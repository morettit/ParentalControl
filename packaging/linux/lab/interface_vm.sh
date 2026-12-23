#!/usr/bin/env bash
# F4 in a desktop VM of the lab: the Avalonia interface in the GNOME session of the child, used as
# a parent would use it, with the real dialog of polkit (M13). Run as root by
# Invoke-InterfaceTest.ps1 one step at a time: GNOME Shell draws the dialog of polkit, so between
# the steps the host takes the pictures of the screen and types on the keyboard of the VM.
# Usage: interface_vm.sh setup <package> <interface.tar.gz> <polkit action> <results>
#            (the password for the administrators of the VM on standard input)
#        interface_vm.sh press <name> [role] <results>
#        interface_vm.sh expect <installed|not-installed> <seconds> <results>
#        interface_vm.sh says <text> <results>
#        interface_vm.sh saved <category> <results>
#        interface_vm.sh evidence <results>
set -u
HERE="$(cd "$(dirname "$0")" && pwd)"
CHILD=labkid
APP_DIR=/opt/parentalcontrol
UNIT=parentalcontrol.service
STEP="$1"
OUT="${*: -1}"
mkdir -p "$OUT"
RESULTS="$OUT/results.txt"
TRANSCRIPT="$OUT/transcript.txt"
record() { printf '%-30s %-5s %s\n' "$1" "$2" "$3" | tee -a "$RESULTS"; }

# A command in the GNOME session of the child, with its session bus and the bus of AT-SPI.
as_child() {
    local uid
    uid="$(id -u "$CHILD")"
    runuser -u "$CHILD" -- env XDG_RUNTIME_DIR="/run/user/$uid" \
        DBUS_SESSION_BUS_ADDRESS="unix:path=/run/user/$uid/bus" "$@"
}

atspi() { as_child python3 "$HERE/atspi_dump.py" "$@" 2>&1; }

case "$STEP" in
setup)
    PACKAGE="$2"
    INTERFACE="$3"
    POLICY="$4"
    : > "$RESULTS"
    : > "$TRANSCRIPT"
    IFS= read -r PASSWORD
    # PowerShell on Windows ends the line with CR LF.
    PASSWORD="${PASSWORD%$'\r'}"
    case "$PACKAGE" in
        *.deb) DEBIAN_FRONTEND=noninteractive apt-get install -y "$PACKAGE" ;;
        *.rpm) dnf install -y "$PACKAGE" ;;
    esac >> "$TRANSCRIPT" 2>&1
    if [[ -x "$APP_DIR/ParentalControl" ]]; then record cli_package PASS "$(basename "$PACKAGE")"; else record cli_package FAIL "$(tail -2 "$TRANSCRIPT" | tr '\n' ' ')"; exit 1; fi

    # The interface next to the CLI, as the package of phase 5b will install it: the files of the
    # CLI stay as they are. The archive comes from Windows, which keeps no executable bit.
    STAGING="$(mktemp -d)"
    tar -xzf "$INTERFACE" -C "$STAGING"
    cp -r --update=none "$STAGING"/. "$APP_DIR"/
    chmod 0755 "$APP_DIR/ParentalControl.UI"
    install -m 0644 "$POLICY" /usr/share/polkit-1/actions/
    ACTION="$(pkaction --action-id io.github.morettit.parentalcontrol.manage --verbose 2>&1)"
    if printf '%s' "$ACTION" | grep -q 'implicit active: *auth_admin_keep'; then
        record polkit_action PASS "io.github.morettit.parentalcontrol.manage, auth_admin_keep"
    else
        record polkit_action FAIL "$(printf '%s' "$ACTION" | tr '\n' ' ')"
    fi
    printf '%s\n' "$ACTION" >> "$TRANSCRIPT"

    # The dialog of polkit may offer any administrator: each gets the password of this run.
    ADMINS="$(getent group sudo wheel | cut -d: -f4 | tr ',' ' ')"
    for admin in $ADMINS; do printf '%s:%s\n' "$admin" "$PASSWORD" | chpasswd; done
    record administrators INFO "$ADMINS"

    # The welcome window of the first sign-in would stay above the interface.
    pkill -u "$CHILD" -f 'gnome-initial-setup|gnome-tour|desktop-provision|welcome' || true
    # Accessibility on, as with a screen reader: Avalonia joins the bus of AT-SPI.
    as_child dbus-send --session --print-reply --dest=org.a11y.Bus /org/a11y/bus \
        org.freedesktop.DBus.Properties.Set string:org.a11y.Status string:IsEnabled variant:boolean:true > /dev/null 2>&1
    # Started by the service manager of the child, as GNOME starts an application.
    as_child systemd-run --user --unit=pc-interface --collect "$APP_DIR/ParentalControl.UI" --ui-language it-IT >> "$TRANSCRIPT" 2>&1
    if atspi tree ParentalControl > "$OUT/atspi-tree.txt"; then
        record interface_opened PASS "$(tail -1 "$OUT/atspi-tree.txt")"
    else
        record interface_opened FAIL "$(tail -1 "$OUT/atspi-tree.txt")"
        as_child journalctl --user -u pc-interface --no-pager | tail -5 >> "$TRANSCRIPT"
    fi
    ;;
press)
    if [[ "$#" -gt 3 ]]; then ROLE="$3"; else ROLE=""; fi
    PRESSED="$(atspi press ParentalControl "$2" ${ROLE:+"$ROLE"})"
    printf '$ press %s %s\n%s\n' "$2" "$ROLE" "$PRESSED" >> "$TRANSCRIPT"
    case "$PRESSED" in pressed*) record "press" PASS "$2${ROLE:+ ($ROLE)}" ;; *) record "press" FAIL "$2: $PRESSED"; exit 1 ;; esac
    ;;
expect)
    for _ in $(seq "$3"); do
        if systemctl is-enabled --quiet "$UNIT" 2>/dev/null; then STATE=installed; else STATE=not-installed; fi
        [[ "$STATE" = "$2" ]] && break
        sleep 1
    done
    if [[ "$STATE" = "$2" ]]; then
        record "protection_$2" PASS "systemctl is-enabled: $(systemctl is-enabled "$UNIT" 2>&1), is-active: $(systemctl is-active "$UNIT" 2>&1)"
    else
        record "protection_$2" FAIL "after $3 s: $(systemctl is-enabled "$UNIT" 2>&1)"
        exit 1
    fi
    ;;
says)
    # Up to a minute: the protection applies saved settings within seconds.
    for _ in $(seq 60); do
        atspi tree ParentalControl > "$OUT/atspi-says.txt"
        grep -qF "$2" "$OUT/atspi-says.txt" && break
        sleep 1
    done
    if grep -qF "$2" "$OUT/atspi-says.txt"; then
        record interface_says PASS "$(grep -F "$2" "$OUT/atspi-says.txt" | head -1 | sed 's/^ *//')"
    else
        record interface_says FAIL "$2"
        exit 1
    fi
    ;;
saved)
    # The settings of root, changed by the CLI that pkexec started, never by the interface.
    SETTINGS=/etc/parentalcontrol/appsettings.json
    ENABLED="$(python3 -c "import json, sys; print(json.load(open(sys.argv[1], encoding='utf-8-sig'))['ParentalControl']['CategoryLists'][sys.argv[2]]['Enabled'])" "$SETTINGS" "$2" 2>&1)"
    OWNER="$(stat -c '%U:%G %a' "$SETTINGS")"
    if [[ "$ENABLED" = True ]] && [[ "${OWNER%% *}" = root:root ]]; then
        record settings_saved PASS "$2 enabled in $SETTINGS ($OWNER)"
    else
        record settings_saved FAIL "$2 enabled: $ENABLED; $OWNER"
        exit 1
    fi
    ;;
evidence)
    # pkexec tells which command it ran as root for whom, and which request was dismissed; polkitd
    # names the action of the failed requests (polkit 127 does not log the successful ones).
    journalctl -b --no-pager -o short-iso _COMM=pkexec > "$OUT/pkexec.txt" 2>&1
    journalctl -b --no-pager -o short-iso -u polkit.service > "$OUT/polkit.txt" 2>&1
    RAN="$(grep -o 'Executing command .*COMMAND=/opt/parentalcontrol/ParentalControl [^]]*' "$OUT/pkexec.txt" | sed 's/.*ParentalControl \(--[a-z-]*\).*/\1/' | tr '\n' ' ')"
    DISMISSED="$(grep -c 'Request dismissed.*COMMAND=/opt/parentalcontrol/ParentalControl' "$OUT/pkexec.txt")"
    if [[ -n "$RAN" ]]; then record pkexec_ran_as_root PASS "$RAN"; else record pkexec_ran_as_root FAIL "no command of the CLI"; fi
    if grep -q 'io.github.morettit.parentalcontrol.manage' "$OUT/polkit.txt"; then
        record pkexec_dismissed PASS "$DISMISSED, for the action io.github.morettit.parentalcontrol.manage"
    else
        record pkexec_dismissed FAIL "$DISMISSED; polkitd names no action of ParentalControl"
    fi
    as_child journalctl --user -u pc-interface --no-pager -o cat > "$OUT/app.log" 2>&1
    as_child systemctl --user stop pc-interface > /dev/null 2>&1
    ;;
*)
    sed -n '2,12p' "$0"
    exit 2
    ;;
esac
