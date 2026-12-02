#!/usr/bin/env python3
"""Run the authorized Phase 01–07 and project-foundation static validators.

These checks inspect repository content only; they are not a C# build, test run,
Windows/WPF launch, Rhino plugin load, or Supabase/provider integration test.
"""

from __future__ import annotations

import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
VALIDATORS = (
    "validate_phase01.py",
    "validate_phase02.py",
    "validate_phase03.py",
    "validate_phase04.py",
    "validate_phase05.py",
    "validate_phase06.py",
    "validate_phase07.py",
    "validate_phase08.py",
    "validate_phase09.py",
    "validate_project_foundation.py",
)


def main() -> int:
    failures: list[str] = []
    for name in VALIDATORS:
        path = ROOT / "tools" / name
        print(f"=== {name} ===", flush=True)
        if not path.is_file():
            print(f"FAIL: validator is missing: {path}", file=sys.stderr)
            failures.append(name)
            continue
        result = subprocess.run([sys.executable, str(path)], cwd=ROOT, check=False)
        if result.returncode != 0:
            failures.append(name)

    if failures:
        print("FAIL: repository checks failed: " + ", ".join(failures), file=sys.stderr)
        return 1

    phases = [name for name in VALIDATORS if name.startswith("validate_phase")]
    print(f"PASS: {len(phases)} phase validators ({phases[0][9:-3]}-{phases[-1][9:-3]}) and project-foundation static validators")
    print("NOTE: static validators do not compile C#, run C# tests, launch WPF, or load Rhino")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
