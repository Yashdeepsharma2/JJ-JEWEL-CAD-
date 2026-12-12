# Phase 001–025 — Consolidated pending check

Date: 2026-12-01. Scope: root PDF tasks 001.01–025.10, current working tree including uncommitted changes. This is a **source/static-evidence review**, not a full executable, live security or CAD accuracy audit. No phase is certified complete. The user requested Phase 023–025 work followed by this check; that is not approval of earlier numerical/policy proposals.

## What changed in the latest three-phase increment

- Prong/setting schemas, generators, seats and editable metadata reviewed against Phase 023; source existence does not prove stone engagement or a usable template library.
- Gemstone estimates now refuse the `Other` placeholder density unless a user supplies a density with a source. Recorded user weight remains recorded, not geometry-derived or certified.
- Pavé collision/bead-clearance inputs now reject nonfinite/negative gaps, invalid positions/radii/neighbour indices and over-budget input sets. NaN must not silently produce an empty/pass-looking report.
- Straight/curved channel entry points now reject nonfinite/negative spacing and nonfinite elevation.
- `SettingCatalogueChecks` added to retained StartupChecks: pavé boundaries, channel input refusals, sourced-density and recorded-weight cases. Executed successfully in Windows CI for source `40223fa`; no local SDK/native Rhino execution.

## Pending by phase

All rows remain open. “Source exists” is not feature completion. Follow the exact task rows in [tracker](phase-tracker.md); tests below are closure requirements, not passing evidence.

| Phase | Main pending work | Evidence required to close |
| --- | --- | --- |
| 001 Requirements | Approve launch scope, proposed platform/file/performance budgets, grace/renewal and retention rules | Explicit decisions and signed-off baseline; relevant exit evidence |
| 002 Architecture | Qualify .NET 10 desktop / .NET 8 adapter-plugin / exact Rhino service-release combination; experimental embedding versus default release | Current official compatibility evidence and named-host build/load/four-view test |
| 003 Repository | Run pinned-SDK builds/analyzers, full release secret/dependency license review; verify enforced code review | Clean CI with these changes; actual repository rules and inventory evidence |
| 004 Contracts | Complete all-operation schema/version parity and serialization/negative coverage | Execute new production-linked tests plus compatibility/serialization suite |
| 005 Shell | Single instance, docking, document tabs, reset/pinning, crash recovery, immediate workspace and no backend-config prompts | Windows startup/shutdown/offline/denial/layout tests at supported DPI/monitors |
| 006 Themes | Full-screen/control accessibility, original icon inventory, empty/loading/offline states, persisted themes | Contrast check covers only primary button tokens; keyboard/screen-reader/visual QA still required |
| 007 Menus | Full CAD File/Edit/geometry menu lifecycle; unavailable/null workspace actions are not real handlers | Per-visible-action handler/help/CanExecute inventory and real native execution |
| 008 Ribbon/toolbars | Full jewellery ribbon, arrangements/favourites/persistence/reset and native adapter wiring | Real command/button tests, keyboard/context states and saved-layout round trip |
| 009 Rhino feasibility/plugin | Exact installed SDK/runtime, plugin build/load/lifecycle, deployment/signing and measured compatibility | Authorized Windows/licensed Rhino runs; install/upgrade/repair/remove and runtime metrics |
| 010 Document bridge | Reconnect, multi-document identity, units/selection/layers/events and closed/stale document cases | Actual Rhino integration fixtures; verify captures separately from geometric projection |
| 011 Secure IPC | Caller-trust limits, replay/interruption/heartbeat/session coverage, full redaction audit | Execute new JSON guards and frame checks; real pipe fuzz/reconnect/mutation-cancel tests |
| 012 Typed execution | Exhaustive tool schemas/approval, queued cancellation, progress, target/undo/partial-outcome handling | Approved and rejected real-document tests for every enabled operation |
| 013 Inspection | Canonical measurement conversion is fixed in source; transforms/metadata/summaries and accuracy still unverified | Execute conversion fixtures, known-size Rhino documents and stale/deleted-object cases |
| 014 Undo/safety | Named checkpoints, durable recovery metadata, genuine multi-step rollback and crash safety | Native Undo/Redo plus crash/partial-failure tests; preflight tests alone are insufficient |
| 015 File lifecycle | Complete New/Open/Save/SaveAs, dirty prompts/recent files/recovery and qualified format routes | Real 3DM/STL/OBJ/STEP round trips, units/tolerance, locks/corrupt/large/cancelled input tests |
| 016 Layers/materials | Nested-layer creation, visibility/lock/name/user strings, cross-panel sync and protected-target coverage | Native persistence/selection/metadata and locked/hidden-object tests |
| 017 Geometry tools | All primitive/transform/surface/Boolean variants, closure/continuity and error handling | All-exposed-operation native regression including degeneracy/tolerance/version cases |
| 018 Meshes | Desktop import integration, explicit repairs/reduction/conversion bounds, derived provenance, defect completeness | Large-mesh memory/native export tests; offline GLB preview is not manufacturing proof |
| 019 Measurements | Run new scale correction tests; native annotations/leaders/labels and all measurement accuracy cases | Known-length/area/volume documents in mm/cm/m/in/ft; unsupported scale refusal; UI labels |
| 020 Views | Picking/navigation/display modes, temporary/highlight state, consented per-step before/after previews | Interactive four-view and capture/performance/cleanup tests on named machine |
| 021 Jewellery domain | Full schema/relationships, configurable tolerance approval, sourced density/standards and expert examples | Execute size/table tests and domain fixtures; independent jewellery expert review |
| 022 Ring library | Every original shank/style template, preview assets and insert/edit/duplicate/save/native regeneration | Per-template unit/closed-geometry/editability and persistence tests |
| 023 Prongs/settings | All requested style templates, basket/gallery/bar coverage, previews, seats/contact/prong engagement | Native collision/clearance/connected-metal fixtures and expert manufacturability warnings |
| 024 Gemstones | Source-attributed calibrated tables, fancy-shape/orientation/preview/placement and custom persistence | Verify dated authoritative references; execute weight/data tests and native dimension/pose fixtures |
| 025 Pavé/channel | Grid/irregular boundaries/clipping/end margins, shared engagement, variable stones, performance | Run validation tests plus curved/irregular/large native layouts; partial layouts explicitly reported |

## Priority order — fix these before claiming release readiness

1. **Build/test gate:** execute retained portable checks and desktop builds for this exact working tree, then compile/load native adapter/plugin on an authorized licensed Windows/Rhino host. Current local checks cannot prove C# compiles. Prior green CI predates these changes.
2. **Same-EXE blocker:** experimental embedded path is not default production acceptance. Resolve runtime compatibility, four-view focus/picking/DPI/airspace/disposal before enabling by default. No external-window fallback counts as completion.
3. **Real actions and document safety:** finish CAD file lifecycle/menu/ribbon handlers, revision/approval/locked-object coverage and genuine rollback/crash recovery. Do not enable unsupported operations merely to remove disabled labels.
4. **Geometric correctness:** validate measurement correction, every library template, stone-seat contact and all mesh/Boolean failure modes against real fixtures and expert criteria.
5. **Security/data provenance:** complete caller identity/redaction/replay review and reference/license clearance. Supplied density or a source label is not automatically verified scientific evidence.

### Specific unresolved risks discovered/reconfirmed

- `ChannelStoneRun.Curved` fits centre travel into an arc; complete end-girdle margins and chord-based clearance on tight arcs still need design/tests. Finite spacing checks do not solve this.
- `PaveFieldLayout` collision checks use planar centre/radius distances; they are not exact 3D cut-stone contact tests for curved/tilted placements. Bead placement/normal behaviour and irregular clipping need further work.
- Gemstone dimension-formula coefficients are shape-based. Species/density applicability and formula description/reference accuracy require review before treating non-diamond estimates as reliable. The new density guard does not certify the formula.
- Public positional record constructors can bypass some gemstone factory validation. Audit every persistence/calculation boundary rather than assuming factory validation always ran.
- Some source XML comments reference historical deleted verification reports. Those references are not accessible evidence and cannot be used to pass SDK qualification.
- New measurement response version `rhino-measurement/1.0.1` corrects non-mm scaling. Earlier non-mm results must be remeasured, not relabelled.

## Verified latest source — `40223fa`

[Windows run 48708637718](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48708637718) **SUCCESS**: startup regression build/execution (including new IPC/measurement/setting/history/instance cases), both desktop publishes, installer compilation, actual shell startup, silent install/same-version reinstall/uninstall, deployed endpoint licensing-denial checks, checksums and artifact upload. Explicit backend trial verification and release jobs were skipped; no live signed-trial or native geometry claim follows. This result supersedes earlier “C# checks unrun” statements for the checks wired into StartupChecks at this source commit. UI interaction/native Rhino/expert gates are not superseded.

## Latest closure increment (2026-12-01)

- Baseline source committed/pushed as `3f96de7`. Windows run [48707883630](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48707883630) completed the production-linked startup regression step, both desktop publishes and installer compilation successfully; installer lifecycle job outcome was still pending when recorded. This is now actual Windows compiler/regression evidence for that commit, not native Rhino evidence.
- Offline run [48707883621](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48707883621) **succeeded** for `3f96de7`, including theme and synthetic archive/mesh/PE checks.
- Follow-up source: curved channels now enforce adjacent chord separation, full end-envelope angular margins and all-pair clearance (including wrap-around). This closes the identified centre-only arc-fit defect in source; does not certify 3D cut-stone engagement.
- Non-diamond dimension-only formulas now refuse unqualified estimates; use actual volume plus sourced density or recorded weight. Calculation boundaries validate dimensions even when callers bypass the factory. Formula description no longer claims an extra carat conversion absent from the calculation.
- Customer startup now holds an exclusive per-user process lease before host creation; duplicate startup refuses without starting another Rhino session. Lease file existence alone does not prevent restart. Activation/foreground handoff and crash-process QA remain separate.
- View menu now has a real panel-layout reset handler; resets widths/visibility and persists, reporting save failure. Does not mutate CAD geometry or reset provider/license settings.
- Client IPC response JSON errors are replaced by a generic transport error before caller logging, avoiding disclosure of JSON property paths through exceptions.
- New chord/end-margin, malformed dimension, species refusal and single-instance regression cases added. Follow-up portable cases passed in run 48708637718; native geometry and GUI interaction cases remain separate.
- Native **compile-only** workflow dispatch was attempted on the current branch and refused HTTP 403 by the GitHub integration. No metered runtime, token workaround or permission bypass was attempted. This is a concrete external verification blocker, not native success.

## Evidence and limits

Local XML/XAML/source-reference/whitespace/theme checks remain static. The baseline portable checks have Windows CI evidence as stated above; follow-up portable cases passed in the latest Windows run above. No licensed native test, provider-to-native workflow, new Supabase deployment, billing authorization, geometry certification or expert approval is claimed.

The phase table above is still an open backlog, not a completed audit certificate. Its original references to missing build evidence are partially superseded by the commit-specific evidence here; interactive/native/all-operation evidence is still outstanding. Source fixes supersede the specific channel/species issues noted above, but exact 3D contact, clipping, full schema-boundary coverage, runtime qualification and wider menu/library/recovery work remain pending.

All 250 tasks have a planning/source/gap record. All 25 phase exit gates remain unclosed; there is no defensible “25 phases complete” percentage. Preserve existing code beyond Phase 025 without implicitly accepting it.


## Native file-menu closure increment

Customer File menu and Ctrl+O/Ctrl+S/Ctrl+Shift+S now route through `IEmbeddedRhinoSession` to
`EmbeddedRhinoView` and its existing guarded Open/Save/SaveAs coordinator. Preferences no longer
consume Ctrl+S. Commands are disabled without the optional native host, and during close; Save also
requires a native document. Toolbar Save/SaveAs share the same entry points. No arbitrary Rhino
command strings or artificial save success are introduced. Structural menu/shortcut/handler checks
pass locally and are wired into offline CI. Desktop compilation and native interaction evidence
must be evaluated for this increment separately from the earlier `40223fa` run. File New, recent
files, full menu/ribbon wiring, native save fidelity and recovery remain open.


The same closure batch wires ten fixed command-search panel routes to existing registered panels.
Former unavailable entries now accurately offer opening/review, not automatic geometry creation.
Native Undo/Redo search opens the existing history review panel rather than executing immediately.
Unsupported creation/export actions remain disabled. Static checks confirm the ten dispatch targets
are actual registered panel classes; plugin compilation/interaction is still blocked by the native
verification environment. Initial menu increment `173d1dd` passed offline run 48710049969; its Windows
run 48710050850 was still pending when recorded. Later route-source changes need their own checks.


The closure batch also removes automatic separate `Rhino.exe` startup from Customer. Default builds
now disclose that embedded Rhino has not started and keep native file commands disabled; they do not
substitute external-window launch for the same-EXE requirement. Successful experimental host startup
updates the notice. This eliminates a conflicting fallback, but **does not complete embedding** or
qualify the native default release. Explicit development bridge connection is not production acceptance.

## Requested Phase 001–035 pending-work closure pass

This pass does **not** accept every phase merely because work was requested. Phase 001 policy decisions, named-machine qualifications, licensed native acceptance and full feature scope still require the evidence specified above. No later phase (036+) is authorized by this request.

Connected fixes:

- AI generic plan parsing is now a closed schema with every coordinate explicitly present: missing numbers no longer become zero. Duplicate/escaped-alias/extra fields, invalid finite ranges, absent radius, invalid dependencies and cycles refuse. Raw JSON/inner parser errors are not exposed. Unknown/custom document units refuse before credential access/upload; actual supported document units replace the previous hardcoded millimetre prompt. This is schema validation, not proof the provider understood dimensions.
- Domain plans expose read-only dependency collections and reject excessive/null/duplicate graph inputs before unbounded materialization. Existing approval/document/revision/partial-outcome boundaries remain required; no atomic native rollback is claimed.
- Provider HTTP envelopes reject duplicate/case-ambiguous properties recursively before adoption; a later stop/content field cannot overwrite an earlier refusal/truncation value.
- Gemstone definition validation now handles positional-record factory bypasses (missing dimensions/cut/facets, invalid enums, nonfinite dimensions and bounded metadata). Density values explicitly entered by a user require their own source; published reference sources are never attached to a different custom density. `Other` requires explicitly sourced density.
- Central catalogue metadata validation runs on factory, application save and JSON load/save/export. Imported attestation flags are cleared pending local review. Corrupt catalogue reads keep the original in place; merges fail rather than overwrite an unreadable live library. Editing after a diagnostic/partial load refuses. Invalid/duplicate/null saves must leave existing bytes unchanged. This is synthetic persistence evidence, not independently certified gem data or geometry fidelity.
- Native AI bridge was missing explicit production protocol source links; these are now present and an SDK-only bridge compilation was added to ordinary Windows CI. Native configuration UI source now offers each reviewed wire protocol, account/upstream fields and native output budget, rather than silently configuring every provider as OpenAI chat. Endpoint/protocol/account changes require explicit credential entry; no credential is rebound across endpoints. The actual native UI still needs protected SDK compilation and licensed interaction evidence.
- Protected native compile script now includes the real Rhino plugin and same-EXE Customer composition, not only the adapter/test harness. This prepares a stronger gate; it does not execute it or switch production to an unqualified host. Compile-only workflow dispatch retried in this pass: GitHub HTTP 403, no runtime/billing request or permission bypass.

Verification evidence to date: `cb11fb3` Windows run 48731187574 SUCCESS for strict-plan/domain/provider-envelope fixes. `603e223` run 48731413772 failed nullable-reference compilation; no acceptance claimed for that source. Null flow was corrected in follow-up source. `4f64bdf` Windows run 48731530512 SUCCESS for production-linked synthetic gemstone JSON persistence/plan checks, both desktop publishes, setup/lifecycle and licensing-denial steps. Bridge/configuration/native compile-script changes have separate subsequent verification; an earlier green run is not evidence for those changes.

Still open: complete advertised File/Edit/ribbon operations, crash recovery, real same-EXE native rendering/focus/picking/four-view/Undo/file fidelity, all library/template/setting/mesh/contact fixtures and expert review, full provider streaming/discovery/usage/routing/pricing UI/live qualification, security/license inventory/repository-review enforcement, and Phase 001's outstanding policy/budget decisions. Passing the new bounded checks cannot close all 350 PDF tasks.

Final verification for this pass: **767a9a1**, Windows [48732797452](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48732797452), SUCCESS. Authenticated GitHub step statuses confirm shared net8 AI bridge compilation without Rhino, retained/new production-linked regression build/execution, both desktop publishes, Inno Setup compilation, install/upgrade/uninstall and licensing-denial checks. Backend/release skipped. Offline run 48732258464 SUCCESS for source 9647dff. These results supersede this section's earlier pending labels for the bounded bridge/plan/persistence checks only; they do not qualify actual native UI/plugin/same-EXE runtime, live APIs, scientific reference tables or complete phase scope. Raw log archive retrieval remains network-blocked; results are GitHub run/step status evidence, not claimed local native execution.

## Active pending-work request: phases 001–050

User authorization now includes remaining work inside 001–050 (supersedes the older no-036+ scope restriction above). Implemented and tested bounded closure: Customer image ingestion/analysis and local mesh-inspection UI, correct export-workspace routing/availability, request-scoped consent/approval invalidation, credential/request mutual exclusion, raw-exception/AI-client logging safeguards and direct conversation-constructor memory guards. [Exact implementation and open scope](../architecture/ingestion-workspace.md#001050-pending-work-closure-increment-source-d0908e6-and-follow-up).

Source **106d86d**, Windows **48752590195 SUCCESS**: production-linked startup regressions, WPF decode/thumbnail checks, shared bridge compilation, both desktop publishes, two setup EXEs and installer/denial lifecycle. This clears prior pending compiled-regression labels for the retained suites; it does not close entire phases or native runtime gates. Follow-up eac61f5 changes CI coverage only; its run 48753166580 was pending when recorded.

Remaining implementation (not merely external approval): full advertised File/Edit/ribbon and recovery/document lifecycle; incomplete jewellery/template/geometry paths; persistent model registry/preferences/full routing/streaming/usage UI; qualified real 3D model/job adapters and conversion/preview/import; full project conversation management/context integration; PDF extraction/OCR and durable source-linked ingestion. Remaining external/qualification gates separately include Phase 001 policy decisions, exact same-EXE licensed Rhino host qualification, real document round trips/accuracy/contact fixtures, legal/weights/provider service eligibility, user-authorized live API/GPU runs and accessibility/expert review. No 500-task completion claim and no 051+ work.
