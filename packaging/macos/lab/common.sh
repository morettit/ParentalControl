#!/bin/bash
# Helpers of the macOS lab scenarios (M30), compatible with the bash 3.2 of macOS.
# Every scenario writes in $OUT/<scenario>/:
#   transcript.txt  each command, its output, its errors and its exit code, for the emulators of
#                   M28 (format 2: src/Tests/Emulators/Transcript.cs reads it)
#   results.txt     one line per check: name, PASS, FAIL, INFO or SKIP, detail

init_scenario() {
    SCENARIO="$1"
    DIR="$OUT/$SCENARIO"
    mkdir -p "$DIR"
    TRANSCRIPT="$DIR/transcript.txt"
    RESULTS="$DIR/results.txt"
    printf '# transcript format 2\n' > "$TRANSCRIPT"
    : > "$RESULTS"
    LAB="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
    # Used by the scenarios that source this file.
    # shellcheck disable=SC2034
    SHARED="$(cd "$LAB/../../lab" && pwd)"
}

record() {
    printf '%-32s %-5s %s\n' "$1" "$2" "$3" | tee -a "$RESULTS"
}

# Runs a command and keeps it in the transcript: the arguments quoted like the shell, so that
# names with spaces stay whole, the output, the errors after [stderr] and the exit code. Prints
# the output, then the errors, and returns the exit code of the command.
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
        if [ -n "$output" ]; then
            printf '\n'
        fi
        cat "$errors"
    fi
    rm -f "$errors"
    return $status
}

oneline() {
    printf '%s' "$1" | tr '\n' ' ' | cut -c1-110
}

# Waits until the probe name resolves through the given DNS server and port.
wait_for_stub() {
    local server="$1" port="$2"
    for _ in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20; do
        if dig +short +time=1 +tries=1 -p "$port" @"$server" probe.parentalcontrol.test A 2>/dev/null | grep -q 192.0.2.53; then
            return 0
        fi
        sleep 0.5
    done
    return 1
}

# Runs a command for at most the given seconds (macOS has no timeout command); 124 when stopped.
run_with_timeout() {
    local seconds="$1" pid waited=0
    shift
    "$@" &
    pid=$!
    while kill -0 "$pid" 2>/dev/null; do
        if [ "$waited" -ge "$seconds" ]; then
            kill "$pid" 2>/dev/null
            wait "$pid" 2>/dev/null
            return 124
        fi
        sleep 1
        waited=$((waited + 1))
    done
    wait "$pid"
}
