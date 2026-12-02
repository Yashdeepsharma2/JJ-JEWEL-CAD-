#!/usr/bin/env python3
"""Validate Phase 01 status/docs and repository workflow, not product behavior.

This validator checks the current branch's documentation and local links. It is
not a .NET build, WPF launch/UI test, RhinoCommon integration test, or proof that
Phase 01/02 exit gates are complete.
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
REQUIRED_DOCS = (
    "docs/architecture/System-Overview.md",
    "docs/architecture/Project-Structure.md",
    "docs/development/Environment-Setup.md",
    "docs/development/Build-Instructions.md",
    "docs/development/Development-Tracker.md",
    "docs/development/Phase-01-Report.md",
)
LINK_SCAN_DOCS = ("README.md", *REQUIRED_DOCS)


def require(condition: bool, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def read(path: str) -> str:
    return (ROOT / path).read_text(encoding="utf-8")


def validate_local_links(path: str, text: str) -> int:
    checked = 0
    for target in re.findall(r"(?<!!)\[[^\]]*\]\(([^)]+)\)", text):
        target = target.strip().split(maxsplit=1)[0].strip("<>")
        if not target or target.startswith(("https://", "http://", "mailto:", "#")):
            continue
        target_path = target.split("#", 1)[0].split("?", 1)[0]
        if not target_path:
            continue
        resolved = (ROOT / path).parent.joinpath(target_path).resolve()
        require(resolved.is_file() or resolved.is_dir(), f"Broken local link in {path}: {target}")
        checked += 1
    return checked


def main() -> int:
    for path in REQUIRED_DOCS:
        require((ROOT / path).is_file(), f"Required project-foundation document is missing: {path}")

    require(not (ROOT / "docs/Architecture").exists(), "Do not add case-only docs/Architecture beside docs/architecture")
    require(not (ROOT / "docs/Development").exists(), "Do not add case-only docs/Development beside docs/development")

    environment = read("docs/development/Environment-Setup.md")
    build = read("docs/development/Build-Instructions.md")
    structure = read("docs/architecture/Project-Structure.md")
    report = read("docs/development/Phase-01-Report.md")
    request_tracker = read("docs/development/Development-Tracker.md")
    authoritative_tracker = read("docs/plan/phase-tracker.md")

    for value in (
        "Debian GNU/Linux 12", "`/usr/bin/git`", "`/usr/bin/python3`",
        "`/usr/local/bin/node`", "dotnet: unavailable", "Rhino 8 / RhinoCommon",
        "No Windows installation is present or accessible",
    ):
        require(value in environment, f"Environment report is missing observed host evidence: {value}")
    require("Product build is blocked" in build, "Build instructions must state the current product build blocker")
    require("not runnable" in build and "have not passed" in build, "Build instructions must distinguish commands from successful results")
    require("Source structure exists" in structure, "Project structure must describe the authored source, not claim it is absent")
    require("JJ-JEWEL-CAD.sln" in structure and "net10.0-windows" in structure and "net8.0" in structure,
            "Project structure must record the current solution and selected framework targets")
    require("**Overall status:** **IN PROGRESS — EXTERNAL VERIFICATION PENDING**" in report,
            "Phase 01 report must show in-progress status while external evidence is pending")
    require("Phase 01 status: IN PROGRESS — EXTERNAL VERIFICATION PENDING." in report,
            "Phase 01 exit decision must remain explicit and not claim completion")
    require("## Pending work — external evidence and approvals" in report,
            "Phase 01 report must list host-dependent and owner-input work as pending")

    require("P001 is *Product discovery and requirements baseline*" in authoritative_tracker,
            "The 100-phase tracker must retain its original P001 meaning")
    require("does not rename or replace P001" in authoritative_tracker,
            "Tracker must explain the separate request-specific Phase 01 numbering")
    task_numbers = [int(number) for number in re.findall(r"(?m)^\| 01 \| (\d{2}) \|", request_tracker)]
    require(task_numbers == list(range(1, 11)), f"Request-specific Phase 01 tracker must contain tasks 01..10; found {task_numbers}")
    require("**Overall Phase 01 status: In Progress — external verification pending.**" in request_tracker,
            "Request-specific tracker must keep feasible work in progress while external items are pending")
    require("## Pending work — external evidence and approvals" in request_tracker,
            "Request-specific tracker must list unavailable host checks as pending work")

    workflow_path = ".github/workflows/repository-validation.yml"
    workflow = read(workflow_path)
    for action in ("actions/checkout", "actions/setup-python"):
        require(re.search(rf"uses: {re.escape(action)}@[0-9a-f]{{40}}", workflow) is not None,
                f"Workflow action {action} must be pinned to a full commit SHA")
    require("python tools/validate_repository.py" in workflow,
            "Repository CI must execute the combined repository validators")
    require("dotnet build" not in workflow and "Rhino" in workflow,
            "Repository-only CI must not imply a product build and must document the Rhino blocker")

    link_count = sum(validate_local_links(path, read(path)) for path in LINK_SCAN_DOCS)
    print(f"PASS: Phase 01 foundation docs — {len(REQUIRED_DOCS)} required documents and {link_count} local links")
    print("PASS: environment/build claims, selected targets, separate tracker semantics, and in-progress status with pending external work are explicit")
    print("PASS: repository-only workflow uses full-SHA-pinned actions and does not claim a product build")
    print("NOTE: this validates documentation/source inventory only; no .NET/WPF or Rhino 8 product build/load test is performed")
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (AssertionError, OSError) as error:
        print(f"FAIL: {error}", file=sys.stderr)
        raise SystemExit(1)
