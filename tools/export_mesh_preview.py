#!/usr/bin/env python3
"""Offline mesh-only 3DM → GLB preview. No document edits, tessellation or certification."""
import argparse
import importlib.metadata
import json
import math
import os
import shutil
from pathlib import Path
import struct
import subprocess
import sys
import tempfile

from inspect_3dm import PINNED_VERSION, read_snapshot

MAX_VERTICES = 250000
MAX_TRIANGLES = 500000
MAX_OBJECTS = 200
MAX_GLB = 32 * 1024 * 1024


def checked_triangle(points):
    """Reject zero-area output triangles using the actual float32-stored coordinates.

    No epsilon/engineering tolerance is invented. Nonzero area is not quality evidence.
    """
    a, b, c = points
    u = tuple(b[i] - a[i] for i in range(3))
    v = tuple(c[i] - a[i] for i in range(3))
    cross = (u[1] * v[2] - u[2] * v[1],
             u[2] * v[0] - u[0] * v[2],
             u[0] * v[1] - u[1] * v[0])
    if not all(math.isfinite(x) for x in cross) or all(x == 0 for x in cross):
        raise ValueError('Zero-area or collapsed output triangle; no preview published.')
    return cross


def build(path):
    if importlib.metadata.version('rhino3dm') != PINNED_VERSION:
        raise ValueError('Install the pinned tools/requirements-rhino3dm.txt dependency.')
    import rhino3dm as r
    data = read_snapshot(path)
    model = r.File3dm.FromByteArray(data)
    if model is None:
        raise ValueError('Cannot parse 3DM.')
    scales = {r.UnitSystem.Millimeters: .001, r.UnitSystem.Centimeters: .01,
              r.UnitSystem.Meters: 1., r.UnitSystem.Inches: .0254, r.UnitSystem.Feet: .3048}
    scale = scales.get(model.Settings.ModelUnitSystem)
    if scale is None:
        raise ValueError('Explicit supported document units required; no assumed scale.')
    positions, indices = [], []
    count = 0
    for obj in model.Objects:
        count += 1
        if count > MAX_OBJECTS:
            raise ValueError('Object budget exceeded.')
        mesh = obj.Geometry
        if not isinstance(mesh, r.Mesh):
            raise ValueError('Mesh-only preview: unsupported object; nothing silently omitted.')
        if not mesh.IsValid or not obj.Attributes.Visible:
            raise ValueError('Invalid or hidden mesh refused.')
        layer = model.Layers.FindIndex(obj.Attributes.LayerIndex)
        if layer is None or not layer.Visible:
            raise ValueError('Missing or hidden layer refused.')
        # Parent-layer visibility/instance transforms require a separate audited adapter.
        if layer.ParentLayerId.int != 0:
            raise ValueError('Nested layers are not supported by this preview adapter.')
        offset = len(positions)
        if offset + len(mesh.Vertices) > MAX_VERTICES:
            raise ValueError('Vertex budget exceeded.')
        for v in mesh.Vertices:
            # Rhino Z-up to glTF Y-up, right-handed; narrow to actual stored float32.
            point = (v.X * scale, v.Z * scale, -v.Y * scale)
            if not all(math.isfinite(x) for x in point):
                raise ValueError('Nonfinite vertex.')
            point = struct.unpack('<3f', struct.pack('<3f', *point))
            if not all(math.isfinite(x) for x in point):
                raise ValueError('Vertex exceeds float32 range.')
            positions.append(point)
        for face in mesh.Faces:
            a, b, c, d = face
            if any(i < 0 or i >= len(mesh.Vertices) for i in face):
                raise ValueError('Invalid mesh index.')
            triangles = [(a, b, c)] if c == d else [(a, b, c), (a, c, d)]
            if len(indices) // 3 + len(triangles) > MAX_TRIANGLES:
                raise ValueError('Triangle budget exceeded.')
            for triangle in triangles:
                if len(set(triangle)) != 3:
                    raise ValueError('Degenerate face indices.')
                checked_triangle([positions[offset + i] for i in triangle])
                indices.extend(offset + i for i in triangle)
    if not positions or not indices:
        raise ValueError('Nonempty mesh geometry required.')
    vertex_bytes = b''.join(struct.pack('<3f', *v) for v in positions)
    index_bytes = struct.pack('<' + 'I' * len(indices), *indices)
    binary = vertex_bytes + index_bytes
    document = {
        'asset': {'version': '2.0', 'generator': 'JJ mesh-only offline preview'},
        'scene': 0, 'scenes': [{'nodes': [0]}],
        'nodes': [{'mesh': 0}],
        'meshes': [{'primitives': [{'attributes': {'POSITION': 0}, 'indices': 1, 'mode': 4}]}],
        'buffers': [{'byteLength': len(binary)}],
        'bufferViews': [{'buffer': 0, 'byteOffset': 0, 'byteLength': len(vertex_bytes), 'target': 34962},
                        {'buffer': 0, 'byteOffset': len(vertex_bytes), 'byteLength': len(index_bytes), 'target': 34963}],
        'accessors': [{'bufferView': 0, 'componentType': 5126, 'count': len(positions), 'type': 'VEC3',
                       'min': [min(v[i] for v in positions) for i in range(3)],
                       'max': [max(v[i] for v in positions) for i in range(3)]},
                      {'bufferView': 1, 'componentType': 5125, 'count': len(indices), 'type': 'SCALAR'}],
        'extras': {'previewOnly': True, 'units': 'meters', 'sourceObjectCount': count,
                   'limitations': 'Meshes only; no materials, normals, textures, names, IDs or CAD edit history. Not manufacturing evidence.'}}
    encoded = json.dumps(document, separators=(',', ':'), allow_nan=False).encode()
    encoded += b' ' * (-len(encoded) % 4)
    binary += b'\0' * (-len(binary) % 4)
    total = 12 + 8 + len(encoded) + 8 + len(binary)
    if total > MAX_GLB:
        raise ValueError('Output byte budget exceeded.')
    glb = (struct.pack('<4sII', b'glTF', 2, total) + struct.pack('<I4s', len(encoded), b'JSON') + encoded +
           struct.pack('<I4s', len(binary), b'BIN\0') + binary)
    if read_snapshot(path) != data:
        raise ValueError('Source changed during conversion.')
    return glb


def validate_preview(path):
    node = shutil.which('node')
    validator = Path(__file__).resolve().parent / 'glb-validation' / 'validate.cjs'
    if node is None or not validator.is_file():
        raise ValueError('Validation tooling unavailable; no output published.')
    # Capture only a bounded summary; the checked-in wrapper caps issue counts and omits messages.
    with tempfile.TemporaryFile() as report_file:
        result = subprocess.run([node, str(validator), str(path)], stdout=report_file,
                                stderr=subprocess.DEVNULL, timeout=20)
        report_file.seek(0)
        raw = report_file.read(65537)
    if result.returncode != 0 or len(raw) > 65536:
        raise ValueError('Independent GLB validation failed; no output published.')
    try:
        report = json.loads(raw)
    except (ValueError, UnicodeError) as error:
        raise ValueError('Invalid validator report; no output published.') from error
    if (not isinstance(report, dict) or report.get('structurallyValid') is not True or
            type(report.get('errors')) is not int or report['errors'] != 0 or
            report.get('externalResourcesRefused') is not False or
            type(report.get('warnings')) is not int or report['warnings'] < 0):
        raise ValueError('Validator did not confirm structural success; no output published.')
    return report['warnings']


def export(source, output, validate=False):
    source, output = Path(source), Path(output)
    if output.suffix.lower() != '.glb' or output.exists() or output.is_symlink():
        raise ValueError('Choose a NEW .glb output file.')
    # Native parsing/conversion is bounded by child timeout; this is not an OS sandbox.
    with tempfile.TemporaryDirectory(prefix='jj-preview-') as folder:
        temporary = Path(folder) / 'preview.glb'
        result = subprocess.run([sys.executable, str(Path(__file__).resolve()), '--worker', str(source), str(temporary)],
                                stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=20)
        if result.returncode != 0:
            raise ValueError('Preview refused: check mesh-only content, units, layers and budgets. No output published.')
        if not temporary.exists() or not 0 < temporary.stat().st_size <= MAX_GLB:
            raise ValueError('Worker output budget failed.')
        payload = temporary.read_bytes()
        warnings = validate_preview(temporary) if validate else None
        if validate and temporary.read_bytes() != payload:
            raise ValueError('Preview changed during validation; no output published.')
        # Exclusive create prevents accidental replacement, including a destination race.
        created = False
        try:
            with output.open('xb') as stream:
                created = True
                stream.write(payload)
                stream.flush()
                os.fsync(stream.fileno())
        except BaseException:
            if created:
                output.unlink(missing_ok=True)
            raise
        return warnings


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--worker', action='store_true', help=argparse.SUPPRESS)
    parser.add_argument('--validate', action='store_true', help='Require offline Khronos structural validation before publication (Node and locked npm dependency required).')
    parser.add_argument('source', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    try:
        if args.worker:
            args.output.write_bytes(build(args.source))
        else:
            warnings = export(args.source, args.output, validate=args.validate)
            if warnings is not None:
                print('Independent structural validation passed; warnings: ' + str(warnings))
            print('GLB mesh preview written. Not editable CAD or manufacturing verification.')
    except (ValueError, OSError, OverflowError, subprocess.TimeoutExpired) as error:
        print(type(error).__name__ + ': ' + str(error), file=sys.stderr)
        sys.exit(1)
