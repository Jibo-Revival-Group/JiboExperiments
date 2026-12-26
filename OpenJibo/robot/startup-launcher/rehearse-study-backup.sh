#!/usr/bin/env bash
# Ubuntu lab only. Reads an image file through a read-only loop, never mounts it.
set -euo pipefail
umask 077

inspect_ssm=false
if [[ ${1:-} == --inspect-ssm ]]; then
  inspect_ssm=true
  shift
fi
if [[ $# != 4 || ! $2 =~ ^[0-9a-f]{64}$ || ! $4 =~ ^[0-9a-f]{64}$ ]]; then
  echo "Usage: bash $0 [--inspect-ssm] IMAGE IMAGE_SHA256 PROVISIONING_ZIP ZIP_SHA256" >&2
  exit 2
fi
image=$(realpath -e -- "$1")
expected_image_sha=$2
bundle=$(realpath -e -- "$3")
bundle_sha=$4
[[ -f $image && -f $bundle ]]
printf '%s  %s\n' "$expected_image_sha" "$image" "$bundle_sha" "$bundle" | sha256sum --strict -c -

work=$(mktemp -d /tmp/openjibo-study-rehearsal.XXXXXX)
echo "Private rehearsal directory is $work"
printf '{"backupSha256":"%s","bundleSha256":"%s","syntheticCredentials":true}\n' \
  "$expected_image_sha" "$bundle_sha" > "$work/inputs.json"
mkdir "$work/tool"
python3 -m zipfile -e "$bundle" "$work/tool"
(
  cd "$work/tool"
  python3 -B -m unittest -q
)
sudo -v

loop=
created_loop=false
prepared=false
run_trial() {
  sudo -n python3 -B "$work/tool/offline_provisioning.py" "$1" \
    --root "$work/copy" --state "$work/journal" "${@:2}"
}

associated_loops() {
  sudo -n losetup --associated "$image" --list --noheadings --raw --output NAME
}

verify_loop_cleanup() {
  local attached
  [[ $loop =~ ^/dev/loop[0-9]+$ ]] || return 1
  attached=$(associated_loops) || return 1
  [[ $attached == "$loop" ]] || return 1

  if [[ $created_loop == false ]]; then
    printf '%s\n' existing-loop-retained
    return
  fi

  sudo -n losetup --detach "$loop" || return 1
  # A successful detach can leave a busy loop marked for autoclear.
  sudo -n udevadm settle --timeout=10 || return 1
  attached=$(associated_loops) || return 1
  [[ -z $attached ]] || return 1
  printf '%s\n' owned-loop-detached
}

cleanup() {
  local code=$?
  trap - EXIT
  if [[ $prepared == true ]] || sudo -n test -f "$work/journal/journal.json"; then
    if ! run_trial rollback | tee "$work/rollback.json" ||
       ! run_trial status | tee "$work/final-status.json" ||
       ! python3 - "$work/final-status.json" <<'PY'
import json, sys
with open(sys.argv[1], encoding="utf-8") as receipt:
    result = json.load(receipt)
verified = (result["baselineRestored"] is True and result["rollbackStarted"] is True
            and result["unexpectedChanges"] is False and result["pendingStagedFiles"] == 0)
raise SystemExit(0 if verified else 1)
PY
    then
      echo "Rollback could not be verified. Keep this directory and journal private." >&2
      code=1
    fi
  fi
  local loop_disposition=
  if [[ -n $loop ]] && ! loop_disposition=$(verify_loop_cleanup); then
    echo "Could not verify loop cleanup. Inspect the image association before retrying." >&2
    code=1
  fi
  local final_hash source_verified=false
  echo "Rechecking the source backup SHA-256 after cleanup." >&2
  if final_hash=$(sha256sum < "$image") && [[ ${final_hash%% *} == "$expected_image_sha" ]]; then
    source_verified=true
  else
    echo "The source backup could not be verified after the rehearsal." >&2
    code=1
  fi
  if ! printf '{"sourceBackupHashVerified":%s}\n' "$source_verified" | tee "$work/source-backup-status.json"; then
    code=1
  fi
  if [[ $code == 0 ]] && ! python3 -B - "$work" "$expected_image_sha" "$bundle_sha" "$loop_disposition" "$inspect_ssm" <<'PY'
import hashlib
import json
from pathlib import Path
import sys

directory, backup_sha, bundle_sha, loop_disposition, inspect_ssm = sys.argv[1:]
work = Path(directory)
if loop_disposition not in ("owned-loop-detached", "existing-loop-retained"):
    raise SystemExit("No verified loop disposition.")


def read(name):
    return json.loads((work / name).read_bytes())


prepare = read("prepare.json")
apply = read("apply.json")
final = read("final-status.json")
if not (prepare["prepared"] is True and prepare["syntheticJetstream"] is True
        and apply["candidateInstalled"] is True and final["baselineRestored"] is True
        and final["rollbackStarted"] is True and final["unexpectedChanges"] is False
        and type(final["pendingStagedFiles"]) is int and final["pendingStagedFiles"] == 0
        and read("source-backup-status.json")["sourceBackupHashVerified"] is True):
    raise SystemExit("Incomplete detached rehearsal evidence.")

ssm_sha = None
if inspect_ssm == "true":
    inventory = (work / "ssm-baseline.json").read_bytes()
    if json.loads(inventory)["backupSha256"] != backup_sha:
        raise SystemExit("SSM inventory belongs to a different backup.")
    ssm_sha = hashlib.sha256(inventory).hexdigest()

receipt = {
    "schema": "openjibo.detached-provisioning-rehearsal.v1",
    "backupSha256": backup_sha,
    "bundleSha256": bundle_sha,
    "syntheticCredentials": True,
    "syntheticJetstream": True,
    "candidateInstalled": True,
    "baselineRestored": True,
    "sourceBackupHashVerified": True,
    "loopDisposition": loop_disposition,
    "ssmInventorySha256": ssm_sha,
}
payload = (json.dumps(receipt, sort_keys=True, indent=2) + "\n").encode("utf-8")
with (work / "rehearsal-receipt.json").open("xb") as output:
    output.write(payload)
print("Rehearsal receipt SHA-256 " + hashlib.sha256(payload).hexdigest())
PY
  then
    code=1
  fi
  exit "$code"
}
trap cleanup EXIT

attached=$(associated_loops)
if [[ -z $attached ]]; then
  loop=$(sudo -n losetup --find --show --read-only --partscan "$image")
  created_loop=true
  sudo -n udevadm settle --timeout=10
else
  [[ $attached != *$'\n'* ]]
  loop=$attached
fi
[[ $loop =~ ^/dev/loop[0-9]+$ ]]
loop_geometry=$(sudo -n losetup --list --noheadings --raw --output RO,OFFSET,SIZELIMIT,LOG-SEC "$loop")
[[ $loop_geometry == '1 0 0 512' && $(associated_loops) == "$loop" ]]
services="${loop}p4"
var="${loop}p5"
[[ $(lsblk -dnro PARTLABEL "$services") == services && $(lsblk -dnro RO "$services") == 1 ]]
[[ $(lsblk -dnro PARTLABEL "$var") == var && $(lsblk -dnro RO "$var") == 1 ]]

if [[ $inspect_ssm == true ]]; then
  python3 -B - "$services" "$work/ssm-baseline.json" "$expected_image_sha" <<'PY'
import hashlib
import json
import re
import subprocess
import sys

device, output, image_sha = sys.argv[1:]
paths = {
    "packageManifest": ("/bin/jibo-ssm/package.json", 65536),
    "mainProcess": ("/bin/jibo-ssm/lib/main-process.js", 1048576),
    "skillsMainProcess": ("/bin/jibo-ssm/lib/skills-main-process.js", 1048576),
}


def debugfs(command):
    return subprocess.run(["sudo", "-n", "debugfs", "-R", command, device],
                          check=True, timeout=10, stdout=subprocess.PIPE,
                          stderr=subprocess.DEVNULL).stdout


files = {}
version = None
for name, (path, limit) in paths.items():
    stat = debugfs("stat " + path)
    file_type = re.search(rb"\bType:\s+regular\b", stat)
    size = re.search(rb"\bSize:\s+(\d+)\b", stat)
    if not file_type or not size or not 0 < int(size[1]) <= limit:
        files[name] = None
        continue
    data = debugfs("cat " + path)
    if len(data) != int(size[1]):
        raise SystemExit("Could not read the retained SSM file exactly.")
    files[name] = {"sizeBytes": len(data), "sha256": hashlib.sha256(data).hexdigest()}
    if name == "packageManifest":
        try:
            document = json.loads(data)
        except (ValueError, UnicodeError):
            continue
        candidate = document.get("version") if isinstance(document, dict) else None
        if isinstance(candidate, str) and re.fullmatch(r"[0-9]{1,4}(?:\.[0-9]{1,4}){2}", candidate):
            version = candidate

with open(output, "x", encoding="utf-8") as receipt:
    json.dump({"source": "retained-services-partition", "backupSha256": image_sha,
               "ssmVersion": version, "files": files}, receipt, indent=2)
    receipt.write("\n")
PY
  echo "SSM inventory saved in the private rehearsal directory."
fi

service_entries=$(sudo -n debugfs -R 'ls -p /etc' "$services")
var_entries=$(sudo -n debugfs -R 'ls -p /jibo' "$var")
[[ $service_entries =~ /10[0-7]{4}/[0-9]+/[0-9]+/jibo-server-service\.json/[0-9]+/ ]]
[[ $var_entries =~ /10[0-7]{4}/[0-9]+/[0-9]+/mode\.json/[0-9]+/ ]]
if [[ $service_entries == */jibo-jetstream-service.json/* || $var_entries == */credentials.json/* ]]; then
  echo "The image contains a standard Jetstream or credentials file. Use the matching offline profile." >&2
  exit 1
fi
sudo -n install -d -m 700 "$work/copy" "$work/copy/usr/local/etc" "$work/copy/var/jibo" "$work/journal"
sudo -n debugfs -R "dump -p /etc/jibo-server-service.json $work/copy/usr/local/etc/jibo-server-service.json" "$services"
sudo -n debugfs -R "dump -p /jibo/mode.json $work/copy/var/jibo/mode.json" "$var"
sudo -n test -s "$work/copy/usr/local/etc/jibo-server-service.json"
sudo -n test -s "$work/copy/var/jibo/mode.json"

sudo -n sh -c 'umask 077; set -C; cat > "$1"' sh "$work/issued.json" <<'JSON'
{
  "allowMissingJetstreamForOfflineRehearsal": true,
  "credentials": {
    "accessKeyId": "synthetic-study-key",
    "secretAccessKey": "synthetic-study-secret-offline-only",
    "region": "lab"
  },
  "apiHost": "api.study.home.arpa",
  "apiPort": 443,
  "hubHost": "hub.study.home.arpa",
  "hubPort": 443,
  "socketSuffix": "-socket.study.home.arpa",
  "mode": "normal"
}
JSON
run_trial prepare --input "$work/issued.json" | tee "$work/prepare.json"
prepared=true
run_trial apply | tee "$work/apply.json"
