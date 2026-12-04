#!/bin/sh
set -eu
umask 077

if [ "$#" -ne 1 ] || [ "$(uname -s)" != Linux ]; then
    printf '%s\n' 'Usage on Linux: sh qualify-stock-startup-ota.sh DETACHED_STOCK_ROOTFS' >&2
    exit 2
fi

for tool in node python3 qemu-arm readelf timeout; do
    command -v "$tool" >/dev/null || { printf 'Required local tool missing: %s\n' "$tool" >&2; exit 2; }
done
if [ "$(node -p 'process.versions.node.split(".")[0]')" != 22 ]; then
    printf '%s\n' 'Use host Node 22 to generate the detached fixture.' >&2
    exit 2
fi

root=$(realpath -e -- "$1")
case "$root" in
    /|/proc|/proc/*|/sys|/sys/*|/dev|/dev/*) exit 2 ;;
esac
loader=$(realpath -e -- "$root/lib/ld-linux-armhf.so.3")
stock_node=$(realpath -e -- "$root/usr/bin/node")
for binary in "$loader" "$stock_node"; do
    case "$binary" in
        "$root"/*) ;;
        *) printf '%s\n' 'Stock executable resolves outside the detached root.' >&2; exit 2 ;;
    esac
    header=$(LC_ALL=C readelf -h -- "$binary")
    printf '%s\n' "$header" | grep -q 'Class: *ELF32'
    printf '%s\n' "$header" | grep -q 'Machine: *ARM'
    printf '%s\n' "$header" | grep -q 'Flags: .*hard-float ABI'
done

project=$(CDPATH='' cd -- "$(dirname -- "$0")/../.." && pwd -P)
tests="$project/tests/Jibo.Cloud.JavaScript.Tests"
scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
mkdir -m 700 "$scratch/state"

node "$tests/stock-startup-ota.test.mjs" --fixture-only > "$scratch/fixture.json"
timeout 45s qemu-arm -cpu cortex-a15 -L "$root" "$loader" \
    --inhibit-cache --library-path "$root/lib:$root/usr/lib" "$stock_node" \
    "$tests/stock-startup-ota-runtime-probe.js" stock-armv7 "$scratch/fixture.json" "$scratch/state"
