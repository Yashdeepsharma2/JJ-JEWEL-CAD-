# JJ-JEWEL-CAD Product Requirements Baseline

**Baseline:** 0.2 (derived draft; primary-window preference recorded)
**Date:** 2026-12-01 (UTC)
**Authority:** `JJ-JEWEL-CAD_100_Phases_10-15_Tasks_Each.pdf`
**Status:** In Review — user confirmed Rhino 8 as the primary CAD window with a WPF companion, but the full baseline is not yet owner-approved; platform/API/legal decisions listed in `docs/requirements/open-decisions.md` remain open.

This document converts the supplied master plan and product request into testable requirements. It is a requirements baseline, not evidence that any implementation, vendor compatibility, licence, API, price, or test result has been verified. The source PDF remains authoritative if there is a conflict. No proprietary MatrixGold code, icons, libraries, or protected assets may be copied.

## 1. Product definition and launch boundary

JJ-JEWEL-CAD is a Windows jewellery-design workstation consisting of a customer WPF application (`JJ-JEWEL-CAD.exe`), a separately secured owner WPF application (`JJ-JEWEL-OWNER.exe`), and a Rhino 8 plugin using the genuine RhinoCommon geometry/document APIs. The desktop applications coordinate AI requests, structured design plans, a real Rhino document, local project data, and optional Supabase-backed accounts/licensing/storage. The Rhino plugin—not a browser canvas, preview mesh, or simulated viewport—must perform CAD operations.

### Launch scope (P0 unless stated otherwise)

- A working customer desktop shell, a separate owner/admin executable, and an installable Rhino 8 plugin.
- A genuine Rhino 8 document/viewport connection; supported file lifecycle operations; typed, allow-listed modelling commands; progress, cancellation, validation, and recovery.
- An AI Workspace with independently selectable provider/model for supported task categories, multiple reference inputs, an editable brief and plan, human-controlled stepwise execution, correction, and explicit model synchronisation.
- Original, editable jewellery-domain components/libraries and dimension/geometry checks. Generated meshes and AI suggestions are not declared manufacturing-ready.
- Supabase PostgreSQL/Auth/Storage and trusted server-side licensing operations, protected by migrations, least privilege, and Row Level Security (RLS). The service-role key must never ship in either executable.
- Machine-bound licence activation, owner plan/key/device operations, signed offline entitlements, expiry/clock checks, and online reconciliation.
- Safe import and export of the formats that pass the compatibility and security qualification gates below; automated tests, integration tests on real Rhino 8, installers, and operator/user documentation.

Provider-specific AI and 3D-generation integrations are capability-gated deliverables, not a promise that every named provider/model will be available in every release. Each integration is enabled only after API availability, licence/commercial rights, quota/pricing, hardware, and data-handling terms have been checked and recorded. Credentials are supplied/configured by the customer or owner; none are embedded in the product.

### Explicit exclusions

- No claim that AI-created geometry, meshes, stone seats, prongs, wall thickness, or settings are safe for manufacture, casting, or sale without qualified human review.
- No unrestricted execution of model-generated C#, Python, RhinoScript, shell commands, or other code. Any scripting capability is out of scope unless a separately reviewed sandbox is proven safe; the default is typed tools only.
- No fake Rhino viewport, canned AI response, demo-only workflow, mock-only production path, or visible control with no real action.
- No replacement for a valid Rhino 8 licence or unsupported Rhino embedding/window-manipulation hacks.
- No claim of free AI inference, free commercial use, fixed pricing, fixed quota, or guaranteed availability without current provider evidence.
- No remote revocation while a device is completely disconnected; revocation is applied the next time the client can reconcile with the trusted backend.
- No payment collection, public multi-tenant CAD collaboration, macOS/Linux customer application, Windows ARM support, or automatic manufacturing/CAM output in the initial launch baseline unless added through an approved change.

## 2. Personas, roles, and journeys

| Persona / role | Permissions and boundary | Representative journey |
|---|---|---|
| Jewellery CAD designer / customer | Owns local design files and AI-provider credentials; chooses when references leave the machine; approves plans and geometry changes. | Open or create a Rhino document; add multiple references and a brief; inspect extracted assumptions/dimensions; answer questions; edit and approve a plan; approve each modelling step; review geometry/warnings; manually edit in Rhino; Sync Model; re-plan; save/export. |
| Product owner / administrator | Uses the separate owner application and authenticated owner role; manages plans, licences, device resets, expiry, suspension/revocation, reports, and audit history. | Sign in; create or update a plan; issue a licence; bind/reset a device; inspect status/audit trail; renew, suspend, or revoke; export a redacted support report. |
| Support operator | Least-privilege support role, if enabled; no default access to design content, API secrets, or owner-only licence mutations. Customer explicitly chooses whether to share a diagnostic bundle. | Receive a user-approved, redacted diagnostic package; troubleshoot connection/activation; escalate privileged changes to an owner. |

A role is not considered implemented merely because a screen is hidden: every privileged action must be authorised by the trusted backend and verified by automated permission-boundary tests.

## 3. Definition of a working feature

A release feature is **working** only when its advertised path performs the real operation against its intended dependency, validates input, handles success/cancel/offline/error states, records safe diagnostics, has automated tests (and a real-dependency integration test where applicable), and is documented. A mock may be used in a test seam only; it cannot be the only implementation. A disabled, unverified third-party integration must be labelled unsupported/not configured and must not masquerade as available.

## 4. Functional and quality requirements

Acceptance criteria below are release gates; detailed test cases and phase ownership are maintained in `docs/requirements/traceability.csv` and `docs/plan/phase-tracker.md`.

| ID | Priority | Requirement | Acceptance criteria |
|---|---|---|---|
| REQ-APP-001 | P0 | Deliver the customer application as a distinct C#/.NET WPF executable, with Rhino 8 as the primary CAD window and the WPF application as its companion. | On a qualified Windows PC, the JJ launch flow starts or attaches to Rhino 8 and brings its real CAD window forward; the separate WPF app can run side-by-side or on demand for AI Workspace, settings, files, and Sync Model; the Rhino plugin operates on the actual document/viewport through supported APIs; startup failure does not corrupt data and every action has a real command/test. No viewport embedding or auto-launch behavior is claimed until verified on Rhino 8. |
| REQ-APP-002 | P0 | Deliver a separately secured C#/.NET WPF owner executable. | It has its own authenticated session and role-aware navigation; owner mutations are backend-authorised and audited; customer binaries cannot invoke owner-only actions; login/expiry/unauthorised paths are tested. |
| REQ-RHINO-001 | P0 | Use genuine Rhino 8 and RhinoCommon for modelling and document operations. | A signed/identified plugin loads in a supported Rhino 8 build; a real Rhino document/viewport is discovered; test commands create/query actual Rhino geometry visible in that viewport; integration evidence includes Rhino build and test machine. |
| REQ-RHINO-002 | P0 | Connect desktop and plugin using versioned, authenticated local IPC and a typed allow-list. | Requests are schema-validated, size/time limited, correlated, cancellable, and rejected when malformed, unknown, stale, unauthorised, or from the wrong document; arbitrary model-generated code is never dispatched. |
| REQ-RHINO-003 | P0 | Preserve document safety for geometry edits. | Each operation has preconditions, an undo/checkpoint or explicit non-reversible warning, affected-object IDs, a structured result, and recovery behaviour; locked/hidden/unrelated user objects are not silently overwritten. |
| REQ-AI-001 | P0 | Support multiple provider adapters and individual model selection by task/capability. | Users can configure provider and model independently for vision, reasoning/planning, coding/tool selection, and 3D generation where supported; discovery data has source/verification time; incompatible or stale models are visibly rejected; fallback is opt-in and explained. |
| REQ-AI-002 | P0 | Accept a text brief with multiple labelled image/file references and extract a reviewable design brief. | The UI preserves source labels and ordering; extraction distinguishes observed facts from estimates/assumptions, records dimensions with units/source/confidence, and asks for missing critical inputs before planning. |
| REQ-AI-003 | P0 | Generate an editable dependency-aware plan before changing geometry. | Each plan has typed steps, tool IDs/parameters, dimensions/units, preconditions, postconditions, dependencies, risks, assumptions, expected objects, and rollback points; users can edit/reorder/approve/reject it; no geometry mutates before approval. |
| REQ-AI-004 | P0 | Execute only approved plan steps through safe Rhino tools. | Execution is visibly stepwise; high-impact/destructive actions require a fresh confirmation; users can pause/cancel; validation, progress, result IDs, failures, and recovery are shown; invalid/unknown tool calls fail closed. |
| REQ-AI-005 | P0 | Support natural-language correction, direct manual Rhino edits, and Sync Model. | Manual changes are detected against a document revision; the UI offers adopt/compare/discard rather than overwriting; explicit Sync Model updates context and invalidates stale downstream steps; re-planning is limited to affected steps. |
| REQ-AI-006 | P1 | Make provider failures, usage, and cost uncertainty understandable. | Timeouts, cancellation, invalid credentials, rate limits, quota exhaustion, refusal, and schema errors are distinct; retries obey provider guidance; cost is displayed only from a dated/source-backed price and otherwise shown as unknown. |
| REQ-3D-001 | P1 | Evaluate local and hosted 3D-generation candidates before enabling them. | TRELLIS, Hunyuan3D, Stable Fast 3D, TripoSR, InstantMesh, Meshy, Tripo, Rodin, and replacements have a recorded version, source, API/access status, commercial licence, costs/quotas, hardware/data terms, benchmark, provenance, and jewellery limitations; unsupported candidates stay disabled. |
| REQ-FILE-001 | P0 | Ingest multiple JPG/PNG/WEBP references safely. | Type is detected from content as well as extension; size, dimensions, decode time, and count are bounded; thumbnails are local; originals are preserved; corrupt/duplicate/oversized inputs produce actionable errors. |
| REQ-FILE-002 | P0 | Extract supported PDF, DOCX, and TXT content for user review. | Text/tables retain page/paragraph provenance; scanned-PDF OCR is enabled only with an approved engine/licence; encrypted, malformed, macro-bearing, oversized, and unsupported content is safely rejected or explicitly reported. |
| REQ-FILE-003 | P0 | Inspect/import/export 3DM, STL, OBJ, and STEP/STP through supported Rhino/licensed paths. | Source files are not overwritten by default; units/tolerance and unsupported entities are reported; round-trip fixtures and corrupt/large-file tests pass on a qualified Rhino installation; output format is accurately labelled. |
| REQ-FILE-004 | P0 | Safely ingest ZIP project packages. | Extraction uses an isolated directory; absolute paths, traversal, symlinks/reparse points, duplicate-name collisions, excessive nesting, file counts, compressed/decompressed size, and compression-ratio abuse are rejected before unsafe writes; cleanup is verified. |
| REQ-JEW-001 | P0 | Provide original editable jewellery-domain libraries and parametric workflows. | Ring, gemstone, setting/prong, repeated-stone, pendant, necklace, earring, and bracelet components use versioned schemas and real Rhino geometry; insert/edit/duplicate/save operations are tested; no protected third-party assets are copied. |
| REQ-JEW-002 | P0 | Report CAD and manufacturing-review warnings without overstating certainty. | Validation reports dimensions/units, Brep validity/closure, mesh normals/watertightness, wall-thickness where measurable, clearances, collisions, stone-seat/prong engagement, and export suitability with evidence/severity; uncertain checks say so and require expert review. |
| REQ-LIC-001 | P0 | Manage plan and licence lifecycle from the owner app. | An authorised owner can create plans and secure licence keys; activate, renew, suspend/reactivate, revoke, and retire; inspect history; and export redacted reports; secret material is not recoverable from ordinary list/search screens. |
| REQ-LIC-002 | P0 | Enforce one-PC activation with a privacy-conscious device binding and owner reset. | One active device is enforced server-side; fingerprint inputs are minimised/protected; rebind/reset requires an authorised, audited owner action; hardware/OS reinstall and spoofing limitations are documented and tested. |
| REQ-LIC-003 | P0 | Verify signed offline entitlements and clock rollback policy. | Entitlement claims include issuer, device, plan/features, issue/not-before/expiry and refresh limits; clients verify signatures with a public key; private signing keys stay server-side; expired/invalid claims and rollback are rejected; valid offline behaviour follows the approved policy. |
| REQ-LIC-004 | P0 | Reconcile renewals and revocations online. | Server state is authoritative when reachable; client refresh is bounded and auditable; remote suspension/revocation/plan changes apply at next successful contact; the UI honestly explains that a disconnected device cannot receive a remote revocation. |
| REQ-BE-001 | P0 | Use Supabase PostgreSQL, Auth, Storage, migrations, and trusted functions for backend responsibilities. | Ordered migrations create constraints/indexes and tested policies; authentication/session lifecycle is configured; private files use scoped access/signed URLs; local/CI setup and restore/backup procedures are documented. |
| REQ-BE-002 | P0 | Enforce least privilege and keep privileged keys server-side. | RLS is enabled and tested for every user-owned table/bucket; owner operations validate role server-side; service-role/secret keys are absent from both EXEs, client settings, logs, and release artifacts; negative cross-user tests pass. |
| REQ-SEC-001 | P0 | Protect customer AI-provider credentials locally. | On Windows, API keys are protected with DPAPI or another reviewed OS-backed mechanism scoped to the current user/machine; masked UI, test/rotate/delete, redaction, and corrupted-secret recovery are tested. |
| REQ-SEC-002 | P0 | Protect local desktop-to-Rhino IPC. | Endpoint discovery, caller/session validation, least privilege, timeouts, request IDs, payload limits, cancellation, replay/stale-session handling, and redacted audit events are implemented and fuzz-tested. |
| REQ-SEC-003 | P0 | Treat prompts, documents, archives, meshes, model output, and provider responses as untrusted input. | Parser/resource limits, safe temporary paths, schema validation, allow-listed tool names, no prompt-authorised privilege escalation, cancellation, and security regression tests are present. |
| REQ-SEC-004 | P0 | Keep logs and diagnostics useful without leaking secrets/designs. | API keys, tokens, licence keys, private file contents, and unnecessary personal/device identifiers are redacted; diagnostic bundles are previewable and user-approved; retention/deletion is tested. |
| REQ-PRIV-001 | P0 | Obtain explicit consent before sending designs to an external provider. | Before the first external transfer for a request, show the exact provider/model, data categories/files, known retention/training terms, and user choice; local-only mode never silently falls back externally; revoke/delete controls are available. |
| REQ-NFR-001 | P0 | Define and qualify a support matrix for Windows, .NET, Rhino 8, and hardware. | Release qualification names exact Windows builds, Rhino 8 service release, RhinoCommon/API and .NET target, CPU/RAM/GPU profile, and installer prerequisites, all supported by official vendor documentation and clean-machine tests. |
| REQ-NFR-002 | P0 | Fail gracefully when Rhino, network, provider, storage, or licensing is unavailable. | Offline/unavailable states preserve local files; reconnect is explicit and safe; no lost or silently duplicated operation occurs; recoverable errors have next steps and diagnostics. |
| REQ-NFR-003 | P1 | Support keyboard use, readable contrast, high DPI, and multi-monitor layouts. | Menus, plans, dialogs, status, and primary workflows are operable without a pointer; focus order/labels/contrast are checked; 100%, 150%, and 200% scaling plus mixed-DPI displays are tested. |
| REQ-PERF-001 | P1 | Keep the shell responsive while file, AI, IPC, and geometry work runs. | On the agreed reference workstation, shell cold-start target is <= 5 s excluding Rhino startup; ordinary UI actions target <= 100 ms at p95 while work is active; IPC metadata request/response target is <= 100 ms at p95 for payloads <= 1 MiB. Test harness, percentile calculation, and machine are recorded. External model latency and geometry-kernel operation time are measured separately, not promised. |
| REQ-PERF-002 | P1 | Define a bounded, testable initial project/file envelope. | Qualification profile: <= 10,000 Rhino document objects; <= 500 MiB per 3DM/STEP file; <= 250 MiB per STL/OBJ; <= 2,000,000 mesh triangles per imported asset; <= 20 reference images, <= 25 MiB each and <= 12,000 px per side; PDF <= 100 MiB / 500 pages; DOCX/TXT <= 25 MiB; ZIP <= 200 MiB compressed, <= 1 GiB expanded, <= 500 entries and <= 16 path levels. Values are proposed caps until stress tests on the reference machine pass; all excess inputs fail safely with a clear limit. |
| REQ-OPS-001 | P0 | Package and update both applications and the Rhino plugin. | User and owner installers are distinct; plugin installation follows a documented Rhino-supported path; clean install/upgrade/repair/uninstall/rollback preserve user data as specified; checksums and signing readiness are documented; no release is labelled signed unless a real signing certificate was used. |
| REQ-SUPPORT-001 | P1 | Provide the owner-specified support contact and safe diagnostics. | Owner contact page shows +91 9509095161 (Call/WhatsApp), yashdeep.sharma2@gmail.com, and jivanshijewellery.in.net; exported diagnostics omit secrets and design files unless explicitly selected by the user. |
| REQ-LEGAL-001 | P0 | Respect third-party IP, model licences, terms, and user data obligations. | Dependency/model inventory records version, source, licence, commercial rights, attribution, API terms, and verification date; legally unclear assets/models remain disabled; privacy notice and release terms are reviewed before production claims. |
| REQ-TEST-001 | P0 | Verify software with automated tests and real-dependency integration evidence. | Deterministic domain/security/contract/licensing tests run in CI; real Rhino geometry/plugin/IPC tests run on qualified Rhino 8 Windows hosts; Supabase migrations/RLS tests run against an isolated test project or local stack; provider live tests are opt-in and never use invented credentials; build/test reports identify environment and failures. |
| REQ-TRACE-001 | P0 | Trace every requirement to implementation phases, verification, and deliverables. | Every `REQ-*` ID appears exactly once in the traceability matrix with priority, acceptance evidence, phase mapping, test ID, and deliverable; phase/task statuses and blockers are maintained in the tracker without fabricating completion dates or results. |

## 5. User approval and automation levels

1. **Inspect:** read-only context capture, reference analysis, and validation.
2. **Plan:** produce/edit a proposal; no document mutation.
3. **Approved step:** execute one displayed, typed, precondition-checked step at a time; pause for the next step unless the user explicitly selected a separately validated low-risk batch.
4. **High-impact/destructive:** a separate, immediate confirmation is required even if the parent plan was approved. Cancellation and undo/checkpoint status remain visible.

No level permits model prose or arbitrary generated code to bypass the allow-list. The default for a new session is Inspect/Plan; the default mutation mode is stepwise approval.

## 6. Proposed support, input, and performance envelope

These values make testing measurable; they are **proposed baselines**, not verified vendor limits or tested capabilities. Phase 2 must resolve framework/integration choices against official Rhino 8 documentation; later file, performance, and integration phases must validate or revise these values through a recorded change.

- **OS target:** x64 Windows 11 on a Microsoft-supported servicing release at the time of release. Other Windows versions are not launch-supported unless the exact OS lifecycle and Rhino 8 compatibility are verified and added to the qualification matrix. Windows ARM, macOS, and Linux are out of scope for the WPF customer/owner applications.
- **CAD prerequisite:** a genuine, licensed Rhino 8 for Windows installation on a qualified Rhino 8 service release. Exact service release, edition/entitlements, RhinoCommon compatibility, and .NET target are intentionally not asserted until official documentation and a Windows/Rhino test host are available.
- **Reference workstation for target measurements:** x64 CPU with 8 logical cores, 32 GiB RAM, NVMe SSD, 1920x1080 or higher display; dedicated GPU/VRAM is optional for Rhino operation and is separately qualified for local 3D inference. This is a proposed reproducible test profile, not Rhino's minimum specification.
- **File and project caps:** use the exact limits in `REQ-PERF-002` for initial stress tests; enforce configurable limits before parsing, extraction, image decoding, or upload. Increase only through evidence and a requirements change.
- **Responsiveness targets:** use `REQ-PERF-001`; measure on the named reference host with a recorded test harness. Provider/network latency, Rhino geometry-kernel duration, and local 3D inference are reported separately and are not guaranteed.
- **Provider behavior:** provider/model catalogs refresh only through documented supported mechanisms; static fallback entries are visibly dated/stale. On timeout, outage, refusal, invalid credentials, quota/rate limit, or unavailable modality, preserve the brief/plan, present an actionable status, and never silently switch provider or incur an unapproved paid request.

## 7. Licensing baseline proposal (owner approval required)

- One licence has one active machine binding. Owners can define plans/entitlements and their term, renewals, and limits; customer payment processing is not assumed.
- A trusted backend verifies licence status and device binding and returns a signed entitlement. The signing private key and Supabase service-role/secret keys remain server-side. The client verifies claims locally with a public key.
- **Proposed offline refresh policy:** warn after 24 hours without a successful online check; permit up to 7 days from the last valid signed server response for licensed operation, bounded by the signed plan expiry. After the approved offline window/expiry, block licensed operations with a clear recovery path while preserving local project files. An online server suspension/revocation cannot reach a completely disconnected PC until reconnect.
- Detect obvious clock rollback using persisted last-trusted-server time and signed claim bounds. Do not promise tamper-proof enforcement on a fully user-controlled PC.
- These durations, read-only behaviour, reset limits, plan names/prices, and owner authentication/recovery policy remain proposals pending owner/security sign-off.

## 8. Privacy, security, and legal acceptance

- Local project storage is the default. Cloud upload is optional and has an explicit purpose/retention policy.
- Each external AI transfer shows its provider, selected model, files/text to be sent, and known provider retention/training terms. Consent is per request or a clearly scoped user-controlled setting; no consent means no external transfer.
- User API keys are protected by Windows DPAPI or an equivalent reviewed OS-backed secret store. This Linux sandbox cannot verify DPAPI behaviour.
- Supabase anon/publishable access is restricted by RLS; service-role and licence-signing private keys live only in trusted functions/server configuration. Neither is embedded in customer/owner EXEs or source-controlled config.
- File parsers, archive extraction, provider replies, AI tool arguments, plugin IPC, and 3D assets are untrusted inputs. Limits, validation, timeouts, cancellation, safe temporary directories, redaction, and security regression tests are mandatory.
- Manufacturing/structural checks are advisory, with evidence and limitations. Final release language must not imply jewellery manufacturing certification or substitute for an expert setter/manufacturer review.
- A qualified privacy/legal review of provider terms, consent text, retention, support data, and commercial licences is a release gate; this document is not legal advice.

## 9. Phase 01 completion mapping

| Plan task | Baseline evidence |
|---|---|
| 01 | Product scope, launch boundary, roles, and user journeys above; workflows are derived from the supplied brief, not represented as stakeholder interviews. |
| 02 | Personas/permissions and the definition of a working feature are above. |
| 03 | Customer app, owner app, Rhino plugin, AI, licensing, and backend acceptance criteria are in the requirements table. |
| 04 | Reliability, accessibility, privacy, safety, performance, and manufacturing-review boundaries are specified above. |
| 05 | Proposed Windows/Rhino/hardware support matrix and autonomy gates are explicit; exact Rhino/.NET qualification is blocked on official SDK documentation and a Windows/Rhino host. |
| 06 | Supported input formats, proposed caps, units/provenance, provider assumptions, and failure behavior are explicit; provider capabilities and limits remain to be verified. |
| 07 | AI use, local/offline boundaries, consent, licensing, security, and legal review gates are explicit; final privacy/legal approval is pending. |
| 08 | One-PC binding, signed offline entitlement, renewal/revocation, and a proposed offline policy are documented; commercial/owner approval is pending. |
| 09 | Requirement IDs, priorities, acceptance criteria, phase/test/deliverable mapping are in the traceability CSV. |
| 10 | Completeness sweep is recorded in `docs/plan/phase-tracker.md`; all unverified external decisions and test blockers are listed, not hidden or called complete. |

## 10. Change control and sign-off

**Revision 0.2 (2026-12-01):** the user selected Rhino 8 as the foreground primary CAD window with the customer WPF application as a side-by-side/on-demand companion. The selection is recorded in `REQ-APP-001`, its traceability row, the Phase 02 architecture, and ADR-0004. This confirms the intended window arrangement, not the Rhino launch/activation API or an SDK-tested implementation.

Changes to priorities, support matrix, caps, offline policy, data flows, or acceptance criteria must update the requirement and traceability rows, identify affected phases/tests, and record an owner/reviewer and date. The baseline cannot be called signed off until the product owner has approved the open items in `docs/requirements/open-decisions.md`. No absent approval, vendor evidence, credential, test run, or signature may be inferred.
