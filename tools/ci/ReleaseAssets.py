#!/usr/bin/env python3
"""Exact, streamed development artifact integrity contract. Hashes are not publisher signatures."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import stat
import xml.etree.ElementTree as ET

PAYLOADS = {"JJ-JEWEL-CAD-Setup.exe", "JJ-JEWEL-OWNER-Setup.exe", "release-readiness.json"}
MANIFEST = "release-manifest.json"
SUMS = "SHA256SUMS.txt"


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError("Duplicate JSON field")
        result[key] = value
    return result


def load(path):
    if path.stat().st_size > 65_536:
        raise ValueError("Oversized release metadata")
    return json.loads(path.read_text(encoding="utf-8-sig"), object_pairs_hook=unique_object)


def digest(path):
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or path.is_symlink() or getattr(info, "st_file_attributes", 0) & 1024:
        raise ValueError("Release asset must be a regular non-reparse file")
    if info.st_size < 1 or info.st_size > 1024 ** 3:
        raise ValueError("Invalid release asset size")
    hasher = hashlib.sha256()
    total = 0
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1024 * 1024), b""):
            total += len(block)
            if total > info.st_size:
                raise ValueError("Release asset changed while hashing")
            hasher.update(block)
    if total != info.st_size:
        raise ValueError("Release asset changed while hashing")
    return {"name": path.name, "bytes": info.st_size, "sha256": hasher.hexdigest()}


def validate_identity(version, source):
    if not isinstance(version, str) or not re.fullmatch(r"[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}", version):
        raise ValueError("Invalid three-part product version")
    if not isinstance(source, str) or not re.fullmatch(r"[0-9a-f]{40}", source):
        raise ValueError("Invalid source revision")


def verify(folder, source, tag=None):
    if {p.name for p in folder.iterdir()} != PAYLOADS | {MANIFEST, SUMS}:
        raise ValueError("Missing or unexpected release assets")
    for name in PAYLOADS | {MANIFEST, SUMS}:
        digest(folder / name)
    manifest = load(folder / MANIFEST)
    if not isinstance(manifest, dict) or set(manifest) != {"schema", "version", "sourceSha", "channel", "artifacts"} or type(manifest["schema"]) is not int or manifest["schema"] != 1 or manifest["channel"] != "development":
        raise ValueError("Invalid development manifest")
    validate_identity(manifest["version"], manifest["sourceSha"])
    if manifest["sourceSha"] != source:
        raise ValueError("Artifact source does not match release job")
    expected = [digest(folder / name) for name in sorted(PAYLOADS)]
    if manifest["artifacts"] != expected:
        raise ValueError("Artifact digest/size/name mismatch")
    readiness = load(folder / "release-readiness.json")
    if not isinstance(readiness, dict) or readiness.get("sourceSha") != source or readiness.get("sourceModified") is not False or type(readiness.get("productionReady")) is not bool or readiness.get("taskCount") != 1000:
        raise ValueError("Readiness report is not bound to clean release source")
    sums = "".join(f"{item['sha256']}  {item['name']}\n" for item in [digest(folder / name) for name in sorted(PAYLOADS | {MANIFEST})])
    if (folder / SUMS).read_text(encoding="utf-8-sig").replace("\r\n", "\n") != sums:
        raise ValueError("Checksum list must cover exactly the allowlisted assets")
    if tag is not None and not re.fullmatch(r"v" + re.escape(manifest["version"]) + r"-dev\.[0-9]+(?:\.[0-9]+)*", tag):
        raise ValueError("Tag must match the artifact version and numeric development suffix")
    return manifest


def create(folder, source, version):
    validate_identity(version, source)
    if {p.name for p in folder.iterdir()} != PAYLOADS:
        raise ValueError("Manifest creation requires only the three expected payload files")
    manifest = {"schema": 1, "version": version, "sourceSha": source, "channel": "development", "artifacts": [digest(folder / name) for name in sorted(PAYLOADS)]}
    (folder / MANIFEST).write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    (folder / SUMS).write_text("".join(f"{item['sha256']}  {item['name']}\n" for item in [digest(folder / name) for name in sorted(PAYLOADS | {MANIFEST})]), encoding="utf-8")
    return verify(folder, source)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("mode", choices=["create", "verify", "version"])
    parser.add_argument("--directory", type=Path, default=Path("artifacts"))
    parser.add_argument("--source", required=True)
    parser.add_argument("--tag")
    args = parser.parse_args()
    if args.mode == "create":
        root = Path(__file__).resolve().parents[2]
        version = ET.parse(root / "Directory.Build.props").findtext("PropertyGroup/Version")
        result = create(args.directory, args.source, version)
    else:
        result = verify(args.directory, args.source, args.tag)
    print(result["version"] if args.mode == "version" else "PASS: exact development asset set, source/version binding and streamed checksums; not signature or native acceptance.")


if __name__ == "__main__":
    main()
