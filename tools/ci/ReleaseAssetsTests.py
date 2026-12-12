#!/usr/bin/env python3
"""Synthetic bytes, not executable/installed product or trusted release evidence."""
from pathlib import Path
import tempfile
import unittest
import json
import ReleaseAssets as policy

SOURCE = "a" * 40


class ReleaseAssetsTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.folder = Path(self.temporary.name)
        for name in policy.PAYLOADS:
            (self.folder / name).write_bytes(b"synthetic-not-an-installer")
        (self.folder / "release-readiness.json").write_text(json.dumps({"sourceSha": SOURCE, "sourceModified": False, "productionReady": False, "taskCount": 1000}), encoding="utf-8")
        policy.create(self.folder, SOURCE, "0.1.0")

    def tearDown(self):
        self.temporary.cleanup()

    def test_good_development_contract(self):
        self.assertEqual(policy.verify(self.folder, SOURCE, "v0.1.0-dev.123.1")["version"], "0.1.0")
        with self.assertRaises(ValueError): policy.create(self.folder, SOURCE, "0.1.0")

    def test_version_source_and_stable_tag_refuse(self):
        for source, tag in (("b" * 40, "v0.1.0-dev.1"), (SOURCE, "v9.0.0-dev.1"), (SOURCE, "v0.1.0"), (SOURCE, "v0.1.0-dev.1."), (SOURCE, "v0.1.0-dev.bad")):
            with self.assertRaises(ValueError): policy.verify(self.folder, source, tag)

    def test_tamper_and_unexpected_assets_refuse(self):
        target = self.folder / "JJ-JEWEL-CAD-Setup.exe"
        target.write_bytes(b"altered")
        with self.assertRaises(ValueError): policy.verify(self.folder, SOURCE)
        target.write_bytes(b"synthetic-not-an-installer")
        extra = self.folder / "private-note.txt"; extra.write_text("must-not-upload")
        with self.assertRaises(ValueError): policy.verify(self.folder, SOURCE)
        extra.unlink()
        (self.folder / policy.SUMS).write_text("0" * 64 + "  ../unrelated-file\n")
        with self.assertRaises(ValueError): policy.verify(self.folder, SOURCE)

    def test_duplicate_metadata_and_link_refuse(self):
        manifest = self.folder / policy.MANIFEST
        manifest.write_text('{"schema":1,"schema":1}')
        with self.assertRaises(ValueError): policy.verify(self.folder, SOURCE)
        target = self.folder / "JJ-JEWEL-CAD-Setup.exe"; target.unlink()
        # Creating Windows symlinks may require privileges. Directory substitution is always invalid.
        target.mkdir()
        with self.assertRaises(ValueError): policy.verify(self.folder, SOURCE)

    def test_dirty_readiness_refuses_even_if_rehashed(self):
        for name in (policy.MANIFEST, policy.SUMS): (self.folder / name).unlink()
        (self.folder / "release-readiness.json").write_text(json.dumps({"sourceSha": SOURCE, "sourceModified": True, "productionReady": False, "taskCount": 1000}))
        with self.assertRaises(ValueError): policy.create(self.folder, SOURCE, "0.1.0")


if __name__ == "__main__":
    unittest.main()
