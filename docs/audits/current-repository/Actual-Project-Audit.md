# JJ-JEWEL-CAD — actual current repository audit

**Audited commit:** `ff227c1c6fb5087f3d16361b4dc1dfc947e5761b` on `arena/cf745bf6-jj-jewel-cad`. Working tree was clean at start. The existing preservation commit `cb37eed` remains intact. This change adds only audit documentation/evidence: no restart, source deletion, module rewrite, migration deployment or product-scope expansion.

## Executive conclusion

**The source contains a substantial jewellery CAD foundation, but there is no evidence here that the complete application builds or works in Windows/WPF/Rhino 8.** No product phase is assigned IMPLEMENTED AND RUNTIME VERIFIED.

The original product direction remains **AI-powered jewellery designing with actual editable Rhino 8 geometry**, not POS, GST billing, refunds, shop inventory or workshop ERP. Preserve core geometry, project files, digital catalogues, validation/export, authentication/licensing and reusable infrastructure. Freeze business expansion; isolate it in a reviewed future change rather than deleting it or falsely describing it as already isolated.

This report inventories the full tracked repository and reviews targeted source paths. It does not claim exhaustive manual semantic inspection of all 634 C# files, a full security certification, a real compiler run or a live Rhino test.

## Deliverable index (requested ten outputs)

| Requested output | Evidence/report |
|---|---|
| 1 Repository inventory | [Repository-Inventory.md](Repository-Inventory.md), [Inventory.json](Inventory.json) |
| 2 Actual build report | [Build-and-Rhino-Report.md](Build-and-Rhino-Report.md), [Build-Attempts.json](Build-Attempts.json) |
| 3 Rhino integration | Build-and-Rhino-Report.md, source capability/test table |
| 4 AI integration | [AI-Integration-Report.md](AI-Integration-Report.md) |
| 5 Real geometry test report | [Geometry-and-UI-Report.md](Geometry-and-UI-Report.md), ten requested feature rows, all live cases explicitly unexecuted |
| 6 UI implementation | Geometry-and-UI-Report.md, [UI-Source-Findings.json](UI-Source-Findings.json) |
| 7 Phase 01–27 status | [Phase-01-27-Status.md](Phase-01-27-Status.md) |
| 8 Critical bugs | Triage table below; direct source paths in companion reports |
| 9 Missing dependencies | Build-and-Rhino-Report.md setup steps and command evidence |
| 10 Recommended next development | Ordered corrective steps below |

## 1. Repository facts

Snapshot has **810 tracked files**, **634 C# files** (581 source + 53 test/support), **18 projects** (13 source + 5 test), **one solution** (`JJ-JEWEL-CAD.sln`), **13 XAML files**, and **27 ViewModel-named files** including partials. Not all XAML files are views; not all ViewModel files are distinct classes. Counts exclude ignored scratch/generated folders and these new audit files.

- Customer executable: `src/Desktop/JJ.JewelCad.Customer/JJ.JewelCad.Customer.csproj`, assembly `JJ-JEWEL-CAD`, WPF/net10.0-windows.
- Owner executable: `src/Desktop/JJ.JewelCad.Owner/JJ.JewelCad.Owner.csproj`, assembly `JJ-JEWEL-OWNER`, WPF/net10.0-windows.
- Rhino plugin: `src/Rhino/JJ.JewelCad.RhinoPlugin/JJ.JewelCad.RhinoPlugin.csproj`, net8.0 with installed RhinoCommon reference and .rhp copy target.
- Domain modules: jewellery dimensions/design/parameters; Components, Gemstones, Settings, Ornaments, Wristwear, Surfaces, Text, Templates, Measurement, Materials, Animation, Rendering, Manufacturing (technical validation), Export, Projects; non-core Business, Inventory, Production, Quality and Packaging namespaces.
- Infrastructure: Configuration, Http (including NamedPipeRhinoClient partials), Auditing, Diagnostics, Files, Manufacturing; optional/non-core Packaging, Production, Quality writers; separate Supabase and Windows security projects.
- IPC: Core Contracts Ipc* and Rhino* DTOs; named-pipe client/server; RhinoCommandRegistry, RhinoIpcDispatcher (+ Export partial), DocumentRevisionTracker.
- AI: one configurable chat-style adapter (`AiPlanService`), model catalogue and in-memory conversations; no demonstrated vendor-specific/live vision integration.
- Five test projects: Application.Tests, Architecture.Tests, Customer.Tests, Domain.Tests, Infrastructure.Tests. Inventory.json lists full paths and declared methods; it is not a discovered/executed case count.
- Configuration/build paths and all direct references/packages are enumerated in Repository-Inventory.md. NuGet transitive restore and binary dependency audit were not possible.

## 2. Actual execution evidence, not substituted evidence

| Activity | Result | Meaning |
|---|---|---|
| Toolchain and build attempts (10 commands) | **BLOCKED BY EXTERNAL DEPENDENCY** | Executables absent; no restore/compiler/test process started. Exact attempted commands in Build-Attempts.json. |
| Full Python repository gate | Exit 0, PASS | Static checks plus Python rule mirrors, not a C# build. Output: Static-Validation.txt. |
| Separate `python3 tools/mirror_phase19.py` | Exit 0, PASS | Executed Python port of rendering rules, no C# or image. Output: Phase19-Python-Mirror.txt. |
| Border structural XML inspection | One invalid multi-content Border identified | Source-level WPF content defect; details in UI-Source-Findings.json. Not a WPF compilation. |
| Real Rhino integration/geometry | **BLOCKED BY EXTERNAL DEPENDENCY** | No Rhino executable/version, loaded plugin, IPC round-trip or real editable object observed. |
| AI provider/network authentication | **BLOCKED BY EXTERNAL DEPENDENCY** | No runtime provider configured/tested; checked-in Providers list empty; overrides and stored credentials uninspected. |

No C# tests, real renders/exports, PDFs, scanner/printer, external business records or genuine geometry cases are reported as passed. Existing Python suite reports 21 phase validators and 95 inspected handlers; those figures do not measure functional completeness. Phase19 mirror is deliberately listed separately because the gate does not include it. Python mirrors execute Python rather than the shipped C#.

## 3. Critical issues and architectural gaps

| Priority | Finding and evidence | Required next action |
|---|---|---|
| P0 | `Customer/MainWindow.xaml` around 2714–2721 places RenderingWorkspaceView and ExportWorkspaceView directly under one Border | Separate valid containers and visibility; run WPF build and navigation tests. Compiler diagnostics unavailable, but WPF single-content rule is decisive. |
| P0 | `AI/AiPlanService.cs` admits CreatePoint/CreateSphere only; DesignPlan wraps primitive GeometryOperation | Add versioned jewellery specification/compiler using existing typed jewellery engines; do not allow arbitrary scripts. |
| P0 | Image input missing from AiPlanRequest/provider path; CustomerMainViewModel supports text notes only | Build real consented bounded image/vision-to-spec route with uncertainty/clarification, then typed geometry. |
| P0 | No actual build/plugin/runtime evidence | Obtain qualified Windows/.NET/Rhino host; execute recorded setup/build/test procedure, fix compiler findings. |
| P1 | Measurement/animation/render/export transport setters appear only at definitions in source | Wire real host transports/composition and verify source-to-view-to-IPC request route. |
| P1 | Export visibility/name incomplete; availability checks wrong condition; open-folder handler status-only | Repair navigation/capability/action behavior without replacing stable modelling modules. |
| P1 | ViewCapture is not verified photorealistic render-engine execution | Keep capture honest; independently implement/verify real render settings/job/output. |
| P1 | Semantic AI editing/two-way synchronization is not proven by revision/change-feed APIs | Stable component/object parameter mapping, stale-plan invalidation, scoped edit/regeneration and reconnect tests. |
| P1 | Sequential plan execution can leave partial geometry; bounded approvals are in-memory | Verify actual failure/undo/replay behavior; report partial state rather than promising whole-design transactionality. |
| P2 | Business code still compiled/registered in shared projects | Freeze expansion; separate optional modules/packages/composition with dependency and regression evidence. Preserve code/history. |

Source references are relative to `src/Desktop/JJ.JewelCad.Customer`, `src/AI/JJ.JewelCad.AI`, and Core Application/Domain as detailed in companion reports. Additional compile/runtime defects may exist; a static pass is not evidence of absence.

## 4. Correct product scope and safe handling of non-core work

**Retain as core:** prompt/reference understanding, typed jewellery specification and plans, actual editable Rhino geometry, parametric ring/ornament/wristwear tools, stones/settings, engraving/patterns, design editing, sync, materials/rendering, CAD technical validation/export and native CAD project save/recovery.

**Freeze and later isolate:** CRM/quotations, physical shop inventory/purchases, workforce/production ERP, physical QC administration and packaging/dispatch. Do not confuse `Domain/Manufacturing` technical CAD validation with workshop `Domain/Production`; the former remains core. Digital component/material/gemstone catalogues remain core even though physical stock is not. Login CustomerProfile is not CRM CustomerRecord.

Isolation is NOT completed by this audit. Current SDK projects include business source automatically; shared Infrastructure includes barcode packages; SupabaseServiceCollectionExtensions registers inventory posting. Proposed change: optional assemblies/composition with preserved tests/history and no default CAD dependency on ERP services/migrations. Compile both preserved optional and CAD configurations before accepting separation. No database state was inspected or changed in this audit.

## 5. Recommended next development steps and acceptance gates

1. **Build baseline:** follow Build-and-Rhino-Report.md on qualified Windows. Fix Border/navigation first, then every compiler/test failure. Preserve exact versions, binlogs/TRX with sensitive information reviewed.
2. **One genuine geometry slice:** load plugin, connect companion, create ring band, inspect actual editable object IDs/types/validity, change dimensions, undo, save and reopen. Repeat with ring head/stone/prong/bezel before broad claims.
3. **Wire existing tools:** repair measurement/animation/render/export transports and connection state. Verify no-plugin, closed document, stale approval, cancellation and failed replacement paths.
4. **Text-to-jewellery bridge:** structured jewellery design specification -> validation -> allow-listed create/edit plan -> preview/approval -> existing engines. First prove an editable ring with gemstone/setting, then a prompt-based modification. No picture-only acceptance.
5. **Image-to-design:** explicit consent/privacy, bounded image input, capable provider adapter, source-linked uncertain measurements, required user dimensions and the same typed compiler. No inferred dimension may be called measured.
6. **Synchronization:** bind semantic parameters/components to real host identities, process document/selection changes, invalidate stale proposals and test reconnect/document switches.
7. **Rendering/validation/export:** distinguish viewport capture from render-engine output; write and open actual files. Run geometry-family cases in Geometry-and-UI-Report.md.
8. **Scope isolation:** preserve and opt non-core business assemblies/services out of default CAD composition in a separately reviewed change; never make stock/QC/dispatch ERP prerequisites for designing jewellery.

No feature or phase is complete solely because one of these procedures is written. Phase 27 is **NOT IMPLEMENTED** in the current repository evidence; no requirements or code were invented for it. See the complete Phase 01–27 matrix for source/UI/host/test gaps.
