#!/usr/bin/env python3
"""Real synthetic 3DM → GLB regression cases; not viewer/native Rhino evidence."""
import json
from pathlib import Path
import struct
import sys
import tempfile
import unittest
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import export_mesh_preview as preview
import rhino3dm as r


class PreviewChecks(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.folder.cleanup)
        self.source = Path(self.folder.name) / 'source.3dm'
        self.output = Path(self.folder.name) / 'output.glb'

    def model(self, units=r.UnitSystem.Millimeters, curve=False, hidden=False, nested=False):
        model = r.File3dm()
        model.Settings.ModelUnitSystem = units
        layer = r.Layer()
        layer.Name = 'PRIVATE_LAYER'
        if nested:
            parent = r.Layer()
            parent.Name = 'Parent'
            parent_index = model.Layers.Add(parent)
            layer.ParentLayerId = model.Layers.FindIndex(parent_index).Id
        index = model.Layers.Add(layer)
        attributes = r.ObjectAttributes()
        attributes.LayerIndex = index
        attributes.Name = 'PRIVATE_OBJECT'
        attributes.Visible = not hidden
        if curve:
            model.Objects.AddLine(r.Point3d(0, 0, 0), r.Point3d(1, 1, 1), attributes)
        else:
            mesh = r.Mesh()
            for p in [(0, 0, 0), (1000, 0, 0), (1000, 1000, 1000), (0, 1000, 1000)]:
                mesh.Vertices.Add(*p)
            mesh.Faces.AddFace(0, 1, 2, 3)
            model.Objects.AddMesh(mesh, attributes)
        self.assertTrue(model.Write(str(self.source), 8))

    def test_glb_real_mesh_units_axes_indices_and_source_preservation(self):
        self.model()
        original = self.source.read_bytes()
        preview.export(self.source, self.output)
        data = self.output.read_bytes()
        magic, version, total = struct.unpack_from('<4sII', data)
        self.assertEqual((magic, version, total), (b'glTF', 2, len(data)))
        size, kind = struct.unpack_from('<I4s', data, 12)
        self.assertEqual(kind, b'JSON')
        document = json.loads(data[20:20 + size])
        self.assertTrue(document['extras']['previewOnly'])
        self.assertNotIn(b'PRIVATE', data)
        start = 20 + size
        length, kind = struct.unpack_from('<I4s', data, start)
        self.assertEqual(kind, b'BIN\0')
        binary = data[start + 8:]
        self.assertEqual(len(binary), length)
        self.assertEqual(struct.unpack_from('<3f', binary, 24), (1., 1., -1.))
        self.assertEqual(struct.unpack_from('<6I', binary, 48), (0, 1, 2, 0, 2, 3))
        self.assertEqual(self.source.read_bytes(), original)

    def test_existing_output_preserved(self):
        self.model()
        self.output.write_bytes(b'keep')
        with self.assertRaises(ValueError): preview.export(self.source, self.output)
        self.assertEqual(self.output.read_bytes(), b'keep')

    def test_unsupported_hidden_nested_and_unitless_refused(self):
        for settings in [dict(curve=True), dict(hidden=True), dict(nested=True),
                         dict(units=getattr(r.UnitSystem, 'None'))]:
            with self.subTest(settings=settings):
                self.model(**settings)
                with self.assertRaises(ValueError): preview.export(self.source, self.output)
                self.assertFalse(self.output.exists())

    def test_vertex_budget(self):
        self.model()
        old = preview.MAX_VERTICES
        try:
            preview.MAX_VERTICES = 3
            with self.assertRaises(ValueError): preview.build(self.source)
        finally: preview.MAX_VERTICES = old


if __name__ == '__main__': unittest.main()
