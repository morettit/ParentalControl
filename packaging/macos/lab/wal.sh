#!/bin/bash
# Scenario "wal" (F0.3 on macOS): history readable by the administrators' group only, while the
# service writes it. Layout of the plan (§9): data directory 2750 root:<group>, umask 0027.
. "$(dirname "$0")/common.sh"
init_scenario wal
GROUP=labadmins
PARENT=labparent
KID=labkid
BASE="/Library/Application Support/PC-Lab-WAL"
DATA="$BASE/data"
DB="$DATA/tracking.db"
PY="$(command -v python3)"

capture sudo dseditgroup -o create "$GROUP" > /dev/null
for user in "$PARENT" "$KID"; do
    capture sudo sysadminctl -addUser "$user" -password "$(uuidgen)" > /dev/null
done
capture sudo dseditgroup -o edit -a "$PARENT" -t user "$GROUP" > /dev/null
cleanup() {
    sudo rm -rf "$BASE"
    for user in "$PARENT" "$KID"; do sudo sysadminctl -deleteUser "$user" > /dev/null 2>&1; done
    sudo dseditgroup -o delete "$GROUP" > /dev/null 2>&1
}
trap cleanup EXIT

sudo rm -rf "$BASE"
sudo install -d -m 0755 "$BASE"
sudo install -d -m 2750 -o root -g "$GROUP" "$DATA"
sudo install -m 0755 "$SHARED/wal_check.py" "$BASE/wal_check.py"

# shellcheck disable=SC2024 # the log belongs to the runner account
sudo bash -c "umask 0027; exec '$PY' '$BASE/wal_check.py' writer '$DB' 12" > "$DIR/writer.out" 2>&1 &
WRITER=$!
for _ in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20; do
    grep -q ready "$DIR/writer.out" 2>/dev/null && break
    sleep 0.3
done
sleep 1
capture sudo ls -le "$DATA" > /dev/null

read_as() { capture sudo -u "$1" "$PY" "$BASE/wal_check.py" reader "$DB" "${2:-}"; }
OUTPUT="$(read_as "$PARENT")"
case "$OUTPUT" in rows=*) record parent_reads_while_open PASS "$OUTPUT" ;; *) record parent_reads_while_open FAIL "$(oneline "$OUTPUT")" ;; esac
OUTPUT="$(read_as "$KID")"
case "$OUTPUT" in error=*) record kid_cannot_read PASS "$OUTPUT" ;; *) record kid_cannot_read FAIL "$(oneline "$OUTPUT")" ;; esac
MODES="$(capture sudo stat -f '%Lp %Su:%Sg %N' "$DB" "$DB-wal" "$DB-shm" | tr '\n' ';')"
case "$MODES" in
    *"640 root:$GROUP $DB;640 root:$GROUP $DB-wal;640 root:$GROUP $DB-shm"*) record file_modes PASS "$MODES" ;;
    *) record file_modes FAIL "$MODES" ;;
esac

wait "$WRITER"
capture sudo ls -le "$DATA" > /dev/null
record parent_reads_after_close INFO "$(oneline "$(read_as "$PARENT")")"
OUTPUT="$(read_as "$PARENT" immutable)"
case "$OUTPUT" in rows=*) record parent_immutable_after PASS "$OUTPUT" ;; *) record parent_immutable_after FAIL "$(oneline "$OUTPUT")" ;; esac
