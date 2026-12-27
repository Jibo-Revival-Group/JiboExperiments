#!/usr/bin/env python3
"""Check the attended Startup receipt against independently recorded trial IDs."""

import argparse
import json
import re
from pathlib import Path


BOOT_ID = re.compile(r"[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}")
LAUNCH_ID = re.compile(r"[0-9a-f]{32}")


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def unique_object(pairs):
    obj = {}
    for key, value in pairs:
        require(key not in obj, "Receipt contains a duplicate JSON field")
        obj[key] = value
    return obj


def verify(lines, sequence, boot_id, launch_id):
    require(type(sequence) is int and sequence > 0, "Invalid signed sequence")
    require(type(boot_id) is str and BOOT_ID.fullmatch(boot_id), "Invalid pre-crash boot ID")
    require(type(launch_id) is str and LAUNCH_ID.fullmatch(launch_id), "Invalid pre-crash launch ID")
    records = [json.loads(line, object_pairs_hook=unique_object) for line in lines if line.strip()]
    require(all(isinstance(record, dict) and "error" not in record for record in records),
            "Operator returned an error or an invalid record")
    require(len(records) == 4, "Expected one complete attended run")
    watch, confirmed, restored, final = records
    require(watch.get("watchScreen") is True, "Missing observation window")
    observation_ms = watch.get("observationMs")
    require(type(observation_ms) is int and 1 <= observation_ms <= 30000,
            "Invalid observation window duration")
    require(confirmed.get("trial") == "confirmed" and confirmed.get("candidateConfirmed") is True,
            "Candidate was not confirmed before the crash")
    require(restored.get("rollback") == "baseline-restored" and restored.get("baselineRestored") is True,
            "Rollback did not restore the baseline")

    result = final.get("result")
    require(isinstance(result, dict) and result.get("state") == "baseline-restored",
            "Final state is not baseline-restored")
    journal = result.get("journal")
    require(isinstance(journal, dict) and journal.get("phase") == "baseline" and
            type(journal.get("sequenceFloor")) is int and journal["sequenceFloor"] == sequence,
            "Baseline journal did not retain the trial sequence")
    evidence = result.get("rollbackEvidence")
    require(isinstance(evidence, dict), "Fresh rollback evidence is missing")
    require(type(evidence.get("sequence")) is int and evidence["sequence"] == sequence and
            evidence.get("launchId") == launch_id and evidence.get("launchBootId") == boot_id and
            evidence.get("recoveryBootId") == boot_id,
            "Rollback evidence does not match the observed same-boot launch")
    require(evidence.get("rendererExitVerified") is True and
            evidence.get("waitingScreenRecheckedAfterExitProof") is True,
            "Missing renderer-exit or waiting-screen proof")
    require(evidence.get("rendererExitVerifiedBeforeCleanupTerminate") is True,
            "The supervisor did not prove the renderer had already exited before its cleanup request")
    return {"sameBootRollbackVerified": True, "sequence": sequence,
            "rendererExitVerified": True, "rendererExitVerifiedBeforeCleanupTerminate": True,
            "waitingScreenRecheckedAfterExitProof": True}


def read_receipt(path, limit, description):
    with path.open(encoding="utf-8") as stream:
        text = stream.read(limit + 1)
    require(len(text) <= limit, f"{description} exceeds the response limit")
    return text


def read_pre_crash(path, sequence):
    record = json.loads(read_receipt(path, 1024, "Pre-crash receipt"), object_pairs_hook=unique_object)
    require(type(record) is dict and set(record) == {"result"}, "Expected a pre-crash launch-proof response")
    launch = record["result"]
    require(type(launch) is dict and set(launch) == {"sequence", "bootId", "launchId"},
            "Expected a pre-crash launch-proof response")
    require(type(launch["sequence"]) is int and launch["sequence"] == sequence,
            "Pre-crash sequence does not match the signed offer")
    return launch["bootId"], launch["launchId"]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("receipt", type=Path)
    parser.add_argument("--sequence", type=int, required=True)
    parser.add_argument("--pre-crash-receipt", type=Path)
    parser.add_argument("--boot-id")
    parser.add_argument("--launch-id")
    args = parser.parse_args()
    if args.pre_crash_receipt:
        if args.boot_id is not None or args.launch_id is not None:
            parser.error("Supply the pre-crash receipt or both manual identifiers.")
    elif args.boot_id is None or args.launch_id is None:
        parser.error("Supply the pre-crash receipt or both manual identifiers.")
    try:
        if args.pre_crash_receipt:
            boot_id, launch_id = read_pre_crash(args.pre_crash_receipt, args.sequence)
        else:
            boot_id, launch_id = args.boot_id, args.launch_id
        text = read_receipt(args.receipt, 8192, "Attended receipt")
        result = verify(text.splitlines(), args.sequence, boot_id, launch_id)
    except (json.JSONDecodeError, UnicodeError, RecursionError):
        parser.exit(1, "Receipt refused. Invalid receipt JSON.\n")
    except OSError:
        parser.exit(1, "Receipt refused. Unable to read the private receipt.\n")
    except ValueError as error:
        parser.exit(1, f"Receipt refused. {error}.\n")
    print(json.dumps(result))


if __name__ == "__main__":
    main()
