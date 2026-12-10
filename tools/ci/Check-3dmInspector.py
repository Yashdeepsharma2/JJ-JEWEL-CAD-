"""Executable regression checks using real rhino3dm-generated synthetic files only."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

import rhino3dm as r

INSPECTOR = Path(__file__).resolve().parents[1] / "inspect_3dm.py"


class InspectorChecks(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory(prefix="jj-3dm-inspector-")
        self.addCleanup(self.directory.cleanup)
        self.path = Path(self.directory.name) / "synthetic.3dm"

    def invoke(self, path=None):
        return subprocess.run([sys.executable, str(INSPECTOR), str(path or self.path)],
                              capture_output=True, text=True, timeout=30, check=False)

    def model(self, points=1):
        model = r.File3dm()
        model.Settings.ModelUnitSystem = r.UnitSystem.Millimeters
        layer = r.Layer()
        layer.Name = "SyntheticMetal"
        index = model.Layers.Add(layer)
        attributes = r.ObjectAttributes()
        attributes.LayerIndex = index
        attributes.Name = "SyntheticPoint"
        for i in range(points):
            model.Objects.AddPoint(r.Point3d(i, 0, 0), attributes)
        self.assertTrue(model.Write(str(self.path), 8))
        return model

    def test_inventory_and_no_source_modification(self):
        self.model()
        before = self.path.read_bytes()
        result = self.invoke()
        self.assertEqual(result.returncode, 0, result.stderr)
        report = json.loads(result.stdout)
        self.assertEqual(report["file"]["sha256"], hashlib.sha256(before).hexdigest())
        self.assertEqual(report["parser"]["version"], "8.35.0")
        self.assertEqual(report["model"]["unitSystem"], "UnitSystem.Millimeters")
        self.assertEqual(report["model"]["objectCount"], 1)
        self.assertEqual(report["model"]["objectsWithMissingLayer"], 0)
        self.assertEqual(report["layers"][0]["name"], "SyntheticMetal")
        self.assertFalse(report["objectSampleTruncated"])
        self.assertEqual(self.path.read_bytes(), before)
        self.assertNotIn("volume", report["model"])
        self.assertNotIn("weight", report["model"])

    def test_reported_unitless_not_assumed_millimeters(self):
        model = r.File3dm()
        model.Settings.ModelUnitSystem = getattr(r.UnitSystem, "None")
        self.assertTrue(model.Write(str(self.path), 8))
        result = self.invoke()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertNotEqual(json.loads(result.stdout)["model"]["unitSystem"], "UnitSystem.Millimeters")

    def test_object_sample_truncation_is_explicit(self):
        self.model(201)
        result = self.invoke()
        self.assertEqual(result.returncode, 0, result.stderr)
        report = json.loads(result.stdout)
        self.assertEqual(report["model"]["objectCount"], 201)
        self.assertEqual(len(report["objectSample"]), 200)
        self.assertTrue(report["objectSampleTruncated"])

    def test_invalid_header_and_missing_file_fail_closed(self):
        self.path.write_bytes(b"not a model")
        self.assertNotEqual(self.invoke().returncode, 0)
        self.path.unlink()
        self.assertNotEqual(self.invoke().returncode, 0)

    def test_truncated_native_file_refused(self):
        self.model()
        self.path.write_bytes(self.path.read_bytes()[:64])
        result = self.invoke()
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(result.stdout, "")

    def test_wrong_extension_and_directory_refused(self):
        self.model()
        renamed = self.path.with_suffix(".exe")
        self.path.rename(renamed)
        self.assertNotEqual(self.invoke(renamed).returncode, 0)
        self.assertNotEqual(self.invoke(Path(self.directory.name)).returncode, 0)

    def test_oversized_file_refused_before_parse(self):
        with self.path.open("wb") as stream:
            stream.truncate(50 * 1024 * 1024 + 1)
        result = self.invoke()
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(result.stdout, "")

    @unittest.skipIf(os.name == "nt", "Windows symlink privileges vary; exercised on POSIX")
    def test_leaf_symlink_refused(self):
        self.model()
        link = self.path.with_name("link.3dm")
        link.symlink_to(self.path)
        self.assertNotEqual(self.invoke(link).returncode, 0)


if __name__ == "__main__":
    unittest.main()
