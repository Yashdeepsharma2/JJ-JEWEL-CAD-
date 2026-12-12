#!/usr/bin/env python3
"""Validate tracker integrity; production is blocked until all tasks AND reviewed acceptance pass.
A supplied acceptance receipt is an operator attestation, not runtime evidence verification.
"""
import argparse
import json
import re
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
GATES = {"native_same_exe", "manual_accessibility_e2e", "clean_install_upgrade_rollback", "signed_packages", "backend_rls_backup_restore", "provider_privacy", "security_review", "support_incident_rollback", "release_documentation"}


def review(text, receipt, source):
    headings = re.findall(r"^## Phase (\d{3}) —", text, re.M)
    if len(headings) != 100 or set(headings) != {f"{p:03}" for p in range(1, 101)}:
        raise ValueError("Tracker must contain exactly 100 unique phase headings")
    rows = re.findall(r"^\| (\d{3}\.\d{2}) \| ([^|\r\n]+)\|", text, re.M)
    expected = {f"{p:03}.{t:02}" for p in range(1, 101) for t in range(1, 11)}
    if len(rows) != 1000 or {r[0] for r in rows} != expected:
        raise ValueError("Tracker must contain each of the 1000 task IDs exactly once")
    # Each task must occur under its own heading, not just appear somewhere in the file.
    current = None
    for line in text.splitlines():
        heading = re.match(r"^## Phase (\d{3}) —", line)
        if heading:
            current = heading[1]
        task = re.match(r"^\| (\d{3})\.\d{2} \|", line)
        if task and task[1] != current:
            raise ValueError("Task filed under the wrong phase")
    pending = [task for task, status in rows if status.strip() != "COMPLETE"]
    blockers = []
    if pending:
        blockers.append(f"{len(pending)} task statuses are not COMPLETE")
    if not isinstance(receipt, dict) or receipt.get("schema") != 1 or receipt.get("sourceSha") != source:
        blockers.append("Missing/invalid current-source acceptance receipt")
    else:
        gates = receipt.get("gates")
        if not isinstance(gates, dict) or set(gates) != GATES:
            blockers.append("Acceptance receipt must cover every named release gate")
        else:
            for name, gate in sorted(gates.items()):
                if not isinstance(gate, dict) or gate.get("status") != "passed" or not isinstance(gate.get("evidence"), str) or not gate["evidence"].startswith("https://") or not isinstance(gate.get("reviewer"), str) or not gate["reviewer"].strip():
                    blockers.append(f"Acceptance missing: {name}")
        if type(receipt.get("unresolvedHighCritical")) is not int or receipt["unresolvedHighCritical"] != 0:
            blockers.append("Unresolved high/critical defects not explicitly zero")
    return {"schema": 1, "sourceSha": source, "productionReady": not blockers, "taskCount": len(rows), "pendingTaskCount": len(pending), "blockers": blockers, "notice": "Tracker/attestation policy only; does not verify remote evidence, signatures, geometry or runtime. Development artifacts are not production acceptance."}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--production", action="store_true")
    parser.add_argument("--receipt", type=Path)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    source = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    receipt = json.loads(args.receipt.read_text(encoding="utf-8")) if args.receipt else None
    result = review((ROOT / "docs/plan/phase-tracker.md").read_text(encoding="utf-8"), receipt, source)
    modified = bool(subprocess.check_output(["git", "status", "--porcelain"], cwd=ROOT, text=True).strip())
    result["sourceModified"] = modified
    if modified:
        result["productionReady"] = False
        result["blockers"].append("Working tree differs from the acceptance source revision")
    rendered = json.dumps(result, indent=2) + "\n"
    if args.output:
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(rendered, encoding="utf-8")
    print(rendered, end="")
    return 1 if args.production and not result["productionReady"] else 0


if __name__ == "__main__":
    raise SystemExit(main())
