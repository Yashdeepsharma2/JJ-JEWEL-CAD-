#!/usr/bin/env python3
"""Real synthetic 3DM → GLB regression cases; not viewer/native Rhino evidence."""
import json
from pathlib import Path
import struct
import sys
import tempfile
import unittest
from unittest.mock import patch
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

    def test_all_explicit_unit_scales(self):
        for units, expected in [(r.UnitSystem.Millimeters, 1.), (r.UnitSystem.Centimeters, 10.),
                                (r.UnitSystem.Meters, 1000.), (r.UnitSystem.Inches, 25.4),
                                (r.UnitSystem.Feet, 304.8)]:
            with self.subTest(units=units):
                self.model(units=units)
                data = preview.build(self.source)
                size = struct.unpack_from('<I', data, 12)[0]
                binary = data[20 + size + 8:]
                self.assertAlmostEqual(struct.unpack_from('<3f', binary, 12)[0], expected, places=4)

    def test_multiple_mesh_offsets_and_winding(self):
        self.model()
        model = r.File3dm.Read(str(self.source))
        duplicate = model.Objects[0].Geometry.Duplicate()
        model.Objects.AddMesh(duplicate, model.Objects[0].Attributes)
        self.assertTrue(model.Write(str(self.source), 8))
        before = self.source.read_bytes()
        data = preview.build(self.source)
        size = struct.unpack_from('<I', data, 12)[0]
        document = json.loads(data[20:20 + size])
        binary = data[20 + size + 8:]
        self.assertEqual(document['extras']['sourceObjectCount'], 2)
        self.assertEqual(document['accessors'][0]['count'], 8)
        self.assertEqual(struct.unpack_from('<12I', binary, 96),
                         (0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7))
        self.assertEqual(self.source.read_bytes(), before)

    def test_zero_area_and_float32_collapse(self):
        with self.assertRaises(ValueError):
            preview.checked_triangle([(0., 0., 0.), (1., 1., 1.), (2., 2., 2.)])
        # Distinct double coordinates collapse when serialized as float32.
        original = [(100000000., 0., 0.), (100000001., 0., 0.), (100000000., 1., 0.)]
        preview.checked_triangle(original)
        stored = [struct.unpack('<3f', struct.pack('<3f', *p)) for p in original]
        with self.assertRaises(ValueError): preview.checked_triangle(stored)
        # Small but nonzero triangles are not rejected using an invented epsilon.
        preview.checked_triangle([(0., 0., 0.), (1e-20, 0., 0.), (0., 1e-20, 0.)])

    def test_geometry_check_failure_prevents_publication(self):
        self.model()
        original = self.source.read_bytes()
        # The worker invokes the same checked_triangle function; exercise actual conversion path.
        with patch.object(preview, 'checked_triangle', side_effect=ValueError('collapsed')):
            with self.assertRaises(ValueError): preview.build(self.source)
        self.assertFalse(self.output.exists())
        self.assertEqual(self.source.read_bytes(), original)

    def test_real_mesh_collapsing_after_unit_conversion_is_refused(self):
        model = r.File3dm()
        model.Settings.ModelUnitSystem = r.UnitSystem.Millimeters
        layer = r.Layer()
        layer.Name = 'mesh'
        index = model.Layers.Add(layer)
        attributes = r.ObjectAttributes()
        attributes.LayerIndex = index
        mesh = r.Mesh()
        for p in [(1.9757132530212402, 0., 0.), (1.9757133722305298, 0., 0.),
                  (1.9757132530212402, 1., 0.)]:
            mesh.Vertices.Add(*p)
        mesh.Faces.AddFace(0, 1, 2)
        self.assertTrue(mesh.IsValid)
        model.Objects.AddMesh(mesh, attributes)
        self.assertTrue(model.Write(str(self.source), 8))
        before = self.source.read_bytes()
        with self.assertRaisesRegex(ValueError, 'collapsed'):
            preview.build(self.source)
        with self.assertRaises(ValueError): preview.export(self.source, self.output)
        self.assertFalse(self.output.exists())
        self.assertEqual(self.source.read_bytes(), before)

    def test_triangle_object_and_output_budgets(self):
        self.model()
        for name, limit in [('MAX_TRIANGLES', 1), ('MAX_OBJECTS', 0), ('MAX_GLB', 20)]:
            with self.subTest(budget=name), patch.object(preview, name, limit):
                with self.assertRaises(ValueError): preview.build(self.source)

    def test_existing_output_symlink_is_preserved(self):
        self.model()
        target = Path(self.folder.name) / 'keep.bin'
        target.write_bytes(b'keep')
        self.output.symlink_to(target)
        with self.assertRaises(ValueError): preview.export(self.source, self.output)
        self.assertTrue(self.output.is_symlink())
        self.assertEqual(target.read_bytes(), b'keep')


if __name__ == '__main__': unittest.main()
