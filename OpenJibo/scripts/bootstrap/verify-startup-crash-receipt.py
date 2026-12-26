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


def verify(lines, sequence, boot_id, launch_id):
    require(type(sequence) is int and sequence > 0, "Invalid signed sequence")
    require(BOOT_ID.fullmatch(boot_id), "Invalid pre-crash boot ID")
    require(LAUNCH_ID.fullmatch(launch_id), "Invalid pre-crash launch ID")
    records = [json.loads(line) for line in lines if line.strip()]
    require(all(isinstance(record, dict) and "error" not in record for record in records),
            "Operator returned an error or an invalid record")
    require(len(records) == 4, "Expected one complete attended run")
    watch, confirmed, restored, final = records
    require(watch.get("watchScreen") is True, "Missing observation window")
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
    return {"sameBootRollbackVerified": True, "sequence": sequence,
            "rendererExitVerified": True, "waitingScreenRecheckedAfterExitProof": True}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("receipt", type=Path)
    parser.add_argument("--sequence", type=int, required=True)
    parser.add_argument("--boot-id", required=True)
    parser.add_argument("--launch-id", required=True)
    args = parser.parse_args()
    try:
        with args.receipt.open(encoding="utf-8") as receipt:
            text = receipt.read(8193)
        require(len(text) <= 8192, "Attended receipt exceeds the response limit")
        result = verify(text.splitlines(), args.sequence, args.boot_id, args.launch_id)
    except (json.JSONDecodeError, UnicodeError):
        parser.exit(1, "Receipt refused. Invalid JSONL.\n")
    except OSError:
        parser.exit(1, "Receipt refused. Unable to read the private receipt.\n")
    except ValueError as error:
        parser.exit(1, f"Receipt refused. {error}.\n")
    print(json.dumps(result))


if __name__ == "__main__":
    main()
