#!/usr/bin/env python3
"""Run the independent validator against exported and deliberately invalid GLBs."""
import importlib.util
import json
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
from unittest.mock import patch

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
        warnings = checks.preview.export(fixture.source, fixture.output, validate=True)
        assert warnings == 0
        # A validation failure must happen before even creating the destination.
        refused = Path(folder) / 'unpublished.glb'
        with patch.object(checks.preview, 'validate_preview', side_effect=ValueError('refused')):
            try:
                checks.preview.export(fixture.source, refused, validate=True)
            except ValueError:
                pass
            else:
                raise AssertionError('Validation failure was ignored')
        assert not refused.exists()
        with patch.object(checks.preview.shutil, 'which', return_value=None):
            try:
                checks.preview.export(fixture.source, refused, validate=True)
            except ValueError:
                pass
            else:
                raise AssertionError('Missing validator tooling was ignored')
        assert not refused.exists()
        with patch.object(checks.preview, 'validate_preview', side_effect=subprocess.TimeoutExpired('validator', 20)):
            try:
                checks.preview.export(fixture.source, refused, validate=True)
            except subprocess.TimeoutExpired:
                pass
            else:
                raise AssertionError('Validation timeout was ignored')
        assert not refused.exists()
        # Malformed or contradictory success reports never authorize publication.
        for raw in [b'not-json', b'[]', b'{"structurallyValid":true}',
                    b'{"structurallyValid":true,"errors":false,"warnings":0,"externalResourcesRefused":false}']:
            def fake_run(*args, **kwargs):
                kwargs['stdout'].write(raw)
                return subprocess.CompletedProcess(args, 0)
            with patch.object(checks.preview.shutil, 'which', return_value='node'), patch.object(checks.preview.subprocess, 'run', side_effect=fake_run):
                try:
                    checks.preview.validate_preview(fixture.output)
                except ValueError:
                    pass
                else:
                    raise AssertionError('Invalid report accepted')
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
        print('PASS: validate-before-publication, missing tooling, failed validation and malformed/contradictory reports.')
        print('Validator:', report['validator'], 'warnings:', report['warnings'])
    finally:
        fixture.doCleanups()
