#!/bin/bash
# Helpers of the macOS lab scenarios (M30), compatible with the bash 3.2 of macOS.
# Every scenario writes in $OUT/<scenario>/:
#   transcript.txt  each command, its output and its exit code, for the emulators of M28
#   results.txt     one line per check: name, PASS, FAIL, INFO or SKIP, detail

init_scenario() {
    SCENARIO="$1"
    DIR="$OUT/$SCENARIO"
    mkdir -p "$DIR"
    TRANSCRIPT="$DIR/transcript.txt"
    RESULTS="$DIR/results.txt"
    : > "$TRANSCRIPT"
    : > "$RESULTS"
    LAB="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
    # Used by the scenarios that source this file.
    # shellcheck disable=SC2034
    SHARED="$(cd "$LAB/../../lab" && pwd)"
}

record() {
    printf '%-32s %-5s %s\n' "$1" "$2" "$3" | tee -a "$RESULTS"
}

# Runs a command, keeps it with its output and exit code in the transcript, prints the output
# and returns the exit code of the command.
capture() {
    local output status
    output="$("$@" 2>&1)"
    status=$?
    printf '$ %s\n%s\n[exit %s]\n\n' "$*" "$output" "$status" >> "$TRANSCRIPT"
    printf '%s' "$output"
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
