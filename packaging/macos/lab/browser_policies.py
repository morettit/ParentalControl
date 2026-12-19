#!/usr/bin/env python3
"""Scenario "browser" (F0.6): do the browsers of a macOS runner apply the DNS policies of M17?

Firefox: the policies written with `defaults` (DNSOverHTTPS disabled and locked).
Chrome and Edge: DnsOverHttpsMode=off, written by the scenario as managed preferences.
Usage: browser_policies.py <results file>
"""
import sys
import time

from selenium import webdriver

RESULTS = sys.argv[1]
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


def record(name, status, detail):
    line = f"{name:<32} {status:<5} {str(detail)[:150]}"
    print(line, flush=True)
    with open(RESULTS, "a", encoding="utf-8") as results:
        results.write(line + "\n")


def firefox():
    options = webdriver.FirefoxOptions()
    options.binary_location = "/Applications/Firefox.app/Contents/MacOS/firefox"
    options.add_argument("-headless")
    # Chrome context, to read the policy engine and the preferences (Firefox 138 and later).
    options.add_argument("-remote-allow-system-access")
    driver = webdriver.Firefox(options=options)
    try:
        version = driver.capabilities.get("browserVersion")
        with driver.context(driver.CONTEXT_CHROME):
            policies = driver.execute_script("return Services.policies.getActivePolicies();")
            mode = driver.execute_script("return Services.prefs.getIntPref('network.trr.mode', -1);")
            locked = driver.execute_script("return Services.prefs.prefIsLocked('network.trr.mode');")
        dns = (policies or {}).get("DNSOverHTTPS")
        if dns == {"Enabled": False, "Locked": True}:
            record("firefox_policy_active", "PASS", f"Firefox {version}: DNSOverHTTPS {dns}")
        else:
            record("firefox_policy_active", "FAIL", f"Firefox {version}: active policies {policies}")
        # 5 means "off by choice": Firefox never turns DNS over HTTPS on by itself.
        if mode == 5 and locked:
            record("firefox_trr_off_and_locked", "PASS", f"network.trr.mode={mode}, locked")
        else:
            record("firefox_trr_off_and_locked", "FAIL", f"network.trr.mode={mode}, locked={locked}")
    finally:
        driver.quit()


def chromium(name, options, binary, factory, page):
    options.binary_location = binary
    options.add_argument("--headless=new")
    driver = factory(options=options)
    try:
        version = driver.capabilities.get("browserVersion")
        driver.get(page)
        time.sleep(3)
        text = driver.execute_script(SHADOW_TEXT)
        start = text.find("DnsOverHttpsMode")
        excerpt = text[start:start + 120] if start >= 0 else text[:200]
        if start >= 0 and " off " in f" {excerpt} ":
            record(f"{name}_policy_applied", "PASS", f"{name} {version}: {excerpt}")
        else:
            record(f"{name}_policy_applied", "FAIL", f"{name} {version}: {excerpt}")
    finally:
        driver.quit()


CHECKS = (
    ("firefox_policy_active", firefox),
    ("chrome_policy_applied", lambda: chromium(
        "chrome", webdriver.ChromeOptions(), "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
        webdriver.Chrome, "chrome://policy")),
    ("edge_policy_applied", lambda: chromium(
        "edge", webdriver.EdgeOptions(), "/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge",
        webdriver.Edge, "edge://policy")),
)
for name, check in CHECKS:
    try:
        check()
    except Exception as error:  # a browser that cannot start must not hide the others
        record(name, "FAIL", f"{type(error).__name__}: {error}")
