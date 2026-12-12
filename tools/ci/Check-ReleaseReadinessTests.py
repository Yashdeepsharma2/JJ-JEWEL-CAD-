#!/usr/bin/env python3
"""Synthetic acceptance-policy tests; no fixture represents a qualified release."""
import importlib.util
from pathlib import Path
import unittest

spec = importlib.util.spec_from_file_location("readiness", Path(__file__).with_name("Check-ReleaseReadiness.py"))
policy = importlib.util.module_from_spec(spec)
spec.loader.exec_module(policy)


def tracker(status):
    return "\n".join(f"## Phase {p:03} — Synthetic\n" + "\n".join(f"| {p:03}.{t:02} | {status} | fixture |" for t in range(1, 11)) for p in range(1, 101))


class ReleasePolicyTests(unittest.TestCase):
    def receipt(self):
        return {"schema": 1, "sourceSha": "a" * 40, "unresolvedHighCritical": 0, "gates": {g: {"status": "passed", "evidence": "https://example.invalid/synthetic-not-evidence", "reviewer": "synthetic"} for g in policy.GATES}}

    def test_partial_cannot_release(self):
        result = policy.review(tracker("IN PROGRESS"), self.receipt(), "a" * 40)
        self.assertFalse(result["productionReady"])
        self.assertEqual(result["pendingTaskCount"], 1000)

    def test_receipt_required_even_when_tracker_claims_complete(self):
        self.assertFalse(policy.review(tracker("COMPLETE"), None, "a" * 40)["productionReady"])

    def test_synthetic_attestation_contract(self):
        self.assertTrue(policy.review(tracker("COMPLETE"), self.receipt(), "a" * 40)["productionReady"])
        for mutation in (lambda r: r.update(sourceSha="b" * 40), lambda r: r.update(unresolvedHighCritical=1), lambda r: r["gates"].pop("native_same_exe"), lambda r: r["gates"]["signed_packages"].update(status="pending"), lambda r: r["gates"]["security_review"].update(evidence=""), lambda r: r["gates"]["security_review"].update(reviewer="")):
            receipt = self.receipt(); mutation(receipt)
            self.assertFalse(policy.review(tracker("COMPLETE"), receipt, "a" * 40)["productionReady"])

    def test_malformed_tracker_refuses(self):
        text = tracker("COMPLETE")
        for invalid in (text.replace("| 001.01", "| 002.01"), text.replace("## Phase 100", "## Phase 099"), text.replace("| 100.10 | COMPLETE | fixture |", ""), text.replace("| 001.01 | COMPLETE | fixture |", "", 1) + "\n| 001.01 | COMPLETE | fixture |"):
            with self.assertRaises(ValueError): policy.review(invalid, None, "a" * 40)


if __name__ == "__main__":
    unittest.main()
