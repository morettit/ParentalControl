#!/bin/bash
# Scenario "tools" (M28): the tools that the macOS adapters of the protection run, recorded for
# the command emulators of the tests: dscl (accounts, M8), defaults (the policies of Firefox, M17)
# and launchctl (the daemon, M16), here with a stand-in daemon that only waits.
. "$(dirname "$0")/common.sh"
init_scenario tools

LABEL=io.github.morettit.parentalcontrol
PLIST="/Library/LaunchDaemons/$LABEL.plist"
# A domain of the lab, never one of a browser: defaults writes and deletes keys as the protection
# does with those of Firefox.
LAB_DOMAIN=/Library/Preferences/io.github.morettit.parentalcontrol.lab

# Records the exit code of a command; "-" when the lab only notes it.
expect_exit() {
    local name="$1" wanted="$2" status
    shift 2
    capture "$@" > /dev/null
    status=$?
    if [ "$wanted" = "-" ]; then
        record "$name" INFO "exit $status: $*"
    elif [ "$status" = "$wanted" ]; then
        record "$name" PASS "exit $status: $*"
    else
        record "$name" FAIL "exit $status, wanted $wanted: $*"
    fi
}

record system INFO "$(sw_vers -productName) $(sw_vers -productVersion) ($(sw_vers -buildVersion)), $(uname -m)"

# Accounts: the whole list with their UIDs, the full name of one, and a name that does not exist.
expect_exit dscl_list 0 dscl . -list /Users UniqueID
expect_exit dscl_realname 0 dscl . -read "/Users/$(id -un)" RealName
expect_exit dscl_missing - dscl . -read /Users/pc-nobody-here RealName

# Preferences of the system: keys written, read back, deleted one at a time. The domain did not
# exist before; the lab removes its file at the end.
if [ -e "$LAB_DOMAIN.plist" ]; then
    record defaults_absent FAIL "$LAB_DOMAIN.plist already exists on this Mac: not touching it"
else
    expect_exit defaults_unknown 1 defaults read "$LAB_DOMAIN"
    expect_exit defaults_write_bool 0 sudo defaults write "$LAB_DOMAIN" LabEnabled -bool TRUE
    expect_exit defaults_write_string 0 sudo defaults write "$LAB_DOMAIN" LabMode -string off
    expect_exit defaults_read 0 defaults read "$LAB_DOMAIN"
    expect_exit defaults_delete 0 sudo defaults delete "$LAB_DOMAIN" LabEnabled
    expect_exit defaults_read_rest 0 defaults read "$LAB_DOMAIN"
    expect_exit defaults_delete_last 0 sudo defaults delete "$LAB_DOMAIN" LabMode
    # The domain of the last key goes away with it.
    expect_exit defaults_read_emptied 1 defaults read "$LAB_DOMAIN"
    sudo rm -f "$LAB_DOMAIN.plist"
fi

# The daemon of the protection: from unknown to loaded, restarted, unloaded and removed, as
# --install-service and --uninstall-service go through it.
if [ -e "$PLIST" ]; then
    record daemon_absent FAIL "$PLIST already exists on this Mac: not touching it"
    exit 0
fi
cat > "$DIR/stand-in.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>Label</key>
    <string>$LABEL</string>
    <key>ProgramArguments</key>
    <array>
        <string>/bin/sleep</string>
        <string>86400</string>
    </array>
    <key>RunAtLoad</key>
    <true/>
    <key>KeepAlive</key>
    <true/>
</dict>
</plist>
EOF
expect_exit daemon_unknown 113 sudo launchctl print "system/$LABEL"
expect_exit plist_written 0 sudo install -m 0644 -o root -g wheel "$DIR/stand-in.plist" "$PLIST"
expect_exit bootstrap 0 sudo launchctl bootstrap system "$PLIST"
expect_exit print_loaded 0 sudo launchctl print "system/$LABEL"
expect_exit bootstrap_again - sudo launchctl bootstrap system "$PLIST"
expect_exit kickstart 0 sudo launchctl kickstart -k "system/$LABEL"
expect_exit bootout 0 sudo launchctl bootout "system/$LABEL"
expect_exit print_unloaded 113 sudo launchctl print "system/$LABEL"
expect_exit bootout_again - sudo launchctl bootout "system/$LABEL"
expect_exit kickstart_unloaded - sudo launchctl kickstart -k "system/$LABEL"
expect_exit plist_removed 0 sudo rm -f "$PLIST"
