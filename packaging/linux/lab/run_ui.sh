#!/usr/bin/env bash
# F4 on the Linux lab (M29): the Avalonia interface on X11 (Xvfb), AT-SPI2 and Orca, in the WSL
# distribution and in disposable containers of Ubuntu 24.04, Debian 13, Fedora 44 and Fedora 45,
# whose Orca versions met the prototype in F0.4 (ui_check.sh).
# Usage, as root inside the lab distribution: run_ui.sh <repository> <published interface> <results directory>
# The interface is published for linux-x64 beforehand:
#   dotnet publish src/UI.Avalonia/ParentalControl.UI.Avalonia.csproj -c Release -r linux-x64 --self-contained -o <directory>
set -u
REPO="$1"
APP="$(cd "$2" && pwd)"
OUT="$3"
LAB="$REPO/packaging"
mkdir -p "$OUT"

if [ "${SKIP_WSL:-0}" != 1 ]; then
    echo "=== F4 in WSL ($(. /etc/os-release; echo "$PRETTY_NAME"), Orca $(orca --version 2>/dev/null | grep -oE '[0-9][0-9.]*' | head -1))"
    bash "$LAB/linux/lab/ui_check.sh" "$APP" "$OUT/wsl/interface" > /dev/null 2>&1
    cat "$OUT/wsl/interface/results.txt"
fi

for image in docker.io/library/ubuntu:24.04 docker.io/library/debian:13 registry.fedoraproject.org/fedora:44 \
    registry.fedoraproject.org/fedora:45; do
    name="$(basename "$image" | tr ':' '-')"
    echo "=== F4 in a container: $image"
    rm -rf "${OUT:?}/$name"
    mkdir -p "$OUT/$name"
    podman run --rm --network slirp4netns -v "$LAB:/lab:ro" -v "$APP:/app:ro" -v "$OUT/$name:/out" \
        "$image" bash /lab/linux/lab/container_ui.sh /lab /app /out ui_check.sh > "$OUT/$name/run.log" 2>&1
    cat "$OUT/$name/system.txt" "$OUT/$name/interface/results.txt" 2>/dev/null || tail -5 "$OUT/$name/run.log"
done
