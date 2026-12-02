# Phase 05 — Jewellery Domain Model & Ring Band Studio

**Report date:** 2026-12-02 (UTC)
**Status:** **AUTHORIZED — IN PROGRESS; NOT BUILD- OR RUNTIME-VERIFIED**
**Addendum (2026-12-02):** The combined repository validator now runs `validate_phase06.py` as well; the envelope advertises protocol minor 3 (ring design operations), while the minor-2 floor for typed jewellery operations is unchanged. See `Phase-06-Report.md`.
**Branch:** `arena/1175af4c-jj-jewel-cad` (active)
**Base commit:** `491d4e8a13e3e0c01bbee9f744632b108cf0cc31`

## Scope and tracking boundary

This is the user-requested **request-specific Phase 05**: the jewellery domain foundation, typed ring-band operations over the Phase 04 IPC bridge, a genuine RhinoCommon ring-solid geometry engine, and a customer-app ring band studio. The user separately authorized this work while request-specific Phases 01–04 remain in progress. That authorization does not mark those earlier phases complete.

Do not conflate this work with the PDF-derived tracker: **P021** is “Jewellery domain model and measurement rules” and **P022** is “Ring design library”; this phase is not those PDF-plan phases and does not change any PDF-plan status. **Phase 06 was not authorized at the time this report was written; it has since been separately authorized and is in progress (see `Phase-06-Report.md`).** This report does not complete, rename, or change the status of any PDF-plan phase or waive the separate P001 gate.

## Source work present

- **Domain foundation:** unit-normalized `Length` (mm canonical, explicit conversions for cm/m/in/ft), `LengthUnitConverter`, `ModellingPrecision`, ISO circumference/US-Canada `RingSize` conversions, `JewelleryProfileDefinition` (flat, rounded, round, half-round, square, rectangular, oval, tapered, bounded self-intersection-checked custom closed profiles), `RingBandParameters` with persisted display name and parameter version, `JewelleryDesign`/`JewelleryDesignComponent` aggregates with stable component IDs, fingerprints, and regeneration status, and `JewelleryModellingRequest`/`JewelleryModellingResult` (typed operation, document/revision binding, one-time approval tokens, `OutcomeKnown` uncertainty reporting, partial-geometry failure reporting).
- **Typed IPC at protocol minor 2:** `jewellery.operation.execute` is negotiated only at minor ≥ 2 on both endpoints (client refuses pre-minor-2 peers; dispatcher rejects pre-minor-2 requests with `ipc.feature.unavailable`). JSON serializers omit null members. The typed `RhinoJewelleryRequest` carries create/regenerate/inspect ring-band operations only — no scripts, no arbitrary command text, no `DeleteComponent`. The response union carries `RhinoJewelleryResult` with geometry references and validation issues; response arrays are defensively cloned.
- **Rhino plugin:** `RhinoRingBandGeometryEngine` validates the section polygon (bounds, degenerate edges, non-zero area, non-self-intersection) and revolves it around the ring axis into a Rhino Brep, requiring a closed solid with finite positive volume. `RhinoJewelleryCommandService` performs document/revision binding, one-time approval replay protection (bounded in-memory cache), full parameter validation against the active document tolerance/unit system, parameter persistence in in-object versioned user strings (schema version, parameter version, JSON payload, SHA-256 fingerprint), and staged replacement that adds the validated Brep first and removes the previous component only after the new solid exists — deleting the staged object and reporting partial-failure state if the swap cannot complete. The dispatcher also refuses jewellery mutations lacking a valid one-time approval identifier before reaching the handler (defense in depth; the typed payload validation and service replay cache still apply). Failures preserve the last valid geometry and report geometry references and validation issues.
- **Dispatch and composition:** `RhinoIpcDispatcher.ExecuteJewellery`, an explicit `RhinoCommandRegistry` entry (read ops unapproved; mutations carry the service-side one-time approval check), `JJJewelCadPlugin` service registration, and `DocumentRevisionTracker` recording of create/regenerate/partial-failure events.
- **Desktop client:** `NamedPipeRhinoClient` maps `JewelleryModellingRequest` to/from typed IPC, distinguishes a confirmed failure from an uncertain transport outcome (`OutcomeKnown = false` on timeout/IO/JSON/validation ambiguity), enforces a 30-second lifetime for jewellery calls, and is registered in DI as `IRingBandModellingService`.
- **Customer app:** the customer WPF workspace gains a *Ring band studio* in the center pane (design/component identity with GUID generation, display name, inner diameter/width/thickness in millimetres, eight typed profile kinds with taper only for tapered, live ring-size readout, domain preflight validation, explicit confirmation dialog showing the target document and revision before any mutation, and approval-token creation). The tool library exposes *Create ring band*, *Regenerate ring band*, and *Inspect ring band* as runnable items; the former "Ring shank generator — not implemented" entry is gone. Results are reported only from genuine Rhino operation outcomes, including explicit uncertainty after lost responses. `CustomerMainViewModel` is now `partial` (`CustomerMainViewModel.RingBand.cs`).
- **Tests authored (not executed):** domain request/result invariants, display-name/parameter-version persistence, geometry-change reference requirements, ring-size conversions (existing), component fingerprint/upsert behavior (existing), IPC protocol minor gating, typed payload shape rules, custom-profile rejection cases, and frame codec coverage.

## Security and implementation limitations

- Approval identifiers are shape-checked (64 hex) and replay-cached in memory (1,024 entries); they are workflow safeguards, **not** signed authorization evidence. The cache is not persisted across plugin restarts.
- A lost IPC response after a mutation leaves the client unable to know the outcome; `JewelleryModellingResult.OutcomeKnown = false` instructs callers to refresh Rhino state before retrying. There is no automatic retry of mutations.
- Ring-band mutation is a Rhino-document operation inside an undo record, not a desktop transaction; cancellation after Rhino begins cannot be rolled back by pipe cancellation. Undo behavior must be verified in Rhino.
- Parameters persist inside Rhino object user strings (bounded JSON + fingerprint), not in a database; tampering is detected by fingerprint/version checks and refuses regeneration rather than "fixing" state silently.
- Document IDs are Rhino runtime serial numbers, valid only for the live session.
- The client sends parameters in millimetres; the plugin re-validates against the active document unit system and tolerance and never changes document settings.
- No ring/gem/other Phase 06 scope is included.
- `net8.0` plugin target and all RhinoCommon symbols remain unverified against an installed Rhino 8 service release; no actual Rhino document, Brep, undo record, or IPC round-trip has been exercised in this sandbox.
- Ring-size display conversions are informational; the persisted inner diameter is authoritative.

## Verification record

| Check | Current result | Evidence / limitation |
|---|---|---|
| Repository combined static validators | PASS | `python3 tools/validate_repository.py` ran `validate_phase01.py`…`validate_phase05.py` and `validate_project_foundation.py`; all passed. These checks are repository-only. |
| Phase 05 standalone validator | PASS | `python3 tools/validate_phase05.py` passed the typed protocol/source inventory and wiring checks. |
| Python validator syntax | PASS | `python3 -m py_compile tools/validate_phase03.py tools/validate_phase04.py tools/validate_phase05.py tools/validate_repository.py` passed. |
| XML/XAML project parsing | PASS | All `.csproj` and `.xaml` files parse as XML; `MainWindow.xaml` and themes parse. |
| C# static syntax parse | PASS (not a compiler) | A tree-sitter C# grammar pass over 215 files reported no syntax errors; this does **not** resolve types, overloads, or RhinoCommon signatures and is not a build. |
| Whitespace/control-character and Markdown link scan | PASS | No control characters; docs local links resolve. |
| .NET build and C# tests | Not run; toolchain unavailable | `dotnet`, MSBuild, C# compilers, Mono, Windows/WPF, Rhino 8, and RhinoCommon were not found (Debian 12 sandbox). Do not interpret source/test presence as a pass. |
| Rhino plugin load / live IPC / ring solid / undo / parameter persistence | Not run; qualified host unavailable | Requires Windows and an installed Rhino 8 build with its matching RhinoCommon assembly. |

## Remaining work and acceptance

1. Rerun `python3 tools/validate_repository.py` after subsequent edits and keep this record accurate.
2. Build the solution and C# tests on a qualified Windows host; record SDK, Windows, Rhino, and RhinoCommon versions and exit codes.
3. Compile and load the plugin in Rhino 8; verify `JJCADDESKSTATUS`, negotiation at minor 2, session/version/correlation handling, and that pre-minor-2 peers are refused for jewellery operations.
4. In a real document, verify ring band creation (all eight profiles), regeneration with staged replacement, inspect readback and fingerprint integrity, refusal on ambiguous/locked/invalid existing components, and undo as one action per operation.
5. Verify failure handling: invalid profile (self-intersecting custom section), tolerance breach, parameter-fingerprint tamper, lost response (`OutcomeKnown=false`), cancellation before vs. after Rhino begins, and plugin restart replay behavior.
6. Verify the customer UI: ring studio validation messages, confirmation content, live readout, DPI at multiple scales, keyboard access, and that no UI-only geometry is presented as Rhino data.
7. Complete and record remaining Phase 01–04 evidence in `Previous-Phases-Outstanding-Work.md`; those phases remain in progress. **Do not begin Phase 06 without its own separate authorization.**

This report is an implementation/status record, not a completion certificate, build report, Rhino compatibility proof, security approval, or manufacturing acceptance.
