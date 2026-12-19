#!/usr/bin/env bash
# Phase F0 on the Linux lab (M29): F0.1 and F0.3 in the WSL distribution itself and in
# disposable containers of Ubuntu 24.04, Debian 13 and Fedora 44; F0.4 in WSL when AVALONIA_APP
# names the prototype published for linux-x64 (see f0_avalonia.sh).
# Usage, as root inside the lab distribution: run_f0.sh <repository> <results directory>
set -u
REPO="$1"
OUT="$2"
LAB="$REPO/packaging"
IMAGES=(docker.io/library/ubuntu:24.04 docker.io/library/debian:13 registry.fedoraproject.org/fedora:44)
mkdir -p "$OUT"

# Containers cannot load kernel modules: the lab loads those the table needs beforehand.
modprobe -a nft_redir nft_reject_inet nft_reject_ipv4 nft_reject_ipv6 2>/dev/null

if [ "${SKIP_WSL:-0}" != 1 ]; then
    rm -rf "$OUT/wsl"
    echo "=== F0.1 in WSL ($(. /etc/os-release; echo "$PRETTY_NAME"))"
    bash "$LAB/linux/lab/f0_nftables.sh" "$LAB/lab/dns_stub.py" "$OUT/wsl/nftables" > /dev/null
    cat "$OUT/wsl/nftables/results.txt"

    echo "=== F0.3 in WSL"
    bash "$LAB/linux/lab/f0_sqlite_wal.sh" "$LAB/lab/wal_check.py" "$OUT/wsl/sqlite" > /dev/null
    cat "$OUT/wsl/sqlite/results.txt"
fi

if [ -n "${AVALONIA_APP:-}" ]; then
    echo "=== F0.4 in WSL: the Avalonia prototype on X11 (Xvfb), AT-SPI2 and Orca"
    bash "$LAB/linux/lab/f0_avalonia.sh" "$AVALONIA_APP" "$OUT/wsl/avalonia" > /dev/null 2>&1
    cat "$OUT/wsl/avalonia/results.txt"
    # Each distribution brings its own Orca: the AT-SPI behaviour of Avalonia meets each of them.
    for image in "${IMAGES[@]}" registry.fedoraproject.org/fedora:45; do
        name="$(basename "$image" | tr ':' '-')"
        echo "=== F0.4 in a container: $image"
        rm -rf "${OUT:?}/$name/ui"
        mkdir -p "$OUT/$name/ui"
        podman run --rm --network slirp4netns -v "$LAB:/lab:ro" -v "$AVALONIA_APP:/app:ro" -v "$OUT/$name/ui:/out" \
            "$image" bash /lab/linux/lab/container_ui.sh /lab /app /out > "$OUT/$name/ui/run.log" 2>&1
        cat "$OUT/$name/ui/system.txt" "$OUT/$name/ui/avalonia/results.txt" 2>/dev/null || tail -5 "$OUT/$name/ui/run.log"
    done
fi

for image in "${IMAGES[@]}"; do
    name="$(basename "$image" | tr ':' '-')"
    echo "=== F0.1 in a container: $image"
    # Only the results of this check: the ui directory of F0.4 sits next to them.
    rm -rf "${OUT:?}/$name/nftables" "${OUT:?}/$name/run.log"
    mkdir -p "$OUT/$name"
    # Each container has a network of its own (slirp4netns: the bridge of netavark is refused
    # under WSL): its rules never reach WSL or Windows.
    podman run --rm --network slirp4netns --cap-add NET_ADMIN --cap-add NET_RAW \
        -v "$LAB:/lab:ro" -v "$OUT/$name:/out" "$image" \
        bash /lab/linux/lab/container_entry.sh /lab/linux/lab/f0_nftables.sh /lab/lab/dns_stub.py /out/nftables > "$OUT/$name/run.log" 2>&1
    if [ -f "$OUT/$name/nftables/results.txt" ]; then
        cat "$OUT/$name/nftables/results.txt"
    else
        echo "no results; last lines of the run:"
        tail -5 "$OUT/$name/run.log"
    fi
done
