#!/usr/bin/env bash
# F0.1: the nftables redirection of the plan (M10), checked as root on this Linux system.
# Usage: f0_nftables.sh <dns_stub.py> <results directory>
# It loads the same table that NftablesDnsRedirect.BuildRuleset would write, checks what a normal
# account and root see, then removes the table again.
set -u
STUB="$1"
OUT="$2"
PORT=5353
TABLE=parentalcontrol
KID=labkid
mkdir -p "$OUT"
TRANSCRIPT="$OUT/transcript.txt"
RESULTS="$OUT/results.txt"
printf '# transcript format 2\n' > "$TRANSCRIPT"
: > "$RESULTS"

log() { printf '%s\n' "$*" | tee -a "$TRANSCRIPT"; }
record() { printf '%-28s %-5s %s\n' "$1" "$2" "$3" | tee -a "$RESULTS"; }
# Runs a command and keeps it in the transcript, in format 2 for the emulators of M28: the
# arguments quoted like the shell, the output, the errors after [stderr] and the exit code. Prints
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
as_kid() { runuser -u "$KID" -- "$@"; }

. /etc/os-release
log "system: $PRETTY_NAME, kernel $(uname -r)"
log "resolv.conf: $(grep -v '^#' /etc/resolv.conf | tr '\n' ' ')"

# Upstream of the stub: the system resolver, unless it is the local systemd-resolved stub.
UPSTREAM="$(awk '/^nameserver/ { print $2; exit }' /etc/resolv.conf)"
case "$UPSTREAM" in 127.0.0.53|"") UPSTREAM=1.1.1.1 ;; esac
log "stub upstream: $UPSTREAM"

id "$KID" >/dev/null 2>&1 || useradd --create-home "$KID"

python3 "$STUB" --listen 127.0.0.1 --listen ::1 --port "$PORT" --upstream "$UPSTREAM" --log "$OUT/stub.log" > "$OUT/stub.out" 2>&1 &
STUB_PID=$!
cleanup() {
    nft delete table inet "$TABLE" 2>/dev/null
    kill "$STUB_PID" 2>/dev/null
}
trap cleanup EXIT
for _ in $(seq 20); do
    dig +short +time=1 +tries=1 -p "$PORT" @127.0.0.1 "probe.parentalcontrol.test" A | grep -q 192.0.2.53 && break
    sleep 0.5
done

cat > "$OUT/ruleset.nft" <<EOF
table inet $TABLE
delete table inet $TABLE
table inet $TABLE {
    chain redirect_dns {
        type nat hook output priority dstnat; policy accept;
        meta skuid 0 return
        meta l4proto { tcp, udp } th dport 53 redirect to :$PORT
    }
    chain refuse_encrypted_dns {
        type filter hook output priority filter; policy accept;
        meta skuid 0 return
        meta l4proto tcp th dport 853 reject with tcp reset
        meta l4proto udp th dport 853 reject
    }
}
EOF
if ! capture nft -f "$OUT/ruleset.nft" > /dev/null || ! nft list table inet "$TABLE" > /dev/null 2>&1; then
    record ruleset FAIL "nft could not load the table: $(tail -2 "$TRANSCRIPT" | tr '\n' ' ')"
    exit 1
fi
capture nft list table inet "$TABLE" > /dev/null
record ruleset PASS "table inet $TABLE loaded"

expect() {  # name, expected text, command...
    local name="$1" wanted="$2" output
    shift 2
    output="$(capture "$@")"
    if printf '%s' "$output" | grep -q -- "$wanted"; then
        record "$name" PASS "$(printf '%s' "$output" | tr '\n' ' ' | cut -c1-90)"
    else
        record "$name" FAIL "wanted '$wanted', got: $(printf '%s' "$output" | tr '\n' ' ' | cut -c1-90)"
    fi
}
reject() {  # name, unwanted text, command...
    local name="$1" unwanted="$2" output
    shift 2
    output="$(capture "$@")"
    if printf '%s' "$output" | grep -q -- "$unwanted"; then
        record "$name" FAIL "got '$unwanted': $(printf '%s' "$output" | tr '\n' ' ' | cut -c1-90)"
    else
        record "$name" PASS "$(printf '%s' "$output" | tr '\n' ' ' | cut -c1-90)"
    fi
}
DIG=(dig +time=3 +tries=1)

# A normal account: every query to port 53 reaches the stub, whatever server it names.
expect kid_udp_any_server 192.0.2.53 as_kid "${DIG[@]}" +short @1.1.1.1 probe.parentalcontrol.test A
expect kid_tcp_any_server 192.0.2.53 as_kid "${DIG[@]}" +tcp +short @9.9.9.9 probe.parentalcontrol.test A
expect kid_system_resolver 192.0.2.53 as_kid getent ahostsv4 probe.parentalcontrol.test
expect kid_ipv6_loopback 2001:db8::53 as_kid "${DIG[@]}" -6 +short @::1 probe.parentalcontrol.test AAAA
expect kid_canary_firefox NXDOMAIN as_kid "${DIG[@]}" @1.1.1.1 use-application-dns.net
expect kid_canary_icloud NXDOMAIN as_kid "${DIG[@]}" @1.1.1.1 mask.icloud.com
expect kid_canary_icloud_h2 NXDOMAIN as_kid "${DIG[@]}" @1.1.1.1 mask-h2.icloud.com
# Real names still resolve: the stub runs as root, so its own query to the upstream is not
# redirected back to itself. The stub may try the upstream twice: this query waits longer.
expect kid_forwarded_name 'status: NOERROR' as_kid dig +time=6 +tries=1 @1.1.1.1 example.com A

IPV6_ROUTE="$(ip -6 route show default 2>/dev/null)"
if [ -n "$IPV6_ROUTE" ]; then
    expect kid_ipv6_any_server 2001:db8::53 as_kid "${DIG[@]}" -6 +short @2606:4700:4700::1111 probe.parentalcontrol.test AAAA
else
    record kid_ipv6_any_server SKIP "no IPv6 default route on this system"
fi

# The browsers of the account resolve through the filter too: their network logs must show the
# address of the probe. Firefox may turn DNS over HTTPS on by itself (United States): the
# canary answered NXDOMAIN keeps it on the system resolver. The browsers run with the clean
# environment of the account (runuser keeps HOME and XDG_RUNTIME_DIR of root otherwise).
as_kid_desktop() { runuser -u "$KID" -- env -i HOME="/home/$KID" USER="$KID" PATH=/usr/local/bin:/usr/bin:/bin "$@"; }
if command -v google-chrome > /dev/null; then
    NETLOG="/tmp/pc-lab-chrome-netlog.json"
    rm -rf "$NETLOG" /tmp/pc-lab-chrome-profile
    as_kid_desktop timeout 25 google-chrome --headless=new --no-sandbox --disable-gpu --user-data-dir=/tmp/pc-lab-chrome-profile \
        --log-net-log="$NETLOG" --dump-dom http://probe.parentalcontrol.test/ > "$OUT/kid-chrome.log" 2>&1
    if grep -q '192\.0\.2\.53' "$NETLOG" 2>/dev/null; then
        record kid_chrome_resolves PASS "Chrome $(google-chrome --version 2>/dev/null | grep -oE '[0-9.]+ *$'): probe at 192.0.2.53 in its net log"
    else
        record kid_chrome_resolves FAIL "probe address missing from the net log ($(wc -c < "$NETLOG" 2>/dev/null || echo 0) bytes): $(tail -2 "$OUT/kid-chrome.log" | tr '\n' ' ' | cut -c1-100)"
    fi
    rm -rf "$NETLOG" /tmp/pc-lab-chrome-profile
else
    record kid_chrome_resolves SKIP "Google Chrome is not installed"
fi
if command -v firefox > /dev/null && [ "$(readlink -f "$(command -v firefox)")" != /snap/bin/firefox ]; then
    rm -rf /tmp/pc-lab-firefox*
    PROFILE="$(as_kid mktemp -d /tmp/pc-lab-firefox-profile.XXXX)"
    as_kid_desktop MOZ_LOG=sync,nsHostResolver:5 MOZ_LOG_FILE=/tmp/pc-lab-firefox.log timeout 25 firefox --headless \
        --profile "$PROFILE" --screenshot /tmp/pc-lab-firefox.png http://probe.parentalcontrol.test/ > "$OUT/kid-firefox.log" 2>&1
    if cat /tmp/pc-lab-firefox.log* 2>/dev/null | grep -q '192\.0\.2\.53'; then
        record kid_firefox_resolves PASS "Firefox: probe at 192.0.2.53 in its resolver log"
    else
        record kid_firefox_resolves FAIL "probe address missing from the resolver log: $(tail -2 "$OUT/kid-firefox.log" | tr '\n' ' ' | cut -c1-100)"
    fi
    rm -rf /tmp/pc-lab-firefox*
else
    record kid_firefox_resolves SKIP "no Firefox outside snap"
fi
# DNS over TLS or QUIC on port 853 is refused at once to a normal account.
START=$(date +%s%N)
DOT_KID="$(capture as_kid timeout 6 bash -c 'exec 3<>/dev/tcp/1.1.1.1/853 && echo connected')"
ELAPSED=$(( ($(date +%s%N) - START) / 1000000 ))
# The plan (M10, revision 3) answers TCP with a reset: an ICMP reject made each attempt wait ~1 s.
if printf '%s' "$DOT_KID" | grep -qi 'refused' && [ "$ELAPSED" -lt 500 ]; then
    record kid_dot_853_refused PASS "connection refused after ${ELAPSED} ms"
elif printf '%s' "$DOT_KID" | grep -qi 'refused'; then
    record kid_dot_853_refused FAIL "refused only after ${ELAPSED} ms: no TCP reset"
else
    record kid_dot_853_refused FAIL "after ${ELAPSED} ms: $(printf '%s' "$DOT_KID" | tr '\n' ' ' | cut -c1-80)"
fi

# Root is left alone: its queries and its DNS over TLS go out unchanged.
reject root_not_redirected 192.0.2.53 "${DIG[@]}" +short @1.1.1.1 probe.parentalcontrol.test A
DOT_ROOT="$(capture timeout 6 bash -c 'exec 3<>/dev/tcp/1.1.1.1/853 && echo connected')"
if printf '%s' "$DOT_ROOT" | grep -q connected; then
    record root_dot_853_allowed PASS "root connects to 1.1.1.1:853"
else
    record root_dot_853_allowed INFO "root could not connect to 1.1.1.1:853 either (network): $(printf '%s' "$DOT_ROOT" | tr '\n' ' ' | cut -c1-60)"
fi

# One query, one forward: a loop would repeat it.
FORWARDS="$(grep -c 'example.com type=1 forward' "$OUT/stub.log")"
if [ "$FORWARDS" -ge 1 ] && [ "$FORWARDS" -le 2 ]; then
    record no_forwarding_loop PASS "example.com forwarded $FORWARDS time(s)"
else
    record no_forwarding_loop FAIL "example.com forwarded $FORWARDS time(s)"
fi

# Removing the table gives normal DNS back.
capture nft delete table inet "$TABLE" > /dev/null
reject removal_restores 192.0.2.53 as_kid "${DIG[@]}" +short @1.1.1.1 probe.parentalcontrol.test A
if nft list table inet "$TABLE" > /dev/null 2>&1; then
    record table_removed FAIL "table still present"
else
    record table_removed PASS "no table inet $TABLE left"
fi

log ""
log "summary: $(grep -c ' PASS ' "$RESULTS") pass, $(grep -c ' FAIL ' "$RESULTS") fail, $(grep -cE ' (SKIP|INFO) ' "$RESULTS") skip/info"
