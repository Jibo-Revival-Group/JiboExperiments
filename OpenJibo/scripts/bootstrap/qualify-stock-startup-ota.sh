#!/bin/sh
set -eu
umask 077

if { [ "$#" -ne 1 ] && [ "$#" -ne 2 ]; } || [ "$(uname -s)" != Linux ]; then
    printf '%s\n' 'Usage on Linux: sh qualify-stock-startup-ota.sh DETACHED_STOCK_ROOTFS [SYNTHETIC_FIXTURE_JSON]' >&2
    exit 2
fi

for tool in qemu-arm readelf timeout; do
    command -v "$tool" >/dev/null || { printf 'Required local tool missing: %s\n' "$tool" >&2; exit 2; }
done
fixture=
if [ "$#" -eq 2 ]; then
    fixture=$(realpath -e -- "$2")
    if [ ! -f "$fixture" ] || [ "$(wc -c < "$fixture")" -gt 4194304 ]; then
        printf '%s\n' 'Expected the detached synthetic fixture JSON.' >&2
        exit 2
    fi
else
    for tool in node python3; do
        command -v "$tool" >/dev/null || { printf 'Required local tool missing: %s\n' "$tool" >&2; exit 2; }
    done
    if [ "$(node -p 'process.versions.node.split(".")[0]')" != 22 ]; then
        printf '%s\n' 'Use host Node 22 to generate the detached fixture.' >&2
        exit 2
    fi
fi

root=$(realpath -e -- "$1")
case "$root" in
    /|/proc|/proc/*|/sys|/sys/*|/dev|/dev/*) exit 2 ;;
esac
loader=$(realpath -e -- "$root/lib/ld-linux-armhf.so.3")
electron=$(realpath -e -- "$root/usr/local/electron/electron")
for binary in "$loader" "$electron"; do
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

if [ -z "$fixture" ]; then
    fixture="$scratch/fixture.json"
    node "$tests/stock-startup-ota.test.mjs" --fixture-only > "$fixture"
fi
timeout 45s qemu-arm -B 0x10000000 -cpu cortex-a15 -L "$root" \
    -E ELECTRON_RUN_AS_NODE=1 \
    -E LD_LIBRARY_PATH="$root/usr/local/electron:$root/lib:$root/usr/lib:$root/usr/local/lib" "$electron" \
    "$tests/stock-startup-ota-runtime-probe.js" stock-armv7 "$fixture" "$scratch/state"
