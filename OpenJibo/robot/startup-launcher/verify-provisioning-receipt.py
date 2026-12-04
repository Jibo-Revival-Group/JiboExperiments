#!/usr/bin/env python3
"""Verify a transferred detached provisioning receipt against retained pins."""

import argparse
import hashlib
import json
from pathlib import Path
import re


RECEIPT_FIELDS = {
    "schema", "backupSha256", "bundleSha256", "syntheticCredentials", "syntheticJetstream",
    "candidateInstalled", "baselineRestored", "sourceBackupHashVerified", "loopDisposition",
    "ssmInventorySha256",
}
PASS_FIELDS = {
    "syntheticCredentials", "syntheticJetstream", "candidateInstalled",
    "baselineRestored", "sourceBackupHashVerified",
}
INVENTORY_LIMITS = {"packageManifest": 65536, "mainProcess": 1048576, "skillsMainProcess": 1048576}


def is_digest(value):
    return isinstance(value, str) and re.fullmatch(r"[0-9a-f]{64}", value) is not None


def unique_object(pairs):
    result = dict(pairs)
    if len(result) != len(pairs):
        raise ValueError("Duplicate evidence field.")
    return result


def read_pinned_json(path, digest, label):
    if not path.is_file():
        raise ValueError(f"{label} must be a regular file.")
    with path.open("rb") as source:
        data = source.read(8193)
    if len(data) > 8192 or hashlib.sha256(data).hexdigest() != digest:
        raise ValueError(f"{label} size or SHA-256 did not match.")
    value = json.loads(data.decode("utf-8"), object_pairs_hook=unique_object)
    if not isinstance(value, dict):
        raise ValueError(f"{label} must be a JSON object.")
    return value


def validate_inventory(path, digest, backup_sha):
    inventory = read_pinned_json(path, digest, "SSM inventory")
    if (set(inventory) != {"source", "backupSha256", "ssmVersion", "files"}
            or inventory["source"] != "retained-services-partition"
            or inventory["backupSha256"] != backup_sha):
        raise ValueError("SSM inventory did not match the backup and schema.")
    version, files = inventory["ssmVersion"], inventory["files"]
    if (version is not None and
            (not isinstance(version, str) or not re.fullmatch(r"[0-9]{1,4}(?:\.[0-9]{1,4}){2}", version))):
        raise ValueError("Invalid SSM inventory version.")
    if not isinstance(files, dict) or set(files) != set(INVENTORY_LIMITS):
        raise ValueError("Invalid SSM inventory file set.")
    for name, limit in INVENTORY_LIMITS.items():
        entry = files[name]
        if entry is not None and (
            not isinstance(entry, dict) or set(entry) != {"sizeBytes", "sha256"}
            or type(entry["sizeBytes"]) is not int or not 0 < entry["sizeBytes"] <= limit
            or not is_digest(entry["sha256"])
        ):
            raise ValueError("Invalid SSM inventory file entry.")
    if version is not None and files["packageManifest"] is None:
        raise ValueError("SSM inventory version has no package manifest.")
    return version is not None and all(entry is not None for entry in files.values())


def verify(receipt_path, receipt_sha, backup_sha, bundle_sha, inventory_path=None):
    if not all(is_digest(digest) for digest in (receipt_sha, backup_sha, bundle_sha)):
        raise ValueError("Expected three lowercase SHA-256 pins.")
    receipt = read_pinned_json(receipt_path, receipt_sha, "Rehearsal receipt")
    if (set(receipt) != RECEIPT_FIELDS
            or receipt["schema"] != "openjibo.detached-provisioning-rehearsal.v1"
            or receipt["backupSha256"] != backup_sha or receipt["bundleSha256"] != bundle_sha):
        raise ValueError("Rehearsal receipt did not match the schema, backup, and kit.")
    if (any(receipt[field] is not True for field in PASS_FIELDS)
            or receipt["loopDisposition"] not in ("owned-loop-detached", "existing-loop-retained")):
        raise ValueError("Receipt did not record a completed detached rehearsal.")
    inventory_sha = receipt["ssmInventorySha256"]
    if inventory_sha is not None and not is_digest(inventory_sha):
        raise ValueError("Invalid SSM inventory pin.")
    if inventory_path is not None and inventory_sha is None:
        raise ValueError("Rehearsal receipt has no SSM inventory pin.")
    complete = validate_inventory(inventory_path, inventory_sha, backup_sha) if inventory_path is not None else False
    return {
        "receiptVerified": True,
        "baselineRestored": True,
        "loopDisposition": receipt["loopDisposition"],
        "ssmInventoryVerified": inventory_path is not None,
        "ssmInventoryComplete": complete,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("receipt", type=Path)
    parser.add_argument("--receipt-sha256", required=True)
    parser.add_argument("--backup-sha256", required=True)
    parser.add_argument("--bundle-sha256", required=True)
    parser.add_argument("--inventory", type=Path)
    args = parser.parse_args()
    try:
        result = verify(args.receipt, args.receipt_sha256, args.backup_sha256,
                        args.bundle_sha256, args.inventory)
    except (OSError, ValueError, RecursionError):
        parser.exit(1, "Receipt verification failed. Check the retained pins and private evidence files.\n")
    print(json.dumps(result, sort_keys=True))


if __name__ == "__main__":
    main()
