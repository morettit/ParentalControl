#!/bin/bash
# Scenario "sonda" (F0): what a GitHub macOS runner offers to the lab.
. "$(dirname "$0")/common.sh"
init_scenario sonda

record system INFO "$(sw_vers -productName) $(sw_vers -productVersion) ($(sw_vers -buildVersion)), $(uname -m)"
capture sw_vers > /dev/null
capture id > /dev/null
capture who > /dev/null

CONSOLE="$(capture stat -f%Su /dev/console)"
record console_user INFO "$CONSOLE (the account in front of the screen)"
if sudo -n true 2>/dev/null; then
    record sudo_without_password PASS "sudo -n true"
else
    record sudo_without_password FAIL "the scenarios need sudo"
fi
record sip INFO "$(oneline "$(capture csrutil status)")"
record gatekeeper INFO "$(oneline "$(capture spctl --status)")"

capture networksetup -listallnetworkservices > /dev/null
capture networksetup -listallhardwareports > /dev/null
capture networksetup -listnetworkserviceorder > /dev/null
record network_services INFO "$(networksetup -listallnetworkservices | tail -n +2 | tr '\n' ';')"
networksetup -listallnetworkservices | tail -n +2 | sed 's/^\*//' | while IFS= read -r service; do
    capture networksetup -getdnsservers "$service" > /dev/null
    capture networksetup -getinfo "$service" > /dev/null
done
RESOLVER="$(capture scutil --dns)"
record dns_servers INFO "$(printf '%s' "$RESOLVER" | awk '/nameserver\[[0-9]+\]/ { print $3 }' | sort -u | tr '\n' ' ')"
capture cat /etc/resolv.conf > /dev/null

for app in "Google Chrome" "Google Chrome for Testing" "Microsoft Edge" "Firefox" "Safari"; do
    plist="/Applications/$app.app/Contents/Info"
    if [ -f "$plist.plist" ]; then
        record "browser $app" INFO "$(defaults read "$plist" CFBundleShortVersionString 2>&1) ($(defaults read "$plist" CFBundleIdentifier 2>&1))"
    else
        record "browser $app" INFO "not installed"
    fi
done
for driver in chromedriver msedgedriver geckodriver safaridriver; do
    record "driver $driver" INFO "$(oneline "$(capture "$driver" --version)")"
done

if screencapture -x "$DIR/screen.png" 2>> "$TRANSCRIPT" && [ -s "$DIR/screen.png" ]; then
    record screencapture PASS "$(stat -f%z "$DIR/screen.png") bytes, screen capture allowed"
else
    record screencapture FAIL "screen capture not allowed or no screen"
fi

record python INFO "$(python3 --version 2>&1) at $(command -v python3)"
record sqlite INFO "$(sqlite3 --version 2>&1 | cut -d' ' -f1)"
record dotnet INFO "$(oneline "$(capture dotnet --list-sdks)")"
record dig INFO "$(dig -v 2>&1)"
capture sudo profiles status -type enrollment > /dev/null
capture sudo profiles list > /dev/null
capture defaults read /Library/Preferences/org.mozilla.firefox > /dev/null
capture ls -la "/Library/Managed Preferences" > /dev/null
