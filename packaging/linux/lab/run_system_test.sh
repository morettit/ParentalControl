#!/usr/bin/env bash
# Runs the system test of the protection (system_test.sh) in disposable containers with systemd as
# PID 1: Ubuntu 24.04, Debian 13 and Fedora 44, each with a network of its own, so that the table
# of nftables never reaches WSL or Windows.
# Usage, as root inside the lab distribution:
#   run_system_test.sh <repository> <folder of the CLI published for linux-x64> <results directory>
set -u
REPO="$1"
CLI="$(cd "$2" && pwd)"
mkdir -p "$3"
OUT="$(cd "$3" && pwd)"
LAB="$REPO/packaging/linux/lab"
IMAGES=(docker.io/library/ubuntu:24.04 docker.io/library/debian:13 registry.fedoraproject.org/fedora:44)
FAILED=0

# Containers cannot load kernel modules: the lab loads those the table needs beforehand.
modprobe -a nft_redir nft_reject_inet nft_reject_ipv4 nft_reject_ipv6 2>/dev/null

for image in "${IMAGES[@]}"; do
    name="$(basename "$image" | tr ':' '-')"
    tag="pclab-systemd-$name"
    echo "=== system test in a container with systemd: $image"
    if ! podman image exists "$tag"; then
        podman build -q --network slirp4netns --build-arg BASE="$image" -t "$tag" -f "$LAB/Containerfile" "$LAB" \
            > "$OUT/build-$name.log" 2>&1 \
            || { echo "image build failed:"; tail -5 "$OUT/build-$name.log"; FAILED=1; continue; }
    fi
    rm -rf "${OUT:?}/$name"
    mkdir -p "$OUT/$name"
    container="$(podman run -d --systemd=always --network slirp4netns --cap-add NET_ADMIN --cap-add NET_RAW \
        -v "$LAB:/lab:ro" -v "$CLI:/release:ro" -v "$OUT/$name:/out" "$tag")"
    podman exec "$container" systemctl is-system-running --wait > /dev/null 2>&1
    podman exec "$container" bash /lab/system_test.sh /release /out/system > "$OUT/$name/run.log" 2>&1
    podman rm -f "$container" > /dev/null
    if [ -f "$OUT/$name/system/results.txt" ]; then
        cat "$OUT/$name/system/results.txt"
        grep -q ' FAIL ' "$OUT/$name/system/results.txt" && FAILED=1
    else
        echo "no results; last lines of the run:"
        tail -5 "$OUT/$name/run.log"
        FAILED=1
    fi
done
exit "$FAILED"
