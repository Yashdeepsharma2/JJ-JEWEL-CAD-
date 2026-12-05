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
    "validate_phase10.py",
    "validate_phase11.py",
    "validate_phase12.py",
    "validate_phase12_backend.py",
    "validate_phase13.py",
    "validate_phase14.py",
    "validate_phase15.py",
    "validate_phase16.py",
    # Not a static check: a Python port of the Phase 15 geometry and rules that actually executes, because there is no
    # .NET toolchain here. It was previously kept in a gitignored scratch directory and was destroyed by an environment
    # reset, which silently removed the only behavioural evidence the phase had. It lives here now so it runs on every
    # repository check and cannot be lost again.
    "mirror_phase15.py",
    # The Phase 16 counterpart, same reasoning. Covers unit conversion, the measurement arithmetic, dimension association,
    # annotation labels and sheet validation.
    "mirror_phase16.py",
    # The Phase 17 counterparts. The static checker enforces the phase's separation of appearance from composition and its
    # honesty about rendering; the mirror executes the colour arithmetic, the refusal rules and the assignment precedence,
    # because nothing here compiles.
    "validate_phase17.py",
    "mirror_phase17.py",
    "validate_phase18.py",
    "validate_phase19.py",
    "validate_phase20.py",
    "mirror_phase18.py",
    "validate_project_foundation.py",
    # Not phase validators: cross-file C# checks that a per-file parse cannot
    # perform. A duplicate member across partial parts (CS0111) and a wrong
    # argument or tuple arity at a call site (CS1729/CS8132) both parse cleanly
    # in isolation, so they are checked here.
    "check_csharp_duplicates.py",
    "check_csharp_arity.py",
    # Also cross-file, and the third class a per-file parse cannot see: an IPC operation that is registered but cannot be
    # dispatched. Two shipped defects were exactly that - a payload member read that no type declared (a compile error), and
    # four operations registered as requiring a document with no route to resolve one (a well-formed request that could
    # never succeed, refused as "document unavailable" before doing any work).
    "check_ipc_dispatch.py",
    # The fourth cross-file class: a command whose handler never leaves its own status text. It compiles, it binds, it enables,
    # and it reports success - which is exactly why a static per-file parse cannot see it and why the brief forbids it.
    "check_command_handlers.py",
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
    checks = [name for name in VALIDATORS if name.startswith("check_")]
    print(f"PASS: {len(phases)} phase validators ({phases[0][9:-3]}-{phases[-1][9:-3]}), "
          f"project-foundation static validators, and {len(checks)} cross-file C# checks "
          f"({', '.join(n[:-3] for n in checks)})")
    print("NOTE: static validators do not compile C#, run C# tests, launch WPF, or load Rhino")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
