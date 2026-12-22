#!/usr/bin/env bash
# The Linux lab on GitHub runners (M29): whole Ubuntu VMs, with what the WSL lab lacks:
# systemd-resolved in front of the DNS, AppArmor for the snaps, the browsers of the runner image.
# Usage, as the runner user (sudo without a password): ci.sh <all|nftables|wal|browser|ui|tools> <results directory>
# Several scenarios in quotes run one after the other, for example "nftables tools".
set -u
HERE="$(cd "$(dirname "$0")" && pwd)"
SHARED="$(cd "$HERE/../../lab" && pwd)"
mkdir -p "$2"
OUT="$(cd "$2" && pwd)"
case "$1" in
    all) SCENARIOS="nftables wal browser ui" ;;
    *) SCENARIOS="$1" ;;
esac
export DEBIAN_FRONTEND=noninteractive
sudo apt-get update -qq > /dev/null

for scenario in $SCENARIOS; do
    echo "::group::scenario $scenario"
    case "$scenario" in
        nftables)
            sudo apt-get install -y -qq nftables bind9-dnsutils > /dev/null
            sudo bash "$HERE/f0_nftables.sh" "$SHARED/dns_stub.py" "$OUT/nftables"
            ;;
        tools)
            sudo apt-get install -y -qq nftables > /dev/null
            sudo bash "$HERE/tools.sh" "$OUT/tools"
            ;;
        wal)
            sudo bash "$HERE/f0_sqlite_wal.sh" "$SHARED/wal_check.py" "$OUT/wal"
            ;;
        browser)
            sudo apt-get install -y -qq python3-venv unzip binutils > /dev/null
            bash "$HERE/f0_browsers.sh" "$SHARED" "$OUT/browser"
            ;;
        ui)
            sudo apt-get install -y -qq xvfb libice6 libsm6 libfontconfig1 at-spi2-core python3-gi \
                gir1.2-atspi-2.0 x11-apps netpbm xdotool orca > /dev/null
            rid=linux-x64
            if [ "$(uname -m)" = aarch64 ]; then rid=linux-arm64; fi
            dotnet publish "$SHARED/avalonia/PcLab.Panoramica.csproj" -c Release -r "$rid" --self-contained \
                -o "$OUT/ui-app" -nologo -v q
            bash "$HERE/f0_avalonia.sh" "$OUT/ui-app" "$OUT/ui"
            rm -rf "$OUT/ui-app"
            ;;
        *)
            echo "unknown scenario: $scenario"
            ;;
    esac
    echo "::endgroup::"
done

# The transcripts go to the log as well: they feed the command emulators of M28.
for scenario in $SCENARIOS; do
    echo "::group::transcript $scenario"
    cat "$OUT/$scenario/transcript.txt" 2>/dev/null
    echo "::endgroup::"
done

FAILED=0
# Several scenarios write as root (files 0640): the upload step runs as the runner user.
sudo chown -R "$(id -u):$(id -g)" "$OUT"
for scenario in $SCENARIOS; do
    echo "=== $scenario"
    if [ -f "$OUT/$scenario/results.txt" ]; then
        cat "$OUT/$scenario/results.txt"
        if grep -q ' FAIL ' "$OUT/$scenario/results.txt"; then FAILED=1; fi
    else
        echo "no results"
        FAILED=1
    fi
done
exit "$FAILED"