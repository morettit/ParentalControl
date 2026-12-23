#!/bin/bash
# Phase F0 on a disposable GitHub macOS runner (M30).
# Usage: run.sh <all|sonda|dns|wal|browser|pkg|ui|tools|interface> <results directory>
# Several scenarios in quotes run one after the other, for example "sonda dns browser tools".
# The runner account runs the scenarios; they use sudo where the protection would run as root.
set -u
HERE="$(cd "$(dirname "$0")" && pwd)"
mkdir -p "$2"
OUT="$(cd "$2" && pwd)"
export OUT
case "$1" in
    all) SCENARIOS="sonda dns wal browser pkg ui" ;;
    *) SCENARIOS="$1" ;;
esac

for scenario in $SCENARIOS; do
    echo "::group::scenario $scenario"
    bash "$HERE/$scenario.sh"
    echo "::endgroup::"
done

# The transcripts go to the log as well: they feed the command emulators of M28.
for scenario in $SCENARIOS; do
    echo "::group::transcript $scenario"
    cat "$OUT/$scenario/transcript.txt" 2>/dev/null
    echo "::endgroup::"
done

# Small JPEG copies in base64 between markers, for whoever reads the log without the artifact.
for image in "$OUT"/*/*.jpg; do
    [ -f "$image" ] || continue
    name="${image#"$OUT"/}"
    echo "::group::image $name"
    echo "-----BEGIN $name-----"
    base64 -i "$image" -b 100
    echo "-----END $name-----"
    echo "::endgroup::"
done

echo "=== F0 results on $(sw_vers -productName) $(sw_vers -productVersion), $(uname -m)"
for scenario in $SCENARIOS; do
    echo "--- $scenario"
    cat "$OUT/$scenario/results.txt" 2>/dev/null || echo "(no results)"
done
FAILED="$(cat "$OUT"/*/results.txt 2>/dev/null | grep -c ' FAIL ')"
echo "=== $FAILED failed check(s)"
[ "$FAILED" -eq 0 ]
