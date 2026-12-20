#!/usr/bin/env python3
"""Do the browsers apply the DNS policies of the plan (M12 on Linux, M17 on macOS)?

Usage:
  browser_policies.py <results file> firefox <check> <firefox binary> [geckodriver]
      Firefox with DNSOverHTTPS disabled and locked, wherever the scenario wrote the policy.
      Records <check>_policy_active and <check>_trr_off_and_locked.
  browser_policies.py <results file> firefox-running <check> <Marionette port>
      The same for a Firefox started with --marionette and MOZ_REMOTE_ALLOW_SYSTEM_ACCESS=1, such
      as the Flatpak in its sandbox: the check joins it on the Marionette port instead of starting one.
  browser_policies.py <results file> chromium <check> <strict|observe> <chrome|edge> <binary> [driver]
      A Chromium browser with DnsOverHttpsMode=off where the scenario wrote it. "strict" fails when
      the policy is missing, "observe" only reports what the policy page of the browser shows.
Without a driver, Selenium Manager finds one.
"""
import json
import os
import socket
import sys
import time

from selenium import webdriver

SHADOW_TEXT = """
function collect(node) {
    let text = '';
    if (node.shadowRoot) { text += collect(node.shadowRoot); }
    for (const child of node.childNodes) {
        text += child.nodeType === Node.TEXT_NODE ? child.textContent + ' ' : collect(child);
    }
    return text;
}
return collect(document.body).replace(/\\s+/g, ' ');
"""
KINDS = {
    "chrome": (webdriver.ChromeOptions, webdriver.ChromeService, webdriver.Chrome, "chrome://policy"),
    "edge": (webdriver.EdgeOptions, webdriver.EdgeService, webdriver.Edge, "edge://policy"),
}


def record(results, name, status, detail):
    line = f"{name:<32} {status:<5} {str(detail)[:160]}"
    print(line, flush=True)
    with open(results, "a", encoding="utf-8") as file:
        file.write(line + "\n")


def firefox(results, check, binary, driver):
    options = webdriver.FirefoxOptions()
    options.binary_location = binary
    options.add_argument("-headless")
    # geckodriver 0.36 and later must allow the chrome context, which reads the policy engine.
    service = webdriver.FirefoxService(executable_path=driver, service_args=["--allow-system-access"])
    browser = webdriver.Firefox(options=options, service=service)
    try:
        version = browser.capabilities.get("browserVersion")
        with browser.context(browser.CONTEXT_CHROME):
            policies = browser.execute_script("return Services.policies.getActivePolicies();")
            mode = browser.execute_script("return Services.prefs.getIntPref('network.trr.mode', -1);")
            locked = browser.execute_script("return Services.prefs.prefIsLocked('network.trr.mode');")
        firefox_verdict(results, check, version, policies, mode, locked)
    finally:
        browser.quit()


# The Marionette protocol of Firefox, version 3: messages are "<length>:<JSON>"; a command is
# [0, id, name, parameters] and its answer [1, id, error, result].
def marionette(port):
    connection = socket.create_connection(("127.0.0.1", port), timeout=60)
    reader = connection.makefile("rb")

    def receive():
        length = b""
        while not length.endswith(b":"):
            length += reader.read(1)
        return json.loads(reader.read(int(length[:-1])))

    message = [0]

    def send(command, parameters):
        message[0] += 1
        data = json.dumps([0, message[0], command, parameters]).encode()
        connection.sendall(str(len(data)).encode() + b":" + data)
        answer = receive()
        if answer[2]:
            raise RuntimeError(f"{command}: {answer[2]}")
        return answer[3]

    receive()
    return send


def firefox_running(results, check, port):
    send = marionette(int(port))
    version = send("WebDriver:NewSession", {}).get("capabilities", {}).get("browserVersion")
    send("Marionette:SetContext", {"value": "chrome"})

    def run(script):
        return send("WebDriver:ExecuteScript", {"script": script, "args": []}).get("value")

    policies = run("return Services.policies.getActivePolicies();")
    mode = run("return Services.prefs.getIntPref('network.trr.mode', -1);")
    locked = run("return Services.prefs.prefIsLocked('network.trr.mode');")
    firefox_verdict(results, check, version, policies, mode, locked)


def firefox_verdict(results, check, version, policies, mode, locked):
    dns = (policies or {}).get("DNSOverHTTPS")
    if dns == {"Enabled": False, "Locked": True}:
        record(results, f"{check}_policy_active", "PASS", f"Firefox {version}: DNSOverHTTPS {dns}")
    else:
        record(results, f"{check}_policy_active", "FAIL", f"Firefox {version}: active policies {policies}")
    # 5 means "off by choice": Firefox never turns DNS over HTTPS on by itself.
    if mode == 5 and locked:
        record(results, f"{check}_trr_off_and_locked", "PASS", f"network.trr.mode={mode}, locked")
    else:
        record(results, f"{check}_trr_off_and_locked", "FAIL", f"network.trr.mode={mode}, locked={locked}")


def chromium(results, check, strict, kind, binary, driver):
    options_type, service_type, browser_type, page = KINDS[kind]
    options = options_type()
    options.binary_location = binary
    options.add_argument("--headless=new")
    # The sandbox is not under test: Ubuntu 24.04 restricts the user namespaces it needs, and
    # Edge exits at start where no AppArmor profile allows them.
    if sys.platform.startswith("linux") or (hasattr(os, "geteuid") and os.geteuid() == 0):
        options.add_argument("--no-sandbox")
    browser = browser_type(options=options, service=service_type(executable_path=driver))
    try:
        version = browser.capabilities.get("browserVersion")
        browser.get(page)
        time.sleep(3)
        text = browser.execute_script(SHADOW_TEXT)
        start = text.find("DnsOverHttpsMode")
        excerpt = text[start:start + 110] if start >= 0 else "DnsOverHttpsMode not listed"
        applied = start >= 0 and excerpt.split()[1:2] == ["off"]
        if strict:
            record(results, check, "PASS" if applied else "FAIL", f"{version}: {excerpt}")
        else:
            record(results, check, "INFO", f"{version}: {'applied' if applied else 'not applied'}: {excerpt}")
    finally:
        browser.quit()


def main(argv):
    results, mode, check = argv[1], argv[2], argv[3]
    try:
        if mode == "firefox":
            firefox(results, check, argv[4], argv[5] if len(argv) > 5 and argv[5] else None)
        elif mode == "firefox-running":
            firefox_running(results, check, argv[4])
        else:
            strict, kind, binary = argv[4] == "strict", argv[5], argv[6]
            chromium(results, check, strict, kind, binary, argv[7] if len(argv) > 7 and argv[7] else None)
    except Exception as error:  # a browser that cannot start must not hide the others
        name = f"{check}_policy_active" if mode.startswith("firefox") else check
        record(results, name, "FAIL", f"{type(error).__name__}: {str(error).splitlines()[0] if str(error) else ''}")


if __name__ == "__main__":
    main(sys.argv)