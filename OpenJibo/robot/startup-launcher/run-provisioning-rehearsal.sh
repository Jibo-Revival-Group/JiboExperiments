#!/usr/bin/env bash
# Entry point for the downloadable Ubuntu kit.
set -euo pipefail
umask 077

usage() {
  printf 'Usage: bash %s IMAGE VERIFIED_IMAGE_SHA256\n' "$0" >&2
  printf '   or: bash %s {--verify-receipt|--verify-v3-receipt} RECEIPT RECEIPT_SHA256 BACKUP_SHA256 [SSM_INVENTORY]\n' "$0" >&2
  exit 2
}

kit=$(dirname -- "$(realpath -e -- "$0")")
bundle="$kit/openjibo-provisioning-offline-v4.zip"
bundle_sha=b38bc289193bc4aae5f8bde5725f266064d40643b4b28e19cbd8d101bdc80082

if [[ ${1:-} == --verify-receipt || ${1:-} == --verify-v3-receipt ]]; then
  [[ $# == 4 || $# == 5 ]] || usage
  [[ $3 =~ ^[0-9a-f]{64}$ && $4 =~ ^[0-9a-f]{64}$ ]] || usage
  (cd "$kit" && sha256sum --strict -c SHA256SUMS) >&2
  if [[ $1 == --verify-v3-receipt ]]; then
    bundle_sha=e8cc6b0d20e55d78f43cc8197610230028f2678d462a38eab4b5d025cb2de76b
  fi
  args=("$2" --receipt-sha256 "$3" --backup-sha256 "$4" --bundle-sha256 "$bundle_sha")
  if [[ $# == 5 ]]; then args+=(--inventory "$5"); fi
  exec python3 -I -B "$kit/verify-provisioning-receipt.py" "${args[@]}"
fi

[[ $# == 2 && $2 =~ ^[0-9a-f]{64}$ ]] || usage
(cd "$kit" && sha256sum --strict -c SHA256SUMS)
exec bash "$kit/rehearse-study-backup.sh" --inspect-ssm "$1" "$2" "$bundle" "$bundle_sha"
