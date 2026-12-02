#!/usr/bin/env python3
"""Validate Phase 02 architecture artifacts without claiming a product build."""
from __future__ import annotations

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
ARCH = ROOT / "docs/architecture/README.md"
DECISIONS = ROOT / "docs/decisions"
TRACKER = ROOT / "docs/plan/phase-tracker.md"

ADR_FILES = [
    "ADR-0001-modular-boundaries.md",
    "ADR-0002-dotnet-rhinocommon-target.md",
    "ADR-0003-wpf-mvvm-di.md",
    "ADR-0004-rhino-connected-window.md",
    "ADR-0005-local-ipc.md",
    "ADR-0006-ai-adapters.md",
    "ADR-0007-supabase-boundary.md",
    "ADR-0008-operations-and-secrets.md",
]


def require(condition: bool, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def main() -> int:
    architecture = ARCH.read_text(encoding="utf-8")
    tracker = TRACKER.read_text(encoding="utf-8")
    mermaid_count = architecture.count("```mermaid")
    require(mermaid_count == 4, f"Expected context/container/component/deployment diagrams; found {mermaid_count} Mermaid diagrams")

    for phrase in (
        "## 2. System context", "## 3. Container and deployment view",
        "### Deployment diagram", "## 4. Component and dependency boundaries",
        "Rhino 8 plus RhinoCommon", "Authenticated local IPC",
        "Supabase PostgreSQL with RLS", "Consent-gated HTTPS",
        "C# WPF", "HttpClient", "current-user ACL", "public/publishable",
        "service-role", "RLS", "Windows DPAPI", "Do not reparent Rhino windows",
        "foreground primary CAD window", "side-by-side or on demand",
    ):
        require(phrase in architecture, f"Architecture baseline is missing: {phrase}")

    adr_contents: dict[str, str] = {}
    required_sections = (
        "## Context", "## Decision", "## Alternatives considered", "## Rationale",
        "## Consequences", "## Migration path",
    )
    for filename in ADR_FILES:
        path = DECISIONS / filename
        require(path.is_file(), f"Missing ADR: {filename}")
        text = path.read_text(encoding="utf-8")
        adr_contents[filename] = text
        for section in required_sections:
            require(section in text, f"{filename} is missing {section}")
        require("**Status:**" in text and "**Date:** 2026-12-01" in text, f"{filename} needs a status and date")
        require(any(section in text for section in ("## Verification", "## Missing evidence", "## Missing input", "## Acceptance evidence")), f"{filename} has no verification/next-step section")

    target_adr = adr_contents["ADR-0002-dotnet-rhinocommon-target.md"]
    target_lower = target_adr.lower()
    require("user-selected implementation targets" in target_lower, "ADR-0002 must record the user-selected implementation targets")
    require("net10.0-windows" in target_adr and "net8.0" in target_adr, "Both selected Windows/Rhino target frameworks must be recorded")
    require("explicitly accepted" in target_lower and "lifecycle risk" in target_lower, "The accepted .NET 8 lifecycle risk must remain explicit")
    require("net7.0-windows;net48" in target_adr, "Preliminary Rhino 8 sample TFMs must be recorded")
    require(".NET 8 ended on 2026-11-10" in target_adr or "support for .NET 8 ended on 2026-11-10" in target_adr, "The current Rhino 8 runtime lifecycle conflict must be recorded")
    require("deprecated" in target_lower and "net48" in target_lower, "The Rhino 8 .NET Framework fallback risk must be recorded")
    require("compatibility remains unverified" in target_lower, "Selected targets must not be presented as verified compatibility")
    require("dotnet/core/blob/" in target_adr and "rhino-developer-samples/blob/" in target_adr, "Framework evidence must link to pinned GitHub source revisions")
    rhino_ui_adr = adr_contents["ADR-0004-rhino-connected-window.md"]
    require("user-confirmed product direction" in rhino_ui_adr.lower(), "Rhino-primary window choice must be recorded")
    require("foreground primary CAD window" in rhino_ui_adr, "Rhino must be the selected primary CAD window")
    require("WPF companion" in rhino_ui_adr, "Separate WPF companion must remain in the architecture")
    require("reparent" in rhino_ui_adr.lower(), "Unsupported Rhino window hacks must be rejected")
    require("named pipes" in adr_contents["ADR-0005-local-ipc.md"].lower(), "IPC decision is missing")
    require("allow-listed" in adr_contents["ADR-0006-ai-adapters.md"], "AI tool allow-list boundary is missing")
    require("HttpClient" in adr_contents["ADR-0006-ai-adapters.md"], "AI REST client boundary is missing")
    require("RLS" in adr_contents["ADR-0007-supabase-boundary.md"], "Supabase RLS boundary is missing")
    require("service-role" in adr_contents["ADR-0007-supabase-boundary.md"], "Supabase service-role boundary is missing")
    require("DPAPI" in adr_contents["ADR-0008-operations-and-secrets.md"], "OS-backed secret handling is missing")
    require("telemetry" in adr_contents["ADR-0008-operations-and-secrets.md"].lower(), "Telemetry policy is missing")

    require("Phase 001 (PDF-derived plan)" in tracker and "**P001 status:** Blocked" in tracker, "PDF-plan P001 must remain separately blocked")
    require("request-specific Project Foundation Phase 01 is In Progress" in tracker,
            "Request-specific Phase 01 status must be distinguished from PDF-plan P001")
    p2_summary = re.search(r"(?m)^\| P002 \|[^\n]+", tracker)
    require(p2_summary is not None, "Tracker has no P002 summary")
    require("Not Started" not in p2_summary.group(0), "Phase 02 work was created but tracker still says Not Started")
    p2_rows = re.findall(r"(?m)^\| P002-T\d{2} \|[^\n]+", tracker)
    require(len(p2_rows) == 10, f"Expected ten P002 task rows; found {len(p2_rows)}")
    require(any("Blocked" in row for row in p2_rows), "P002 must show unresolved SDK/build blocker")

    print(f"PASS: architecture diagrams — {mermaid_count} Mermaid diagrams (context, containers, deployment, components)")
    print(f"PASS: architecture decisions — {len(ADR_FILES)} ADRs with context, choice, alternatives, rationale, consequences, migration, and verification")
    print("PASS: user-selected WPF/Rhino targets and .NET lifecycle risk are recorded without claiming compatibility")
    print("PASS: security boundaries — Rhino IPC, typed AI tools, Supabase RLS/server secrets, DPAPI, consent, and telemetry are recorded")
    print("PASS: tracker — PDF-plan P001 remains Blocked, request-specific Phase 01 has pending work, and Phase 002 has ten task records")
    print("NOTE: this validates architecture documents only; no .NET/WPF/Rhino/Supabase-policy/provider integration build was run")
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (AssertionError, OSError) as error:
        print(f"FAIL: {error}", file=sys.stderr)
        raise SystemExit(1)
