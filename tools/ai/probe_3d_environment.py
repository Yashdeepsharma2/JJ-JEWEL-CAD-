#!/usr/bin/env python3
"""Opt-in, metadata-only environment observation. Never imports torch/loads weights/installs dependencies."""
import argparse
import datetime
import importlib.metadata
import json
import platform
import subprocess
from pathlib import Path


def probe(nvidia_smi=None):
    def version(name):
        try:
            return importlib.metadata.version(name)
        except importlib.metadata.PackageNotFoundError:
            return None

    result = {"schemaVersion": 1, "system": platform.system(), "pythonVersion": platform.python_version(),
              "torchPackageVersion": version("torch"), "cudaRuntimeVersion": None,
              "nvidiaAvailable": None, "gpus": [],
              "observedAt": datetime.datetime.now(datetime.timezone.utc).isoformat(),
              "notice": "Metadata only. Installed torch version is not a successful import/CUDA/inference test. No model weights or package installation. No licence/performance/jewellery qualification."}
    if nvidia_smi:
        executable = Path(nvidia_smi)
        if not executable.is_absolute() or not executable.is_file() or executable.is_symlink():
            raise ValueError("Provide an explicit trusted absolute nvidia-smi executable; PATH lookup/shell execution is forbidden.")
        completed = subprocess.run([str(executable), "--query-gpu=name,memory.free,driver_version", "--format=csv,noheader,nounits"],
                                   stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                                   timeout=8, check=True, shell=False)
        if len(completed.stdout) > 16384:
            raise ValueError("GPU observation exceeds output budget.")
        for line in completed.stdout.decode("utf-8", errors="strict").splitlines():
            fields = [part.strip() for part in line.split(",")]
            if len(fields) != 3 or len(fields[0]) > 160 or not fields[1].isdigit() or len(fields[2]) > 80:
                raise ValueError("Unsupported GPU observation; no values inferred.")
            result["gpus"].append({"name": fields[0], "freeVramMiB": int(fields[1]), "driverVersion": fields[2]})
            if len(result["gpus"]) > 16:
                raise ValueError("GPU observation count exceeds limit.")
        result["nvidiaAvailable"] = bool(result["gpus"])
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--nvidia-smi", help="Explicit trusted executable path; setting it consents to a bounded diagnostic process, not model inference.")
    args = parser.parse_args()
    try:
        print(json.dumps(probe(args.nvidia_smi), indent=2))
    except (ValueError, OSError, subprocess.SubprocessError):
        parser.exit(1, "Environment observation failed/refused. No CUDA/model support inferred; raw executable output omitted.\n")
