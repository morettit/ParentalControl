#!/usr/bin/env bash
# The exit test of phase 2 in a desktop VM of the lab (M29): Ubuntu Desktop or Fedora Workstation,
# built by hyperv/New-LabVm.ps1 with the child signed in to GNOME and the parent on tty3, both on
# seat0. It installs the package and turns the protection on, blocks a name for everyone and the
# gambling category for the child, and checks, switching the console between the two, that the
# child is filtered and the parent is not, through dig and through the resolver of the system:
# systemd-resolved, or the dnsmasq of NetworkManager with "dnsmasq". It checks that the browsers
# of the system, of snap and of Flatpak lose their secure DNS, then removes the package and checks
# that the computer is as before.
# Usage, as root through sudo from the SSH account of the lab:
#   desktop_test.sh <.deb | .rpm> <results directory> [resolved | dnsmasq]
# The SSH account is exempt like the parent: its session counts as someone at the computer.
set -u
SOURCE="$(realpath "$1")"
OUT="$2"
RESOLVER="${3:-resolved}"
HERE="$(cd "$(dirname "$0")" && pwd)"
ADMIN="${SUDO_USER:-}"
UNIT=parentalcontrol.service
PACKAGE=parentalcontrol-cli
KID=labkid
PARENT=labparent
BLOCKED=example.org
INSTALLED=/opt/parentalcontrol/ParentalControl
SETTINGS=/etc/parentalcontrol/appsettings.json
STATUS=/var/lib/parentalcontrol/status.json
LISTS=/var/cache/parentalcontrol/lists
FIREFOX_POLICIES=/etc/firefox/policies/policies.json
FLATPAK_FIREFOX=org.mozilla.firefox
case "$SOURCE" in
    *.deb) FLOW=deb ;;
    *.rpm) FLOW=rpm ;;
    *) echo "desktop_test.sh needs a .deb or a .rpm" >&2; exit 2 ;;
esac
mkdir -p "$OUT"
TRANSCRIPT="$OUT/transcript.txt"
RESULTS="$OUT/results.txt"
printf '# transcript format 2\n' > "$TRANSCRIPT"
: > "$RESULTS"

log() { printf '%s\n' "$*" | tee -a "$TRANSCRIPT"; }
record() { printf '%-32s %-5s %s\n' "$1" "$2" "$3" | tee -a "$RESULTS"; }
oneline() { printf '%s' "$1" | tr '\n' ' ' | cut -c1-140; }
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
check() {
    local name="$1" output
    shift
    if output="$(capture "$@" 2>&1)"; then
        record "$name" PASS "$*"
    else
        record "$name" FAIL "$* → $(oneline "$output")"
    fi
}
check_not() {
    local name="$1" output
    shift
    if output="$(capture "$@" 2>&1)"; then
        record "$name" FAIL "$* succeeded: $(oneline "$output")"
    else
        record "$name" PASS "! $*"
    fi
}
as_user() {
    local user="$1"
    shift
    runuser -u "$user" -- env HOME="$(getent passwd "$user" | cut -d: -f6)" \
        XDG_RUNTIME_DIR="/run/user/$(id -u "$user")" "$@"
}
first_address() { "$@" 2>/dev/null | grep -Ev '^;|^$' | head -1; }
# What a name resolves to for an account: through the filter with dig, through the resolver of the
# system with getent.
dig_as() { first_address as_user "$1" dig +time=3 +tries=1 +short @1.1.1.1 "$2" A; }
system_as() { as_user "$1" getent ahostsv4 "$2" 2>/dev/null | awk 'NR == 1 { print $1 }'; }
is_blocked() { [ "$1" = 0.0.0.0 ]; }
is_open() { [ -n "$1" ] && [ "$1" != 0.0.0.0 ]; }
# Asks again for up to a minute: the filter follows the console within seconds.
expect() {  # check blocked|open account name dig_as|system_as
    local answer=""
    for _ in $(seq 60); do
        answer="$("$5" "$3" "$4")"
        if { [ "$2" = blocked ] && is_blocked "$answer"; } || { [ "$2" = open ] && is_open "$answer"; }; then
            record "$1" PASS "$4 → $answer for $3 (${5%_as})"
            return
        fi
        sleep 1
    done
    record "$1" FAIL "$4 → ${answer:-no answer} for $3 (${5%_as}), expected $2"
}
# The session of an account on seat0, as "id vt".
console_session() {
    local id
    for id in $(loginctl list-sessions --no-legend | awk '{ print $1 }'); do
        if [ "$(loginctl show-session "$id" -p Name --value)" = "$1" ] &&
            [ "$(loginctl show-session "$id" -p Seat --value)" = seat0 ] &&
            [ "$(loginctl show-session "$id" -p Class --value)" = user ]; then
            printf '%s %s\n' "$id" "$(loginctl show-session "$id" -p VTNr --value)"
            return 0
        fi
    done
    return 1
}
# Brings the session of an account to the front of seat0, as the switch of user of GNOME does.
take_console() {  # check account
    local id vt
    read -r id vt <<< "$(console_session "$2")"
    if [ -z "${vt:-}" ]; then
        record "$1" FAIL "$2 has no session on seat0"
        return
    fi
    chvt "$vt"
    for _ in $(seq 20); do
        [ "$(loginctl show-session "$id" -p Active --value)" = yes ] && break
        sleep 0.5
    done
    if [ "$(loginctl show-session "$id" -p Active --value)" = yes ]; then
        record "$1" PASS "session $id of $2 active on seat0, tty$vt"
    else
        record "$1" FAIL "session $id of $2 on tty$vt is not active"
    fi
}
package_install() { if [ "$FLOW" = deb ]; then DEBIAN_FRONTEND=noninteractive apt-get install -y -q "$SOURCE"; else dnf install -y -q "$SOURCE"; fi; }
package_remove() { if [ "$FLOW" = deb ]; then DEBIAN_FRONTEND=noninteractive apt-get remove -y -q "$PACKAGE"; else dnf remove -y -q "$PACKAGE"; fi; }
flatpak_policies() { as_user "$ADMIN" flatpak run --command=cat "$FLATPAK_FIREFOX" /app/etc/firefox/policies/policies.json 2>/dev/null; }

. /etc/os-release
log "system: $PRETTY_NAME, kernel $(uname -r), systemd $(systemctl --version | awk 'NR == 1 { print $2 }'), resolver $RESOLVER"
if [ "$(id -u)" != 0 ] || [ -z "$ADMIN" ]; then
    record root FAIL "run desktop_test.sh through sudo from the SSH account"
    exit 1
fi
if [ -e "$INSTALLED" ] || [ -e "/usr/lib/systemd/system/$UNIT" ]; then
    record clean_system FAIL "the protection is already installed: restore the checkpoint 'clean'"
    exit 1
fi
command -v getenforce > /dev/null && record selinux INFO "$(getenforce)"
for user in "$KID" "$PARENT"; do
    read -r id vt <<< "$(console_session "$user")"
    if [ -n "${id:-}" ]; then
        record "session_$user" PASS "$(loginctl show-session "$id" -p Type -p Class -p Seat -p VTNr --value | tr '\n' ' ')"
    else
        record "session_$user" FAIL "$user is not signed in on seat0"
    fi
done

# NetworkManager with its dnsmasq instead of systemd-resolved, as some distributions configure it.
if [ "$RESOLVER" = dnsmasq ]; then
    printf '[main]\ndns=dnsmasq\n' > /etc/NetworkManager/conf.d/90-pclab-dnsmasq.conf
    capture systemctl disable --now systemd-resolved > /dev/null
    rm -f /etc/resolv.conf
    capture systemctl restart NetworkManager > /dev/null
    for _ in $(seq 30); do
        grep -q '^nameserver 127\.0\.0\.1' /etc/resolv.conf 2>/dev/null && pgrep -x dnsmasq > /dev/null && break
        sleep 1
    done
    check dnsmasq_resolver grep -q '^nameserver 127.0.0.1' /etc/resolv.conf
fi
record resolv_conf INFO "$(grep '^nameserver' /etc/resolv.conf | tr '\n' ' ')"
take_console kid_at_console "$KID"
expect kid_before_system open "$KID" "$BLOCKED" system_as

# The package installs the program without turning the protection on; the parents do.
capture apt-get update -q > /dev/null 2>&1 || true
check package_install package_install
check_not package_protection_off systemctl is-enabled --quiet "$UNIT"
check install parentalcontrol --install-service
check unit_active systemctl is-active --quiet "$UNIT"
check table_loaded nft list table inet parentalcontrol

# The parents block example.org for everyone and gambling for the child; they and the SSH
# account of the lab are exempt.
python3 - "$SETTINGS" "$OUT/edited.json" "$BLOCKED" "$(id -u "$PARENT")" "$(id -u "$ADMIN")" "$ADMIN" <<'EOF'
import json
import sys
path, edited, domain, parent, admin, admin_name = sys.argv[1:]
with open(path, encoding="utf-8") as source:
    data = json.load(source)
settings = data["ParentalControl"]
settings["BlockedDomains"] = [domain]
settings["CategoryLists"]["gambling"]["Enabled"] = True
settings["Users"]["Exempt"] = [
    {"Sid": f"S-1-22-1-{parent}", "Name": "labparent"},
    {"Sid": f"S-1-22-1-{admin}", "Name": admin_name},
]
settings["Users"]["Everyone"] = ["configured"]
with open(edited, "w", encoding="utf-8") as target:
    json.dump(data, target, indent=2)
EOF
chmod 644 "$OUT/edited.json"
SAVED_AT="$(date -u +%Y-%m-%dT%H:%M:%S.%N)"
START="$(date +%s)"
check save_settings parentalcontrol --save-settings "$OUT/edited.json" --expected-sha256 "$(sha256sum "$SETTINGS" | cut -d' ' -f1)"
# The site added by hand blocks at once, with the lists already downloaded.
expect kid_blocked_name_at_once blocked "$KID" "$BLOCKED" dig_as
# The new category blocks list by list: its lists download side by side and each one takes
# effect as soon as it arrives. With all of them in, the protection reports the save as applied,
# as the interface waits for it.
applied() {
    python3 - "$STATUS" "$SAVED_AT" <<'EOF' 2>/dev/null
import json, re, sys
from datetime import datetime

def moment(text):
    match = re.match(r"(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)(?:\.(\d+))?", text or "")
    if not match:
        return None
    micro = int((match.group(2) or "0")[:6].ljust(6, "0"))
    return datetime.strptime(match.group(1), "%Y-%m-%dT%H:%M:%S").replace(microsecond=micro)

status = json.load(open(sys.argv[1]))
saved = moment(sys.argv[2])
loaded = moment(status.get("SettingsLoadedAt"))
done = moment(status.get("SettingsAppliedAt"))
sys.exit(0 if loaded and done and loaded > saved and done >= loaded else 1)
EOF
}
for _ in $(seq 600); do
    applied && break
    sleep 1
done
if applied; then
    record settings_applied PASS "$(($(date +%s) - START)) s after the save, with the lists of the new category"
else
    record settings_applied FAIL "status.json does not report the save as applied after 10 minutes"
fi
check gambling_lists_downloaded ls "$LISTS"
# A name of the gambling lists that resolves for root, whom the filter never sees.
CATEGORY_NAME=""
for name in $(cat "$LISTS"/gambling-*.txt 2>/dev/null | sed 's/#.*//' | awk 'NF { print $NF }' |
    grep -E '^[a-z0-9-]+(\.[a-z0-9-]+)*\.[a-z]{2,}$' | grep -v '^www\.' | head -400 | shuf -n 40); do
    if is_open "$(first_address dig +time=2 +tries=1 +short @1.1.1.1 "$name" A)"; then
        CATEGORY_NAME="$name"
        break
    fi
done
record category_name INFO "${CATEGORY_NAME:-none found} from $(find "$LISTS" -name 'gambling-*.txt' 2>/dev/null | wc -l) gambling lists"

# The child at the computer: every block applies, through the filter and through the system.
expect kid_blocked_name blocked "$KID" "$BLOCKED" dig_as
expect kid_blocked_category blocked "$KID" "$CATEGORY_NAME" dig_as
expect kid_blocked_system blocked "$KID" "$BLOCKED" system_as
expect kid_blocked_category_system blocked "$KID" "$CATEGORY_NAME" system_as
expect admin_filtered_too blocked "$ADMIN" "$CATEGORY_NAME" dig_as
# Root never goes through the filter; a lost UDP query is asked again, as for the other accounts.
ROOT_ANSWER=""
for _ in $(seq 10); do
    ROOT_ANSWER="$(first_address dig +time=3 +tries=1 +short @1.1.1.1 "$BLOCKED" A)"
    is_open "$ROOT_ANSWER" && break
    sleep 1
done
if is_open "$ROOT_ANSWER"; then
    record root_not_filtered PASS "$BLOCKED → $ROOT_ANSWER for root"
else
    record root_not_filtered FAIL "$BLOCKED → ${ROOT_ANSWER:-no answer} for root"
fi

# The parent takes the console: only the blocks for everyone stay.
SINCE="$(date '+%Y-%m-%d %H:%M:%S')"
take_console parent_at_console "$PARENT"
expect parent_category_open open "$PARENT" "$CATEGORY_NAME" dig_as
expect parent_category_open_system open "$PARENT" "$CATEGORY_NAME" system_as
expect parent_everyone_blocked blocked "$PARENT" "$BLOCKED" dig_as
check service_follows_parent bash -c "journalctl -u $UNIT --since '$SINCE' --no-pager | grep -q 'categories for everyone only'"

# Back to the child, as after a switch of user.
take_console kid_back_at_console "$KID"
expect kid_blocked_again blocked "$KID" "$CATEGORY_NAME" dig_as
expect kid_blocked_again_system blocked "$KID" "$CATEGORY_NAME" system_as

# The browsers: their policy files, what the sandboxes of snap and Flatpak see, and the secure DNS
# turned off in the browsers themselves (browser_policies.py, as in phase 0).
for _ in $(seq 20); do
    [ -f "$FIREFOX_POLICIES" ] && [ -f /etc/opt/chrome/policies/managed/parentalcontrol.json ] && break
    sleep 1
done
check firefox_policy_file grep -q DNSOverHTTPS "$FIREFOX_POLICIES"
check chrome_policy_file grep -q '"DnsOverHttpsMode": "off"' /etc/opt/chrome/policies/managed/parentalcontrol.json
record status_browsers INFO "$(python3 -c "import json; print(json.load(open('$STATUS')).get('BrowserPolicies'))" 2>&1)"
if [ -d "/var/lib/flatpak/app/$FLATPAK_FIREFOX" ]; then
    if flatpak_policies | grep -q '"DNSOverHTTPS"'; then
        record flatpak_firefox_sees_policy PASS "/app/etc/firefox/policies/policies.json in the sandbox"
    else
        record flatpak_firefox_sees_policy FAIL "$(oneline "$(flatpak_policies 2>&1)")"
    fi
fi
VENV="/tmp/pc-desktop-venv"
capture as_user "$ADMIN" python3 -m venv "$VENV" > /dev/null
capture as_user "$ADMIN" "$VENV/bin/pip" install --quiet selenium > /dev/null
chmod 666 "$RESULTS"
browser() { as_user "$ADMIN" "$VENV/bin/python" "$HERE/browser_policies.py" "$RESULTS" "$@" >> "$TRANSCRIPT" 2>&1; }
# The images install the browsers of the external stores only when the store answers in time
# (user-data): a browser this system should have is reported when it is missing.
missing() { record "$1" SKIP "not installed in this VM"; }
if [ -x /snap/firefox/current/usr/lib/firefox/firefox ]; then
    browser firefox firefox_snap /snap/firefox/current/usr/lib/firefox/firefox /snap/bin/firefox.geckodriver
elif command -v snap > /dev/null; then
    missing firefox_snap
fi
system_firefox=""
for firefox in /usr/lib64/firefox/firefox /usr/lib/firefox/firefox; do
    if [ -x "$firefox" ]; then
        system_firefox="$firefox"
        break
    fi
done
if [ -n "$system_firefox" ]; then
    browser firefox firefox_system "$system_firefox"
elif ! command -v snap > /dev/null; then
    missing firefox_system
fi
if [ -x /snap/chromium/current/usr/lib/chromium-browser/chrome ]; then
    browser chromium chromium_snap strict chrome /snap/chromium/current/usr/lib/chromium-browser/chrome /snap/bin/chromium.chromedriver
elif command -v snap > /dev/null; then
    missing chromium_snap
fi
if [ -x /opt/google/chrome/chrome ]; then
    browser chromium chrome strict chrome /opt/google/chrome/chrome
else
    missing chrome
fi
if [ ! -d "/var/lib/flatpak/app/$FLATPAK_FIREFOX" ] && command -v flatpak > /dev/null; then
    missing firefox_flatpak
fi
if [ -d "/var/lib/flatpak/app/$FLATPAK_FIREFOX" ]; then
    # The Flatpak runs in its sandbox: the check joins it through the Marionette port. Firefox gives
    # the chrome context, where its policy engine is, only with MOZ_REMOTE_ALLOW_SYSTEM_ACCESS.
    as_user "$ADMIN" flatpak run --env=MOZ_REMOTE_ALLOW_SYSTEM_ACCESS=1 "$FLATPAK_FIREFOX" --headless --marionette \
        --no-remote about:blank > /dev/null 2>&1 &
    for _ in $(seq 60); do
        (exec 3<>/dev/tcp/127.0.0.1/2828) 2> /dev/null && break
        sleep 1
    done
    browser firefox-running firefox_flatpak 2828
    as_user "$ADMIN" flatpak kill "$FLATPAK_FIREFOX" > /dev/null 2>&1
fi
if command -v ausearch > /dev/null; then
    # Without a terminal ausearch reads its standard input: --input-logs reads the audit log.
    check_not selinux_denials ausearch --input-logs -m AVC -ts boot -c ParentalControl
fi

# Removing the package takes the protection away before its files: everything goes back.
check package_remove package_remove
check_not unit_active_after systemctl is-active --quiet "$UNIT"
check_not table_after nft list table inet parentalcontrol
check_not hosts_entries_after grep -q PARENTAL-CONTROL /etc/hosts
check_not chrome_policy_after test -e /etc/opt/chrome/policies/managed/parentalcontrol.json
check_not firefox_policy_after test -e "$FIREFOX_POLICIES"
if [ -d "/var/lib/flatpak/app/$FLATPAK_FIREFOX" ]; then
    if flatpak_policies | grep -q '"DNSOverHTTPS"'; then
        record flatpak_policy_after FAIL "the sandbox still sees the policy"
    else
        record flatpak_policy_after PASS "the sandbox no longer sees the policy"
    fi
fi
take_console kid_at_console_after "$KID"
expect kid_after_dig open "$KID" "$BLOCKED" dig_as
expect kid_after_system open "$KID" "$BLOCKED" system_as
expect kid_after_category open "$KID" "$CATEGORY_NAME" system_as
if [ "$FLOW" = deb ]; then
    check package_purge env DEBIAN_FRONTEND=noninteractive apt-get purge -y -q "$PACKAGE"
    check_not history_after_purge test -e /var/lib/parentalcontrol
fi

log ""
log "summary: $(grep -c ' PASS ' "$RESULTS") pass, $(grep -c ' FAIL ' "$RESULTS") fail, $(grep -cE ' (SKIP|INFO) ' "$RESULTS") skip/info"
if grep -q ' FAIL ' "$RESULTS"; then
    exit 1
fi
