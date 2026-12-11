# Phase 001–025 — Consolidated pending check

Date: 2026-12-01. Scope: root PDF tasks 001.01–025.10, current working tree including uncommitted changes. This is a **source/static-evidence review**, not a full executable, live security or CAD accuracy audit. No phase is certified complete. The user requested Phase 023–025 work followed by this check; that is not approval of earlier numerical/policy proposals.

## What changed in the latest three-phase increment

- Prong/setting schemas, generators, seats and editable metadata reviewed against Phase 023; source existence does not prove stone engagement or a usable template library.
- Gemstone estimates now refuse the `Other` placeholder density unless a user supplies a density with a source. Recorded user weight remains recorded, not geometry-derived or certified.
- Pavé collision/bead-clearance inputs now reject nonfinite/negative gaps, invalid positions/radii/neighbour indices and over-budget input sets. NaN must not silently produce an empty/pass-looking report.
- Straight/curved channel entry points now reject nonfinite/negative spacing and nonfinite elevation.
- `SettingCatalogueChecks` added to retained StartupChecks: pavé boundaries, channel input refusals, sourced-density and recorded-weight cases. **Not executed**: no local .NET SDK.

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

## Evidence and limits

Local checks for this pass: XML/XAML/project paths, phase/task coverage and statuses, linked files, whitespace and existing theme contrast regression. New C# regression sources were inspected/wired but **not executed**. No native test, provider call, Supabase deployment, billing authorization, generated screenshot, geometry certification or expert approval is claimed. Supabase changes are not required for the current three-phase source increment.

All 250 tasks now have a planning/source/gap record. All 25 phase exit gates remain blocked; there is no defensible “25 phases complete” percentage. Preserve existing code beyond Phase 025 without implicitly accepting it.
