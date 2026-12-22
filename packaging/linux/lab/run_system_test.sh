#!/usr/bin/env bash
# Runs the system test of the protection (system_test.sh) in disposable containers with systemd as
# PID 1: Ubuntu 22.04, 24.04 and 26.04, Debian 13, Fedora 43, 44 and 45, every version of D2 from
# the oldest to the newest, each with a network of its own, so that the table of nftables never
# reaches the computer that runs them. Each flow gets a new container: the archive, unpacked and
# installed with --install-service, and the package of the system, the .deb on Ubuntu and Debian
# and the .rpm on Fedora.
# Usage, as root inside the lab distribution or on a CI runner:
#   run_system_test.sh <repository> <assets of build-release.ps1 -Runtime linux-x64> <results directory> [flows]
# flows is "archive package" by default. PODMAN_NETWORK chooses the network of the containers:
# slirp4netns, which the lab of WSL needs, when it is not set; the default one of Podman when it
# is empty, as on the CI runners. SYSTEM_TEST_IMAGES chooses the images.
set -u
REPO="$1"
ASSETS="$(cd "$2" && pwd)"
mkdir -p "$3"
OUT="$(cd "$3" && pwd)"
read -r -a FLOWS <<< "${4:-archive package}"
LAB="$REPO/packaging/linux/lab"
NETWORK=()
[ -n "${PODMAN_NETWORK-slirp4netns}" ] && NETWORK=(--network "${PODMAN_NETWORK-slirp4netns}")
read -r -a IMAGES <<< "${SYSTEM_TEST_IMAGES:-docker.io/library/ubuntu:22.04 docker.io/library/ubuntu:24.04 docker.io/library/ubuntu:26.04 docker.io/library/debian:13 registry.fedoraproject.org/fedora:43 registry.fedoraproject.org/fedora:44 registry.fedoraproject.org/fedora:45}"
FAILED=0

# Containers cannot load kernel modules: the host loads those the table needs beforehand.
modprobe -a nft_redir nft_reject_inet nft_reject_ipv4 nft_reject_ipv6 2>/dev/null

for image in "${IMAGES[@]}"; do
    name="$(basename "$image" | tr ':' '-')"
    tag="pclab-systemd-$name"
    if ! podman image exists "$tag"; then
        echo "=== building the image with systemd: $image"
        podman build -q "${NETWORK[@]}" --build-arg BASE="$image" -t "$tag" -f "$LAB/Containerfile" "$LAB" \
            > "$OUT/build-$name.log" 2>&1 \
            || { echo "image build failed:"; tail -5 "$OUT/build-$name.log"; FAILED=1; continue; }
    fi
    for flow in "${FLOWS[@]}"; do
        case "$flow" in
            archive)
                # Unpacked by an account that is not root, as a person would in Downloads.
                source='install -d -o nobody /tmp/cli && runuser -u nobody -- tar -xzf /release/ParentalControl-CLI-*.tar.gz -C /tmp/cli && echo /tmp/cli/ParentalControl-CLI-*' ;;
            package)
                case "$name" in
                    fedora*) source='echo /release/*.rpm' ;;
                    *) source='echo /release/*.deb' ;;
                esac ;;
            *) echo "unknown flow: $flow"; FAILED=1; continue ;;
        esac
        results="$OUT/$name-$flow"
        echo "=== system test in a container with systemd: $image, from the $flow"
        rm -rf "$results"
        mkdir -p "$results"
        container="$(podman run -d --systemd=always "${NETWORK[@]}" --cap-add NET_ADMIN --cap-add NET_RAW \
            -v "$LAB:/lab:ro" -v "$ASSETS:/release:ro" -v "$results:/out" "$tag")"
        podman exec "$container" systemctl is-system-running --wait > /dev/null 2>&1
        podman exec "$container" bash -c "target=\"\$($source)\" && bash /lab/system_test.sh \"\$target\" /out/system" \
            > "$results/run.log" 2>&1
        podman rm -f "$container" > /dev/null
        if [ -f "$results/system/results.txt" ]; then
            cat "$results/system/results.txt"
            grep -q ' FAIL ' "$results/system/results.txt" && FAILED=1
        else
            echo "no results; last lines of the run:"
            tail -5 "$results/run.log"
            FAILED=1
        fi
    done
done
exit "$FAILED"