#!/usr/bin/env python3
"""Run the independent validator against exported and deliberately invalid GLBs."""
import importlib.util
import json
from pathlib import Path
import struct
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('mesh_checks', Path(__file__).with_name('Check-MeshPreview.py'))
checks = importlib.util.module_from_spec(spec)
spec.loader.exec_module(checks)

def validate(path, expected):
    result = subprocess.run(['node', str(ROOT / 'tools/glb-validation/validate.cjs'), str(path)],
                            capture_output=True, text=True, timeout=25)
    if (result.returncode == 0) != expected:
        raise AssertionError('Unexpected validator result: ' + result.stdout + result.stderr)
    return json.loads(result.stdout) if result.stdout.strip() else None

with tempfile.TemporaryDirectory() as folder:
    fixture = checks.PreviewChecks()
    fixture.setUp()
    try:
        fixture.model()
        checks.preview.export(fixture.source, fixture.output)
        report = validate(fixture.output, True)
        assert report['errors'] == 0 and not report['externalResourcesRefused']
        original = fixture.output.read_bytes()
        broken = Path(folder) / 'broken.glb'
        broken.write_bytes(original[:24])
        validate(broken, False)
        # Valid GLB framing but invalid vertex index: independent semantic validation.
        size = struct.unpack_from('<I', original, 12)[0]
        damaged = bytearray(original)
        struct.pack_into('<I', damaged, 20 + size + 8 + 48, 999999)
        broken.write_bytes(damaged)
        bad = validate(broken, False)
        assert bad['errors'] > 0
        # A declared external buffer may never trigger a local/network fetch.
        document = {'asset': {'version': '2.0'}, 'buffers': [{'uri': 'forbidden.bin', 'byteLength': 4}]}
        encoded = json.dumps(document).encode()
        encoded += b' ' * (-len(encoded) % 4)
        broken.write_bytes(struct.pack('<4sII', b'glTF', 2, 20 + len(encoded)) +
                           struct.pack('<I4s', len(encoded), b'JSON') + encoded)
        external = validate(broken, False)
        assert external['externalResourcesRefused']
        link = Path(folder) / 'link.glb'
        link.symlink_to(fixture.output)
        validate(link, False)
        assert fixture.output.read_bytes() == original
        print('PASS: independent validator accepts real export; refuses truncated GLB, invalid index, external buffer and symlink; source preserved.')
        print('Validator:', report['validator'], 'warnings:', report['warnings'])
    finally:
        fixture.doCleanups()
