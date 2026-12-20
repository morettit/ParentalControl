#!/usr/bin/env bash
# The system tools that the Linux adapters of the protection run, recorded as root on a disposable
# system with systemd for the command emulators of the tests (M28): getent (accounts, M8),
# systemctl (the unit, M11), resolvectl (DNS cache, M6) and nft without the table (M10; the
# loaded table is in the nftables scenario).
# Usage: tools.sh <results directory>
set -u
OUT="$1"
UNIT=parentalcontrol.service
UNIT_FILE="/etc/systemd/system/$UNIT"
TABLE=parentalcontrol
KID=labkid
mkdir -p "$OUT"
TRANSCRIPT="$OUT/transcript.txt"
RESULTS="$OUT/results.txt"
printf '# transcript format 2\n' > "$TRANSCRIPT"
: > "$RESULTS"

log() { printf '%s\n' "$*" | tee -a "$TRANSCRIPT"; }
record() { printf '%-28s %-5s %s\n' "$1" "$2" "$3" | tee -a "$RESULTS"; }
# Runs a command and keeps it in the transcript in format 2: the arguments quoted like the shell,
# the output, the errors after [stderr] and the exit code. Prints the output and returns the exit
# code of the command.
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
    rm -f "$errors"
    return $status
}
expect_exit() {  # name, expected exit code, command...
    local name="$1" wanted="$2" status
    shift 2
    capture "$@" > /dev/null
    status=$?
    if [ "$status" = "$wanted" ]; then
        record "$name" PASS "exit $status: $*"
    else
        record "$name" FAIL "exit $status, wanted $wanted: $*"
    fi
}

. /etc/os-release
log "system: $PRETTY_NAME, kernel $(uname -r)"
if [ "$(id -u)" != 0 ]; then
    record root FAIL "run this scenario as root"
    exit 1
fi

# Accounts: the whole list, one account, and a name that does not exist.
id "$KID" > /dev/null 2>&1 || useradd --create-home --comment "Lab Kid" --shell /bin/bash "$KID"
expect_exit getent_list 0 getent passwd
expect_exit getent_one 0 getent passwd "$KID"
expect_exit getent_missing 2 getent passwd pc-nobody-here

# The unit of the protection, here a stand-in that only waits: from absent to started, stopped,
# disabled and removed, as --install-service, --repair-db and --uninstall-service go through it.
# is-enabled and is-active answer 4 for a unit that systemd does not know.
if [ -e "$UNIT_FILE" ] || [ -e "/usr/lib/systemd/system/$UNIT" ]; then
    record unit_absent FAIL "$UNIT is already installed on this system: not touching it"
    exit 1
fi
capture systemctl --version > /dev/null
expect_exit unit_unknown_enabled 4 systemctl is-enabled --quiet "$UNIT"
expect_exit unit_unknown_active 4 systemctl is-active --quiet "$UNIT"
printf '[Unit]\nDescription=ParentalControl lab stand-in\n\n[Service]\nExecStart=/bin/sleep infinity\n\n[Install]\nWantedBy=multi-user.target\n' > "$OUT/stand-in.service"
expect_exit unit_written 0 install -m 0644 "$OUT/stand-in.service" "$UNIT_FILE"
expect_exit daemon_reload 0 systemctl daemon-reload
expect_exit unit_disabled 1 systemctl is-enabled --quiet "$UNIT"
expect_exit unit_enable_now 0 systemctl enable --now "$UNIT"
expect_exit unit_enabled 0 systemctl is-enabled --quiet "$UNIT"
expect_exit unit_enable_again 0 systemctl enable --now "$UNIT"
expect_exit unit_active 0 systemctl is-active --quiet "$UNIT"
expect_exit unit_stop 0 systemctl stop "$UNIT"
expect_exit unit_stopped 3 systemctl is-active --quiet "$UNIT"
expect_exit unit_start 0 systemctl start "$UNIT"
expect_exit unit_restart 0 systemctl restart "$UNIT"
expect_exit unit_disable_now 0 systemctl disable --now "$UNIT"
expect_exit unit_disabled_again 1 systemctl is-enabled --quiet "$UNIT"
expect_exit unit_disable_again 0 systemctl disable --now "$UNIT"
expect_exit unit_inactive 3 systemctl is-active --quiet "$UNIT"
expect_exit unit_removed 0 rm -f "$UNIT_FILE"
expect_exit daemon_reload_again 0 systemctl daemon-reload
expect_exit unit_gone 4 systemctl is-enabled --quiet "$UNIT"
expect_exit unit_gone_disable 1 systemctl disable --now "$UNIT"
expect_exit unit_gone_stop 5 systemctl stop "$UNIT"

# The DNS cache of systemd-resolved, where it is installed.
# Whether it runs is recorded too: the emulator starts from that state.
if [ -x /usr/bin/resolvectl ]; then
    if [ "$(capture systemctl is-active systemd-resolved)" = active ]; then
        expect_exit resolved_flush 0 resolvectl flush-caches
    else
        expect_exit resolved_flush_not_running 1 resolvectl flush-caches
    fi
else
    record resolved_flush SKIP "systemd-resolved is not installed"
fi

# nft without the table of the protection: listing and deleting fail alike.
if [ -x /usr/sbin/nft ]; then
    nft delete table inet "$TABLE" 2> /dev/null
    expect_exit nft_list_absent 1 nft list table inet "$TABLE"
    expect_exit nft_delete_absent 1 nft delete table inet "$TABLE"
else
    record nft_absent SKIP "nftables is not installed"
fi

log ""
log "summary: $(grep -c ' PASS ' "$RESULTS") pass, $(grep -c ' FAIL ' "$RESULTS") fail, $(grep -cE ' (SKIP|INFO) ' "$RESULTS") skip/info"
