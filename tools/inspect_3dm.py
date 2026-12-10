#!/usr/bin/env python3
"""Read-only, offline .3dm inventory. No Rhino runtime, geometry edits or certification.

Native parsing runs in a timed child process. This is NOT a security sandbox;
inspect untrusted files in a suitably isolated OS environment.
"""
import argparse
import collections
import hashlib
import importlib.metadata
import json
import math
import os
from pathlib import Path
import stat
import subprocess
import sys
import tempfile

PINNED_VERSION = "8.35.0"
MAX_BYTES = 50 * 1024 * 1024
MAX_OBJECTS = 100000
MAX_LAYERS = 2000
MAX_ROWS = 200
MAX_REPORT = 2 * 1024 * 1024
TIMEOUT_SECONDS = 20


def text(value):
    """Bound strings and remove terminal control characters; don't export user strings."""
    return "".join(c for c in str(value or "") if c.isprintable())[:160]


def finite(value):
    number = float(value)
    return number if math.isfinite(number) else None


def read_snapshot(path):
    if path.suffix.lower() != ".3dm":
        raise ValueError("Only .3dm files are accepted.")
    before = path.lstat()
    if not stat.S_ISREG(before.st_mode) or path.is_symlink():
        raise ValueError("Choose a regular file, not a directory or symbolic link.")
    if not 0 < before.st_size <= MAX_BYTES:
        raise ValueError("File exceeds the 50 MiB inspection limit or is empty.")
    flags = os.O_RDONLY | getattr(os, "O_BINARY", 0) | getattr(os, "O_NOFOLLOW", 0)
    with os.fdopen(os.open(path, flags), "rb") as stream:
        opened = os.fstat(stream.fileno())
        if (before.st_dev, before.st_ino) != (opened.st_dev, opened.st_ino):
            raise ValueError("File changed before read.")
        data = stream.read(MAX_BYTES + 1)
        after = os.fstat(stream.fileno())
    current = path.lstat()
    identity = lambda s: (s.st_dev, s.st_ino, s.st_size, s.st_mtime_ns, s.st_ctime_ns)
    if len(data) > MAX_BYTES or identity(before) != identity(after) or identity(after) != identity(current):
        raise ValueError("File changed during read or exceeded the size limit.")
    if not data.startswith(b"3D Geometry File Format "):
        raise ValueError("Not a recognized .3dm header.")
    return data


def inspect(path):
    # Exact package major/API isolation; no automatic installation or latest-version fallback.
    if importlib.metadata.version("rhino3dm") != PINNED_VERSION:
        raise ValueError("Install the exact version in tools/requirements-rhino3dm.txt.")
    import rhino3dm
    data = read_snapshot(path)
    model = rhino3dm.File3dm.FromByteArray(data)
    if model is None:
        raise ValueError("The .3dm parser did not return a model.")
    if len(model.Objects) > MAX_OBJECTS or len(model.Layers) > MAX_LAYERS:
        raise ValueError("Model exceeds the object/layer inspection budget; no partial report produced.")
    layers = []
    layer_indices = set()
    layer_ids = set()
    for layer in model.Layers:
        identifier = str(layer.Id)
        if identifier in layer_ids or layer.Index in layer_indices:
            raise ValueError("Ambiguous layer identity/index.")
        layer_ids.add(identifier)
        layer_indices.add(layer.Index)
        layers.append({"id": identifier, "index": layer.Index, "name": text(layer.Name),
                       "parentId": str(layer.ParentLayerId), "visible": bool(layer.Visible),
                       "locked": bool(layer.Locked)})
    types = collections.Counter()
    invalid = 0
    missing_layers = 0
    definition_objects = 0
    rows = []
    for item in model.Objects:
        geometry = item.Geometry
        attributes = item.Attributes
        kind = str(geometry.ObjectType)
        valid = bool(geometry.IsValid)
        types[kind] += 1
        invalid += not valid
        missing_layers += attributes.LayerIndex not in layer_indices
        definition_objects += bool(attributes.IsInstanceDefinitionObject)
        if len(rows) < MAX_ROWS:
            rows.append({"id": str(attributes.Id), "name": text(attributes.Name),
                         "type": kind, "layerIndex": attributes.LayerIndex,
                         "geometryReportsValid": valid,
                         "isDefinitionObject": bool(attributes.IsInstanceDefinitionObject)})
    unit = str(model.Settings.ModelUnitSystem)
    return {"schemaVersion": 1, "parser": {"library": "rhino3dm", "version": PINNED_VERSION},
            "file": {"name": text(path.name), "bytes": len(data),
                     "sha256": hashlib.sha256(data).hexdigest(), "archiveVersion": model.ArchiveVersion},
            "model": {"unitSystem": unit,
                      "absoluteTolerance": finite(model.Settings.ModelAbsoluteTolerance),
                      "objectCount": len(model.Objects), "layerCount": len(layers),
                      "instanceDefinitionCount": len(model.InstanceDefinitions),
                      "definitionObjectCount": definition_objects, "objectTypes": dict(sorted(types.items())),
                      "invalidGeometryCount": invalid, "objectsWithMissingLayer": missing_layers},
            "layers": layers, "objectSample": rows,
            "objectSampleTruncated": len(model.Objects) > len(rows),
            "limitations": ["Read-only file snapshot, not an active Rhino document or interactive viewport.",
                            "No geometry edits, plugin loading, script execution, linked-file loading or embedded-payload extraction requested.",
                            "Definition geometry and instance references are inventoried, not expanded, transformed or counted as assembled solids.",
                            "Units are reported as stored; unknown/unitless files are not assigned a scale.",
                            "Geometry validity is a parser flag, not proof of solidness, assemblies, volume, weight, strength or manufacturing readiness.",
                            "Size/time/count limits are safeguards, not a native-parser memory limit or OS security sandbox."]}


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("file", type=Path)
    parser.add_argument("--worker", action="store_true", help=argparse.SUPPRESS)
    args = parser.parse_args(argv)
    try:
        if args.worker:
            print(json.dumps(inspect(args.file), ensure_ascii=True, allow_nan=False))
            return 0
        # Do not resolve symlinks away before the worker's regular-file check.
        absolute = os.path.abspath(args.file)
        with tempfile.TemporaryFile() as output:
            completed = subprocess.run([sys.executable, str(Path(__file__).absolute()), absolute, "--worker"],
                                       stdout=output, stderr=subprocess.DEVNULL, timeout=TIMEOUT_SECONDS,
                                       check=False, shell=False)
            if completed.returncode != 0:
                print("Inspection refused/failed. Check the file, pinned dependency and documented budgets.", file=sys.stderr)
                return 2
            output.seek(0)
            payload = output.read(MAX_REPORT + 1)
        if len(payload) > MAX_REPORT:
            raise ValueError("Inspection report exceeds output budget.")
        report = json.loads(payload)
        print(json.dumps(report, indent=2, ensure_ascii=True, allow_nan=False))
        return 0
    except subprocess.TimeoutExpired:
        print("Inspection timed out; no success or partial report produced.", file=sys.stderr)
        return 4
    except (ValueError, OSError, RuntimeError, importlib.metadata.PackageNotFoundError):
        # Do not echo arbitrary parser exception messages, embedded values or local paths.
        print("Inspection refused/failed; no verified inventory produced.", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
