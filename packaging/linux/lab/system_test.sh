#!/usr/bin/env bash
# The system test of the protection of Linux (phase 2), as root on a disposable system with
# systemd: a container of the lab (run_system_test.sh) or a GitHub runner. It installs the CLI,
# from the folder of its archive or from its .deb or .rpm package, checks that the DNS of an
# account that is not root goes through the filter, that a blocked name is refused to it but not
# to root and that DNS over TLS is refused, that the table comes back with the service and that a
# repair of the database leaves the protection running; a package is also updated, which keeps the
# protection running. Then it removes the protection, or the package, and checks that the
# computer is as before.
# Usage: system_test.sh <folder of the CLI | .deb | .rpm> <results directory>
set -u
SOURCE="$(realpath "$1")"
OUT="$2"
UNIT=parentalcontrol.service
KID=labkid
BLOCKED=example.org
ALLOWED=example.com
INSTALLED=/opt/parentalcontrol/ParentalControl
SETTINGS=/etc/parentalcontrol/appsettings.json
STATUS=/var/lib/parentalcontrol/status.json
PACKAGE=parentalcontrol-cli
case "$SOURCE" in
    *.deb) FLOW=deb ;;
    *.rpm) FLOW=rpm ;;
    *) FLOW=archive ;;
esac
mkdir -p "$OUT"
TRANSCRIPT="$OUT/transcript.txt"
RESULTS="$OUT/results.txt"
printf '# transcript format 2\n' > "$TRANSCRIPT"
: > "$RESULTS"

log() { printf '%s\n' "$*" | tee -a "$TRANSCRIPT"; }
record() { printf '%-30s %-5s %s\n' "$1" "$2" "$3" | tee -a "$RESULTS"; }
oneline() { printf '%s' "$1" | tr '\n' ' ' | cut -c1-110; }
# Runs a command and keeps it in the transcript in format 2; prints the output and the errors and
# returns the exit code of the command.
capture() {
    local output status errors
    errors="$(mktemp)"
    output="$("$@" 2>"$errors")"
    status=$?
    {
        printf '$'
        printf ' %q' "$@"
        printf '\n%s\n' "$output"
        if [ -s "$errors" ]; then
            printf '[stderr]\n%s\n' "$(cat "$errors")"
        fi
        printf '[exit %s]\n\n' "$status"
    } >> "$TRANSCRIPT"
    printf '%s' "$output"
    if [ -s "$errors" ]; then
        printf '\n%s' "$(cat "$errors")"
    fi
    rm -f "$errors"
    return $status
}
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
as_kid() { runuser -u "$KID" -- "$@"; }
first_address() { "$@" 2>/dev/null | grep -Ev '^;|^$' | head -1; }
DIG=(dig +time=3 +tries=1 +short)
# The package manager of the system, without questions.
apt_get() { DEBIAN_FRONTEND=noninteractive apt-get -y -q "$@"; }
package_install() { if [ "$FLOW" = deb ]; then apt_get install "$SOURCE"; else dnf install -y -q "$SOURCE"; fi; }
package_update() { if [ "$FLOW" = deb ]; then apt_get install --reinstall "$SOURCE"; else dnf reinstall -y -q "$SOURCE"; fi; }
package_remove() { if [ "$FLOW" = deb ]; then apt_get remove "$PACKAGE"; else dnf remove -y -q "$PACKAGE"; fi; }

. /etc/os-release
log "system: $PRETTY_NAME, kernel $(uname -r), systemd $(systemctl --version | awk 'NR == 1 { print $2 }'), from the $FLOW"
if [ "$(id -u)" != 0 ]; then
    record root FAIL "run the system test as root"
    exit 1
fi
if [ -e "/etc/systemd/system/$UNIT" ] || [ -e "/usr/lib/systemd/system/$UNIT" ] || [ -e "$INSTALLED" ]; then
    record clean_system FAIL "the protection is already installed here: not touching it"
    exit 1
fi
id "$KID" > /dev/null 2>&1 || useradd --create-home "$KID"
HOSTS_BEFORE="$(cat /etc/hosts)"
FIREFOX=/etc/firefox/policies/policies.json
CHROME=/etc/opt/chrome/policies/managed/parentalcontrol.json
FIREFOX_BEFORE="$(cat "$FIREFOX" 2>/dev/null)"
BEFORE="$(first_address as_kid "${DIG[@]}" @1.1.1.1 "$BLOCKED" A)"
record kid_before INFO "$BLOCKED → ${BEFORE:-no answer}"

# The package puts the program, its command, its unit and its settings in place, but the
# protection stays off until the parents turn it on, as with the archive.
if [ "$FLOW" = archive ]; then
    PROGRAM="$SOURCE/ParentalControl"
else
    [ "$FLOW" = deb ] && capture apt-get update -q > /dev/null
    check package_install package_install
    check package_program test -x "$INSTALLED"
    check package_command test "$(readlink -f /usr/bin/parentalcontrol)" = "$INSTALLED"
    check package_unit test -f "/usr/lib/systemd/system/$UNIT"
    check package_settings test -f "$SETTINGS"
    check_not package_protection_off systemctl is-enabled --quiet "$UNIT"
    PROGRAM=parentalcontrol
fi
if output="$(capture "$PROGRAM" --install-service 2>&1)"; then
    record install PASS "$(oneline "$output")"
else
    record install FAIL "$(oneline "$output")"
    capture journalctl -u "$UNIT" --no-pager -n 40 > "$OUT/journal.txt" 2>&1
fi
check unit_enabled systemctl is-enabled --quiet "$UNIT"
check unit_active systemctl is-active --quiet "$UNIT"
check table_loaded nft list table inet parentalcontrol
check program_installed test -x "$INSTALLED"
check program_of_root test "$(stat -c %U "$INSTALLED")" = root
check settings_installed test -f "$SETTINGS"
check settings_readable_by_all test "$(stat -c %a "$SETTINGS")" = 644
# The command of the help: the package brings it, the installation from the archive links it.
if [ "$FLOW" = archive ]; then
    check command_linked test "$(readlink -f /usr/local/bin/parentalcontrol)" = "$INSTALLED"
else
    check_not command_not_linked test -e /usr/local/bin/parentalcontrol
fi

# The parents block a name: the CLI replaces the settings, the running protection reads them.
python3 - "$SETTINGS" "$BLOCKED" "$OUT/edited.json" <<'EOF'
import json
import sys
path, domain, edited = sys.argv[1:]
with open(path, encoding="utf-8") as source:
    data = json.load(source)
data["ParentalControl"]["BlockedDomains"] = [domain]
with open(edited, "w", encoding="utf-8") as target:
    json.dump(data, target, indent=2)
EOF
chmod 644 "$OUT/edited.json"
check save_settings "$INSTALLED" --save-settings "$OUT/edited.json" --expected-sha256 "$(sha256sum "$SETTINGS" | cut -d' ' -f1)"

ANSWER=""
for _ in $(seq 60); do
    ANSWER="$(first_address as_kid "${DIG[@]}" @1.1.1.1 "$BLOCKED" A)"
    [ "$ANSWER" = 0.0.0.0 ] && break
    sleep 1
done
if [ "$ANSWER" = 0.0.0.0 ]; then
    record kid_blocked_udp PASS "$BLOCKED → 0.0.0.0, asked of 1.1.1.1"
else
    record kid_blocked_udp FAIL "$BLOCKED → ${ANSWER:-no answer}"
    capture journalctl -u "$UNIT" --no-pager -n 60 > "$OUT/journal.txt" 2>&1
fi
check kid_blocked_tcp test "$(first_address as_kid "${DIG[@]}" +tcp @9.9.9.9 "$BLOCKED" A)" = 0.0.0.0
check kid_blocked_ipv6 test "$(first_address as_kid "${DIG[@]}" @1.1.1.1 "$BLOCKED" AAAA)" = "::"
ALLOWED_ANSWER="$(first_address as_kid "${DIG[@]}" @1.1.1.1 "$ALLOWED" A)"
if [ -n "$ALLOWED_ANSWER" ] && [ "$ALLOWED_ANSWER" != 0.0.0.0 ]; then
    record kid_resolves_others PASS "$ALLOWED → $ALLOWED_ANSWER through the filter"
else
    record kid_resolves_others FAIL "$ALLOWED → ${ALLOWED_ANSWER:-no answer}"
fi
ROOT_ANSWER="$(first_address "${DIG[@]}" @1.1.1.1 "$BLOCKED" A)"
if [ -n "$ROOT_ANSWER" ] && [ "$ROOT_ANSWER" != 0.0.0.0 ]; then
    record root_not_filtered PASS "$BLOCKED → $ROOT_ANSWER for root"
else
    record root_not_filtered FAIL "$BLOCKED → ${ROOT_ANSWER:-no answer} for root"
fi
DOT="$(capture as_kid timeout 6 bash -c 'exec 3<>/dev/tcp/1.1.1.1/853 && echo connected' 2>&1)"
if printf '%s' "$DOT" | grep -qi refused; then
    record kid_dot_refused PASS "DNS over TLS refused"
else
    record kid_dot_refused FAIL "$(oneline "$DOT")"
fi
# The service writes the count of the blocked domains in its status just after it applies the
# settings, so the status may lag behind the first blocked answer.
for _ in $(seq 30); do
    python3 -c "import json, sys; status = json.load(open('$STATUS')); sys.exit(0 if status.get('BlockedDomains', 0) >= 1 else 1)" 2>/dev/null && break
    sleep 1
done
check status_written python3 -c "import json, sys; status = json.load(open('$STATUS')); sys.exit(0 if status.get('BlockedDomains', 0) >= 1 else 1)"
check status_readable_by_all test "$(stat -c %a "$STATUS")" = 644

# The browsers lose their secure DNS: a file in the managed folder of the Chromium browsers and
# DNSOverHTTPS in the policies of Firefox, both readable by every account.
for _ in $(seq 20); do
    [ -f "$CHROME" ] && grep -q DNSOverHTTPS "$FIREFOX" 2>/dev/null && break
    sleep 1
done
check chrome_policy grep -q '"DnsOverHttpsMode": "off"' "$CHROME"
check firefox_policy python3 -c "import json, sys; p = json.load(open('$FIREFOX'))['policies']['DNSOverHTTPS']; sys.exit(0 if p == {'Enabled': False, 'Locked': True} else 1)"
check policies_readable_by_all test "$(stat -c %a "$CHROME")" = 644
check status_lists_browsers python3 -c "import json, sys; status = json.load(open('$STATUS')); sys.exit(0 if 'BrowserPolicies' in status else 1)"

# As after a restart of the computer, the table is gone: the service loads it again.
capture nft delete table inet parentalcontrol > /dev/null
capture systemctl restart "$UNIT" > /dev/null
for _ in $(seq 30); do
    nft list table inet parentalcontrol > /dev/null 2>&1 && break
    sleep 1
done
check table_back_with_service nft list table inet parentalcontrol

# A repair of the database stops the protection and starts it again.
check repair_db "$INSTALLED" --repair-db
check unit_active_after_repair systemctl is-active --quiet "$UNIT"

# The history belongs to root and to the group of the administrators, who read it from the
# interface (I25); the other accounts cannot open it. The file is read for real: the test -r of
# the Rust coreutils of Ubuntu 26.04 ignores the groups of the account.
ADMINS=sudo
getent group sudo > /dev/null || ADMINS=wheel
PARENT=labparent
HISTORY=/var/lib/parentalcontrol/data/tracking.db
id "$PARENT" > /dev/null 2>&1 || useradd --create-home --groups "$ADMINS" "$PARENT"
check history_of_administrators test "$(stat -c '%a %U:%G' /var/lib/parentalcontrol/data)" = "2750 root:$ADMINS"
check backups_of_administrators test "$(stat -c '%a %U:%G' /var/lib/parentalcontrol/backups)" = "2750 root:$ADMINS"
check history_open_to_administrators test "$(runuser -u "$PARENT" -- head -c 15 "$HISTORY")" = "SQLite format 3"
check_not history_closed_to_others as_kid head -c 15 "$HISTORY"

if [ "$FLOW" = archive ]; then
    # Removal: everything goes back.
    check uninstall "$INSTALLED" --uninstall-service
else
    # An update installs the package over itself: the protection keeps running, with the
    # settings of the parents.
    check package_update package_update
    check unit_active_after_update systemctl is-active --quiet "$UNIT"
    check table_after_update nft list table inet parentalcontrol
    check settings_kept_by_update grep -q "$BLOCKED" "$SETTINGS"
    # Removing the package takes the protection away before its files: everything goes back.
    check package_remove package_remove
fi
check_not unit_enabled_after systemctl is-enabled --quiet "$UNIT"
check_not unit_active_after systemctl is-active --quiet "$UNIT"
check_not unit_file_after test -e "/etc/systemd/system/$UNIT"
check_not table_after nft list table inet parentalcontrol
check_not hosts_entries_after grep -q "PARENTAL-CONTROL" /etc/hosts
AFTER=""
# Right after the removal a query can be lost on the way: as a person would, the test asks again.
for _ in $(seq 10); do
    AFTER="$(first_address as_kid "${DIG[@]}" @1.1.1.1 "$BLOCKED" A)"
    [ -n "$AFTER" ] && break
    sleep 1
done
if [ -n "$AFTER" ] && [ "$AFTER" != 0.0.0.0 ]; then
    record kid_after PASS "$BLOCKED → $AFTER again"
else
    record kid_after FAIL "$BLOCKED → ${AFTER:-no answer}"
fi
if [ "$(cat /etc/hosts)" = "$HOSTS_BEFORE" ]; then
    record hosts_as_before PASS "/etc/hosts as before the installation"
else
    record hosts_as_before FAIL "/etc/hosts changed"
fi
check_not chrome_policy_after test -e "$CHROME"
if [ -z "$FIREFOX_BEFORE" ]; then
    check_not firefox_policy_after test -e "$FIREFOX"
else
    printf '%s' "$FIREFOX_BEFORE" > "$OUT/firefox-before.json"
    check firefox_policies_as_before python3 -c "import json, sys; sys.exit(0 if json.load(open('$OUT/firefox-before.json')) == json.load(open('$FIREFOX')) else 1)"
fi

# The files of the package are gone. apt keeps the settings of the parents until a purge, which
# also deletes the history; dnf keeps the settings they changed aside.
if [ "$FLOW" != archive ]; then
    check_not program_after test -e "$INSTALLED"
    check_not command_after test -e /usr/bin/parentalcontrol
    check_not packaged_unit_after test -e "/usr/lib/systemd/system/$UNIT"
fi
if [ "$FLOW" = deb ]; then
    check settings_kept_by_removal test -f "$SETTINGS"
    check package_purge apt_get purge "$PACKAGE"
    check_not settings_after_purge test -e /etc/parentalcontrol
    check_not history_after_purge test -e /var/lib/parentalcontrol
elif [ "$FLOW" = rpm ]; then
    check settings_kept_by_removal test -f "$SETTINGS.rpmsave"
fi

log ""
log "summary: $(grep -c ' PASS ' "$RESULTS") pass, $(grep -c ' FAIL ' "$RESULTS") fail, $(grep -cE ' (SKIP|INFO) ' "$RESULTS") skip/info"
if grep -q ' FAIL ' "$RESULTS"; then
    exit 1
fi
