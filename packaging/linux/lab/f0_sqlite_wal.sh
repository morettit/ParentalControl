#!/usr/bin/env bash
# F0.3 on Linux: history readable by the administrators' group only, while the service writes it.
# Usage: f0_sqlite_wal.sh <wal_check.py> <results directory>
# Layout of the plan (§9): data directory 2750 root:<group>, service with UMask=0027.
set -u
CHECK="$1"
OUT="$2"
GROUP=labadmins
PARENT=labparent
KID=labkid
DATA=/var/lib/pc-lab-wal/data
DB="$DATA/tracking.db"
mkdir -p "$OUT"
RESULTS="$OUT/results.txt"
TRANSCRIPT="$OUT/transcript.txt"
: > "$RESULTS"
: > "$TRANSCRIPT"
record() { printf '%-28s %-5s %s\n' "$1" "$2" "$3" | tee -a "$RESULTS"; }

getent group "$GROUP" >/dev/null || groupadd "$GROUP"
id "$PARENT" >/dev/null 2>&1 || useradd --create-home "$PARENT"
id "$KID" >/dev/null 2>&1 || useradd --create-home "$KID"
usermod -aG "$GROUP" "$PARENT"

rm -rf /var/lib/pc-lab-wal
install -d -m 0755 /var/lib/pc-lab-wal
install -d -m 2750 -o root -g "$GROUP" "$DATA"
# Readers need to reach the script itself.
cp "$CHECK" /var/lib/pc-lab-wal/wal_check.py
chmod 0755 /var/lib/pc-lab-wal/wal_check.py
CHECK=/var/lib/pc-lab-wal/wal_check.py

(umask 0027; python3 "$CHECK" writer "$DB" 12 > "$OUT/writer.out" 2>&1) &
WRITER=$!
for _ in $(seq 20); do grep -q ready "$OUT/writer.out" 2>/dev/null && break; sleep 0.3; done
sleep 1
{ echo "while the writer is open:"; ls -l "$DATA"; } >> "$TRANSCRIPT"

read_as() { runuser -u "$1" -- python3 "$CHECK" reader "$DB" "${2:-}"; }
OUTPUT="$(read_as "$PARENT")"
echo "$PARENT: $OUTPUT" >> "$TRANSCRIPT"
case "$OUTPUT" in rows=*) record parent_reads_while_open PASS "$OUTPUT" ;; *) record parent_reads_while_open FAIL "$OUTPUT" ;; esac
OUTPUT="$(read_as "$KID")"
echo "$KID: $OUTPUT" >> "$TRANSCRIPT"
case "$OUTPUT" in error=*) record kid_cannot_read PASS "$OUTPUT" ;; *) record kid_cannot_read FAIL "$OUTPUT" ;; esac
MODES="$(stat -c '%a %U:%G %n' "$DB" "$DB-wal" "$DB-shm" 2>&1 | tr '\n' ';')"
case "$MODES" in *"640 root:$GROUP $DB;640 root:$GROUP $DB-wal;640 root:$GROUP $DB-shm"*) record file_modes PASS "$MODES" ;; *) record file_modes FAIL "$MODES" ;; esac

wait "$WRITER"
{ echo "after the writer closed:"; ls -l "$DATA"; } >> "$TRANSCRIPT"
OUTPUT="$(read_as "$PARENT")"
echo "$PARENT after close: $OUTPUT" >> "$TRANSCRIPT"
record parent_reads_after_close INFO "$OUTPUT"
OUTPUT="$(read_as "$PARENT" immutable)"
echo "$PARENT after close, immutable: $OUTPUT" >> "$TRANSCRIPT"
case "$OUTPUT" in rows=*) record parent_immutable_after PASS "$OUTPUT" ;; *) record parent_immutable_after FAIL "$OUTPUT" ;; esac

rm -rf /var/lib/pc-lab-wal
echo "summary: $(grep -c ' PASS ' "$RESULTS") pass, $(grep -c ' FAIL ' "$RESULTS") fail" | tee -a "$TRANSCRIPT"
