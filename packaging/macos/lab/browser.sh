#!/bin/bash
# Scenario "browser" (F0.6): DNS policies of the browsers on macOS (M17).
. "$(dirname "$0")/common.sh"
init_scenario browser
FIREFOX=/Library/Preferences/org.mozilla.firefox
MANAGED="/Library/Managed Preferences"

capture python3 -m venv /tmp/pc-lab-venv > /dev/null
capture /tmp/pc-lab-venv/bin/pip install --quiet selenium > /dev/null
record selenium INFO "$(/tmp/pc-lab-venv/bin/python -c 'import selenium; print(selenium.__version__)' 2>&1)"

# Firefox: the keys M17 writes with defaults, without device management.
capture sudo defaults write "$FIREFOX" EnterprisePoliciesEnabled -bool TRUE > /dev/null
capture sudo defaults write "$FIREFOX" DNSOverHTTPS__Enabled -bool FALSE > /dev/null
capture sudo defaults write "$FIREFOX" DNSOverHTTPS__Locked -bool TRUE > /dev/null
capture defaults read "$FIREFOX" > /dev/null

# Chrome and Edge read mandatory policies only from a configuration profile. Here, on a disposable
# runner and only here, the keys of the profile go straight into the managed preferences that an
# installed profile produces: this checks the keys, not the approval.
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
    sudo killall cfprefsd 2>/dev/null
}
trap cleanup EXIT

/tmp/pc-lab-venv/bin/python "$LAB/browser_policies.py" "$RESULTS" >> "$TRANSCRIPT" 2>&1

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
