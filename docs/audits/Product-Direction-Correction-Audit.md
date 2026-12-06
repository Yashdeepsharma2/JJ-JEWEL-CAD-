# JJ-JEWEL-CAD — Product-direction correction audit

## 1. Executive decision and preservation

**Product:** professional AI-powered jewellery CAD, using genuine Rhino 8 editable geometry. **Not:** shop ERP, POS, accounting, billing, inventory, workshop staffing or dispatch management.

The user's latest direction supersedes earlier requests to expand Phases 22–26 as core functionality. Stop that expansion; preserve its existing source and reusable infrastructure. This is an audit and correction plan, not another development phase or a product-completion claim.

**Preservation commit:** `cb37eedc36e4dfb98c0f88addd3a4e43d73924be` on `arena/cf745bf6-jj-jewel-cad`, created before audit documentation changes. It captures all previously uncommitted Phase 21–26 product source, tests, dependency changes and reports (59 files, 3,220 inserted lines). The base is merge commit `e7ea51a7d45a4cfeef80c2feaaac7346f5d3f215`. No branch switch, source deletion, module move, database mutation, dependency removal or product-code rewrite was performed for this audit. The checkpoint is local Git history; no remote-backup/push claim is made. Ignored caches/scratch/credential paths are intentionally not committed.

**Audit coverage:** complete tracked-tree inventory, byte reads and SHA-256 hashes of **806 files**, including **634 C# files** and **18 projects**; all project files parsed for direct targets/references/packages. Focused semantic review covered AI planning, approval/execution, desktop composition, Rhino IPC, document synchronization interfaces, rendering/export wiring, late business namespaces and phase reports. Automated enumeration is NOT an exhaustive manual review of all 634 C# files, nor a security certification or runtime audit. Those deeper reviews remain required. No honest report can label all previous phases audited-and-verified from the static gate alone.

Companion deliverables:

- `Repository-and-Module-Inventory.md`: per-project targets, references, packages and module counts.
- `Repository-Inventory.json`: every tracked snapshot path, SHA-256, bytes, lines and project dependency inventory. It describes the preservation commit, not this report's later documentation additions.
- `Product-Correction-Static-Validation.txt`: actual baseline validator output from this audit.

## 2. Existing architecture and module inventory

| Layer | Existing implementation | Corrected disposition |
|---|---|---|
| Domain | `src/Core/JJ.JewelCad.Domain`, netstandard2.0; jewellery parameters/builders, designs, materials, settings, surfaces, templates, measurement, rendering/export; late business namespaces | Preserve CAD domains. Freeze non-core business areas; separate through reviewed dependency boundaries later. |
| Contracts | `JJ.JewelCad.Contracts`, Rhino-neutral typed requests/responses/protocol | Preserve and extend with typed jewellery-spec/plan contracts, not scripts. |
| Application | Service interfaces, plan dependency validation/execution, catalogues, compilers; stock-posting abstraction | Preserve CAD orchestration. Remove stock service from default composition only in a later isolated, tested change. |
| Infrastructure | Configuration, HTTP/retries/redaction, audit/files, local catalogue stores, current-user named-pipe client; late tracking/report writers | Preserve shared services. Keep optional business adapters outside the future core dependency graph. |
| AI | `AiPlanService`, provider/model catalogue, in-memory conversation store | Core; currently a minimal typed primitive planner, not a jewellery design-generation engine. |
| Rhino plugin | net8.0; locally referenced RhinoCommon, typed dispatcher, document revision tracker, jewellery engines | Core and central to editable geometry. Plugin `.rhp` packaging source exists. No verified load/build. |
| Customer desktop | `JJ-JEWEL-CAD`, net10.0-windows WPF MVVM; design/AI workspace, modelling studios, materials, measurements, animation/render/export views | Core companion. Fix source composition/build gaps before expanding features. |
| Owner desktop | Separate `JJ-JEWEL-OWNER`, net10.0-windows WPF; licensing/owner composition | Preserve separation and required owner/security functions; do not turn it into ERP. |
| Hosting/licensing/security | Shared DI, licensing, Windows secret/token protection | Preserve security, product access and clear customer/owner boundaries. |
| Supabase | Auth/profile, storage/PostgREST/edge adapters; component migration/function and inventory draft migration | Keep authenticated CAD project/asset/account support. Do not deploy new ERP schema as core. Remote state not inspected. |
| Tests/tools/docs | Five C# test projects, Python static/mirrored harnesses, architecture/ADRs and phase reports | Preserve; add genuine build/runtime evidence rather than promoting static checks. |

Existing architecture decision `docs/decisions/ADR-0004-rhino-connected-window.md` specifies **Rhino-primary + separate WPF companion**, not a fake/embedded browser viewport. Keep it unless the user explicitly changes that choice. Genuine Rhino owns the editable document and viewport; WPF owns AI planning/review/configuration.

## 3. Completed functionality report — distinguish source from verified product

The following work is present in source, but should be labelled **IMPLEMENTED BUT NOT FULLY VERIFIED**, not production-complete:

- Strongly typed dimensions, parametric design state and jewellery-specific parameter/recipe models.
- Ring band/advanced ring, gemstone, setting, ornament, wristwear, text/surface/component engines and associated Rhino adapters.
- AI consent, configured HTTPS provider request, secret-store access, bounded JSON plan parsing and allow-list conversion.
- Plan preview/approval flow, dependency sorting, revision guard and sequential typed execution; failed/cancelled outcomes recorded.
- Current-user local named-pipe contracts/client/server, registered dispatch handlers, Rhino UI-thread invocation, revision/object/selection/change-feed operations and bounded approval replay cache.
- Materials/measurement/animation/render/export domain/UI/host source, with important wiring gaps below.
- Local file staging, metadata/snapshot/integrity routines, configuration and audit patterns.

**COMPLETED AND VERIFIED in this audit:** preservation Git commit exists; tracked-file/dependency inventory generated; existing Python static gate executed successfully. These are audit tasks, not proof that the CAD application runs. No jewellery generation, edit, save, render or export has been newly runtime-verified here.

Previous statements that Phases 17–20 or all tasks were "complete" should be read as historical overstatements: source and passing static checks do not establish product completion. Phase 21–26 reports themselves record partial implementation. None is promoted by this audit.

## 4. Incomplete functionality report and prioritized findings

| Priority | Finding | Source evidence | Required repair/verification |
|---|---|---|---|
| P0 | WPF shell has an invalid single-child container | `MainWindow.xaml` around lines 2714–2721: one Border contains both `RenderingWorkspaceView` and `ExportWorkspaceView` directly | Give each workspace its own correct container/visibility binding; compile WPF and exercise navigation. XML well-formedness is insufficient. |
| P0 | Generic AI planner cannot express jewellery | `AI/AiPlanService.cs` prompt and `ToDomainStep`: only CreatePoint/CreateSphere; `DesignPlanStep.Operation` is the primitive GeometryOperation type | Add jewellery-specific specification and typed operation union/compiler using existing engines. Do not solve by allowing arbitrary script strings. |
| P0 | Image-to-editable-CAD pipeline absent in inspected planning path | `AiPlanRequest` has text/document/model fields only; desktop accepts `.txt/.md/.csv` | Add image consent/validation, real multimodal provider adapter and bounded extraction of geometry parameters with uncertainty/clarification, then compile to typed operations. Never treat a generated picture as geometry. |
| P0 | Application build/test evidence absent | No installed dotnet/MSBuild/csc/Mono; mixed netstandard2/net8/net10 targets | Provision qualified CI/Windows host and run solution/test/plugin build matrix before reliability claims. SDK installation remains an environment/network blocker. |
| P1 | Later workspaces have incomplete transport composition | Repository search finds `UseRenderTransport`, `UseAnimationTransport`, `UseExportTransport` definitions but no source call sites | Trace DI/startup, supply real request transports, then test actual view-to-host paths. Do not call view existence integration. |
| P1 | Export UI state misleading/incomplete | `CustomerMainViewModel.Export.cs`: `IsExportAvailable` checks nonnull document service, while actual send requires `_exportTransport`; open-folder handler sets status only | Use actual connection/transport capability state and real folder action or remove unsupported control. |
| P1 | Export navigation incomplete | Workspaces enum has Export, but `ActiveWorkspaceName` falls back to Design and no IsExportWorkspaceVisible property | Add correct visibility/name notifications alongside shell repair and UI tests. |
| P1 | Rendering is capture, not proven photorealistic rendering | `RhinoRenderSceneService` uses `ViewCapture.CaptureToBitmap` | Preserve capture; implement/test supported render-engine settings/job/output separately. No current photorealism sign-off. |
| P1 | Natural-language editing lacks a rich jewellery plan contract | Primitive plan lacks typed ring/stone/setting edit/reference operations, though dedicated studios and host services exist | Stable selected component/object mapping, old/new parameter preview, revision-bound confirmation, scoped regeneration and undo tests. |
| P1 | Two-way semantic synchronization unproven | Revision tracker/change-feed interfaces exist; no demonstrated continuous AI design-state reconciliation | Implement/test stale selection handling, document switch, reconnect, host edits and invalidation of pending plans. Change feed availability is not semantic sync. |
| P1 | Provider capabilities assumed rather than negotiated | `AiModelCatalog`: fixed 128000 context and supportsStructuredOutput=true; `AiPlanService` uses one chat-style wire format | Explicit capability/config validation and schema/vision adapters per provider, not inferred universal support. |
| P1 | Plan execution is sequential, not whole-design atomic | `DesignPlanService.ExecuteApprovedAsync` stops on failure, records partial result | Define staged design transaction/rollback semantics and accurate partial-state review; preserve working geometry on failed jewellery edits. |
| P2 | Conversations are memory-only | `InMemoryAiConversationService` | Persist only with privacy/retention decisions; distinguish provider output from actual applied CAD history. |
| P2 | Project recovery/file evidence incomplete | Phase 21 records/snapshots lack tested live Rhino save integration | Keep native 3dm; implement verified save/copy/reopen and interruption tests. |

These are source findings, not compiler diagnostics. In particular the Border content rule is a concrete WPF build blocker even though this environment has not run the compiler. Other undiscovered compilation/runtime defects may exist.

## 5. Business modules identification and safe-isolation report

| Non-core area | Files / integration observed | Plan — preserve, do not expand as core |
|---|---|---|
| Customer CRM/orders/quotes | `Domain/Business/*` (5 files), business pricing tests | Freeze. CAD brief/project metadata may later reference an external customer identifier without importing CRM workflows. |
| Shop inventory/purchases | `Domain/Inventory/*` (4 files), `IInventoryMovementService`, `SupabaseInventoryMovementService`, inventory SQL and tests | Freeze. Remove default inventory registration only after dependency/regression review, retain optional adapter source/history. |
| Workshop ERP | `Domain/Production/*` (6 files), job-card HTML writer/tests | Freeze staffing/scheduling/costing. Preserve general scheduling/event/file-safety patterns as examples, not core features. |
| Physical QC/rework | `Domain/Quality/*` (5 files), inspection JSON exporter/tests | Freeze physical inspection/approval workflows. Keep CAD dimensional checks in the core technical validation direction after reviewed separation. |
| Packaging/dispatch/barcodes | `Domain/Packaging/*` (4 files), SVG generator, verification tool, associated tests | Freeze shipping/labels/product-document features. Retain optional code, not an AI CAD prerequisite. |
| POS/GST billing/accounting/refunds | No dedicated functioning subsystem identified in the scoped source/dependency scan | Do not invent one or continue it. Quotation tax arithmetic is not a GST accounting implementation. |

**Not already safely isolated:** namespaces live inside SDK-style shared projects and therefore still compile. Infrastructure references QRCoder/ZXing packages for packaging. `AddJewelCadSupabase` registers the stock service, and shared hosting calls it for customer and owner. Thus “not visible in UI” does not mean absent from the build/composition graph. Conversely, no CRM/inventory/workshop/dispatch workspace navigation was found in `CustomerWorkspace`; these are mostly models/adapters, not working ERP applications.

Future isolation should introduce optional business assemblies/composition or reviewed conditional boundaries, move dependencies with their code/tests, and remove optional registrations/packages from core only after compiling both configurations. Do not blindly move folders, delete SQL, revert the whole Phase 21–26 checkpoint or claim a namespace move is architectural separation. Do not run inventory migrations as part of CAD onboarding. Check any real deployed schema separately before remote changes; no database rollback is authorized by this report.

## 6. Reusable code identification

**Keep as core:** Phase 21 Projects metadata/native-document identity/assets, file snapshot integrity foundations (with pending recovery verification); Phase 01–20 geometry/parametric/domain/contract/host services; CAD materials/gemstone/component catalogues; typed validation and allow-list compilers; current-user IPC; secure provider settings; authentication/licensing; logging/redaction; approval/revision checks; rendering/capture; mesh/export validation.

**Do not confuse names:** `Domain/Manufacturing` technical checks and `Domain/Export` manufacturing-oriented geometry handoff ARE core. `Domain/Production` worker/workshop ERP is not. Existing login `CustomerProfile` is required account data, not business CRM `Business/CustomerRecord`. A digital gemstone/material/component catalogue is not physical shop stock.

**Reuse patterns carefully:** JSON staging + flush + non-overwrite, hash manifests, explicit estimates/provenance, immutable histories and approval records are useful. They still need permissions, live host tests and concurrency review. Physical QC's DimensionalCheck can inform a CAD inspection service, but do not import physical final-approval workflow into geometry validation.

## 7. Rhino 8 integration status

Source architecture is genuine RhinoCommon, not a substitute mesh viewer. Plugin `JJ.JewelCad.RhinoPlugin.csproj` targets net8.0, references installed RhinoCommon through `RhinoSystemDir`, and copies output to `.rhp`. Customer/owner do not directly host the Rhino geometry process. Typed contracts bridge to registered host commands; `RhinoApp.InvokeOnUiThread`, current-user named pipes, revision/selection/snapshot/change operations and jewellery engines exist.

**Unverified:** exact Rhino 8 service-release compatibility, assembly/plugin load, document geometry generation for all jewellery families, Brep/mesh validity, object identity persistence, undo/rollback, save/reopen, reconnect and export. Some prior API research used 9.x sources; exact Rhino 8 surface must be compiled/checked against the selected installed SDK. CurrentUserOnly limits OS user access but is not executable peer authentication. Approval cache is bounded/in-process, not durable replay protection across restarts. Preserve protections; test threat boundaries instead of claiming absolute trust.

## 8. AI integration status and missing bridge

Existing pipeline:

`text + optional UTF-8 notes -> consent/configured HTTPS chat endpoint -> JSON point/sphere steps -> domain bounds/dependency checks -> plan preview and approval -> revision-bound named-pipe geometry calls -> Rhino primitive geometry`

Desired pipeline:

`prompt/reference image -> source-aware JewelleryDesignSpecification -> schema/range/units/catalogue validation + clarification -> typed jewellery modelling/edit plan -> user preview/approval bound to document revision -> existing Rhino jewellery engines -> editable model/object mapping -> user review/edit -> synchronized design state`

This missing **specification/compiler bridge** is the highest-value development target. Dedicated ring/stone/setting builders already exist; do not discard them or replace them with image generation. Provider keys remain in existing secret storage, no unrestricted generated scripts. Reference images require consent, bounded files, EXIF/privacy handling and an explicit statement that hidden dimensions/materials cannot be recovered with certainty. Ask for ring size, thickness and unobserved geometry rather than inventing precision.

No live provider authentication/request or image-to-geometry result was verified during this audit. Supabase connector discovery reports enabled, but no project/database, secrets or remote customer assets were accessed or changed. Connection availability is not provider/backend deployment evidence.

## 9. Build, test and phase-status report

- Baseline static suite: **PASS**, 21 phase validators (01–20 plus phase12 backend), foundation validators and four cross-file checks; IPC reports 22 request types, handler sweep 95 handlers. Actual output preserved in companion TXT.
- C# projects: 18, comprising 13 source projects and 5 test projects. Frameworks/references enumerated in inventory. Build tools absent here: no dotnet, MSBuild, csc or Mono. Full solution/customer/owner/plugin builds and C# tests **NOT RUN**.
- Windows/WPF, licensed Rhino, real provider, genuine CAD reopen/render/export and print/scanner checks **NOT RUN**.
- Prior Microsoft-host SDK download attempts failed under sandbox outbound restrictions. A qualified Windows runner/host with .NET 10 plus Rhino 8/.NET 8 support is the practical resolution; changing all frameworks just to fit this sandbox is not recommended.
- Do not add ever more static string checks as a substitute for compiler/runtime evidence. The invalid Border example demonstrates the blind spot.

| Earlier phases | Source status / corrected disposition |
|---|---|
| 01–04 | Foundation, architecture, WPF/IPC source present; qualified-host build/load evidence incomplete. Retain as core. |
| 05–11 | Jewellery geometry families and parametric/host code present; full genuine geometry/undo/runtime suites unverified. Core priority. |
| 12–14 | Digital component/template/text tools present; documented UI/import/logo gaps remain. Core priority. |
| 15–16 | Technical manufacturing validation, measurement/drawing source present; live host evidence and documented missing features remain. Core. |
| 17–20 | Materials/animation/render/export source present; transport, shell and real-output evidence gaps prevent completion. Core, with repairs. |
| 21 | Project metadata/file-safety foundations partial. Retain CAD project work; live save/recovery/browser unfinished. |
| 22–26 | Mostly business/inventory/workshop/QC/shipping models and adapters, not finished applications. Freeze non-core expansion and isolate safely later. Reuse only demonstrated CAD/shared foundations. |

Canonical Phase-02/Phase-14 report filenames are absent; trackers/alternate documents require reconciliation. Existing reports and Previous-Phases-Outstanding-Work.md remain a backlog, not sign-off. This audit does not claim all prior Task 10 requirements are completed.

## 10. Recommended correction plan — ordered, evidence-gated

### A. Stabilize the CAD baseline and isolate scope (next work)

1. Repair WPF single-child/navigation defects and add actual XAML builds; run all existing test projects and record failures.
2. Wire real render/animation/export transports and test disconnected/reconnected states without altering geometry engines unnecessarily.
3. Trace all business dependencies, then opt them out of default CAD composition/assemblies in a separately reviewed change. Preserve snapshot, tests/history and optional functionality. Keep project management, technical validation, digital catalogues, licensing and security core.
4. On Windows/Rhino 8 prove one ring band round-trip: typed request -> valid editable geometry -> undo -> save/reopen. Capture exact SDK/build versions and object IDs.

### B. Deliver the first genuine text-to-jewellery vertical slice

5. Define a versioned JewelleryDesignSpecification (category, dimensions/units, materials, stones/settings, constraints, assumptions and selected catalogue IDs) and allow-listed typed create/edit operations. Reject unknown/missing values, do not silently default safety-critical dimensions.
6. Compile one ring design with one gemstone/setting into existing engines. Preview interpreted parameters and assumptions before user approval. Bind approved plan to actor/document/revision and handle partial failures explicitly.
7. End-to-end acceptance: prompt -> inspect specification -> approve -> real editable ring + stone/setting -> change size/stone via prompt -> scoped regeneration -> undo/save/reopen. No image-only success criterion.

### C. Reference-image and editing/synchronization

8. Add consented bounded image input and provider-specific vision capability validation. Infer a proposal with uncertainty; request missing dimensions. Use the same typed compiler, not a separate untrusted script path.
9. Reconcile live Rhino selection/object IDs/component parameters with design state; invalidate stale proposals, handle manual host edits, document switches and reconnect. Add human confirmation for destructive edits.

### D. Broaden verified CAD capability and output

10. Extend the proven route to earrings, pendants, necklaces, bracelets, bangles/kada, settings, engraving and decorative patterns using existing domains. Preserve each supported engine and refuse unsupported operations accurately.
11. Verify actual render-engine workflow separately from viewport capture. Open and inspect real image files.
12. Finish CAD validation and manufacturing export; write/open actual 3dm/STL/other supported formats, verify units, validity, scope and document preservation. Improve project recovery through real interruption tests.

Each gate must have compile/test evidence and actual geometry/output checks before a feature is described as complete. No ERP feature development is required to satisfy these gates.

## 11. Changes made for this correction

Only: preserved the existing working tree in Git, generated audit/inventory/validation evidence, and documented the superseding product scope in the tracker. No product source, dependencies, registrations, database schema or application behavior changed during this audit. Safe isolation and CAD repairs are recommendations for the next development change, not work claimed complete here.
