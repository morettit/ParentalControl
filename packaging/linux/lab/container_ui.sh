#!/usr/bin/env bash
# F0.4 in a disposable container: the packages of the distribution, then f0_avalonia.sh, so that
# the same prototype meets the Orca of each distribution.
# Usage, inside the container: container_ui.sh <packaging directory> <published prototype> <results directory>
set -u
LAB="$1"
APP="$2"
OUT="$3"
if command -v apt-get > /dev/null; then
    export DEBIAN_FRONTEND=noninteractive
    apt-get update -qq > /dev/null
    apt-get install -y -qq xvfb libice6 libsm6 libfontconfig1 '^libicu[0-9]+$' dbus at-spi2-core python3-gi \
        gir1.2-atspi-2.0 x11-apps netpbm xdotool orca > /dev/null 2>&1
elif command -v dnf > /dev/null; then
    dnf install -y -q --skip-unavailable xorg-x11-server-Xvfb libICE libSM fontconfig libicu dbus-daemon dbus-tools \
        at-spi2-core python3-gobject xorg-x11-apps xwd netpbm-progs xdotool orca procps-ng > /dev/null 2>&1
fi
mkdir -p "$OUT"
. /etc/os-release
echo "$PRETTY_NAME, Orca $(orca --version 2>/dev/null | grep -oE '[0-9][0-9.]*' | head -1)" | tee "$OUT/system.txt"
bash "$LAB/linux/lab/f0_avalonia.sh" "$APP" "$OUT/avalonia"