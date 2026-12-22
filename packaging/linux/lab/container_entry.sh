#!/usr/bin/env bash
# Inside a disposable container: installs the tools of the lab, then runs a check.
# Usage: container_entry.sh <check script> <results directory> <script arguments...>
set -u
CHECK="$1"
shift
. /etc/os-release
case "$ID" in
    ubuntu|debian)
        export DEBIAN_FRONTEND=noninteractive
        apt-get update -q > /tmp/install.log 2>&1
        apt-get install -y -q --no-install-recommends nftables bind9-dnsutils python3 iproute2 procps util-linux passwd ca-certificates >> /tmp/install.log 2>&1
        ;;
    fedora)
        dnf install -y -q nftables bind-utils python3 iproute procps-ng util-linux shadow-utils > /tmp/install.log 2>&1
        ;;
    *)
        echo "unsupported system: $ID"
        exit 2
        ;;
esac || { tail -5 /tmp/install.log; exit 2; }
exec bash "$CHECK" "$@"
