# Phase 01–27 actual status matrix

Snapshot `ff227c1`. **No phase has evidence qualifying as IMPLEMENTED AND RUNTIME VERIFIED.** This audits request-specific phases, not the separate PDF-derived 100-phase plan. Historical completion language is not current verification.

## Status definitions

- **IMPLEMENTED BUT NOT RUNTIME VERIFIED**: concrete source/service path exists, no verified Windows/Rhino execution.
- **SOURCE CODE ONLY**: partial models/logic/views; full operational integration missing.
- **NOT IMPLEMENTED**: no implementation identified for that requested capability.
- **BLOCKED BY EXTERNAL DEPENDENCY**: required toolchain/host/configuration unavailable.
- **IMPLEMENTED AND RUNTIME VERIFIED**: reserved for actual executed product evidence; none used for a product phase here.

## Common build, runtime and test result for every row

For Phases 01–26, actual C# build = **BLOCKED BY EXTERNAL DEPENDENCY**; actual runtime = **BLOCKED BY EXTERNAL DEPENDENCY**; C# automated-test execution = **BLOCKED BY EXTERNAL DEPENDENCY**. This includes declared test suites: existence does not mean execution. All build commands failed to launch due to missing tool executables (Build-Attempts.json). Windows/WPF/Rhino and configured live provider/service access remain untested. For Phase 27 the feature implementation/tests are **NOT IMPLEMENTED**; build/runtime are not applicable to absent phase work.

Python tests/checks were executed separately: repository gate PASS includes static validators 01–20 plus Python mirrors 15–18; Phase19 mirror separately PASS. They execute Python rules/source checks, not C#, WPF, Rhino or providers. No validators for 21–27 were found.

## Per-phase source, UI, Rhino and remaining work

| Phase | Source status and evidence | UI integration evidence | Rhino integration evidence | Authored automated tests/checks (C# unexecuted) | Remaining work / blockers |
|---|---|---|---|---|---|
| 01 Foundation | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — solution, Directory.Build.props, docs/decisions | App/shell foundations | Plugin scaffold | ProjectBoundaryTests | Qualified Windows clean restore/build and startup |
| 02 Architecture | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Core, Hosting, Infrastructure abstractions and DI | Customer/Owner composition | typed contracts and bridge separation | ProjectBoundaryTests | DI resolution, dependency and security runtime validation |
| 03 WPF customer | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — CustomerMainViewModel, Presentation commands | MainWindow and studios; known invalid Border | commands depend on host services | AsyncRelayCommandTests, WindowPlacementStateTests | Compile XAML, launch, binding/DPI/accessibility tests |
| 04 Rhino IPC | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — RhinoIpcServer, NamedPipeRhinoClient, dispatcher | Connect/refresh flows | source implementation | RhinoIpcProtocolTests | Plugin load, handshake, live undo/cancel/revision checks |
| 05 Ring band | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/RingBandParameters; RhinoRingBandGeometryEngine | RingBand partial/studio | host source | RingBandParametersTests | Live valid/editable band and staged replacement |
| 06 Advanced rings | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/RingDesign*; RhinoRingDesignGeometryEngine | RingDesign studio | host source | RingDesignParametersTests, RhinoRingDesignProtocolTests | Styles/head/shank geometry, undo/reopen |
| 07 Gemstones | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Gemstones; RhinoGemstoneGeometryEngine | Gemstone studio | host source | GemstoneMeshBuilderTests, GemstoneCatalogueTests | All cut/size geometry, volume and catalogue UI |
| 08 Settings | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Settings; RhinoSettingGeometryEngine | Setting studio | host source | SettingEngineTests, RhinoSettingProtocolTests | Prong/bezel/channel/pave validity and stone links |
| 09 Ornaments | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Ornaments; RhinoOrnamentGeometryEngine | Ornament studio | host source | OrnamentEngineTests, RhinoOrnamentProtocolTests | Pendant/earring/necklace topology, scope and undo |
| 10 Wristwear | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Wristwear; RhinoWristwearGeometryEngine | Wristwear studio | host source | WristwearEngineTests, RhinoWristwearProtocolTests | Bracelet/bangle/kada real solids and interference |
| 11 Advanced geometry | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Surfaces; RhinoAdvancedGeometryEngine | partial Surface tools | host source | AdvancedGeometryEngineTests, CurveOperationsTests, RhinoSurfaceProtocolTests | Missing builders/panels and host geometry suites |
| 12 Digital components | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Components; ComponentLibraryService; stores | ComponentLibrary partial | RhinoComponentCommandService source | source checks; component recipes covered indirectly | Library/assembly import workflows and real insertion; sharing deployment |
| 13 Templates | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Templates; RingDesignTemplateLibrary | template browser/source | component/template build path source | RingDesignTemplateLibraryTests, JsonFileRingDesignTemplateStoreTests | Full template workflows/import/export/AI assembly and runtime |
| 14 Text/engraving | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Text; RhinoTextGeometryEngine | no dedicated text workspace identified | host text service source | TextDomainTests | Planar engraving execution; logo/curved support gaps |
| 15 Technical validation | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Manufacturing; RhinoManufacturingInspector | validation workspace model/tools | RhinoValidationCommandService source | ManufacturingValidationTests, RepresentativeSettingTests | Live measurements/markers and documented missing corrections |
| 16 Measurement/drawing | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Measurement; RhinoMeasurementCommandService | Measurement view exists; transport unbound | host/projection source | MeasurementTests, MeasurementEngineTests | Bind transport, true drawing outputs, live unit/section tests |
| 17 Materials | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Materials; RhinoMaterialCommandService | MaterialWorkspaceView | host source | MaterialAssistantTests, MaterialWorkspaceTests, PresentationComposerTests | Actual assignments/render appearance; no appearance guarantee |
| 18 Animation | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Animation; RhinoAnimationCommandService | Animation view; transport unbound | host source | Python mirror only; no dedicated C# suite identified | Bind transport, real playback/frames; no encoder output |
| 19 Rendering | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Rendering; RhinoRenderSceneService | Rendering view; invalid shared Border/transport | ViewCapture path source, not proven render-engine job | mirror_phase19.py; no dedicated C# suite identified | Wire transport, real output; photorealistic engine validation |
| 20 Export | **IMPLEMENTED BUT NOT RUNTIME VERIFIED** — Domain/Export; RhinoExportService; IPC minor 17 | Export view incorrectly nested; transport unbound | host export source | validate_phase20.py only; no dedicated C# suite identified | Compile/wire UI, real files/reopen and pending orchestration |
| 21 CAD project files | **SOURCE CODE ONLY** — Domain/Projects; ProjectMetadataFile, ProjectSnapshotStore | project browser not implemented | live save/recovery adapter missing | ProjectDomainTests, ProjectSnapshotStoreTests | Keep core; implement/test live save/browser/interrupted recovery |
| 22 CRM/quotes | **SOURCE CODE ONLY** — Domain/Business models | not implemented | not implemented | BusinessPricingTests | Freeze non-core CRM/ERP expansion; isolate dependencies |
| 23 Physical inventory | **SOURCE CODE ONLY** — Domain/Inventory; posting adapter; draft SQL | not implemented | not implemented | InventoryTests | Freeze non-core; draft RLS/RPC untested, no deployment claim |
| 24 Workshop | **SOURCE CODE ONLY** — Domain/Production; JobCardHtmlWriter | not implemented | production is not CAD host integration | ProductionTests, JobCardHtmlWriterTests | Freeze ERP; preserve reusable patterns |
| 25 Physical QC | **SOURCE CODE ONLY** — Domain/Quality; InspectionReportFile | not implemented | supplied values only, no live CAD adapter | QualityTests, InspectionReportFileTests | Freeze physical QC; retain technical CAD validation direction |
| 26 Packaging/dispatch | **SOURCE CODE ONLY** — Domain/Packaging; TrackingImageGenerator | not implemented | not implemented | PackagingTests, TrackingImageGeneratorTests | Freeze shipping; images/unicity/dispatch not runtime verified |
| 27 No authorized phase implementation identified | **NOT IMPLEMENTED** — none identified | not implemented | not implemented | none identified | No Phase 27 requirements/implementation found; do not invent status |

Paths: domain folders under `src/Core/JJ.JewelCad.Domain/`; Rhino files under `src/Rhino/JJ.JewelCad.RhinoPlugin/`; UI under `src/Desktop/JJ.JewelCad.Customer/`. Test suite full paths and declared methods are listed in Inventory.json. No test named here was executed as C# in this environment. For exact earlier source gaps retain `docs/development/Previous-Phases-Outstanding-Work.md` and phase reports, reconciled against this current audit rather than treating historical prose as proof.

Freeze does not mean delete: preserve non-core source and tests, but do not develop shop/workshop/dispatch features as prerequisites for AI jewellery CAD. No physical QC approval or inventory number should gate the core CAD modelling workflow.
