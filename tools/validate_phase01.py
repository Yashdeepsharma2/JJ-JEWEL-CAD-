#!/usr/bin/env python3
"""Validate the extracted master plan and Phase 01 documentation/traceability.

This is a deterministic documentation/requirements test. It is not a .NET, WPF,
Rhino, Supabase, API, legal, or manufacturing acceptance test.
"""
from __future__ import annotations

import csv
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PLAN = ROOT / "docs/plan/master-build-plan.md"
BASELINE = ROOT / "docs/requirements/requirements-baseline.md"
TRACEABILITY = ROOT / "docs/requirements/traceability.csv"
DECISIONS = ROOT / "docs/requirements/open-decisions.md"
ENVIRONMENT = ROOT / "docs/plan/environment-assessment.md"
TRACKER = ROOT / "docs/plan/phase-tracker.md"


def require(condition: bool, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def main() -> int:
    plan = PLAN.read_text(encoding="utf-8")
    baseline = BASELINE.read_text(encoding="utf-8")
    decisions = DECISIONS.read_text(encoding="utf-8")
    environment = ENVIRONMENT.read_text(encoding="utf-8")
    tracker = TRACKER.read_text(encoding="utf-8")

    # The plan extraction must retain all 100 ordered phases and exactly 10
    # task markers per phase, with the mandatory sweep as task 10.
    phase_re = re.compile(r"(?m)^PHASE (\d{3}) — (.+)$")
    phases = list(phase_re.finditer(plan))
    require(len(phases) == 100, f"Expected 100 source phases; found {len(phases)}")
    require([int(m.group(1)) for m in phases] == list(range(1, 101)), "Phase IDs must be ordered 001..100")
    total_tasks = 0
    for i, phase in enumerate(phases):
        end = phases[i + 1].start() if i + 1 < len(phases) else plan.find("Required monorepo / repository structure", phase.end())
        if end == -1:
            end = len(plan)
        section = plan[phase.start():end]
        task_matches = list(re.finditer(r"(?m)^(\d{2})\. ", section))
        task_ids = [int(m.group(1)) for m in task_matches]
        require(task_ids == list(range(1, 11)), f"Phase {phase.group(1)} task IDs are {task_ids}, expected 01..10")
        task10_start = task_matches[9].start()
        next_exit = section.find("Exit gate:", task10_start)
        task10 = section[task10_start: next_exit if next_exit >= 0 else len(section)]
        require("PHASE COMPLETENESS SWEEP" in task10, f"Phase {phase.group(1)} task 10 is not the completeness sweep")
        require("Exit gate:" in section, f"Phase {phase.group(1)} has no exit gate")
        total_tasks += len(task_ids)
    require(total_tasks == 1000, f"Expected 1,000 source tasks; found {total_tasks}")
    require("END OF 100-PHASE MASTER BUILD PLAN" in plan, "Extracted plan is missing its end marker")

    # Every requirement must be uniquely and completely traceable.
    baseline_ids = re.findall(r"(?m)^\| (REQ-[A-Z0-9-]+) \|", baseline)
    require(len(baseline_ids) == len(set(baseline_ids)), "Requirement IDs are duplicated in the baseline table")
    with TRACEABILITY.open(encoding="utf-8", newline="") as f:
        reader = csv.DictReader(f)
        expected_fields = {
            "requirement_id", "priority", "primary_phases", "verification_test_id",
            "acceptance_evidence", "deliverable", "dependencies",
        }
        require(set(reader.fieldnames or []) == expected_fields, "Traceability CSV header does not match the contract")
        rows = list(reader)
    trace_ids = [row["requirement_id"] for row in rows]
    require(len(trace_ids) == len(set(trace_ids)), "Requirement IDs are duplicated in traceability.csv")
    require(set(trace_ids) == set(baseline_ids), "Baseline and traceability requirement IDs differ")
    for row in rows:
        require(row["priority"] in {"P0", "P1", "P2"}, f"Invalid priority for {row['requirement_id']}")
        for field in ("primary_phases", "verification_test_id", "acceptance_evidence", "deliverable", "dependencies"):
            require(bool(row[field].strip()), f"{row['requirement_id']} is missing {field}")

    # Required Phase 01 subject areas and explicitly recorded blockers.
    for phrase in (
        "Product definition and launch boundary", "Personas, roles, and journeys",
        "Definition of a working feature", "Functional and quality requirements",
        "Proposed support, input, and performance envelope", "Licensing baseline proposal",
        "Privacy, security, and legal acceptance", "Phase 01 completion mapping",
        "not yet owner-approved", "proposed baselines", "brings its real CAD window forward",
    ):
        require(phrase in baseline, f"Baseline is missing required topic: {phrase}")
    decision_ids = re.findall(r"(?m)^\| (DEC-\d{3}) \|", decisions)
    require(decision_ids == [f"DEC-{i:03d}" for i in range(1, 15)], "Open decision register must contain DEC-001..DEC-014 in order")
    for phrase in ("Debian GNU/Linux 12", "dotnet", "RhinoCommon", "Visual Studio", "No Rhino executable/application was found"):
        require(phrase in environment, f"Environment assessment is missing evidence: {phrase}")

    # Tracker must provide all 100 phase rows and all 1,000 individual task rows.
    summary_ids = re.findall(r"(?m)^\| P(\d{3}) \|", tracker)
    require(summary_ids == [f"{i:03d}" for i in range(1, 101)], "Tracker must contain ordered P001..P100 summaries")
    task_ids = re.findall(r"(?m)^\| (P\d{3}-T\d{2}) \|", tracker)
    expected_task_ids = [f"P{phase:03d}-T{task:02d}" for phase in range(1, 101) for task in range(1, 11)]
    require(task_ids == expected_task_ids, f"Tracker task rows are incomplete/out of order ({len(task_ids)} found)")
    allowed_statuses = {"Not Started", "In Progress", "Blocked", "In Review", "Complete"}
    for line in tracker.splitlines():
        if re.match(r"^\| P\d{3}-T\d{2} \|", line):
            cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
            require(len(cells) == 9, f"Malformed tracker task row: {line}")
            require(cells[2] in allowed_statuses, f"Invalid task status {cells[2]!r}")
            # All required operational columns must have a value, using an
            # em dash when work/evidence is not yet available.
            require(all(cell for cell in cells[3:]), f"Tracker row has an empty required field: {line}")
    require("Phase 001 (PDF-derived plan)" in tracker and "**P001 status:** Blocked" in tracker, "PDF-plan P001 must remain separately blocked")
    require("request-specific Project Foundation Phase 01 is In Progress" in tracker,
            "Request-specific Phase 01 must remain in progress with external work pending")
    require(".NET build" in tracker and "Rhino 8" in tracker, "Current blockers must be explicit in tracker")

    print(f"PASS: authoritative plan extraction — {len(phases)} phases, {total_tasks} numbered tasks, 100 completeness sweeps")
    print(f"PASS: requirements traceability — {len(rows)} unique requirements with priorities, tests, evidence, phases, and deliverables")
    print("PASS: Phase 01 baseline — scope, roles, safety, privacy, support targets, and open decisions are present")
    print(f"PASS: phase tracker — {len(summary_ids)} phase summaries and {len(task_ids)} task records")
    print("NOTE: this does not build .NET/WPF, load Rhino, validate Supabase RLS, call providers, or grant legal/manufacturing approval")
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (AssertionError, OSError, csv.Error) as error:
        print(f"FAIL: {error}", file=sys.stderr)
        raise SystemExit(1)
