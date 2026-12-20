#!/usr/bin/env bash
# Prepares the disk and the cloud-init seed of a desktop VM of the lab (M29), as root in the lab
# distribution of WSL: downloads the cloud image of the system once, checks its SHA-256 against the
# list of the release, gives it 40 GB, converts it to VHDX for Hyper-V and writes a cidata ISO with
# the user-data of the system, the name of the VM and the SSH key of the lab. New-LabVm.ps1 runs it.
# Usage: prepare_image.sh <ubuntu-26.04 | fedora-44> <VM name> <output folder> <SSH public key file>
set -euo pipefail
SYSTEM="$1"
NAME="$2"
OUT="$3"
KEY="$(tr -d '\r\n' < "$4")"
HERE="$(cd "$(dirname "$0")" && pwd)"
CACHE=/root/vm-images
mkdir -p "$CACHE" "$OUT"

case "$SYSTEM" in
    ubuntu-26.04)
        BASE=https://cloud-images.ubuntu.com/releases/26.04/release
        IMAGE=ubuntu-26.04-server-cloudimg-amd64.img
        SUMS=SHA256SUMS
        USER_DATA=user-data-ubuntu.yaml ;;
    fedora-44)
        BASE=https://download.fedoraproject.org/pub/fedora/linux/releases/44/Cloud/x86_64/images
        IMAGE=Fedora-Cloud-Base-Generic-44-1.7.x86_64.qcow2
        SUMS=Fedora-Cloud-44-1.7-x86_64-CHECKSUM
        USER_DATA=user-data-fedora.yaml ;;
    *)
        echo "unknown system: $SYSTEM" >&2
        exit 2 ;;
esac

# The image is downloaded again only when the list of the release gives another SHA-256.
cd "$CACHE"
curl -fsSL -o "$SUMS" "$BASE/$SUMS"
EXPECTED="$(grep -E "( \*| )$IMAGE\$|\($IMAGE\)" "$SUMS" | grep -oE '[0-9a-f]{64}' | head -1)"
if [ -z "$EXPECTED" ]; then
    echo "$IMAGE is not in $BASE/$SUMS" >&2
    exit 1
fi
if [ ! -f "$IMAGE" ] || [ "$(sha256sum "$IMAGE" | cut -d' ' -f1)" != "$EXPECTED" ]; then
    curl -fsSL -o "$IMAGE.part" "$BASE/$IMAGE"
    mv "$IMAGE.part" "$IMAGE"
fi
if [ "$(sha256sum "$IMAGE" | cut -d' ' -f1)" != "$EXPECTED" ]; then
    echo "$IMAGE does not match its SHA-256 $EXPECTED" >&2
    exit 1
fi

WORK="$CACHE/$NAME"
rm -rf "$WORK"
mkdir -p "$WORK"
cp "$IMAGE" "$WORK/disk.qcow2"
qemu-img resize -q "$WORK/disk.qcow2" 40G
qemu-img convert -q -f qcow2 -O vhdx -o subformat=dynamic "$WORK/disk.qcow2" "$WORK/$NAME.vhdx"
# Hyper-V refuses sparse disk files: the copy to Windows writes every block.
cp --sparse=never "$WORK/$NAME.vhdx" "$OUT/$NAME.vhdx"

sed -e "s|@SSH_KEY@|$KEY|" -e "s|@HOSTNAME@|$NAME|" "$HERE/$USER_DATA" | tr -d '\r' > "$WORK/user-data"
printf 'instance-id: %s-%s\nlocal-hostname: %s\n' "$NAME" "$(date +%s)" "$NAME" > "$WORK/meta-data"
genisoimage -quiet -output "$WORK/seed.iso" -volid cidata -joliet -rock "$WORK/user-data" "$WORK/meta-data"
cp "$WORK/seed.iso" "$OUT/$NAME-seed.iso"
rm -rf "$WORK"
echo "$OUT/$NAME.vhdx and $OUT/$NAME-seed.iso ready"
