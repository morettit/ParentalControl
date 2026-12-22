#!/bin/bash
# Scenario "dns" (F0.2): the networksetup redirection of M15 on a disposable runner.
# Every network service resolves through a local server on 127.0.0.1:53, then gets its servers back.
. "$(dirname "$0")/common.sh"
init_scenario dns
STATE="$DIR/state"
mkdir -p "$STATE"
TEST_PLAIN="Rete di prova"
TEST_QUOTED='Rete "citata" di prova'

capture networksetup -listallnetworkservices > /dev/null
ORDER="$(capture networksetup -listnetworkserviceorder)"
PRIMARY="$(printf '%s\n' "$ORDER" | sed -n 's/^([0-9]*) //p' | head -1)"
HARDWARE_PORT="$(printf '%s\n' "$ORDER" | sed -n 's/^(Hardware Port: \([^,]*\),.*/\1/p' | head -1)"
UPSTREAM="$(scutil --dns | awk '/nameserver\[0\]/ { print $3; exit }')"
record primary_service INFO "'$PRIMARY' on hardware port '$HARDWARE_PORT'; upstream $UPSTREAM"

# Two more services on the same hardware port, with the names M15 must survive. They stay disabled,
# so that they never take the network of the runner.
for name in "$TEST_PLAIN" "$TEST_QUOTED"; do
    capture sudo networksetup -createnetworkservice "$name" "$HARDWARE_PORT" > /dev/null
    capture sudo networksetup -setnetworkserviceenabled "$name" off > /dev/null
done
LIST="$(capture networksetup -listallnetworkservices)"
if printf '%s\n' "$LIST" | grep -qx "\*$TEST_PLAIN" && printf '%s\n' "$LIST" | grep -qxF "*$TEST_QUOTED"; then
    record test_services_disabled PASS "listed with a leading '*': $(printf '%s' "$LIST" | tail -n +2 | tr '\n' ';')"
else
    record test_services_disabled FAIL "$(oneline "$LIST")"
fi

# What every service had, kept to be put back: the state file of NetworkState.
networksetup -listallnetworkservices | tail -n +2 | sed 's/^\*//' > "$STATE/services"
index=0
while IFS= read -r service; do
    index=$((index + 1))
    printf '%s' "$service" > "$STATE/$index.name"
    capture networksetup -getdnsservers "$service" > "$STATE/$index.before"
done < "$STATE/services"

# The output files belong to the runner account on purpose.
# shellcheck disable=SC2024
sudo python3 "$SHARED/dns_stub.py" --listen 127.0.0.1 --listen ::1 --port 53 --upstream "$UPSTREAM" \
    --log "$DIR/stub.log" > "$DIR/stub.out" 2>&1 &
if wait_for_stub 127.0.0.1 53; then
    record stub_on_port_53 PASS "listening on 127.0.0.1:53 and [::1]:53, upstream $UPSTREAM"
else
    record stub_on_port_53 FAIL "$(oneline "$(cat "$DIR/stub.out")")"
fi

# Recorded as well: the emulator of networksetup replays the transcript from start to end.
restore() {
    local i=0 service before
    while IFS= read -r service; do
        i=$((i + 1))
        before="$(cat "$STATE/$i.before")"
        if printf '%s' "$before" | grep -q "There aren't any DNS Servers"; then
            capture sudo networksetup -setdnsservers "$service" Empty
        else
            # shellcheck disable=SC2086 # one argument per server
            capture sudo networksetup -setdnsservers "$service" $before
        fi
    done < "$STATE/services"
    capture sudo dscacheutil -flushcache
    capture sudo killall -HUP mDNSResponder
}
cleanup() {
    restore
    sudo pkill -f dns_stub.py
    for name in "$TEST_PLAIN" "$TEST_QUOTED"; do
        sudo networksetup -removenetworkservice "$name" 2>/dev/null
    done
}
trap cleanup EXIT

# ApplyAsync: every service resolves through the local filter.
while IFS= read -r service; do
    capture sudo networksetup -setdnsservers "$service" 127.0.0.1 > /dev/null
done < "$STATE/services"
QUOTED_DNS="$(capture networksetup -getdnsservers "$TEST_QUOTED")"
# A disabled service answers with a note line before its servers: the parser of M15 must skip it.
case "$QUOTED_DNS" in
    *"is currently disabled)"*) record disabled_service_note INFO "$(printf '%s' "$QUOTED_DNS" | head -1)" ;;
esac
if [ "$(printf '%s\n' "$QUOTED_DNS" | tail -1)" = "127.0.0.1" ]; then
    record quoted_name_accepted PASS "'$TEST_QUOTED' set to 127.0.0.1"
else
    record quoted_name_accepted FAIL "$(oneline "$QUOTED_DNS")"
fi
capture sudo dscacheutil -flushcache > /dev/null
capture sudo killall -HUP mDNSResponder > /dev/null
sleep 2

if capture scutil --dns | grep -q 'nameserver\[0\] : 127.0.0.1'; then
    record system_resolver_uses_filter PASS "scutil --dns lists 127.0.0.1 first"
else
    record system_resolver_uses_filter FAIL "127.0.0.1 not in scutil --dns"
fi
LOOKUP="$(capture dscacheutil -q host -a name probe.parentalcontrol.test)"
case "$LOOKUP" in
    *192.0.2.53*) record system_lookup_reaches_filter PASS "$(oneline "$LOOKUP")" ;;
    *) record system_lookup_reaches_filter FAIL "$(oneline "$LOOKUP")" ;;
esac
APP="$(capture python3 -c 'import socket; print(socket.gethostbyname("probe.parentalcontrol.test"))')"
case "$APP" in
    192.0.2.53) record app_lookup_reaches_filter PASS "getaddrinfo of an application: $APP" ;;
    *) record app_lookup_reaches_filter FAIL "$(oneline "$APP")" ;;
esac
for canary in use-application-dns.net mask.icloud.com mask-h2.icloud.com; do
    ANSWER="$(capture dig +time=3 +tries=1 "$canary")"
    case "$ANSWER" in
        *"status: NXDOMAIN"*) record "canary $canary" PASS "NXDOMAIN through the system resolver" ;;
        *) record "canary $canary" FAIL "$(oneline "$ANSWER")" ;;
    esac
done
HTTP="$(capture curl -sS -o /dev/null -w '%{http_code}' --max-time 15 https://www.apple.com/)"
case "$HTTP" in
    2*|3*) record real_names_still_work PASS "https://www.apple.com/ answered $HTTP" ;;
    *) record real_names_still_work FAIL "$(oneline "$HTTP")" ;;
esac
CLIENTS="$(grep ' type=' "$DIR/stub.log" 2>/dev/null | awk '{ print $3 }' | sort | uniq -c | tr '\n' ';')"
record stub_clients INFO "queries per client address: $CLIENTS"

# RemoveAsync: the servers each service had come back.
restore > /dev/null 2>&1
sleep 2
index=0
mismatch=""
while IFS= read -r service; do
    index=$((index + 1))
    now="$(capture networksetup -getdnsservers "$service")"
    [ "$now" = "$(cat "$STATE/$index.before")" ] || mismatch="$mismatch '$service': '$now';"
done < "$STATE/services"
if [ -z "$mismatch" ]; then
    record servers_restored PASS "every service has its servers of before"
else
    record servers_restored FAIL "$mismatch"
fi
AFTER="$(capture dscacheutil -q host -a name probe.parentalcontrol.test)"
case "$AFTER" in
    *192.0.2.53*) record filter_left_after_removal FAIL "$(oneline "$AFTER")" ;;
    *) record filter_left_after_removal PASS "the probe name no longer resolves" ;;
esac
