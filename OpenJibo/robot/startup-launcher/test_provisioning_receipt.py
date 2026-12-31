"""Regression tests for the offline receipt review command."""

import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


VERIFIER = Path(__file__).with_name("verify-provisioning-receipt.py")
BACKUP = "a" * 64
BUNDLE = "b" * 64


class ProvisioningReceiptTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.receipt = Path(folder.name) / "rehearsal-receipt.json"
        self.inventory = Path(folder.name) / "ssm-baseline.json"
        self.result = {
            "schema": "openjibo.detached-provisioning-rehearsal.v1",
            "backupSha256": BACKUP,
            "bundleSha256": BUNDLE,
            "syntheticCredentials": True,
            "syntheticJetstream": True,
            "candidateInstalled": True,
            "baselineRestored": True,
            "sourceBackupHashVerified": True,
            "loopDisposition": "owned-loop-detached",
            "ssmInventorySha256": None,
        }

    @staticmethod
    def save(path, value):
        data = json.dumps(value).encode("utf-8")
        path.write_bytes(data)
        return hashlib.sha256(data).hexdigest()

    def run_verifier(self, pin, *, backup=BACKUP, bundle=BUNDLE, inventory=False):
        args = [sys.executable, "-B", str(VERIFIER), str(self.receipt),
                "--receipt-sha256", pin, "--backup-sha256", backup, "--bundle-sha256", bundle]
        if inventory:
            args += ["--inventory", str(self.inventory)]
        return subprocess.run(args, capture_output=True, text=True, timeout=10)

    def assert_refused(self, result):
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(result.stdout, "")
        self.assertIn("Receipt verification failed", result.stderr)

    def test_receipt_without_inventory_reports_its_review_scope(self):
        self.result["loopDisposition"] = "existing-loop-retained"
        pin = self.save(self.receipt, self.result)
        result = self.run_verifier(pin)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(json.loads(result.stdout), {
            "receiptVerified": True, "baselineRestored": True,
            "loopDisposition": "existing-loop-retained",
            "ssmInventoryVerified": False, "ssmInventoryComplete": False,
        })
        self.assert_refused(self.run_verifier(pin, inventory=True))

    def test_requires_independently_retained_receipt_backup_and_bundle_pins(self):
        pin = self.save(self.receipt, self.result)
        wrong = "f" * 64
        for outcome in (self.run_verifier(wrong), self.run_verifier(pin, backup=wrong),
                        self.run_verifier(pin, bundle=wrong)):
            self.assert_refused(outcome)
        self.receipt.write_bytes(self.receipt.read_bytes() + b"\n")
        self.assert_refused(self.run_verifier(pin))

    def test_refuses_ambiguous_or_incomplete_evidence_even_when_the_hash_matches(self):
        for changes in ({"baselineRestored": False}, {"candidateInstalled": 1},
                        {"loopDisposition": "unknown"}, {"unreviewedField": True}):
            with self.subTest(changes=changes):
                self.assert_refused(self.run_verifier(self.save(self.receipt, self.result | changes)))
        ambiguous = b'{"baselineRestored":false,' + json.dumps(self.result).encode("utf-8")[1:]
        self.receipt.write_bytes(ambiguous)
        self.assert_refused(self.run_verifier(hashlib.sha256(ambiguous).hexdigest()))

    def test_checks_optional_inventory_hash_source_backup_and_completeness(self):
        files = {name: {"sizeBytes": 10, "sha256": "c" * 64}
                 for name in ("packageManifest", "mainProcess", "skillsMainProcess")}
        inventory = {"source": "retained-services-partition", "backupSha256": BACKUP,
                     "ssmVersion": "3.8.3", "files": files}
        self.result["ssmInventorySha256"] = self.save(self.inventory, inventory)
        pin = self.save(self.receipt, self.result)
        result = self.run_verifier(pin, inventory=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue(json.loads(result.stdout)["ssmInventoryComplete"])

        files["skillsMainProcess"] = None
        inventory_pin = self.save(self.inventory, inventory)
        self.assert_refused(self.run_verifier(pin, inventory=True))
        self.result["ssmInventorySha256"] = inventory_pin
        result = self.run_verifier(self.save(self.receipt, self.result), inventory=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue(json.loads(result.stdout)["ssmInventoryVerified"])
        self.assertFalse(json.loads(result.stdout)["ssmInventoryComplete"])

        inventory["backupSha256"] = "f" * 64
        self.result["ssmInventorySha256"] = self.save(self.inventory, inventory)
        self.assert_refused(self.run_verifier(self.save(self.receipt, self.result), inventory=True))

        inventory["backupSha256"] = BACKUP
        files["mainProcess"]["sizeBytes"] = True
        self.result["ssmInventorySha256"] = self.save(self.inventory, inventory)
        self.assert_refused(self.run_verifier(self.save(self.receipt, self.result), inventory=True))


if __name__ == "__main__":
    unittest.main()
