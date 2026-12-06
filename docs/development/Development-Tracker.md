











> **Standing layout / workflow requirement:** [Integrated CAD product direction](../architecture/Integrated-CAD-Product-Direction.md). MatrixGold-style top/right jewellery controls + left AI Workshop + actual Rhino 8 center must share the same document. A standalone companion/chat UI is not final acceptance.

> **AI jewellery source checkpoint:** [implementation/API/status](ai-jewellery/Implementation-Status.md). Bounded spec, proposal adapter, compiler and scope checks added; full approved Rhino vertical slice is NOT IMPLEMENTED. New C# tests remain unexecuted.

> **Current execution audit:** see [`Actual-Project-Audit.md`](../audits/current-repository/Actual-Project-Audit.md) and its Phase 01–27 matrix. Actual C# builds/runtime tests remain blocked; Python results are reported separately. No product phase is runtime-verified by this audit.

> **Product direction correction — supersedes business-phase expansion:** JJ-JEWEL-CAD is an AI-powered jewellery CAD application with genuine Rhino 8 editable geometry, not shop ERP/POS/accounting/inventory/workshop management. Existing work is preserved; non-core business modules are frozen pending safe isolation. Historical Phase 22–26 entries are not the forward core roadmap. See [`Product-Direction-Correction-Audit.md`](../audits/Product-Direction-Correction-Audit.md) for evidence, status and the ordered AI-to-Rhino correction plan. No product module was removed by this audit.

# Phase 01 Development Tracker

**Overall Phase 01 status: In Progress — external verification pending.** The user authorized Phase 03 customer UI work, separately authorized request-specific Phase 04 Rhino integration work, request-specific Phase 05 jewellery domain/ring band work, request-specific Phase 06 advanced ring designing/ring creation tools work, request-specific Phase 07 gemstone database/stone modelling work, and request-specific Phase 08 advanced gemstone-setting/prong modelling work request-specific Phase 09 advanced earrings/pendants/necklaces CAD engine work request-specific Phase 10 advanced bracelet/bangles/kada CAD engine work request-specific Phase 11 advanced NURBS, SubD and organic surface engine work request-specific Phase 12 jewellery components library/smart parts/reusable design assets work and request-specific Phase 13 jewellery design templates, presets and professional design workflow work while feasible Phase 01/02 review continues. Available source, documentation, and static checks are progressing; host-dependent checks and owner/vendor inputs are listed as pending below. This status does not claim Phase 01 complete. The separate PDF-plan P001 discovery track remains recorded in `docs/plan/phase-tracker.md` and retains its own gate. Phase 05 is tracked in `Phase-05-Report.md`; Phase 06 is tracked in `Phase-06-Report.md`; Phase 07 is tracked in `Phase-07-Report.md`; Phase 08 is tracked in `Phase-08-Report.md`; Phase 09 is tracked in `Phase-09-Report.md`; Phase 10 is tracked in `Phase-10-Report.md`; Phase 11 is tracked in `Phase-11-Report.md`; Phase 12 is tracked in `Phase-12-Report.md`; Phase 13 is tracked in `Phase-13-Report.md`.

On 2026-12-01, a fresh host probe found Debian 12 x86_64 without .NET SDK/MSBuild, Windows/WPF, Rhino 8, or RhinoCommon. The user-selected targets (`net10.0-windows` WPF and `net8.0` Rhino 8 plugin) are implementation choices, not compatibility evidence. Product build/test/launch attempts stop with shell exit 127 because `dotnet` is unavailable, so no product build or C# test ran. Phase 01 is in progress with host/owner work pending; Phases 02 and 03 also remain in progress. The current combined-validator result (Phases 01–07 and project foundation) is recorded in `Phase-07-Report.md`.

| Phase | Task | Description | Current artifact/status | Build result | Test/verification result | Remaining work |
|---|---:|---|---|---|---|---|
| 01 | 01 | Inspect OS, .NET, IDE/workload, MSBuild, Git, Rhino/RhinoCommon, disk and tools | Historical inventory plus refreshed bounded host probe recorded in `Environment-Setup.md` and `docs/plan/environment-assessment.md` | Not applicable | Debian 12 confirmed; .NET/Windows/Rhino toolchain unavailable | Qualify exact SDK/Windows/Rhino toolchain on a suitable host |
| 01 | 02 | Repository setup, branch/ignore rules, license, docs, CI and clean checkout | Repository standards, docs and workflow exist on the active Arena branch | No product build | `validate_project_foundation.py` passed its repository/docs checks; not a clean Windows product build | Confirm a clean Windows checkout/build on qualified host |
| 01 | 03 | Solution, projects, references and tests | `JJ-JEWEL-CAD.sln`, `.csproj` files and five test projects exist | Not run; SDK unavailable | Architecture and project-inventory static checks pass; no compile/reference test | Build and resolve project references when host is available |
| 01 | 04 | Customer WPF startup, DI, logging, theme, navigation and settings | Phase 03 work expanded the MVVM workspace, command/menu/shortcut routing, theme dictionaries, searchable tools, window placement, provider plan UI, attachments, and consent/review flows | Not run; no .NET SDK/Windows host | Static XML/source checks only; no WPF launch/UI automation | Build and launch on Windows; complete all workflows and automated UI evidence |
| 01 | 05 | Separate owner WPF application and secure owner services | Separate `JJ-JEWEL-OWNER.exe` source, sign-in and server-routed licensing UI exist | Not run | No auth/authorization integration test | Confirm server role policy and owner UI on qualified environment |
| 01 | 06 | Rhino 8 RhinoCommon plugin entry, metadata, commands and document adapter | `net8.0` plugin source, status command, versioned/current-user IPC (envelope protocol minor 4; ring-band operations negotiate at minor 2, ring design operations at minor 3, gemstone operations at minor 4), revision tracker, document/object/selection/change operations, point/sphere/line allow-list, and typed ring-band create/regenerate/inspect, typed ring design create/regenerate/inspect, and typed gemstone create/regenerate/inspect sources exist | Not run; RhinoCommon requires installed Rhino 8 reference | No plugin load, document, viewport, undo, geometry, or IPC runtime test | Build against exact Rhino 8 `RhinoCommon.dll`, install/load and test a real document, including ring-band and advanced ring operations |
| 01 | 07 | Domain/Application/Infrastructure/Presentation boundaries | Layered source, adapters, composition, architecture docs and dependency test source exist | Not run | `validate_phase02.py` passes architecture-document checks; C# architecture tests not run | Compile references and test DI/dependency rules on qualified host |
| 01 | 08 | Nullable/style/analyzers/logging/errors/tests/CI | Shared package/build policy, redacted logging, five test projects (including customer UI model/layout and async-command busy/cancellation cases), and repository workflow exist | Not run; .NET unavailable | Current-tree static validators pass; C# tests could not start because `dotnet` is missing | Run C# tests and Windows/Rhino CI once host/toolchain is available |
| 01 | 09 | System, structure, environment, build and tracker docs | Architecture, Rhino plugin, build, environment and tracker docs are updated | Not applicable | Current `validate_repository.py` run passes Phase 01–05 and project-foundation static checks; this does not verify product behavior | Keep docs synchronized with product verification evidence |
| 01 | 10 | Sweep Tasks 01–09; full build/test; clean-checkout evidence | Local source/docs review is in progress; external evidence pending | Static validators pass; product build/test did not start (`dotnet` unavailable) | Phase exit evidence remains pending, not a phase-level stop | Complete listed Windows/Rhino checks and owner approvals, then record the final sweep |

## Pending work — external evidence and approvals

| Pending item | Resume trigger |
|---|---|
| Windows/.NET restore, builds, and C# test suites | Qualified Windows x64 host with the chosen SDK and Windows Desktop targeting pack. |
| WPF startup, DPAPI, DPI, keyboard, and accessibility checks | Windows desktop session; record safe, non-secret evidence. |
| Rhino plugin load, live IPC, document/geometry, cancellation, and undo checks | Rhino 8 install plus its matching `RhinoCommon.dll`. |
| Exact platform compatibility and owner approval (DEC-001..003, DEC-013) | Record supported Windows/Rhino versions and obtain the product-owner baseline sign-off. |
| Full Phase 01 exit sweep | After the above evidence and approvals are available. |

## Phase exit decision

Phase 01 is **In Progress — external verification pending**, not complete. Continue feasible source/document work and record unavailable Windows/Rhino items above as pending. Phases 02, 03, 04, 05, 06, and 07 remain in progress and unverified at the product level. Request-specific Phase 06 (advanced ring designing & ring creation tools), Phase 07 (gemstone database & advanced stone modelling), Phase 08 (advanced gemstone setting & prong modelling), Phase 09 (advanced earrings, pendants & necklace CAD engine), Phase 10 (advanced bracelets, bangles & kada CAD engine), Phase 11 (advanced NURBS, SubD and organic surface engine) Phase 12 (jewellery components library) and Phase 13 (jewellery design templates, presets & professional design workflow) are separately authorized and in progress. No request-specific authorization waives the Phase 01–11 evidence gates or completes any PDF-derived phase. Phase 11's own status is in progress: T01–T09 have source, T10 is not complete, and no build, test or Rhino execution has run. Phase 12's own status is in progress: T01–T07 and T09 have source with behavioural Python mirrors measuring them, T08 is partially implemented (scopes are metadata; server-side enforcement, publishing and permission workflows are documented gaps), T10 is not complete, and no build, C# test, WPF render or Rhino execution has run. Phase 13's own status is in progress: T01 and the template/preset/rendering core of T02-T05 have source with 316 static checks and 64 mirrored behaviour checks measuring them, T06-T09 are not started, T10 is not complete, and no build, C# test, WPF render or Rhino execution has run.

## Phase 12 progress (request-specific, separate from the PDF plan)

| Task | Status | Evidence | Not done |
|---:|---|---|---|
| T01 | Source | Metadata model, 5 kinds, versioning refusals, recipe-based persistence, architecture notes in Phase-12-Report | No compile |
| T02 | Source | 34 components across all 8 families; 10 parametric; every one builds a closed measured mesh | No Rhino load |
| T03 | Source | Binder, ranges, dependent parameters, derived read-only in UI; `t_parametric` measures the relationships | No `dotnet test` |
| T04 | Source | Assembly, anchors, mating symmetry (100 pairs), transform error 0.00e+00, collision tolerance | No assembly UI |
| T05 | Source | Panel with 11 real commands; `t_component_ui` 42 checks; XAML well-formed | Never rendered |
| T06 | Source | Real-mesh preview, origin/point/plane placement, approval hash covers parameters, staged replacement | Not executed in Rhino |
| T07 | Source | Atomic store, backup/restore, import validation; `t_library_store` 17 checks incl. crash-mid-write | No UI import dialog |
| T08 | Sources only, undeployed | Scopes; audit events; service-role scan over both binaries; RLS migration and `publish-component` Edge Function, 57 static backend checks (ADR-0008) | Migration not applied, function not deployed, no RLS negative test, no owner UI, no catalogue sync |
| T09 | Source | Advisor (20 checks), transport, confirmation gate; advisor cannot mutate | No end-to-end run |
| T10 | Not complete | This table and Phase-12-Report list the gaps | Full sweep requires a toolchain |

Static: `validate_phase12.py` 84 checks and `validate_phase12_backend.py` 57 checks; `validate_repository.py` runs both
alongside the eleven earlier phase validators plus arity and duplicate checks, all passing. No .NET SDK, WPF or Rhino is
present and nothing has been deployed to Supabase, so no build, execution or sharing claim is made.

## Phase 13 progress (request-specific, separate from the PDF plan)

| Task | Status | Evidence | Not done |
|---:|---|---|---|
| T01 | Source | `Domain/Templates/`: metadata (id/name/category/version/author/tags/preview/units/created), 5 kinds, 4 engines, parameter schemas with ranges and choices, versioning with backwards-move refusal, migration chains with gap refusal, compatibility ordering, catalogue with search/discovery/lifecycle, renderer registry | No compile |
| T02 | Source | 15 ring templates (solitaire, halo, double halo, 3/5/7-stone, eternity, half-eternity, wedding band, cathedral, knife-edge, twisted, split-shank, bypass, tapered); `RingTemplateRenderer` builds a closed band with a real angle-modulated taper and superellipse section; `t_template_ring.py` 26 checks incl. analytic volume and winding | Not generated in Rhino; engine adapter to `RhinoRingDesignGeometryEngine` not written |
| T03 | Source | 8 earring + 5 pendant + 6 necklace templates; `OrnamentTemplateRenderer` drives the real `OrnamentEngine`; every style default is a verified engine enum member | No paired L/R generation pass; not executed |
| T04 | Source | 8 bangle + 4 kada + 4 bracelet templates; `WristwearTemplateRenderer` sizes from wrist circumference and drives the real `WristwearEngine`; closure/wall/decoration controls all consumed | Closure/collision checks not exercised beyond the engine |
| T05 | Source | 18 setting templates covering 12 cuts × prong/bezel/channel/pavé/flush/tension/basket/halo; `SettingTemplateRenderer` builds a real `SettingDefinition` and calls the `SettingEngine`; accent rows laid out by `ChannelStoneRun` | Not wired to the live gemstone database; no Rhino execution |
| T06 | Not started | Parameter schema/configuration/validation primitives exist | Unified editor, live preview, defaults restore, cancellation, undo |
| T07 | Not started | Catalogue search/filter/sort and `TemplatePreview` exist | WPF browser, details page, start screen, favorites, recent |
| T08 | Not started | Migration chain and manifest exist | Save-as-template, import/export, backup/restore, duplicate detection |
| T09 | Not started | — | Natural-language recommendations, approval gate, assembly proposal |
| T10 | Not complete | This table and Phase-13-Report list the gaps | Full sweep requires a toolchain |

Static: `validate_phase13.py` **316** assertions, wired into `validate_repository.py` alongside the thirteen earlier phase
validators plus arity and duplicate checks, all passing. Mirrored behaviour: `t_templates.py` 38 checks (catalogue rules,
compatibility ordering, migration chains, preset range integrity, manifest agreement) and `t_template_ring.py` 26 checks
(closure, outward winding, analytic volume, taper response, every control responsive); both 0 failures.

The validator was itself mutation-tested: eleven defect classes were injected one at a time and all eleven were caught.
It found twenty-plus real defects while the phase was being written — invalid enum names in four choice lists, an empty
`Bracelet` category, seventeen controls that no renderer read, and a ring band that closed perfectly but was inside-out.
No .NET SDK, WPF or Rhino is present, so no build, execution or geometry claim is made.

## Phase 14 progress (request-specific, separate from the PDF plan)

| Task | Status | Evidence | Not done |
|---:|---|---|---|
| T01–T05 | Source | Text engine: font parsing, counter resolution by nesting, raised/recessed/flush solids, validated closed curves, placement on planar/cylindrical/arc geometry with arc-length fidelity, nameplate sizing from measured lettering | No compile, no Rhino execution |
| T06–T09 | Source | `text.operation.execute` at protocol minor version 10, typed request/result contracts, approval gate for destructive operations, client and host version gates | Not executed in a live session |
| T10 | Not complete | `validate_phase14.py` passes; gaps listed below | Full sweep requires a toolchain |

Gaps recorded at close: engrave/recessed paths are planar only; `ImportLogo` is refused rather than implemented; there is no
dedicated WPF text workspace; the Phase-14 report document was not written.

## Phase 15 progress (request-specific, separate from the PDF plan)

**Manufacturing parameters and CAD design validation engine.** The distinguishing requirement of this phase is that four
different claims stay separate: geometrically valid CAD, satisfying configured constraints, appearing suitable for a chosen
manufacturing workflow, and requiring expert inspection. The engine never raises the third claim on its own, and every report
carries a disclaimer stating what it is not.

| Task | Status | Evidence | Not done |
|---:|---|---|---|
| T01 | Source | `Manufacturing/ValidationFinding.cs`, `ManufacturingRule.cs`, `ManufacturingProfile.cs`, `ManufacturingValidationEngine.cs`: severity/category model, versioned rules, coverage gaps, reproducibility key and digest, record of every parameter and rule version used, selection-or-document scope | No compile |
| T02 | Source | `JewelleryMaterial.cs`: gold (yellow/white/rose by karat), silver, platinum, palladium and custom; density is unit-aware (g/cm³ in, mm³→g out); nominal-versus-certified confidence with a required source for certified figures; catalogue with plausibility screening; versioning | No supplier data available, so all 11 shipped materials are `NominalReference` |
| T03 | Source | `StandardProfiles.cs` (6 guidance profiles), `WallThicknessAnalyser.cs`: 0.8/0.7/0.5/0.9/0.6 mm walls per category, prong diameters, clearance, channel and pavé spacing, measured-versus-limit on every finding | No `dotnet test` |
| T04 | Source | `GeometryIntegrityInspector.cs`: open edges, non-manifold edges, degenerate triangles, self-intersections (with an honest `-1` = not checked), duplicates, signed volume, winding; `RhinoManufacturingInspector.cs` defers to `Brep.IsValid`/`Brep.IsSolid` | Safe repair with rollback is **not implemented** |
| T05 | Source | `StoneSettingValidator.cs`: seat bearing and coverage, prong contact, bezel wall, channel depth, pavé spacing, collisions and unsupported contacts, aggregated worst-case across stones with per-feature gating | No visual markers; no representative ring/pendant/earring/bracelet test geometry |
| T06 | Source | `WeightEstimation.cs`: model metal, gemstone (null not zero), model total, production metal, measured weight, each with a `BasisStatement`; documented formula and unit conversion | No uncertainty interval beyond the stated assumptions |
| T07 | Source | Six `ApplicationDefault` guidance profiles; authority statements; effective dates; provenance keys; `profile.not_current` and `profile.no_rules` findings; import/export as a versioned JSON file (`ManufacturingProfileFile`) with consistency checks at import, and a registry that makes an imported profile resolvable by the host (`ManufacturingProfileRegistry`, 12 uncompiled tests) | Admin-published org profiles and customer private profiles with permissions are **not implemented** |
| T08 | Source | `ValidationWorkspaceViewModel.cs` and `CustomerMainViewModel.Validation.cs`: findings list, severity filters, measured-versus-limit display, before/after comparison, honest unavailable state; `validation.operation.execute` at protocol minor 11 | Locate-in-Rhino and marker/highlighting are **not wired**; never rendered |
| T09 | Not started | — | AI-assisted corrections: explain, propose, approve, allow-listed ops, revalidate, undo |
| T10 | Not complete | This table, the validator and the test suite below | Full sweep requires a toolchain |

Static: `validate_phase15.py` runs ~110 checks over the ten domain files plus the wire path and the workspace,
including test-suite presence and the specific claim-ladder assertions. It is wired into `validate_repository.py` alongside
the fifteen earlier phase validators and the two cross-file C# checks, all passing.

Mirrored behaviour (no .NET toolchain, so these are Python ports of the C# logic, not the C# itself):
`tools/mirror_phase15.py`, **38 checks, 0 failures**, now committed and executed by `validate_repository.py` on every run.
It previously lived in a gitignored `.scratch/` directory and was erased by an environment reset — a measurement that cannot
be re-run is not a measurement, so it lives in `tools/` now.

Rebuilding it from scratch found a real defect, and fixing it was possible without a compiler because the Python port
and the C# implement the same algorithm. On the reference shell the reported minimum wall **changed when only the height
changed** — 2 mm tall read 1.499196 mm, 4 mm tall read 0.999364 mm, with a 1.5 mm wall in both. The figure tracked the cap
thickness: samples were cast along a blend of the face and smoothed vertex normals, which on a flat cap tilts the ray down
the body, and the perpendicular correction against the opposite flat face turns that long path into a small number. Casting
along the face's own normal gives 1.499196 mm at every height from 2 mm to 16 mm. Three checks now guard it, and
reintroducing the blend fails two named mirror checks and two named validator checks.

Written but never compiled: 61 domain tests and 24 workspace tests. They have been reconciled member by member against the
committed sources — every constructor, property and method they call was dumped from the source rather than assumed — but no
compiler has seen them.

The validator was mutation-tested: a consolidated sweep of **ten defect classes** injected one at a time, all **10 caught**.
Getting there exposed three faults in the checks and the tests themselves rather than in the code they were meant to guard:

- a shell-winding check that encoded the *old* buggy pattern, so reverting the fix still passed;
- an unavailable-transport check that matched a phrase in a different method, so gutting the command into a silent no-op
  still passed;
- a mutation script whose replacement left the code uncompilable rather than wrong, which made a working check look broken.

Each was fixed and re-verified. The sweep is now a single script so a future phase can re-run all ten in one command.

## Phase 16 progress (request-specific, separate from the PDF plan)

| Task | State | Evidence |
|---|---|---|
| T01 Measurement architecture | Source | `Measurement`, `MeasurementUnits`, `MeasurementPrecision`, `MeasurementResult`, `MeasurementSource`; 70 static checks |
| T02 Jewellery measurements | Source | `JewelleryMeasurements` + the Rhino adapter's per-kind paths; 18 mirror checks |
| T03 Dimensioning engine | Source | `Dimension`, `DimensionStyle`, `DimensionPlacement`, association and `Remeasure`; 18 mirror checks |
| T04 Annotations and labels | Source | `Annotation`, `AnnotationLabels`; 10 mirror checks |
| T05 Automatic 2D views | **Partial** | `DrawingView` exists; **no host projection**, so no view can be generated from a Brep |
| T06 Sections and details | Domain source | `SectionPlane.CutMesh` and `TraceOutline`; 17 mirror checks. No Rhino Brep meshing path |
| T07 Sheets and title blocks | Source | ISO A4–A1, Letter, Tabloid; orientation; margins; `TitleBlock` with every required field |
| T08 Drawing validation and export | **Partial** | `TechnicalDrawing.Validate()` covers eleven fault kinds; **no PDF or DXF export** |
| T09 WPF and Rhino integration | **Partial** | `RhinoMeasurementCommandService`, `measurement.operation.execute` at minor 12, `MeasurementWorkspaceViewModel`. No XAML, no AI view advice, no locate-in-Rhino |
| T10 Sweep | Not complete | See the report |

### Verification status

Nothing compiled, nothing executed in Rhino. `tools/mirror_phase16.py` runs **164 checks, 0 failures** over the arithmetic;
`tools/validate_phase16.py` runs roughly **80 static checks, 0 problems**.

The API verification is stronger than previous phases and still short of verified: every Rhino geometry API used is recorded in
`Phase-16-RhinoMeasurementApiVerification.md` with its signature read from McNeel's published OpenNURBS binding source, which is
reachable where NuGet is not. That is signature-checked, not runtime-verified, and the document says so per row.

**Two defects were found by measurement, not by reading:**

- `GeometryMeasurements.PolygonArea` used a normalised vector type for the shoelace, dividing every area by the square of its
  edge lengths. A 2 mm square reported 1 mm²; a 96-gon disc of radius 10 reported 1.54 instead of 310. Found because the
  mirror's first run showed area = expected/4. Reintroducing it fails five named checks.
- The annular shell fixture's cap triangles were wound inward while the walls were wound outward, so its volume came out at
  exactly one third of the truth. A consistently wrong winding is invisible in a triangle count and shows only in the number.

One unverified API was **removed rather than shipped**: `BrepEdge.EdgeIndex` appears in neither the inspected source nor
elsewhere in this repository, and a description string is not worth a compile risk.

**Four more defects were found by asking whether an IPC operation could actually run**, which is a question no validator was
asking:

- `RhinoIpcDispatcher` read `payload.Surface?.DocumentId`; `RhinoSurfaceRequest` declared no such member. That is a compile
  error (CS1061) in Phase 13 code, invisible to seventeen phase validators because each one parses a single file.
- Text, validation and measurement were registered as requiring a document with no active-document fallback, and the
  dispatcher had no route to resolve one for any of them. Every such request would have been refused as "document
  unavailable" before doing any work — a well-formed request that can never succeed. **Phase 16's own measurement engine was
  among them.**
- `RhinoTextRequest`, `RhinoValidationRequest` and `RhinoMeasurementRequest` had no `DocumentId` member at all.
- During the fix, adding a `View` payload property without a constructor parameter meant a payload variant that could never be
  set; the new checker caught it in the same change that introduced it.

`tools/check_ipc_dispatch.py` now checks all three shapes permanently, and each was verified by reintroducing the defect and
watching it fail. It joins `check_csharp_duplicates` and `check_csharp_arity` as a cross-file check in
`validate_repository.py` — now **3 cross-file checks**.

### What blocks Phase 16 sign-off

1. No compile and no executed test. A single `dotnet build` on a Windows host with Rhino 8 would settle the `Brep.IsValid`
   question and a dozen signatures at once — and would have caught the surface `DocumentId` compile error immediately.
2. No export. PDF and DXF writers are neither in the geometry binding nor in any API this environment can inspect.

Drawing view generation is **no longer a blocker**: `opennurbs_hiddenlinedrawing.cs` is in the published source and
`RhinoViewProjectionService` is written against it. An earlier version of this tracker said that API "could not be inspected";
that claim was asserted without searching for the file, and it was wrong.
## Phase 17 progress (request-specific, separate from the PDF plan)

Materials, lighting presets and render-job validation. `Domain/Materials/` holds 27 polished metal appearances, 12 brushed, 10 satin,
2 matte, 2 hammered, 2 oxidised and 2 rhodium, plus 16 gemstone appearances with real refractive indices. Shader parameters are kept
separate from physical material records, and a material's provenance is stored in Rhino user strings so it survives a save.

**Status: `IMPLEMENTED BUT NOT FULLY VERIFIED`.** No compile, no executed test.

**Corrected in Phase 19.** This phase's verification document concluded that no part of Rhino's rendering configuration was inspectable.
Two parts were: `RhinoDoc.RenderSettings` and `RhinoDoc.Lights`. Both are now in use. The document carries a correction section.

## Phase 18 progress (request-specific, separate from the PDF plan)

Animation domain: timeline, keyframes with easing, exploded views, mechanical joints, path movement, chain articulation, camera
animation, playback and frame export. 16 domain files, contracts, IPC at minor 15, a host service, and a WPF workspace with transport.

**Status: `IMPLEMENTED BUT NOT FULLY VERIFIED`.** Camera preview is `BLOCKED BY EXTERNAL DEPENDENCY`; video export is `NOT COMPLETED`
and no exported video has ever been produced, because Rhino's SDK has no encoder and this build has none of its own.

## Phase 19 progress (request-specific, separate from the PDF plan)

Rendering. A new `Domain/Rendering/` namespace: immutable versioned scenes, polar studio lighting, nine category rigs, six
environments, nine camera compositions, a bounded render queue, an output type that refuses what the writer cannot produce, an
in-session scene library with forward-only restore, and an AI interpreter that emits typed plans against the shipped catalogue.

Two-tone and three-tone metal schemes (six of them) and per-stone lighting recommendations are added to the Phase 17 material layer
rather than beside it. The host service applies lights through `LightTable`, sets the ground plane through `RenderSettings`, captures
through `Display.ViewCapture`, writes the file itself, and reads it back before claiming it exists.

The WPF rendering workspace is reachable from the shell toolbar and Ctrl+7.

**Status: `IMPLEMENTED BUT NOT FULLY VERIFIED`.** Every task has real code and none has been executed. `validate_phase19.py` runs 135
static checks and `mirror_phase19.py` runs 73 executable ones, and the mirror found a real defect in the High-tier capture ceiling.

**Not completed: actual renders.** The brief requires real output from real CAD models for a gold ring, a diamond engagement ring, a
gemstone pendant, earrings and a bracelet, opened and checked. No Rhino here means no picture has been produced. Phase-19-Report §4
lists the eight checks to run first on a machine that has one.

**The distinction the phase insists on.** This is a viewport capture of real geometry, materials and lights — not a Rhino Render or
Raytraced engine render. Only the capture path was verifiable from McNeel's published source; the engine's job control was not.

**Refused, with the reason in the code:** depth of field, sample counts, denoising, exposure, bloom, EXR, WebP, HDR, video, and
per-light throw masks. None is on the inspected capture path, so none is offered.

## Phase 20 progress (request-specific, separate from the PDF plan)

Export, format interoperability and manufacturing validation. A new `Domain/Export/` namespace: twelve formats' worth of catalogue with a
support state that starts `Unknown`, requests whose path and extension must agree by construction, an outcome type that cannot report
completion without a file, a format matrix whose every row is evidence rather than a constant, mesh preparation in the three terms a casting
service quotes, five-valued manufacturing findings, a profile library where provenance is required, a build layout that refuses to call itself
slicing, a typed AI export plan with no script and no path, and a production package that cannot carry a secret.

The host exports through `Export`/`ExportSelected` and **never** `SaveAs`, because every `SaveAs` overload sets `UpdateDocumentPath = true`
and repoints the open document at the export — after which a Ctrl+S writes the model into the STL. Files are read back from the file system
after writing; a return value of `true` from Rhino is not treated as a file.

The WPF export workspace is reachable from the shell toolbar and Ctrl+8.

**Status: `IMPLEMENTED BUT NOT FULLY VERIFIED`.** Every task has real code and none has been executed. `validate_phase20.py` runs 101
static checks; there is no mirror for this phase, because the arithmetic that would be mirrored — a path, a byte count, a bounding box — is
Rhino's to perform and a Python port of it would prove nothing about the host.

**Not completed: actual exports.** The brief requires real files in each format, opened and checked. No Rhino here means nothing has been
written. Phase-20-Report §6 lists what is unproven; the API record §6 lists the five checks to run first on a machine that has one.

**Two corrections worth carrying forward.** An earlier pass concluded from the *Python* binding that `MeshingParameters` had no chord-height
and no maximum-edge-length control. It was wrong: `Tolerance` **is** chord height, and `MaximumEdgeLength` and `RefineAngleInDegrees` both
exist. The Python binder is a partial surface and absence from it means nothing until the C# is read. Nine other members that looked
plausible — `Intersection.MeshRay`, `BoundingBox.Empty`, `MeshFace.Center()`, `RhinoDoc.FileVersion` and five more — do not exist and were
caught before they shipped.

**Refused, with the reason in the code:** slicing, printer-ready jobs, STL exporter option keys, a public file-type catalogue, PDF drawing
export, self-intersection testing, stone-seat clearance, prong strength, and any claim that a geometric check is a manufacturing approval.


## Phase 21 — Project management (first increment)

**Status: NOT COMPLETED.** Project metadata, portable asset references, owner-scoped query and non-undo history models are implemented but unverified. Local snapshot storage stages native document/assets/metadata, verifies hashes and restores only to a new folder. This is not yet a live Rhino auto-save, browser or backup scheduler. C# tests are authored but unexecuted. Existing Phase 01–20 static regression gate passes; full source audit remains open. See `Phase-21-Report.md` for task-by-task status, storage semantics, security limits and remaining work. No Phase 22 progression.

## Phase 22 — Business management (first increment)

**Status: NOT COMPLETED.** CRM/order identity, workflow transitions and immutable dated quotation inputs/calculation models added in `Domain/Business`. Tests authored, not executed. No deployed database, RLS verification, business UI, PDF output or customer communications. Phase 21 preserved and remains incomplete. See `Phase-22-Report.md` for exact scope and outstanding Tasks 1–10; no Phase 23 progression.

## Phase 23 — Physical inventory (first increment)

**Status: NOT COMPLETED.** Unit/purity/stock-balance/purchase-delivery rules and dated valuation records added. Authenticated movement adapter and draft transactional/RLS migration implemented but not deployed or runtime-tested. No inventory UI, supplier/PO workflow, order-scoped reservations, transfers, FIFO accounting or AI integration yet. C# tests authored, unexecuted. Existing baseline static gate passes. See `Phase-23-Report.md`; previous phases remain incomplete/unverified and no Phase 24 sign-off is implied.

## Phase 24 — Workshop manufacturing (first increment)

**Status: NOT COMPLETED.** Added `Domain/Production` with order/project-linked job metadata, explicit saved-design approval references, configurable sequential stage/rework rules, capacity conflict checking, recorded time-cost and actual-vs-estimated material reconciliation. Printable HTML writer added; not PDF and not a complete job card. New C# tests authored, unexecuted. No production database/UI/material-issue/AI workflow exists yet. Existing static regression gate passes. See `Phase-24-Report.md` and `Phase-24-Previous-Phase-Audit.md`; no Phase 25 sign-off.

## Phase 25 — Quality control (first increment)

**Status: NOT COMPLETED.** Added immutable checklist/inspection/reinspection records, supplied-value dimensional comparisons, provenance-separated defect reviews, rework/approval record models and JSON inspection export. No actual Rhino QC, physical inspection UI, image model, authenticated approval/dispatch service, database persistence or PDF output. Fixed Phase 24 order/project category mismatch and added regression test. Tests authored but unexecuted; existing static gate passes. Full previous-phase audit remains open. See `Phase-25-Report.md`; no Phase 26 sign-off.

## Phase 26 — Packaging and dispatch (first increment)

**Status: NOT COMPLETED.** Packaging specification/assignment, opaque tracking payloads, retail checksum validation, library-backed Code 128/QR SVG generators, information-document version rules and shipment transition checks added. Dispatch preflight is fail-closed pending authoritative production/QC/stock/role services. No generated images decoded, PDFs printed, shipment sent or database deployed. Tests authored but unexecuted; existing static gate passes. See `Phase-26-Report.md`; full previous-phase audit and sign-off remain open, no Phase 27 progression.
