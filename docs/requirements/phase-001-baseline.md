# Phase 001 — Product requirements baseline

Date: 2026-12-01. Status: **Draft delivered; approval and exit gate pending**.
Source: repository-root 100-phase PDF, Phase 001 tasks 01–10, interpreted using the user's later explicit decisions. This is a requirements specification, not a product completion certificate. Workflows are derived from those decisions; no interviews or user approval are claimed.

## 1. Scope, precedence and change control (tasks 01–03)

The launch product is a Windows jewellery CAD workstation with a genuine Rhino 8 workspace inside the Customer EXE, independent Owner EXE, trusted licensing backend and approval-bound AI tooling. P0 means launch blocker. P1 means required before claiming the corresponding feature supported; disabling a P1 feature at launch requires explicit owner approval, not silent scope reduction. Optional means not promised for launch.

Mandatory: same-EXE native Rhino/four views; original colourful WPF jewellery ribbon; left AI Workshop/Inspector/Optimizer and right controls; manual modelling; editable AI plans; controlled stepwise execution; revision-safe corrections/sync; ring/settings/gem/pavé/pendant/earring/bracelet workflows; safe supported reference ingestion; separate installers; preconfigured customer licensing; secure Owner administration; failure recovery and honest validation results. Traceability CSV defines individual priorities, dependencies and test IDs.

Optional until explicitly qualified: additional local/hosted 3D generators, chain physics, collaborative geometry editing, extra provider/model combinations. No autonomous arbitrary-code execution, copied MatrixGold assets, unlicensed engine redistribution, invented dimensions, guaranteed free APIs, automatic manufacturing certification or cross-platform launch commitment.

Precedence resolutions:
- Same-EXE Rhino is mandatory; side-by-side/connected-window fallback does not pass customer acceptance.
- AI panel is left, controls right, irrespective of PDF's opposite placement.
- Customer has no signup/login/email/password or anonymous Supabase Auth flow. Machine licensing is not an authentication substitute for Owner authorization.
- Customer immediately opens its workspace; Plan/Activate is secondary. Licensing still gates protected mutations without losing the open document.
- Owner uses its configured password and enters dashboard directly after successful authorization; password change is optional in Settings. Denial never resets it. No customer-visible Owner controls, even on the owner's PC.
- Deployment configuration ships preconfigured and contains public identifiers/verification keys only; customers must not enter Supabase settings. Missing/invalid config is a distribution defect, not a request for privileged keys.

Change control: update the requirement row and affected acceptance tests before implementation; record the reason and request in the tracker. Older README narrative and surviving code do not override these requirements. No phase advances by reclassifying a failing requirement as optional.

## 2. Roles, journeys and working-feature definition (tasks 01–03)

| Role | Allowed | Forbidden / acceptance journey |
| --- | --- | --- |
| Designer/customer | Open/save, manual CAD, references, opt-in providers, approve/cancel plans, inspect measurements, review license | No Owner routes or cross-device data. Install → immediate workspace → local machine entitlement/trial → reference/clarification → editable plan → approval → real geometry → manual edit → sync → save/reopen/export. |
| Owner | Server-authorized dashboard, plans/keys, device reset, activation/renewal/removal/ban, audits and reports | Possession of EXE is not authorization. Login → manage test device → revoke → observe next-online denial → inspect redacted audit. |
| Support | User-approved redacted diagnostics and installation guidance | No implicit admin role, raw keys/design upload or privilege bypass. Customer previews diagnostic export before sharing. |

Working means advertised operation changes/reads the real intended system, handles cancel/invalid/offline/denied states, survives save/reopen where applicable, and has reproducible acceptance evidence. A rendered button, mocked provider, synthetic geometry fixture, static inspection or successful compilation alone is not working-feature evidence.

Customer production gate: clean install/upgrade/uninstall, qualified same-EXE Rhino rendering/picking/focus/four-view interaction, no credential prompts for backend setup, safe licensing denial, file round-trips and all enabled visible actions verified. Owner gate: independent installer, server-authorized operations, concurrency-safe keys/binding/expiry and redacted audit. Plugin gate: named SDK/runtime/host compatibility, real document lifecycle, undo/cancellation, revision/target checks, IPC denial tests and no redistribution of host assemblies.

## 3. Accuracy, reliability, usability and autonomy (tasks 04–05)

- Record model units and document tolerance; mm is the proposed new-jewellery default. Never silently rescale unitless files. Ask for scale/critical dimensions or explicit bounded assumptions before geometry creation.
- Distinguish measured, estimated and unknown values. Geometry volume, density-derived mass and expected finished weight are separate outputs; density must have a declared source/unit. No strength/density/material inference from appearance.
- Validate solid closure, watertightness, wall thickness, stone seats, prong engagement, intersections and clearances where supported. Unknown checks are warnings, not passes. Engineering/manufacturing expert approval remains necessary; no universal tolerance is invented here.
- Selected/stable targets only; preserve unrelated objects. Document/revision/selection/units changes invalidate pending approval. No silent optimization or trading hard dimensions for weight targets.
- Autonomy A0: local inspection/measurement, no mutation. A1: proposed plan only. A2: one explicitly approved typed step, validate and checkpoint. Destructive/high-impact operations require an additional explicit confirmation. A3: unattended arbitrary scripts/whole-document mutation is prohibited.
- Failure/cancel: stop scheduling, report affected objects and checkpoint state, offer verified undo/recovery; never report rollback unless observed. A provider timeout cannot silently retry a paid/mutating operation.
- Keyboard navigation, readable validation, 100/150/200% DPI, mixed-monitor focus/picking and visible busy/cancel states require Windows QA. UI must not block on network work.
- Maintainable boundaries: versioned typed contracts, provider adapters, domain rules separate from WPF/Rhino, deterministic metrics and fail-closed validation. No privileged secrets in either client.

## 4. Compatibility and measurable qualification envelope (tasks 05, 08)

These are **proposed qualification targets**, not measured capabilities or confirmed vendor support. Approval and named-machine measurements are outstanding.

| Area | Proposed launch baseline / gate |
| --- | --- |
| OS | Windows 11 x64 on a currently vendor-supported build; record exact edition/build in test evidence. Windows 10, ARM64, Wine and macOS not qualified. |
| Rhino/runtime | Commercially licensed Rhino 8 Windows x64; .NET 10 embedded-host path requires Rhino 8.32+ per existing integration review. Exact service release, SDK and supported runtime combination must be qualified together. Existing .NET 8 plugin paths need lifecycle/security disposition; do not assume all Rhino 8 builds/editions work. Evaluation/educational editions not promised. |
| Reference workstation | Proposed 8 logical CPU cores, 32 GiB RAM, SSD with 20 GiB free, vendor-supported Rhino-compatible GPU/driver. Record actual CPU/GPU/driver, VRAM, OS and host build; local 3D-model GPU requirements separately qualified. |
| Standard project | Proposed 200 document objects, 250,000 mesh vertices, 500,000 triangles, 50 MiB source. Not a promise for arbitrary Brep complexity; breach must warn/refuse safely, never truncate silently. |
| Benchmarks | 30 runs after 3 warmups on the named machine: p95 workspace-ready cold launch ≤20 s; input-to-local-selection feedback ≤100 ms; cancel acknowledgement ≤1 s; standard-project save/reopen each ≤10 s. Monitor eight-hour edit session for crashes/data loss and ≤20% retained-memory growth after returning to baseline. |
| Network | Proposed 30 s connection timeout; bounded operation-specific request timeout and explicit cancellation. Remote generation latency/cost is disclosed separately, not included in local CAD latency. No automatic paid fallback. |

Qualification must publish raw timings, percentile method, fixture hash and failures. Change budgets only through explicit baseline approval. No benchmark has been run for these targets.

## 5. Files, providers, privacy and offline behaviour (tasks 06–07)

Launch-intended formats: JPG/PNG/WEBP images; PDF/TXT/DOCX references; 3DM/STL/OBJ/STEP/STP CAD through a verified Rhino route; ZIP as a safe container, never executable content. A listed extension is not evidence of implementation. Unknown/encrypted/corrupt inputs get actionable refusal; unsupported exports are disabled. Preserve original files, provenance, scale and units. Round-trip 3DM editable geometry and verify STL/OBJ tessellation/units separately; STEP support requires a qualified translator. External links/macros/scripts are never executed.

Proposed product-ingestion limits pending approval and parser boundary tests: image 20 MiB and 40 megapixels, 10 images/request; PDF 25 MiB/100 pages; TXT 2 MiB UTF-8; DOCX 20 MiB compressed/100 MiB expanded; CAD 50 MiB within qualified complexity budget; ZIP 50 MiB compressed/100 MiB expanded, 200 files, expansion ratio ≤100:1, no nested archives. Reject traversal/absolute paths/symlinks, count actual streaming expansion, isolate temp files and clean up cancellation. A provider's smaller limits take precedence and must be shown before upload.

Existing optional GLB CLI limits (50 MiB, 200 objects, 250k vertices, 500k triangles, 32 MiB output, 20 s) are CLI-specific, not proof of desktop support; other existing importer limits must be reconciled during their implementation phase.

AI uses: reference interpretation, dimensional clarification, editable planning, typed tool proposals, correction, measurement explanation and constrained optimization. Each enabled model must declare vision/reasoning/tool/3D capabilities, current official availability, terms, cost/free eligibility and retention policy. Registry entries are not credentials or live-test evidence. Unavailable/rate-limited/unauthorized providers return explicit errors, retain the plan and never switch providers or upload new data without consent. Local-only mode cannot fall back online.

Before each newly scoped external upload, show provider/model, files/design content and purpose; secure explicit consent. Store provider secrets using Windows DPAPI/equivalent; redact logs and diagnostic bundles. No automatic cloud design storage or training consent. Local deletion removes selected project/cache; server retention/deletion and backup windows must be disclosed and approved before enabling cloud storage. Saved local CAD remains available without AI connectivity; protected editing follows signed entitlement/grace policy, not an offline privilege bypass.

## 6. Licensing, security and legal acceptance (tasks 07–08)

- Automatic multi-hardware PC identity, no customer Auth session. First eligible machine receives one 1-day trial; no repeat trial via reinstall. One PC/one active plan, concurrency enforced server-side.
- Paid terms: 1/3/6/12 calendar months, not 30-day approximations. Server calculates expiry with recorded timezone/IST display, month-end/leap-day fixtures. Renewal rules must be explicit and tested (proposed: active renewals extend current expiry, expired renewals start at server now; awaiting approval).
- Nonreusable key redemption or explicit Owner activation. Owner can inspect/edit plans/keys, renew, suspend/revoke/ban/remove and audit device reset. No plaintext key listings, replayed redemption or unauthorized reset.
- Signed local entitlement, trusted expiry, tamper/clock-rollback detection, online reconciliation. Proposed maximum offline grace 24 h, never past signed expiry; owner approval remains outstanding. Revocation reaches a disconnected PC only on reconnect/grace expiry. Preserve documents on denial; do not reset Owner password or trial.
- Authorization/RLS, device isolation, least privilege, secure local IPC, allowlists, approval binding and secret scanning are launch gates. Public Supabase configuration only in clients; signing/service-role/private keys remain server-side. Machine fingerprint is not TPM attestation.
- Verify third-party/model commercial terms, attribution and engine redistribution rights. MatrixGold references are reference-only; independently author icons/UI/content. Review privacy/data-export/deletion and retention disclosures before release. Public source availability alone is not license clearance.
- Support: yashdeep.sharma2@gmail.com, +919509695161 per explicit user instruction. PDF has a conflicting phone; do not silently replace the instructed number.

## 7. Traceability, evidence and open decisions (tasks 09–10)

`traceability.csv` is the authoritative requirement → priority → phases → planned test ID → acceptance procedure → deliverable → dependencies index. Test IDs are planned verification cases, not claims that matching automated tests exist or pass. `../plan/phase-tracker.md` records all 100 phases/1,000 tasks; only Phase 001 has been examined in this pass. Existing implementation beyond Phase 001 is not discarded or implicitly certified by that tracker.

Open decisions preventing signed-off completion:
1. Owner approval of this launch scope, numerical file/project/performance budgets and supported platform proposal.
2. Named Rhino/Windows/runtime qualification matrix, including .NET 8 lifecycle disposition.
3. Approved offline grace, renewal rule and cloud retention/deletion policy.
4. Phase exit build/relevant regression evidence: no local dotnet, Windows desktop or licensed Rhino available in this sandbox. Native checks previously blocked by workflow permissions; no bypass attempted. Prior CI is not evidence for this document's new acceptance targets.

Review evidence for this change: extracted Phase 001's ten tasks from the source PDF; reviewed existing 39 requirement rows and corrected superseded scope/dead ADR reference; validated CSV identifiers, phase/test/deliverable fields and full tracker task coverage using Python; checked local links and git whitespace. Documentation-only consistency checks cannot satisfy product/runtime qualification. No new backend changes or deployment required.
