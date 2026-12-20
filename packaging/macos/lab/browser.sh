#!/bin/bash
# Scenario "browser" (F0.6): DNS policies of the browsers on macOS (M17).
. "$(dirname "$0")/common.sh"
init_scenario browser
FIREFOX=/Library/Preferences/org.mozilla.firefox
MANAGED="/Library/Managed Preferences"
FIREFOX_APP=/Applications/Firefox.app/Contents/MacOS/firefox
CHROME_APP="/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"
EDGE_APP="/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge"

capture python3 -m venv /tmp/pc-lab-venv > /dev/null
capture /tmp/pc-lab-venv/bin/pip install --quiet selenium > /dev/null
record selenium INFO "$(/tmp/pc-lab-venv/bin/python -c 'import selenium; print(selenium.__version__)' 2>&1)"

# Firefox: the keys M17 writes with defaults, without device management.
capture sudo defaults write "$FIREFOX" EnterprisePoliciesEnabled -bool TRUE > /dev/null
capture sudo defaults write "$FIREFOX" DNSOverHTTPS__Enabled -bool FALSE > /dev/null
capture sudo defaults write "$FIREFOX" DNSOverHTTPS__Locked -bool TRUE > /dev/null
capture defaults read "$FIREFOX" > /dev/null

# Chrome and Edge read mandatory policies only from a configuration profile. First check: the keys
# of the profile written by hand into the managed preferences that a profile produces (only here,
# on a disposable runner).
sudo mkdir -p "$MANAGED"
for domain in com.google.Chrome com.microsoft.Edge; do
    capture sudo defaults write "$MANAGED/$domain" DnsOverHttpsMode -string off > /dev/null
    sudo chmod 644 "$MANAGED/$domain.plist"
done
sudo killall cfprefsd 2>/dev/null
capture ls -l "$MANAGED" > /dev/null

cleanup() {
    sudo defaults delete "$FIREFOX" > /dev/null 2>&1
    sudo rm -f "$MANAGED/com.google.Chrome.plist" "$MANAGED/com.microsoft.Edge.plist"
    defaults delete com.google.Chrome DnsOverHttpsMode > /dev/null 2>&1
    defaults delete com.microsoft.Edge DnsOverHttpsMode > /dev/null 2>&1
    sudo killall cfprefsd 2>/dev/null
}
trap cleanup EXIT

PYTHON=/tmp/pc-lab-venv/bin/python
CHECK() { "$PYTHON" "$SHARED/browser_policies.py" "$RESULTS" "$@" >> "$TRANSCRIPT" 2>&1; }
CHECK firefox firefox "$FIREFOX_APP"
CHECK chromium chrome_managed_by_hand observe chrome "$CHROME_APP"
CHECK chromium edge_managed_by_hand observe edge "$EDGE_APP"

# Second check: the same key in the preferences of the account. Chrome and Edge apply it as a
# recommended policy: the key and its value are the ones the browsers understand.
for domain in com.google.Chrome com.microsoft.Edge; do
    capture defaults write "$domain" DnsOverHttpsMode -string off > /dev/null
done
CHECK chromium chrome_key_recognized strict chrome "$CHROME_APP"
CHECK chromium edge_key_recognized strict edge "$EDGE_APP"

# The configuration profile of M17: valid, and what macOS says when a tool tries to install it.
PROFILE="$DIR/ParentalControl-Browsers.mobileconfig"
cat > "$PROFILE" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>PayloadDisplayName</key><string>ParentalControl: DNS dei browser</string>
  <key>PayloadIdentifier</key><string>io.github.morettit.parentalcontrol.browsers</string>
  <key>PayloadScope</key><string>System</string>
  <key>PayloadType</key><string>Configuration</string>
  <key>PayloadUUID</key><string>$(uuidgen)</string>
  <key>PayloadVersion</key><integer>1</integer>
  <key>PayloadContent</key>
  <array>
    <dict>
      <key>PayloadType</key><string>com.google.Chrome</string>
      <key>PayloadIdentifier</key><string>io.github.morettit.parentalcontrol.browsers.chrome</string>
      <key>PayloadUUID</key><string>$(uuidgen)</string>
      <key>PayloadVersion</key><integer>1</integer>
      <key>DnsOverHttpsMode</key><string>off</string>
    </dict>
    <dict>
      <key>PayloadType</key><string>com.microsoft.Edge</string>
      <key>PayloadIdentifier</key><string>io.github.morettit.parentalcontrol.browsers.edge</string>
      <key>PayloadUUID</key><string>$(uuidgen)</string>
      <key>PayloadVersion</key><integer>1</integer>
      <key>DnsOverHttpsMode</key><string>off</string>
    </dict>
  </array>
</dict>
</plist>
EOF
if capture plutil -lint "$PROFILE" | grep -q ': OK'; then
    record profile_is_valid_plist PASS "plutil -lint OK"
else
    record profile_is_valid_plist FAIL "$(oneline "$(plutil -lint "$PROFILE" 2>&1)")"
fi
record profile_install_by_tool INFO "$(oneline "$(capture sudo profiles install -path "$PROFILE")")"
record profiles_show INFO "$(oneline "$(capture sudo profiles show -type configuration)")"
