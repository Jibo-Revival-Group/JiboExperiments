#!/usr/bin/env bash
# Entry point for the downloadable Ubuntu kit.
set -euo pipefail
umask 077

if [[ $# != 2 || ! $2 =~ ^[0-9a-f]{64}$ ]]; then
  echo "Usage: bash $0 IMAGE VERIFIED_IMAGE_SHA256" >&2
  exit 2
fi

kit=$(dirname -- "$(realpath -e -- "$0")")
bundle="$kit/openjibo-provisioning-offline-v3.zip"
(cd "$kit" && sha256sum --strict -c SHA256SUMS)
exec bash "$kit/rehearse-study-backup.sh" --inspect-ssm "$1" "$2" "$bundle" \
  e8cc6b0d20e55d78f43cc8197610230028f2678d462a38eab4b5d025cb2de76b
