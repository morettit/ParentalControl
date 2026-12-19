#!/usr/bin/env bash
# F0.5 on Linux: do the browsers read the DNS policies where M12 writes them?
# Chrome and Edge as the runner image installs them, Vivaldi from its .deb (which directory does it
# read?), Firefox from the Mozilla .deb and from the snap (does the snap read /etc/firefox?).
# Usage, as a user with sudo on a disposable Ubuntu such as a GitHub runner:
#   f0_browsers.sh <shared lab directory> <results directory>
# SKIP_SNAP=1 leaves the snap out (WSL: snapd runs there without AppArmor, so it proves nothing).
set -u
SHARED="$1"
OUT="$2"
mkdir -p "$OUT"
RESULTS="$OUT/results.txt"
TRANSCRIPT="$OUT/transcript.txt"
: > "$RESULTS"
: > "$TRANSCRIPT"
record() { printf '%-32s %-5s %s\n' "$1" "$2" "$3" | tee -a "$RESULTS"; }
capture() {
    local output
    output="$("$@" 2>&1)"
    printf '$ %s\n%s\n\n' "$*" "$output" >> "$TRANSCRIPT"
    printf '%s' "$output"
}
oneline() { printf '%s' "$1" | tr '\n' ' ' | tr -s ' ' | cut -c1-150; }
driver_in() { if [ -n "${1:-}" ] && [ -x "$1/$2" ]; then printf '%s/%s' "$1" "$2"; fi; }
CHROMIUM_POLICY='{ "DnsOverHttpsMode": "off" }'
FIREFOX_POLICY='{ "policies": { "DNSOverHTTPS": { "Enabled": false, "Locked": true } } }'
POLICY_DIRECTORIES="/etc/opt/chrome/policies /etc/opt/edge/policies /etc/opt/vivaldi/policies /etc/vivaldi/policies /etc/chromium/policies /etc/firefox/policies"
NO_SANDBOX=""
if [ "$(id -u)" = 0 ]; then NO_SANDBOX=--no-sandbox; fi

# The files of M12: root 0644 in root 0755 directories.
write_policy() {  # directory, content, file name
    local file="$1/${3:-parentalcontrol.json}"
    sudo install -d -m 0755 "$1"
    printf '%s\n' "$2" | sudo tee "$file" > /dev/null
    sudo chmod 0644 "$file"
}
cleanup() {
    local directory
    for directory in $POLICY_DIRECTORIES; do sudo rm -rf "$directory"; done
}
trap cleanup EXIT
cleanup

. /etc/os-release
record system INFO "$PRETTY_NAME, $(dpkg --print-architecture), AppArmor $(cat /sys/module/apparmor/parameters/enabled 2>/dev/null || echo absent)"
capture python3 -m venv /tmp/pc-lab-venv > /dev/null
capture /tmp/pc-lab-venv/bin/pip install --quiet selenium > /dev/null
record selenium INFO "$(/tmp/pc-lab-venv/bin/python -c 'import selenium; print(selenium.__version__)' 2>&1)"
CHECK() { /tmp/pc-lab-venv/bin/python "$SHARED/browser_policies.py" "$RESULTS" "$@" >> "$TRANSCRIPT" 2>&1; }

# Chrome and Edge, with the drivers of the runner image when it has them.
CHROME="$(command -v google-chrome || true)"
if [ -n "$CHROME" ]; then
    write_policy /etc/opt/chrome/policies/managed "$CHROMIUM_POLICY"
    CHECK chromium chrome_etc_opt_chrome strict chrome "$CHROME" "$(driver_in "${CHROMEWEBDRIVER:-}" chromedriver)"
else
    record chrome_etc_opt_chrome SKIP "Google Chrome is not installed"
fi
EDGE="$(command -v microsoft-edge || command -v microsoft-edge-stable || true)"
if [ -n "$EDGE" ]; then
    write_policy /etc/opt/edge/policies/managed "$CHROMIUM_POLICY"
    CHECK chromium edge_etc_opt_edge strict edge "$EDGE" "$(driver_in "${EDGEWEBDRIVER:-}" msedgedriver)"
else
    record edge_etc_opt_edge SKIP "Microsoft Edge is not installed"
fi

# Vivaldi: the plan guessed /etc/opt/vivaldi. Each candidate directory is tried alone.
ARCH="$(dpkg --print-architecture)"
DEB="$(curl -fsSL "https://repo.vivaldi.com/archive/deb/dists/stable/main/binary-$ARCH/Packages.gz" | zcat \
    | awk '/^Package: vivaldi-stable$/ { found = 1 } found && /^Filename:/ { print $2; exit }')"
if [ -n "$DEB" ] && curl -fsSLo /tmp/pc-lab-vivaldi.deb "https://repo.vivaldi.com/archive/deb/$DEB" \
    && capture sudo apt-get install -y -qq /tmp/pc-lab-vivaldi.deb > /dev/null && [ -x /opt/vivaldi/vivaldi ]; then
    record vivaldi_installed INFO "$(oneline "$(/opt/vivaldi/vivaldi --version 2>&1)")"
    record vivaldi_paths_in_binary INFO "$(strings /opt/vivaldi/vivaldi-bin | grep -oE '^/etc/[A-Za-z0-9_./-]*polic[a-z]*' | sort -u | tr '\n' ' ')"
    # Vivaldi tells the Chromium it is built on through DevTools ("Chrome/156.0..."); its
    # --dump-dom never exits.
    PROFILE="$(mktemp -d)"
    /opt/vivaldi/vivaldi --headless=new $NO_SANDBOX --disable-gpu --remote-debugging-port=9333 \
        --user-data-dir="$PROFILE" about:blank > /dev/null 2>&1 &
    VIVALDI=$!
    VERSION_JSON=""
    for _ in $(seq 60); do
        VERSION_JSON="$(curl -fsS http://127.0.0.1:9333/json/version 2>/dev/null)" && break
        sleep 0.5
    done
    kill "$VIVALDI" 2>/dev/null
    wait "$VIVALDI" 2>/dev/null
    sleep 2
    rm -rf "$PROFILE" 2>/dev/null
    MAJOR="$(printf '%s' "$VERSION_JSON" | grep -oE '"Browser": *"Chrome/[0-9]+' | grep -oE '[0-9]+$')"
    DRIVER=""
    if [ "$ARCH" = amd64 ] && [ -n "$MAJOR" ]; then
        URL="$(curl -fsSL https://googlechromelabs.github.io/chrome-for-testing/latest-versions-per-milestone-with-downloads.json \
            | python3 -c 'import json, sys
milestone = json.load(sys.stdin)["milestones"].get(sys.argv[1], {})
print(next((d["url"] for d in milestone.get("downloads", {}).get("chromedriver", []) if d["platform"] == "linux64"), ""))' "$MAJOR")"
        if [ -n "$URL" ] && curl -fsSLo /tmp/pc-lab-chromedriver.zip "$URL"; then
            rm -rf /tmp/pc-lab-chromedriver
            unzip -q -o /tmp/pc-lab-chromedriver.zip -d /tmp/pc-lab-chromedriver
            DRIVER=/tmp/pc-lab-chromedriver/chromedriver-linux64/chromedriver
        fi
    fi
    record vivaldi_chromium INFO "Chromium $MAJOR, driver ${DRIVER:-none}"
    if [ -n "$DRIVER" ]; then
        APPLIED=""
        for directory in /etc/opt/vivaldi/policies/managed /etc/vivaldi/policies/managed /etc/chromium/policies/managed; do
            cleanup
            write_policy "$directory" "$CHROMIUM_POLICY"
            name="vivaldi_$(printf '%s' "${directory%/policies/managed}" | sed 's#^/##; s#/#_#g')"
            CHECK chromium "$name" observe chrome /opt/vivaldi/vivaldi "$DRIVER"
            if tail -1 "$RESULTS" | grep -q ': applied:'; then APPLIED="$APPLIED $directory"; fi
        done
        case "$(printf '%s' "$APPLIED" | wc -w)" in
            1) record vivaldi_policy_directory PASS "${APPLIED# }" ;;
            0) record vivaldi_policy_directory FAIL "no candidate directory applied" ;;
            *) record vivaldi_policy_directory INFO "several:$APPLIED" ;;
        esac
        cleanup
    else
        record vivaldi_policy_directory SKIP "no ChromeDriver for Chromium $MAJOR on $ARCH"
    fi
else
    record vivaldi_policy_directory FAIL "Vivaldi could not be installed: $(oneline "$(tail -3 "$TRANSCRIPT")")"
fi

# Firefox: one policies.json for every installation that reads /etc/firefox.
write_policy /etc/firefox/policies "$FIREFOX_POLICY" policies.json
if [ -x /usr/lib/firefox/firefox ] && [ "$(readlink -f "$(command -v firefox)")" != /snap/bin/firefox ]; then
    record firefox_deb INFO "$(oneline "$(/usr/lib/firefox/firefox --version 2>/dev/null)")"
    CHECK firefox firefox_deb /usr/lib/firefox/firefox "$(driver_in "${GECKOWEBDRIVER:-}" geckodriver)"
else
    record firefox_deb_policy_active SKIP "no Firefox .deb in /usr/lib/firefox"
fi
if [ "${SKIP_SNAP:-0}" = 1 ]; then
    record firefox_snap_policy_active SKIP "SKIP_SNAP=1"
elif capture sudo snap install firefox > /dev/null && [ -x /snap/firefox/current/usr/lib/firefox/firefox ]; then
    record firefox_snap INFO "$(oneline "$(snap list firefox 2>&1 | tail -1)")"
    record firefox_snap_policy_plug INFO "$(oneline "$(snap connections firefox 2>&1 | grep -iE 'polic|system-files')")"
    CHECK firefox firefox_snap /snap/firefox/current/usr/lib/firefox/firefox /snap/bin/firefox.geckodriver
else
    record firefox_snap_policy_active FAIL "snap install firefox: $(oneline "$(tail -3 "$TRANSCRIPT")")"
fi

echo "summary: $(grep -c ' PASS ' "$RESULTS") pass, $(grep -c ' FAIL ' "$RESULTS") fail" | tee -a "$TRANSCRIPT"