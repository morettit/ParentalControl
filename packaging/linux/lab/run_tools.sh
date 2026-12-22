#!/usr/bin/env bash
# Records the "tools" scenario (tools.sh) in disposable containers with systemd as PID 1 (M28,
# M29): Ubuntu 24.04, Debian 13 and Fedora 44, each with a network of its own.
# Usage, as root inside the lab distribution: run_tools.sh <repository> <results directory>
set -u
REPO="$1"
mkdir -p "$2"
OUT="$(cd "$2" && pwd)"
LAB="$REPO/packaging/linux/lab"
IMAGES=(docker.io/library/ubuntu:24.04 docker.io/library/debian:13 registry.fedoraproject.org/fedora:44)
FAILED=0

for image in "${IMAGES[@]}"; do
    name="$(basename "$image" | tr ':' '-')"
    tag="pclab-systemd-$name"
    echo "=== tools in a container with systemd: $image"
    if ! podman image exists "$tag"; then
        # The bridge of netavark is refused under WSL: the build gets a network of its own too.
        podman build -q --network slirp4netns --build-arg BASE="$image" -t "$tag" -f "$LAB/Containerfile" "$LAB" \
            > "$OUT/build-$name.log" 2>&1 \
            || { echo "image build failed:"; tail -5 "$OUT/build-$name.log"; FAILED=1; continue; }
    fi
    rm -rf "${OUT:?}/$name"
    mkdir -p "$OUT/$name"
    container="$(podman run -d --systemd=always --network slirp4netns --cap-add NET_ADMIN --cap-add NET_RAW \
        -v "$LAB:/lab:ro" -v "$OUT/$name:/out" "$tag")"
    # degraded is fine: some units of a full system have nothing to do in a container.
    podman exec "$container" systemctl is-system-running --wait > /dev/null 2>&1
    podman exec "$container" bash /lab/tools.sh /out/tools > "$OUT/$name/run.log" 2>&1
    podman rm -f "$container" > /dev/null
    if [ -f "$OUT/$name/tools/results.txt" ]; then
        cat "$OUT/$name/tools/results.txt"
        grep -q ' FAIL ' "$OUT/$name/tools/results.txt" && FAILED=1
    else
        echo "no results; last lines of the run:"
        tail -5 "$OUT/$name/run.log"
        FAILED=1
    fi
done
exit "$FAILED"
