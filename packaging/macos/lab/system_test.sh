#!/bin/bash
# The system test of the protection of macOS (phase 3), on a disposable runner, as the account at
# the console with sudo, like the other scenarios of the lab. It installs the CLI from the folder of
# its archive with sudo ./ParentalControl --install-service and checks:
# - the launchd daemon, the folder of the program and the command of the help;
# - every network service asks the filter, and the system resolver refuses a blocked name;
# - the account at the console is recognised, and exempting it lifts the blocks;
# - a service changed or added afterwards asks the filter again within a minute;
# - Firefox applies its policies and Chrome understands the keys of the profile;
# - the daemon comes back after a crash and after a repair of the database.
# Then it removes the protection and checks that every service has its DNS servers back and that
# the computer is as before.
# Usage: system_test.sh <folder of the CLI> <results directory>
set -u
SOURCE="$(cd "$1" && pwd)"
mkdir -p "$2"
# Read by init_scenario in common.sh.
# shellcheck disable=SC2034
OUT="$(cd "$2" && pwd)"
. "$(dirname "$0")/common.sh"
init_scenario system

LABEL=io.github.morettit.parentalcontrol
PLIST="/Library/LaunchDaemons/$LABEL.plist"
NEWSYSLOG=/etc/newsyslog.d/parentalcontrol.conf
ROOT="/Library/Application Support/ParentalControl"
INSTALLED="$ROOT/ParentalControl"
SETTINGS="$ROOT/appsettings.json"
STATUS="$ROOT/status.json"
PROFILE="$ROOT/ParentalControl-Browsers.mobileconfig"
SERVICE_LOG=/Library/Logs/ParentalControl/service.log
OUTPUT_LOG=/Library/Logs/ParentalControl/output.log
FIREFOX=/Library/Preferences/org.mozilla.firefox
FIREFOX_APP=/Applications/Firefox.app/Contents/MacOS/firefox
CHROME_APP="/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"
BLOCKED=example.org
ALLOWED=example.com
LAB_SERVICE="PC Lab DNS"
NEW_SERVICE="PC Lab new"
LAB_SERVER=192.0.2.1
CONSOLE_USER="$(stat -f%Su /dev/console)"
CONSOLE_SID="S-1-22-1-$(id -u "$CONSOLE_USER")"
VENV=/tmp/pc-system-venv

# A check that passes when the command succeeds.
check() {
    local name="$1" output
    shift
    if output="$(capture "$@" 2>&1)"; then
        record "$name" PASS "$*"
    else
        record "$name" FAIL "$* → $(oneline "$output")"
    fi
}

# A check that passes when the command fails.
check_not() {
    local name="$1" output
    shift
    if output="$(capture "$@" 2>&1)"; then
        record "$name" FAIL "$* succeeded: $(oneline "$output")"
    else
        record "$name" PASS "! $*"
    fi
}

# The address that an application gets for a name, from the resolver of the system.
resolve() {
    python3 -c 'import socket, sys
try:
    print(socket.gethostbyname(sys.argv[1]))
except OSError as error:
    print("error:", error)' "$1"
}

# The DNS servers of a service, without the note of a disabled service.
dns_of() {
    networksetup -getdnsservers "$1" | grep -v '^(Please note'
}

list_services() {
    networksetup -listallnetworkservices | tail -n +2 | sed 's/^\*//'
}

# Waits up to the given seconds for a command to succeed.
wait_for() {
    local seconds="$1" waited=0
    shift
    while ! "$@" > /dev/null 2>&1; do
        if [ "$waited" -ge "$seconds" ]; then
            return 1
        fi
        sleep 1
        waited=$((waited + 1))
    done
}

is_blocked() { [ "$(resolve "$BLOCKED")" = 0.0.0.0 ]; }
is_resolved() { local answer; answer="$(resolve "$1")"; [ -n "$answer" ] && [ "$answer" != 0.0.0.0 ] && [ "${answer#error}" = "$answer" ]; }
asks_filter() { [ "$(dns_of "$1")" = 127.0.0.1 ]; }
# Matched in a variable: grep -q stops reading at the first match, and the printf of capture then
# fails with a broken pipe.
resolver_asks_filter() {
    case "$(capture scutil --dns)" in
        *"nameserver[0] : 127.0.0.1"*) return 0 ;;
        *) return 1 ;;
    esac
}
history_private() { [ "$(stat -f '%OLp' "$ROOT/data" 2>/dev/null)" = 750 ]; }
daemon_pid() { sudo launchctl print "system/$LABEL" 2>/dev/null | awk '$1 == "pid" { print $3; exit }'; }
daemon_restarted() { local pid; pid="$(daemon_pid)"; [ -n "$pid" ] && [ "$pid" != "$1" ]; }
console_recognised() {
    python3 -c 'import json, sys
status = json.load(open(sys.argv[1]))
sys.exit(0 if sys.argv[2] in (status.get("BrowserPolicies") or {}).get("Users", []) else 1)' "$STATUS" "$CONSOLE_SID"
}
firefox_locked() {
    local values
    values="$(defaults read "$FIREFOX" 2>/dev/null)"
    printf '%s' "$values" | grep -q 'EnterprisePoliciesEnabled = 1;' &&
        printf '%s' "$values" | grep -q '"DNSOverHTTPS__Enabled" = 0;' &&
        printf '%s' "$values" | grep -q '"DNSOverHTTPS__Locked" = 1;'
}

# Writes the settings of the protection with a change made by a Python expression on "data", and
# saves them as the interface does.
save_settings() {
    local name="$1" change="$2" edited="$DIR/$1.json" sum
    python3 -c 'import json, sys
data = json.load(open(sys.argv[3]))
exec(sys.argv[1])
json.dump(data, open(sys.argv[2], "w"), indent=2)' "$change" "$edited" "$SETTINGS"
    sum="$(shasum -a 256 "$SETTINGS" | cut -d' ' -f1)"
    check "$name" sudo "$INSTALLED" --save-settings "$edited" --expected-sha256 "$sum"
}

# Whatever happens, the runner keeps a DNS that works: the next steps of the workflow need it.
cleanup() {
    if [ -e "$PLIST" ]; then
        sudo "$INSTALLED" --uninstall-service > /dev/null 2>&1
    fi
    for name in "$LAB_SERVICE" "$NEW_SERVICE"; do
        sudo networksetup -removenetworkservice "$name" > /dev/null 2>&1
    done
    defaults delete com.google.Chrome DnsOverHttpsMode > /dev/null 2>&1
    rm -rf "$VENV"
}
trap cleanup EXIT

record system INFO "$(sw_vers -productName) $(sw_vers -productVersion) ($(sw_vers -buildVersion)), $(uname -m); console: $CONSOLE_USER, $CONSOLE_SID"
if [ -e "$PLIST" ] || [ -e "$INSTALLED" ]; then
    record clean_system FAIL "the protection is already installed here: not touching it"
    trap - EXIT
    exit 1
fi

# A service with servers of its own, besides those of DHCP: disabled, so that it never takes the
# network of the runner.
ORDER="$(capture networksetup -listnetworkserviceorder)"
PRIMARY="$(printf '%s\n' "$ORDER" | sed -n 's/^([0-9]*) //p' | head -1)"
HARDWARE_PORT="$(printf '%s\n' "$ORDER" | sed -n 's/^(Hardware Port: \([^,]*\),.*/\1/p' | head -1)"
capture sudo networksetup -createnetworkservice "$LAB_SERVICE" "$HARDWARE_PORT" > /dev/null
capture sudo networksetup -setnetworkserviceenabled "$LAB_SERVICE" off > /dev/null
capture sudo networksetup -setdnsservers "$LAB_SERVICE" "$LAB_SERVER" > /dev/null

# What the computer had: the servers of every service, /etc/hosts and the preferences of Firefox.
list_services > "$DIR/services"
index=0
while IFS= read -r service; do
    index=$((index + 1))
    capture networksetup -getdnsservers "$service" > "$DIR/before-$index.txt"
done < "$DIR/services"
HOSTS_BEFORE="$(cat /etc/hosts)"
FIREFOX_BEFORE="$(defaults read "$FIREFOX" 2>&1)"
UPSTREAM="$(scutil --dns | awk '/nameserver\[0\]/ { print $3; exit }')"
record before INFO "primary '$PRIMARY' on '$HARDWARE_PORT', resolver $UPSTREAM; $(wc -l < "$DIR/services" | tr -d ' ') services"

# The filter asks 1.1.1.1. A runner that cannot reach it gets its own resolver in the settings of
# the archive, as parents behind such a network would choose.
if [ -n "$(dig +short +time=3 +tries=1 @1.1.1.1 "$ALLOWED" A 2>/dev/null)" ]; then
    record upstream INFO "1.1.1.1 answers from this runner"
else
    python3 -c 'import json, sys
path = sys.argv[1]
data = json.load(open(path))
data["ParentalControl"].setdefault("Tracking", {})["UpstreamDns"] = sys.argv[2]
json.dump(data, open(path, "w"), indent=2)' "$SOURCE/appsettings.json" "$UPSTREAM"
    record upstream INFO "1.1.1.1 does not answer from this runner: the filter asks $UPSTREAM"
fi

if INSTALL_OUTPUT="$(capture sudo "$SOURCE/ParentalControl" --install-service 2>&1)"; then
    record install PASS "$(oneline "$INSTALL_OUTPUT")"
else
    record install FAIL "$(oneline "$INSTALL_OUTPUT")"
fi
check daemon_loaded sudo launchctl print "system/$LABEL"
check plist_of_root test "$(stat -f '%Su:%OLp' "$PLIST")" = root:644
check program_installed test -x "$INSTALLED"
check program_signed codesign --verify --strict "$INSTALLED"
# The files of the protection are root's, whoever unpacked the archive: a copy can keep its owner.
check program_of_root test "$(stat -f '%Su' "$INSTALLED")" = root
check library_of_root test "$(stat -f '%Su' "$ROOT/libe_sqlite3.dylib")" = root
check settings_of_root test "$(stat -f '%Su' "$SETTINGS")" = root
check folder_of_root test "$(stat -f '%Su:%OLp' "$ROOT")" = root:755
check settings_readable_by_all test "$(stat -f '%OLp' "$SETTINGS")" = 644
check command_linked test "$(readlink /usr/local/bin/parentalcontrol)" = "$INSTALLED"
check newsyslog_rotates_the_log test -f "$NEWSYSLOG"
check log_written wait_for 30 sudo test -s "$SERVICE_LOG"
# launchd keeps its file for what the runtime writes before the log starts: nothing, normally.
check_not output_without_log sudo grep -q 'info: ' "$OUTPUT_LOG"
check filter_answers wait_for 30 dig +short +time=2 +tries=1 @127.0.0.1 "$ALLOWED" A
# The history is private to root and the group of the folder: the daemon runs with Umask 027.
check history_private wait_for 30 history_private
record history_owner INFO "$(stat -f '%Su:%Sg %OLp %N' "$ROOT" "$ROOT/data" 2>&1 | tr '\n' ';')"
if printf '%s' "$INSTALL_OUTPUT" | grep -qF "open \"$PROFILE\""; then
    record install_explains_profile PASS "the installation says how to approve the profile"
else
    record install_explains_profile FAIL "$(oneline "$INSTALL_OUTPUT")"
fi

# Every service asks the filter, the disabled ones too.
wrong=""
while IFS= read -r service; do
    asks_filter "$service" || wrong="$wrong '$service': $(oneline "$(dns_of "$service")");"
done < "$DIR/services"
if [ -z "$wrong" ]; then
    record services_ask_filter PASS "every service has 127.0.0.1"
else
    record services_ask_filter FAIL "$wrong"
fi
if resolver_asks_filter; then
    record system_resolver_uses_filter PASS "scutil --dns lists 127.0.0.1 first"
else
    record system_resolver_uses_filter FAIL "127.0.0.1 not first in scutil --dns"
fi

# The account at the console is recognised: status.json names it among the filtered accounts.
if wait_for 60 console_recognised; then
    record console_user_recognised PASS "$CONSOLE_SID in the browser policies of status.json"
else
    record console_user_recognised FAIL "$(oneline "$(sudo cat "$STATUS" 2>&1)")"
fi

# The browsers lose their secure DNS: Firefox through its preferences, the Chromium browsers
# through the profile that the parents approve.
if wait_for 30 firefox_locked; then
    record firefox_policies PASS "EnterprisePoliciesEnabled, DNSOverHTTPS disabled and locked"
else
    record firefox_policies FAIL "$(oneline "$(defaults read "$FIREFOX" 2>&1)")"
fi
check profile_valid plutil -lint "$PROFILE"
check profile_readable_by_all test "$(stat -f '%OLp' "$PROFILE")" = 644
capture python3 -m venv "$VENV" > /dev/null
capture "$VENV/bin/pip" install --quiet selenium > /dev/null
# The browser checks write their results themselves: they are shown here too.
BROWSER_CHECK() {
    local before
    before="$(wc -l < "$RESULTS")"
    "$VENV/bin/python" "$SHARED/browser_policies.py" "$RESULTS" "$@" >> "$TRANSCRIPT" 2>&1
    tail -n +"$((before + 1))" "$RESULTS"
}
if [ -x "$FIREFOX_APP" ]; then
    BROWSER_CHECK firefox firefox "$FIREFOX_APP"
else
    record firefox SKIP "Firefox is not installed on this runner"
fi
# The keys of the payload of Chrome, written in the preferences of the account: Chrome lists them
# as recommended policies (F0.6), so it understands what the profile asks.
KEYS="$(python3 -c 'import plistlib, sys
profile = plistlib.load(open(sys.argv[1], "rb"))
payload = next(p for p in profile["PayloadContent"] if p["PayloadType"] == "com.google.Chrome")
for key, value in payload.items():
    if not key.startswith("Payload"):
        print(key, value)' "$PROFILE" 2>&1)"
record chrome_payload INFO "$(oneline "$KEYS")"
if [ -x "$CHROME_APP" ] && [ "$KEYS" = "DnsOverHttpsMode off" ]; then
    capture defaults write com.google.Chrome DnsOverHttpsMode -string off > /dev/null
    BROWSER_CHECK chromium chrome_understands_profile strict chrome "$CHROME_APP"
    defaults delete com.google.Chrome DnsOverHttpsMode > /dev/null 2>&1
else
    record chrome_understands_profile FAIL "Chrome missing or unexpected payload: $(oneline "$KEYS")"
fi

# The parents block a name: the system resolver refuses it, the other names still resolve.
save_settings block_name 'data["ParentalControl"]["BlockedDomains"] = ["'"$BLOCKED"'"]'
if wait_for 60 is_blocked; then
    record blocked_by_system_resolver PASS "$BLOCKED → 0.0.0.0 for an application"
else
    record blocked_by_system_resolver FAIL "$BLOCKED → $(resolve "$BLOCKED")"
fi
check blocked_by_filter test "$(dig +short +time=3 +tries=1 @127.0.0.1 "$BLOCKED" A)" = 0.0.0.0
if is_resolved "$ALLOWED"; then
    record others_resolve PASS "$ALLOWED → $(resolve "$ALLOWED")"
else
    record others_resolve FAIL "$ALLOWED → $(resolve "$ALLOWED")"
fi
CANARY="$(capture dig +time=3 +tries=1 use-application-dns.net)"
case "$CANARY" in
    *"status: NXDOMAIN"*) record canary_refused PASS "use-application-dns.net: NXDOMAIN through the system resolver" ;;
    *) record canary_refused FAIL "$(oneline "$CANARY")" ;;
esac

# Exempting the account at the console lifts the blocks; taking the exemption back restores them.
save_settings exempt_console 'data["ParentalControl"]["Users"]["Exempt"] = [{"Sid": "'"$CONSOLE_SID"'", "Name": "'"$CONSOLE_USER"'"}]'
if wait_for 60 is_resolved "$BLOCKED"; then
    record exempt_console_unblocked PASS "$BLOCKED → $(resolve "$BLOCKED") for the exempt account"
else
    record exempt_console_unblocked FAIL "$BLOCKED → $(resolve "$BLOCKED")"
fi
save_settings filter_console 'data["ParentalControl"]["Users"]["Exempt"] = []'
if wait_for 60 is_blocked; then
    record console_filtered_again PASS "$BLOCKED → 0.0.0.0 again"
else
    record console_filtered_again FAIL "$BLOCKED → $(resolve "$BLOCKED")"
fi

# A service whose servers someone changes, and a service added afterwards, ask the filter again
# at the next check of the daemon, every minute.
capture sudo networksetup -setdnsservers "$PRIMARY" 9.9.9.9 > /dev/null
capture sudo networksetup -createnetworkservice "$NEW_SERVICE" "$HARDWARE_PORT" > /dev/null
capture sudo networksetup -setnetworkserviceenabled "$NEW_SERVICE" off > /dev/null
if wait_for 100 asks_filter "$PRIMARY"; then
    record changed_service_back PASS "'$PRIMARY' asks the filter again"
else
    record changed_service_back FAIL "'$PRIMARY': $(oneline "$(dns_of "$PRIMARY")")"
fi
if wait_for 100 asks_filter "$NEW_SERVICE"; then
    record new_service_redirected PASS "'$NEW_SERVICE' asks the filter"
else
    record new_service_redirected FAIL "'$NEW_SERVICE': $(oneline "$(dns_of "$NEW_SERVICE")")"
fi

# launchd starts the daemon again after a crash, and a repair of the database stops and starts it.
PID_BEFORE="$(daemon_pid)"
capture sudo kill -9 "$PID_BEFORE" > /dev/null
if wait_for 60 daemon_restarted "$PID_BEFORE" && wait_for 60 dig +short +time=2 +tries=1 @127.0.0.1 "$ALLOWED" A; then
    record daemon_back_after_crash PASS "pid $PID_BEFORE killed, $(daemon_pid) answers"
else
    record daemon_back_after_crash FAIL "pid $PID_BEFORE killed, now '$(daemon_pid)'"
fi
check repair_db sudo "$INSTALLED" --repair-db
check daemon_loaded_after_repair sudo launchctl print "system/$LABEL"
check filter_answers_after_repair wait_for 60 dig +short +time=2 +tries=1 @127.0.0.1 "$ALLOWED" A

# Removal: everything goes back, the program stays.
if UNINSTALL_OUTPUT="$(capture sudo "$INSTALLED" --uninstall-service 2>&1)"; then
    record uninstall PASS "$(oneline "$UNINSTALL_OUTPUT")"
else
    record uninstall FAIL "$(oneline "$UNINSTALL_OUTPUT")"
fi
check_not daemon_loaded_after sudo launchctl print "system/$LABEL"
check_not plist_after test -e "$PLIST"
check_not newsyslog_after test -e "$NEWSYSLOG"
check_not profile_after test -e "$PROFILE"
check program_kept test -x "$INSTALLED"
index=0
mismatch=""
while IFS= read -r service; do
    index=$((index + 1))
    now="$(capture networksetup -getdnsservers "$service")"
    [ "$now" = "$(cat "$DIR/before-$index.txt")" ] || mismatch="$mismatch '$service': '$(oneline "$now")';"
done < "$DIR/services"
if [ -z "$mismatch" ]; then
    record servers_restored PASS "every service has its servers of before, $LAB_SERVER on '$LAB_SERVICE'"
else
    record servers_restored FAIL "$mismatch"
fi
case "$(dns_of "$NEW_SERVICE")" in
    "There aren't any DNS Servers set on $NEW_SERVICE.") record new_service_restored PASS "'$NEW_SERVICE' back to DHCP" ;;
    *) record new_service_restored FAIL "'$NEW_SERVICE': $(oneline "$(dns_of "$NEW_SERVICE")")" ;;
esac
if resolver_asks_filter; then
    record system_resolver_after FAIL "127.0.0.1 still in scutil --dns"
else
    record system_resolver_after PASS "the system resolver no longer asks the filter"
fi
if [ "$(cat /etc/hosts)" = "$HOSTS_BEFORE" ]; then
    record hosts_as_before PASS "/etc/hosts as before the installation"
else
    record hosts_as_before FAIL "/etc/hosts changed"
fi
FIREFOX_AFTER="$(defaults read "$FIREFOX" 2>&1)"
if printf '%s' "$FIREFOX_AFTER" | grep -q DNSOverHTTPS; then
    record firefox_as_before FAIL "$(oneline "$FIREFOX_AFTER")"
else
    record firefox_as_before PASS "no policy of the protection left; before: $(oneline "$FIREFOX_BEFORE")"
fi
if wait_for 30 is_resolved "$BLOCKED"; then
    record name_resolves_after PASS "$BLOCKED → $(resolve "$BLOCKED") again"
else
    record name_resolves_after FAIL "$BLOCKED → $(resolve "$BLOCKED")"
fi

record summary INFO "$(grep -c ' PASS ' "$RESULTS") pass, $(grep -c ' FAIL ' "$RESULTS") fail, $(grep -cE ' (SKIP|INFO) ' "$RESULTS") skip/info"
if grep -q ' FAIL ' "$RESULTS"; then
    exit 1
fi
