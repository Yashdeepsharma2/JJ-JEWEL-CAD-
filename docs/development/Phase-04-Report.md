# Phase 04 — Rhino 8 Integration Engine & CAD Communication Bridge

**Report date:** 2026-12-01 (UTC)
**Status update (2026-12-02):** The user separately authorized request-specific Phase 05 (jewellery domain model & ring band studio); see `Phase-05-Report.md`. This Phase 04 report is unchanged except for that status note and the updated combined-validator description: `tools/validate_repository.py` now runs `validate_phase05.py` as well, and the combined result passed on 2026-12-02. Phase 04 itself remains in progress and is not build- or runtime-verified. The earlier "Do not begin Phase 05" instruction in the remaining-work list is superseded by that separate authorization; Phase 06 still requires its own authorization.
**Status:** **AUTHORIZED — IN PROGRESS; NOT BUILD- OR RUNTIME-VERIFIED**
**Branch:** `arena/1175af4c-jj-jewel-cad` (active)
**Base commit:** `491d4e8a13e3e0c01bbee9f744632b108cf0cc31`

## Scope and tracking boundary

This is the user-requested **request-specific Phase 04**: a typed desktop-to-Rhino 8 communication bridge and source-level integration engine. The user explicitly authorized it to proceed while request-specific Phases 01–03 remain in progress. That authorization does not mark those earlier phases complete.

Do not conflate this work with the PDF-derived tracker: **P004** is “Shared domain and contracts foundation,” while Rhino SDK/plugin work appears later (including **P009**). This report does not complete, rename, or change the status of any PDF-plan phase or waive the separate P001 gate. ~~Phase 05 has not started.~~ (Superseded 2026-12-02: the user separately authorized request-specific Phase 05; see `Phase-05-Report.md`.)

## Source work present

- **Typed protocol contracts:** hello negotiation, selected major/minor version, per-connection session ID, request/correlation IDs, operation, document revision, deadline, typed payload union, bounded errors, rejection of unknown JSON members, and a 4-byte big-endian length-prefixed JSON codec.
- **Desktop named-pipe client:** `NamedPipeRhinoClient` uses current-user pipe options, advertises the supported protocol range, validates the returned version/session/request/correlation, bounds frame sizes and request timeouts, clears temporary frame buffers, and maps typed document/object/selection/change/geometry results to application/domain services.
- **Rhino listener and dispatcher:** one current-user named-pipe server instance handles one hello and one request per connection. An explicit command registry routes document snapshot/list, object list/inspection, selection get/set, document changes, and typed geometry operations; arbitrary script/command execution is not forwarded.
- **Rhino document operations:** snapshots include document identity, revision, units, absolute tolerance, modification state, active state, and basename only; object summaries expose metadata/bounds rather than geometry bytes; selection and bounded change-feed requests are implemented.
- **Geometry safeguards:** point, sphere, and line requests are allow-listed and bounded. Mutations target the exact document ID and expected revision, require a one-time plan-step approval token, check line separation against document tolerance, and require an undo record before creation. Plugin-side approval IDs are shape-checked and replay-cached in memory; they are not signed authorization evidence.
- **Revision tracking/lifecycle:** `DocumentRevisionTracker` subscribes to document, object, property, and selection events; it maintains a bounded non-persistent change feed. `JJJewelCadPlugin` enforces a Rhino 8 major-version host, composes plugin-scoped services, starts/stops tracker and server, and exposes `JJCADDESKSTATUS`.
- **Diagnostics:** the local JSON-lines logger stores bounded event metadata under per-user LocalAppData, keeps exception type but not message/stack or IPC payload, rotates a backup, and treats write failure as best-effort.
- **Review corrections and tests:** the desktop rejects a server-selected version outside its advertised range; both endpoints reject unknown JSON members; geometry is refused if Rhino cannot open an undo record; and the replacement-event handler uses `RhinoReplaceObjectEventArgs` from the inspected Rhino 8 sample. C# protocol tests cover the advertised version range, unknown payload members, framing, and typed contracts; line-domain coverage is present. Rhino geometry/undo behavior has no runtime test evidence. All authored C# tests remain unexecuted.

## Security and implementation limitations

- `PipeOptions.CurrentUserOnly` is a same-Windows-user boundary, **not** process identity attestation or mutual cryptographic authentication. The client/server nonces are fields in the protocol; they are not currently used to authenticate either peer.
- Approval IDs are not cryptographically verified by the plugin. The in-memory replay cache is limited to 1,024 entries and is not persisted across plugin restart. These are safeguards around the workflow, not an authorization system.
- A synchronous mutation cannot be rolled back by pipe cancellation after it starts. A lost response can leave the client uncertain; callers must refresh before any new approval and must not blindly replay.
- Document IDs use Rhino runtime serial numbers and are valid only for the live document session. The tracker seeds the active document at startup and observes lifecycle events after startup; pre-existing non-active documents may not be present in its initial known-document set until discovered by an event or other access.
- The change feed is bounded (2,048 events, 64 object IDs per event) and in-memory only. It is not a durable audit log or cryptographic document hash.
- The selected `net8.0` target and all RhinoCommon symbols remain unverified against an installed Rhino 8 service release. No actual Rhino document or geometry operation has been exercised in this sandbox.

## Verification record

| Check | Current result | Evidence / limitation |
|---|---|---|
| Repository combined static validators | PASS | `python3 tools/validate_repository.py` ran `validate_phase01.py`, `validate_phase02.py`, `validate_phase03.py`, `validate_phase04.py`, and `validate_project_foundation.py`; all passed (2026-12-01). As of 2026-12-02 the same command also runs `validate_phase05.py`; the combined run passed again on 2026-12-02. These checks are repository-only. |
| Phase 04 standalone validator | PASS | `python3 tools/validate_phase04.py` passed source inventory, operation/schema fixtures, 18 semantic counterexamples, and static scenario checks. Full JSON Schema instance validation was skipped because `python-jsonschema` is not installed; no product dependency was added. |
| Python validator syntax and whitespace | PASS | `python3 -m py_compile` passed for the edited validators. A repository source/document whitespace/control-character scan passed; `git diff --check` also returned success, but the current tree is untracked so that command alone does not inspect file contents. |
| .NET build and C# tests | Not run; toolchain unavailable | `dotnet`, MSBuild, C# compilers, Mono, Windows/WPF, Rhino 8, and RhinoCommon were not found. Do not interpret source/test presence as a pass. |
| Rhino plugin load / live IPC / document / geometry / undo | Not run; qualified host unavailable | Requires Windows and an installed Rhino 8 build with its matching RhinoCommon assembly. |
| Security and IPC runtime tests | Not run | Same-user pipe access, peer trust, disconnect ambiguity, frame limits, cancellation, replay, and event behavior require Windows/Rhino testing. |

## Remaining work and acceptance

1. The repository validators and static whitespace/source review passed on this tree; rerun them after any subsequent changes and record any changed result here.
2. Build the solution and C# tests on a qualified Windows host; record .NET SDK, Windows, Rhino, and RhinoCommon versions and the build/test exit codes.
3. Compile and load the plugin in Rhino 8; verify lifecycle, all registered event signatures, named-pipe negotiation, and exact session/version/correlation handling.
4. Test multiple documents, active/non-active targeting, open/close/property/object/selection changes, object paging/inspection, selection modes, and feed truncation.
5. Test approved point/sphere/line creation, exact document/revision binding, tolerance checks, undo record failure and undo behavior, redraw, approval replay, cancellation/disconnect ambiguity, and plugin restart.
6. Review Windows named-pipe security and diagnostics on the actual host; no user CAD payload, credentials, or exception contents may enter logs.
7. Complete and record remaining Phase 01–03 evidence in `Previous-Phases-Outstanding-Work.md`. Keep those phases in progress until their own exit criteria are satisfied. ~~Do not begin Phase 05.~~ (Superseded 2026-12-02: Phase 05 was separately authorized and is tracked in `Phase-05-Report.md`; Phase 06 still requires its own authorization.)

This report is an implementation/status record, not a completion certificate, build report, Rhino compatibility proof, security approval, or manufacturing acceptance.
