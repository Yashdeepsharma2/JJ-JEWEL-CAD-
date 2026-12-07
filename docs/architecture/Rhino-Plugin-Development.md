# Rhino 8 Plugin Development

**Status:** Request-specific Phase 04 source is authorized and in progress, and request-specific Phase 05 jewellery domain/ring-band work is authorized and in progress (see `docs/development/Phase-05-Report.md` and `RhinoApiSupportMatrix.md`). The plugin/client source, typed protocol, and static checks exist, but no .NET build, C# test, Rhino load, Windows IPC, or geometry operation has been verified. The user selected `net8.0` for Rhino 8 and explicitly accepted the .NET 8 lifecycle risk; compatibility remains unverified.

## Scope and boundary

`src/Rhino/JJ.JewelCad.RhinoPlugin/` is the Rhino-hosted adapter. Rhino 8 remains the authority for the interactive document, viewport, selection, and actual CAD geometry. The separate `JJ-JEWEL-CAD.exe` WPF process is a companion client; it does not embed or simulate the Rhino viewport.

The plugin references the plain-value `JJ.JewelCad.Contracts` project and the `RhinoCommon.dll` supplied by the installed Rhino 8 host. It creates a small plugin-scoped dependency-injection container for its logger, revision tracker, command registry, dispatcher, and listener; it does not create the desktop `IHost` or load WPF, DPAPI, Supabase, AI, or licensing adapters.

## Selected target and SDK evidence

- Target framework: **`net8.0`** for the Rhino 8 plugin, as explicitly selected by the user.
- The user explicitly accepted the .NET 8 lifecycle risk so implementation could proceed. This decision is not evidence that the target builds or loads in a particular Rhino service release.
- McNeel's `Moving to .NET Core` guide, inspected at repository commit `d448ac8` on 2026-12-01, describes .NET 8 for Rhino 8.20 and recommends `net8.0` for Rhino 8 plugins. No exact Rhino/RhinoCommon installation is present in this sandbox.
- The project resolves RhinoCommon from `RhinoSystemDir` (or two configured default Windows paths) and marks the vendor reference `Private=false`. Do not copy or redistribute RhinoCommon with the plugin.
- The build target emits `JJ.JewelCad.RhinoPlugin.rhp` next to its managed dependencies. Keep the Contracts and framework dependencies available beside the plugin when deploying.

The following is a qualified-host instruction only; it has **not** been run:

```powershell
dotnet build .\src\Rhino\JJ.JewelCad.RhinoPlugin\JJ.JewelCad.RhinoPlugin.csproj `
  -p:RhinoSystemDir="C:\Program Files\Rhino 8\System"
```

See [`RhinoSdkVersionInfo.md`](../development/RhinoSdkVersionInfo.md) and [`RhinoCompatibilityReport.md`](../development/RhinoCompatibilityReport.md) for reference-only vendor evidence and the exact version gap.

## Plugin lifecycle and status command

`JJJewelCadPlugin.OnLoad` rejects a host whose major version is not 8, creates plugin-scoped logging/services, subscribes the document revision tracker, and starts the IPC listener. If startup fails, it stops partially initialized services and displays a generic message directing the user to redacted local diagnostics. `OnShutdown` stops the listener and unsubscribes the tracker on a best-effort basis.

`JJCADDESKSTATUS` reports the Rhino version and whether the local IPC listener is marked as running. Its presence in source is not evidence that the plugin loaded successfully; run it only after a qualified build and load test.

## Current local IPC protocol

The customer side is `NamedPipeRhinoClient`; the Rhino side is `RhinoIpcServer` and `RhinoIpcDispatcher`.

- The transport is a local byte-mode named pipe. The server permits one connected client instance and handles one negotiation plus one request per connection.
- Both ends request `PipeOptions.CurrentUserOnly`. This limits access to the current Windows user; it is **not** executable identity attestation, a cryptographic peer handshake, or protection from another process running as that same user.
- Hello negotiation exchanges the supported major/minor range. The plugin returns the selected protocol version, a random connection-scoped session ID, and a server nonce. The client nonce and server nonce are currently data fields only; neither side uses them to authenticate the peer or derive a secret.
- Each request is bound to the negotiated session and version. The client verifies response version, session ID, request ID, and correlation ID. Each new operation opens a new pipe connection/session.
- Frames use a 4-byte big-endian length followed by UTF-8 JSON. The configured maximum is 1,048,576 bytes. Both endpoints reject unknown JSON contract members; the server drops malformed, partial, or out-of-range frames without logging their contents.
- The envelope carries protocol version, request/correlation IDs, operation, expected document revision, deadline, session ID, and one typed payload. The dispatcher rejects unsupported operations, expired deadlines, incompatible major versions, and deadlines beyond its 30-second maximum. Normal desktop requests use a 3-second deadline; the server applies a 10-second timeout to one connection/request exchange.
- Rhino document operations are marshalled through `RhinoApp.InvokeOnUiThread`; the pipe listener does not perform RhinoCommon document mutations on its background thread.

The pipe name and protocol details are implementation constants, not a stable public API promise. Change protocol fields/operations only with coordinated desktop/plugin updates and contract review.

## Current operation allow-list

| Operation | Behavior | Current safeguards and limits |
|---|---|---|
| `document.snapshot.get` | Reports an explicit live document or the active document: runtime serial ID, name, revision, file basename, Rhino version, units, absolute tolerance, modified and active flags | Returns a disconnected/error result when the requested/active document is unavailable; does not send a full local path. |
| `document.list` | Returns up to 100 documents known to the plugin tracker, sorted by display name | The tracker seeds the active document on startup and observes document events afterward. A non-active document already open before plugin startup may not be in the initial known set until later discovered; this is not a durable all-documents inventory. |
| `objects.list` | Returns bounded object metadata and optional bounding boxes for a specified document | Page size is 1–200 with an offset bound; raw geometry bytes do not cross IPC. |
| `object.inspect` | Returns metadata for one object ID in a specified document | Requires a GUID and a live matching object. |
| `selection.get` / `selection.set` | Gets or changes selection for a specified document | Supports get, replace, add, remove, and clear; updates accept at most 500 unique object IDs and validate existence/selectability. |
| `document.changes.get` | Returns a cursor page from an in-memory document change feed | Limit is 1–200; tracker retains at most 2,048 events and at most 64 object IDs per event. The feed is volatile and may report truncated history. |
| `geometry.operation.execute` + `CreatePoint`, `CreateSphere`, or `CreateLine` | Creates one typed Rhino object in the exact target document | Requires a 64-hex approval identifier and exact expected document revision; finite coordinates are limited to absolute value `1,000,000`; sphere radius is positive and at most `1,000,000`; line length must exceed document tolerance; a Rhino undo record must open before geometry is created. |

Mutations run inside one Rhino undo record, close that record best-effort, attempt a view redraw, and return the created Rhino object ID and updated snapshot. If Rhino cannot open an undo record, the dispatcher refuses to create geometry. If finalizing a record fails after creation, the operation may already have changed the document; the failure is logged by event/type without payload and the client must refresh. The plugin accepts no generated source code, scripts, arbitrary commands, file paths, or model-selected endpoints.

## Approval and replay behavior

The application derives each per-step approval ID as lowercase SHA-256 hex from the user approval ID, plan ID, and step ID. The plugin validates only the 64-hex-character shape; it does not cryptographically verify the origin or contents of an approved plan. In-memory replay tracking stores completed approvals for the loaded plugin session, is bounded to 1,024 entries, and is not persisted across a Rhino/plugin restart. This mechanism is a duplicate-use guard, not an authorization system or substitute for explicit user approval and Windows process security.

## Document identity and revision behavior

The current document ID is `RhinoDoc.RuntimeSerialNumber`, which identifies the live document session and must not be treated as a durable project identifier. The revision tracker listens for document lifecycle, object add/delete/replace/undelete/attribute, document property, and selection events. Object/property mutations increment the revision; selection changes create feed events without incrementing the geometry revision. Plugin-owned mutations also record a revision/change event. This is a volatile change token, not a cryptographic document hash or a guarantee that every document-level setting/metadata change is represented. Event signatures and behavior remain unverified against an installed RhinoCommon assembly.

## Diagnostics, security, and failure limitations

- The JSON-lines diagnostics file is under the current user's LocalAppData, capped with a single rotated backup, and records event/time/category/level plus exception type only. It deliberately omits formatted messages, exception messages/stacks, IPC content, CAD geometry, credentials, and tokens. File-write failure is best-effort and must not block Rhino startup/shutdown.
- `PipeOptions.CurrentUserOnly` establishes a same-user OS boundary only. There is no signed-client check, peer executable attestation, mutual cryptographic authentication, or separately provisioned session secret.
- The one-time approval ID is not signed by the plugin and does not prove that a user reviewed a particular geometry payload. Do not rely on approval-ID shape alone for security decisions.
- A synchronous Rhino geometry mutation cannot be rolled back by cancellation after it starts. A pipe disconnect can leave the desktop unsure whether a request completed; callers must refresh the active document and must not blindly replay a mutation.
- Listener exceptions and malformed frames are contained without logging request/payload contents. Dedicated security review, recovery UX, and qualified Windows/Rhino testing remain outstanding.
- Only points, spheres, and lines are currently allow-listed. This is an integration scaffold, not a complete jewellery CAD modelling feature set.

## Installation and manual verification plan

No product build, installation, or manual check has been performed. When a qualified Windows/Rhino 8 host is available:

1. Build against the host's official RhinoCommon reference and record the exact Windows, .NET SDK, Rhino service release, and assembly version.
2. Install the `.rhp` and its managed dependencies through Rhino's supported plug-in management path; do not bundle RhinoCommon.
3. Load the plugin, run `JJCADDESKSTATUS`, and confirm listener startup/shutdown and dependency resolution.
4. Connect the companion; exercise hello negotiation, negotiated version, session/request/correlation binding, malformed/oversized frames, cancellation, pipe loss, and reconnect.
5. In disposable multi-document sessions, test snapshot/list, object paging/inspection, selection modes, change-feed cursor/truncation, and close/reopen behavior.
6. Execute explicitly approved point, sphere, and line operations; test stale document/revision rejection, tolerance and coordinate limits, undo-record failure, undo, redraw, approval replay, disconnect ambiguity, and plugin restart.
7. Verify diagnostics contain no prompts, file paths, geometry, credentials, raw exception message/stack, or IPC payload; record safe evidence and exact versions.

These are acceptance steps, not results. Request-specific Phases 04, 05, and 06 are authorized and in progress; this page does not mark any of them complete, does not authorize Phase 07, and does not change the separate PDF-derived P004/P009/P021/P022 status.

## Phase42 — bounded Pattern & Array Designer (source only)

This section is the implementation/operation guide, not evidence that Rhino loaded the plugin.
No screenshot, successful C# test, CAD file or live provider result was produced here.

### Architecture and operation reference

- `Domain/Patterns/JewelleryPatternDefinition.cs`: immutable schema version 1, count 1–128,
  bounded fixed pitch/radius, signed partial/full sweep, per-index rotation and additive scale,
  zero-based exclusions. `JewelleryPatternEngine` reuses `OrnamentRepetition` for baseline
  linear/full-circle math. It refuses to simulate Rhino curve/surface guides.
- `Workspace/PatternDesignerSession.cs`: actual detached Rhino geometry, placement transforms,
  guide sampling, broad-phase warnings, source/revision checks and additive undo transaction.
- `Workspace/PatternDesignerPanel.cs`: source/guide selection capture, explicit origin/direction,
  parameters, preview, approval, cancel and diagnostics. `JJPATTERNDESIGNER` opens the panel.
- TOP RUI menu/toolbar route and RIGHT properties navigation open the same panel. LEFT AI Workshop
  has navigation only; the existing basic reviewed AI pattern route remains unchanged.

Source pivot is the source bounding-box centre; source frame is world XY. Linear arrays use an
explicit unitized direction and absolute first-placement origin. Circular arrays are XY, full
circles omit the duplicate endpoint, partial arcs include both endpoints, signed sweep controls
direction. CurveLength solves normalized arc length; CurveParameter samples parameter intervals,
not physical spacing. Closed curves omit the duplicate seam. A perpendicular curve frame aligns
source local Z with the tangent. SurfaceUv samples underlying UV cell centres on one Brep face;
its oriented normal supplies target Z. A trimmed-face interior test checks the ANCHOR ONLY, not
component footprint or edge clearance. MirrorYZ reflects across world YZ through explicit origin.
Inactive mode parameters are labelled as such in the panel. No dimension is inferred from an image.

### Validation, identity and editing semantics

All generated objects must remain valid, transformed geometry. Exact duplicates of the retained
source or another new instance are refused. Pair bounding-box overlap is only a conservative
warning, not a collision, clearance or gemstone/prong safety result. Full-footprint boundary,
surface penetration, connectivity and manufacturing checks are unevaluated. At most 128 copies
and 100000 aggregate face/span complexity are accepted; operations remain synchronous on the
Rhino UI thread. Cancellation checks exist between adapter steps, not within Rhino kernel calls;
responsive progress/cancel UI and profiling are NOT implemented.

Input objects are not replaced or deleted. Apply creates independent geometry under a Rhino undo
record, checks insertion postconditions and attempts deletion of partial additions on failure;
uncertain rollback is explicitly reported. Consumed/revised previews cannot be applied again.
An identical persisted recipe already represented in the document is refused to prevent repeated
Apply duplication. Runtime undo/redo and persistence are UNVERIFIED.

Layer/material/colour display assignments are copied. Each new instance has a fresh pattern-instance
ID, shared pattern ID, index and JSON provenance recipe containing original source/guide IDs and
parameters. Smart configuration IDs, design/component identities and assembly links are deliberately
not cloned: a repeated Smart shape is NOT a new functioning Smart Component. Blocks and multi-part
assemblies are refused. Stored recipes are provenance, NOT a reconstruction or linked regeneration
engine. Native independent copies can be edited in Rhino; source propagation, replacement,
instance-aware regeneration and recipe reload remain NOT IMPLEMENTED.

### Gemstone patterns and AI schema

Existing `PaveFieldLayout`, `PaveSettingGenerator`, gemstone/setting host services and original
ornament repetition remain preserved. They are not wired into this new designer. Repeating selected
stone geometry is not a connected pavé, halo or cluster setting. No new specialized gemstone pattern
or secure component association is claimed. Attractors, multi-ring patterns, linked symmetry,
random variation and multi-guide distributions remain NOT IMPLEMENTED.

Schema version 1 is a LOCAL typed pattern definition, not an authorized AI operation schema.
No new provider request, automatic file/geometry disclosure, AI execution or image-to-pattern path
was added. Advanced natural-language pattern planning/history is NOT IMPLEMENTED. Existing
provider authentication/secret management and reviewed basic pattern operations are untouched.

### Phase42 requirement status (not a full Phase01–42 task audit)

| Requested sections | Status | Exact limitation |
|---|---|---|
| 1 previous-phase audit | SOURCE CODE ONLY | Historical inventory and validators reviewed; full per-requirement audit still incomplete |
| 2 architecture | SOURCE CODE ONLY | Bounded independent copies; no dependency/reconstruction manager |
| 3 linear | SOURCE CODE ONLY | Direction/count/fixed spacing/rotation/scale/exclusions; not variable spacing/end alignment |
| 4 circular/radial | SOURCE CODE ONLY | XY circular/partial signed arc only; no custom axis or multi-ring radial |
| 5 curve distribution | SOURCE CODE ONLY | One actual curve, length/parameter and tangent frame; no offsets/seam controls |
| 6 surface distribution | SOURCE CODE ONLY | One face, UV cells, anchor trim test; no footprint clearance |
| 7–9 pavé/halo/decorative families | NOT IMPLEMENTED | Existing engines retained separately; no new connected specialized layouts |
| 10 mirror/symmetry | SOURCE CODE ONLY | Independent world-YZ mirror only |
| 11 placement controls | SOURCE CODE ONLY | Count/pitch/radius/rotation/scale/exclusion/UV columns; other combinations absent |
| 12 attractors | NOT IMPLEMENTED | No attractor adapter |
| 13 collision/clearance | SOURCE CODE ONLY | Exact duplicate checks and bounding-box warnings only |
| 14 parametric editing | NOT IMPLEMENTED | Independent copies and provenance, no live regeneration |
| 15 preview | SOURCE CODE ONLY | Explicit rebuild, display-only preview, approval/cancel; no debounced live update |
| 16 workspace | SOURCE CODE ONLY | Menu/panel/LEFT navigation; not all requested contextual controls |
| 17 AI | NOT IMPLEMENTED | Advanced designer planning/execution absent; existing basic AI path preserved |
| 18 execution | SOURCE CODE ONLY | Native Rhino calls authored; no executed host evidence |
| 19 performance | SOURCE CODE ONLY | Count/complexity bounds; no profiling or nonblocking progress UI |
| 20 tests | SOURCE CODE ONLY | 23 authored domain cases; no executed C# or Rhino cases |
| 21 documentation | SOURCE CODE ONLY | This guide records implemented semantics and omissions |
| 22 non-CAD business expansion | OUT OF PRODUCT SCOPE | No business modules added |
| 23 build/runtime verification | BLOCKED BY EXTERNAL DEPENDENCY | dotnet and Rhino executables missing |
| 24 completeness audit | SOURCE CODE ONLY | This phase table is not a complete historical requirement audit |
| 25 execution rule | SOURCE CODE ONLY | Work started immediately; final acceptance not achieved |

### Evidence and qualified-host next steps

Official `mcneel/rhino3dm` branch `8.x` source signatures were inspected for
`Curve.NormalizedLengthParameter`, `Curve.PerpendicularFrameAt`, `Surface.FrameAt`, and
`BrepFace.IsPointOnFace`. This is reference API evidence, not installed RhinoCommon compilation.
No new external library is introduced. Build/test/host commands were attempted and failed to
launch because `dotnet`/`Rhino` are missing. Source syntax and phase/repository validators are
separate checks and must never be presented as C# or geometry runtime acceptance.

Next: qualified Windows/Rhino8 build; execute domain/application tests; load plugin; test all six
placement modes on genuine Brep/curve/mesh/SubD; verify transforms, source preservation, IDs,
trim refusal, duplicate Apply refusal, save/reopen, undo/redo and failure recovery. Then implement
multi-part setting/Smart identity mapping, strict AI plan review, full collision/footprint tests,
recipe reconstruction/regeneration and responsive bounded execution. No later-phase completion
or full Phase42 functionality is claimed.

## Phase43 — surface decoration and engraving (partial source, NOT runtime verified)

### Architecture, operation and integration guide

`Domain/Decoration/JewelleryDecorationDefinition.cs` is a version-1 local typed recipe, with
explicit geometry dimensions and adapter bounds (NOT manufacturing standards).
`Workspace/NativeDecorationBuilder.cs` prepares real Rhino tools without inserting anything.
It reuses `NativePreparedGeometry` and `NativeFinishingReview` for preview/approval, source identity,
replacement checks, undo and failure recovery. `SurfaceWorkshopSession.ProjectDecoration` reuses
Phase41's detached ownership/insertion workflow for projected curves. Milgrain distribution uses
Phase42's open/closed fraction convention. No competing pattern or text engine was introduced.
`DecorationDesignerPanel` is opened by `JJDECORATION` from TOP RUI menu/toolbar, RIGHT properties,
or LEFT Workshop navigation. Text/raised-text buttons call the existing `NativeTextTool` workflow;
its exact installed-font resolution, glyph handling, planar/cylindrical mapping and separate review
remain authoritative. No arbitrary-surface text support is implied. Phase17 materials/render paths
are unchanged: these tools produce CAD geometry, not bump maps or render-only textures.

### Milgrain guide

IndependentMilgrain creates NEW separate spherical Breps on a selected curve at equal arc-length
fractions. JoinedMilgrain requires an explicit editable solid Brep host and applies a union of each
bead with the working host. Diameter is explicit; spheres have full spherical height, not independently
adjustable bead height. Open paths include endpoints; closed paths omit the duplicate seam.
Pair centre distances and equal spherical diameters provide a sphere/sphere overlap check using
current document tolerance; overlapping beads are refused, not silently redistributed. A joined
bead must produce a single valid solid with increased host volume. Disconnected/no-op additions
are refused. There is no surface fitting or inferred host offset. Single row only; no variable sizes,
multiple rows, independent pitch or edge clearance. Independent beads are NOT an attached assembly.

### Engraving and relief guide

RoundGroove subtracts a capped round pipe along an actual curve; RaisedRoundPath unions that pipe.
The source curve is the pipe centreline. Width is diameter; the depth field must equal radius, so
an independently controlled groove depth cannot be silently ignored. Actual cut depth depends on
explicit path/host intersection, not a surface-normal offset inferred by this tool.

RaisedPlanarRelief/RecessedPlanarRelief require one closed planar source boundary without a detected
self-intersection. The boundary controls width/shape, the depth field controls signed extrusion along
the plane normal returned by Rhino. Inspect actual preview orientation: curve-plane normal is not
necessarily the host's outward normal. Capped extrusion must be a valid outward closed Brep. Boolean
union/difference must return exactly one valid closed solid and change volume in the requested
direction for every tool. No-op, split, invalid or disconnected results fail before commit. Host
replacement is separately reviewed, retains host ID and invalidates previous parametric regeneration;
source curve remains unchanged. Undo recovery is authored but not executed in Rhino here.

### Projection, ornament, filigree, inlay and texture status

ProjectDecorationCurves calls `Curve.ProjectToBrep` with explicit model-space direction and document
tolerance. It retains all returned segments, previews them, and inserts only after approval using the
shared Phase41 transaction. Actual Brep trims are delegated to Rhino's projection kernel. Projection
completeness, seams, self-intersection of projected segments and suitability for cutting are not
verified. Source/target IDs are recorded on derived projected geometry. Mapping/morphing, offsets,
curvature-aware placement and full-footprint boundary tests are not implemented.

Custom ornamental paths can be input curves, but no new floral/vine/scrollwork generator is claimed.
The Phase42 panel is linked, not duplicated; independent repeated shapes are not automatically
attached decoration. Filigree/openwork networks and structural connections, matched inlay
pocket/insert pairs, multi-region inlay and geometric texture families are NOT IMPLEMENTED.
No decoration profile persistence was added to Smart Component storage; no Smart identity is cloned.

### Validation, preview, editing and performance

`Intersection.CurveSelf` runs before tool generation and fails closed when unavailable or when an
intersection is returned. Output solid validity/orientation, spherical bead overlap and directional
Boolean volume changes are checked. A successful Boolean does NOT establish safe wall thickness,
local clearances, strength, accessibility, manufacturability or stone security. These are explicitly
unevaluated. Relief cannot silently claim a minimum remaining wall. Surface/curve validity does not
prove absence of every degenerate/internal region or self-intersection.

Panel parameter/source changes dispose detached previews and revoke approval. Document identity,
revision and tolerance changes invalidate pending work. Independent duplicate milgrain recipes are
refused. Expensive calls are synchronous Rhino kernel operations: cancellation is checked between
steps, not inside a Boolean/projection, and no responsive progress/cancel UI or profiling exists.
Input span/face/tool budgets are implementation bounds, not performance benchmark evidence.

Recipes and source IDs are provenance only; live dependencies, depth/spacing regeneration,
source replacement and controlled edit propagation remain NOT IMPLEMENTED. Independent geometry
can be edited/removed using native Rhino tools. No automatic recipe reconstruction is claimed.

### AI schema and safety

The local recipe is NOT an authorized provider/AI operation schema. Advanced decoration prompt
planning, history, image reconstruction and provider-to-geometry execution are NOT IMPLEMENTED.
LEFT Workshop provides navigation only. Existing reviewed text/basic pattern AI services, provider
selection, authentication and secure secrets remain unchanged; no keys, arbitrary scripts or new
provider disclosure were introduced.

### Requirement status and outstanding work

| Phase43 requirement | Status | Remaining limitation |
|---|---|---|
| 1 previous-phase audit | SOURCE CODE ONLY | Historical records/source/regressions reviewed; complete per-requirement Phase01–43 audit still outstanding |
| 2 modular subsystem | SOURCE CODE ONLY | Bounded builder and reuse paths, not all proposed services |
| 3 engraving | SOURCE CODE ONLY | Round pipe on custom curve only; no full style/profile/variable-depth collection |
| 4 text | SOURCE CODE ONLY | Existing reviewed planar/cylindrical text reused; arbitrary-surface/layout extensions absent |
| 5 milgrain | SOURCE CODE ONLY | One-row equal-size spheres, optional reviewed host union |
| 6 relief | SOURCE CODE ONLY | Simple planar boundary extrusion/Boolean only |
| 7 ornamental patterns | SOURCE CODE ONLY | Existing actual curve and Phase42 navigation; no new motif collection |
| 8 filigree/openwork | NOT IMPLEMENTED | No network/connection/structural validation workflow |
| 9 inlay | NOT IMPLEMENTED | No pocket/insert correspondence or clearance engine |
| 10 geometry textures | NOT IMPLEMENTED | Round path tools are not a full texture family |
| 11 projection/conformity | SOURCE CODE ONLY | Directional Brep projection only; completeness/seams unevaluated |
| 12 profile library | NOT IMPLEMENTED | No Smart profile storage/reuse integration |
| 13 interaction | SOURCE CODE ONLY | Explicit rebuild/preview/apply/cancel; not automatic live preview |
| 14 parametric editing | NOT IMPLEMENTED | Provenance only, no live regeneration |
| 15 validation | SOURCE CODE ONLY | Checks listed above, global wall/clearance/structural checks absent |
| 16 workspace | SOURCE CODE ONLY | One menu/panel/navigation path, not every requested individual tool |
| 17 AI | NOT IMPLEMENTED | Advanced decoration schema/provider planning/execution absent |
| 18 native geometry | SOURCE CODE ONLY | Actual Rhino API calls authored, not executed |
| 19 performance | SOURCE CODE ONLY | Budgets/cancellation boundaries, no responsiveness/profile evidence |
| 20 tests | SOURCE CODE ONLY | 23 authored domain cases; real Rhino/C# execution blocked |
| 21 documentation | SOURCE CODE ONLY | This existing guide updated; no runtime evidence fabricated |
| 22 business features | OUT OF PRODUCT SCOPE | No business module introduced |
| 23 builds/runtime | BLOCKED BY EXTERNAL DEPENDENCY | dotnet and Rhino executables missing |
| 24 final historical audit | SOURCE CODE ONLY | This task table does not replace the unfinished historical audit |
| 25 execution | SOURCE CODE ONLY | Current work started without waiting; full acceptance not achieved |

### API evidence, tests and next steps

Reference signatures inspected in official `mcneel/rhino3dm` branch `8.x` sources:
`Intersection.CurveSelf`, disposable `CurveIntersections`, `Curve.ProjectToBrep`,
`Brep.CreatePipe`, `Brep.CreateBooleanDifference/Union`, `Surface.CreateExtrusion`,
`Brep.CapPlanarHoles`, and `Curve.TryGetPlane`. This is API-reference evidence only, not installed
RhinoCommon type checking. No external geometry dependency was added.

New source files: decoration definition, NativeDecorationBuilder, DecorationDesignerPanel,
JewelleryDecorationDefinitionTests and validate_phase43.py. Modified: SurfaceWorkshopSession,
plugin registration, workspace commands, tool loader/RUI, properties and AI navigation, route
validators and this guide. Actual solution/plugin build, domain/application tests and Rhino launch
were attempted; all failed to start due to missing executables. 23 C# domain cases are authored,
not executed. Source validators and syntax checks do not prove any Rhino geometry result.

Qualified-host next actions: compile/load plugin; execute tests; build actual path/host examples;
verify every tool, self-intersection refusal, per-tool volume change, bead-overlap refusal,
projection segmentation and source preservation; test cancellation/failure recovery, text font/glyph
errors, material retention, save/reopen and undo/redo. Then implement responsive execution, real
wall/clearance tests, persistent dependencies/Smart profiles and reviewed AI plans. No screenshot,
CAD export, provider response or Rhino runtime result is supplied as evidence in this phase.

## Phase44 — intelligent stone-setting workflow (partial source only)

### Architecture and actual operation guide

`SettingAutomationAnalysis` is a schema-1 local recipe analysis and rule-based editor catalogue,
not a new setting generator. `IntelligentSettingSession` captures one unchanged origin-based managed
stone, invokes the existing `TryReadNativeStone` recipe-to-native-geometry comparison, reuses
`SettingOptimizationHost.Prepare` and `RhinoSettingGeometryEngine`, and calls the existing approved
`RhinoSettingCommandService` executor. `IntelligentSettingPanel` reuses `ProngParameterDialog` and
`BezelParameterDialog`. No duplicate prong/bezel/seat factory, library storage or secret system added.

`JJINTELLIGENTSETTING` opens the panel from TOP Stone Setting menu/toolbar, RIGHT properties or LEFT
Workshop navigation. Choose one actual managed stone, analyze, select the existing prong/full-bezel
editor, review every dimension, build detached metal preview, approve, then review the separately
rebuilt geometry in the existing final host executor. Final review can be cancelled without committing.
Source stone identity remains unchanged; existing executor persists setting/gemstone/design links.
One setting already linked to this stone causes duplicate creation to be refused in this adapter.

Analysis reports stored shape/cut, explicit recipe length/width, derived height and sampled outline.
This is NOT independent gemstone measurement. Existing `SettingStoneReference` conventions supply
crown/girdle/pavilion envelope values; they are not new measurements or proven seat/contact locations.
Imported/custom-unclassified objects, missing recipes/identities, manually modified geometry and
non-origin/transformed managed placement are refused here. No bounding-box dimensions are silently
substituted for missing stone-local measurements. The existing engine can retain custom outlines,
but this is not arbitrary imported-stone feature recognition.

### Prong/bezel recommendations and validation

Recommendations mean only "these two existing editors are available for this supported input".
They do not select a universally suitable style or invent critical dimensions. Existing dialog defaults
are editable proposals; user review is required. Round-prong editor supports 4/6/8 with explicit
prong/base/height/seat/bearing/overlap/grip/tip and gallery/basket flags. Full-bezel editor exposes
wall/height/rim/seat/clearance/bearing/overlap and discloses its existing fixed base/tolerance.
The existing outline-based setting generators remain authoritative. Channel, pavé, advanced/flush/
tension-style generators remain registered in the existing engine but are NOT wired into this new
selected-stone automation panel. Basket/gallery flags are not a new independently editable gallery
system or proof of attachment to a jewellery body.

Native generation now refuses an invalid OR open Brep conversion, and setting insertion checks the
actual inserted geometry against the prepared Brep before any prior-setting removal. Detached meshes
and Breps are disposed on every normal service exit, including cancelled reviews; failed conversion
also releases the current unowned pair. These are previous-phase resource/validation fixes, not
executed Rhino evidence. Exact whole-stone collision/contact, prong security, global wall/clearance,
connectivity and strength remain unevaluated by this new workflow. Existing sampled/analytic generator
diagnostics must not be promoted to exact geometric or professional manufacturing certification.

### Editing, dependencies, Smart Components, pattern and decoration

Stone analysis and metal previews are revision/document/unit/tolerance-bound; stale previews are
refused. One-time approval/deadline, native preview, relationship persistence, staged creation,
undo and rollback are delegated to the existing setting executor. This panel creates settings; it
DOES NOT provide individual prong movement, setting-type replacement, arbitrary transformed placement
or live source propagation. The existing Setting Optimizer remains a separate origin-based persisted-
setting workflow; the panel gives instructions, not an automatic optimization operation.

Pattern/Decoration navigation opens Phase42/43 panels. This is navigation integration only, NOT
linked repeated-setting/pavé automation. Independent pattern copies are not new associated settings.
Smart setting component storage/replacement/version dependencies are NOT newly integrated. No
new private library or cloned Smart identities were introduced. Parameters/relationships persisted by
the legacy setting service are not a claim that all hand edits remain live-parametric.

### AI operation schema and performance

The analysis schema is LOCAL data, not a new AI-authorized operation schema. Advanced natural-language
setting planning, provider-to-panel adoption, operation history and image reconstruction remain
NOT IMPLEMENTED in this panel. Existing reviewed prong/bezel AI proposal infrastructure is preserved;
no new provider call, key, script execution or model-data disclosure was introduced.

Cancellation is checked at adapter boundaries and by the existing executor. Rhino geometry calls
remain synchronous, no progress/cancel UI or performance profile was added. Large multistone/pavé
batch execution and responsive asynchronous geometry preparation remain outstanding.

### Phase44 requirement status (not a complete historical requirement audit)

| Requirement | Status | Outstanding scope |
|---|---|---|
| 1 historical audit | SOURCE CODE ONLY | Previous records/source guards inspected; full Phase01–44 task audit incomplete |
| 2 architecture | SOURCE CODE ONLY | Reused existing engines with bounded capture/preview/execution adapter |
| 3 analysis | SOURCE CODE ONLY | Validated managed recipe only, not imported feature recognition |
| 4 prong | SOURCE CODE ONLY | Existing 4/6/8 round editor, not full style/individual-prong editing |
| 5 bezel | SOURCE CODE ONLY | Existing full-bezel editor, not all requested profiles |
| 6 channel | NOT IMPLEMENTED | New automation integration absent; existing generator preserved |
| 7 pavé | NOT IMPLEMENTED | New surface/multistone relationship automation absent; existing generator preserved |
| 8 flush | NOT IMPLEMENTED | No new flush host-seat workflow |
| 9 tension | NOT IMPLEMENTED | No new tension automation or certification |
| 10 basket/gallery | SOURCE CODE ONLY | Existing prong flags only, not complete gallery designer |
| 11 custom setting | NOT IMPLEMENTED | No new manual-component assembly/replacement workflow |
| 12 parameter calculation | SOURCE CODE ONLY | Existing recipe-outline algorithms reused; no universal dimensions inferred |
| 13 validation | SOURCE CODE ONLY | Existing generator checks/native closedness/postconditions; exact fit/contact absent |
| 14 recommendations | SOURCE CODE ONLY | Available editor choices with explicit inputs/limitations, not suitability guarantee |
| 15 parametric editing | NOT IMPLEMENTED | New panel is create-only; existing optimizer separate |
| 16 preview | SOURCE CODE ONLY | Detached actual geometry and separate final review, not runtime verified |
| 17 Smart library | NOT IMPLEMENTED | No new linked setting-component library adapter |
| 18 workspace | SOURCE CODE ONLY | One menu/panel/navigation path, not every family-specific panel |
| 19 AI | NOT IMPLEMENTED | New intelligent automation schema/provider workflow absent |
| 20 native execution | SOURCE CODE ONLY | Delegates to existing approved host executor, not executed here |
| 21 performance | SOURCE CODE ONLY | Existing cancellation boundaries; no profiling/responsive progress |
| 22 tests | SOURCE CODE ONLY | 11 authored domain tests; no executed C# or Rhino tests |
| 23 documentation | SOURCE CODE ONLY | Existing guide updated with truthful semantics and limitations |
| 24 business expansion | OUT OF PRODUCT SCOPE | No business features added |
| 25 builds/runtime | BLOCKED BY EXTERNAL DEPENDENCY | dotnet and Rhino executables unavailable |
| 26 final audit | SOURCE CODE ONLY | This table does not replace unfinished full historical audit |
| 27 execution | SOURCE CODE ONLY | Work started immediately; full final acceptance NOT achieved |

### Inventory, evidence and exact next actions

Created: `Domain/SettingAutomation/SettingAutomationAnalysis.cs`,
`Workspace/IntelligentSettingSession.cs`, `Workspace/IntelligentSettingPanel.cs`,
`SettingAutomationAnalysisTests.cs`, `validate_phase44.py`.
Modified: setting geometry/conversion and command service resource/postcondition handling,
plugin registration, native workspace commands, RUI/tool-loader routes, RIGHT/LEFT navigation,
route validators and this existing guide. No extra report files or new external library added.

Actual solution build, domain/application test runs, Rhino plugin build and Rhino launch were
attempted; all failed to start because `dotnet`/`Rhino` executables are absent. The 11 authored tests
cover recipe identity/validation, explicit/derived values and bounded editor recommendations, NOT
native geometry. No setting CAD file, screenshot, provider response, load, undo/reopen or collision
result is supplied as runtime evidence.

Next: qualified Rhino8/Windows build and C# tests; load plugin; compare managed stone dimensions,
outline, girdle/table/pavilion coordinates against actual geometry; create actual prong/bezel settings;
verify source IDs and associations, collision/contact diagnostics, cancellation/rollback, save/reopen
and undo/redo. Resolve any legacy envelope-coordinate discrepancies with regression evidence before
claiming fit accuracy. Then implement individual-prong/persisted editing, multi-stone channel/pavé
links, Smart component mapping, reviewed AI plans and full Phase01–44 requirement audit.

### Pending-work follow-up — setting coordinates and direct editing

Source fixes (not executed Rhino evidence): `SettingStoneReference.FromGemstone` now derives
below-mid-girdle distance from pavilion percentage plus half girdle thickness, matching the Z bounds
used by `GemstoneMeshBuilder`. Previously it used crown height and total-minus-crown, which could
misrepresent seating depth. `StoneEnvelope` no longer invents a half-height pavilion when recorded
pavilion depth is zero. The envelope is still an approximate analytic shape, not an exact cut-surface
contact/clearance solver. No old document geometry or stored settings are silently migrated.
`DiffersFrom` additionally checks girdle/pavilion evidence even when the old signature matches.

Persisted setting capture/optimization now requires a unique unchanged actual managed source stone,
origin placement and matching current seating snapshot. Legacy mismatches fail with an explicit
recreation/migration requirement; user geometry is not overwritten. Missing/changed sources are
not replaced with stored-only guesses.

`SettingParameterEdit` and `NativeSettingEditTool` add direct explicit single-value edits for the
existing family-preserving scalar allowlists. Access: Intelligent Stone Setting panel, select one
persisted setting part, choose Edit. Original stone/count/style/seat/features remain fixed. The
workflow validates fields, prepares actual detached geometry, previews, rechecks current persisted
baseline and invokes the existing separately reviewed RegenerateSetting executor. Setting/design/
component IDs are retained by that executor; individual part object IDs may change. This does NOT
implement individual-prong editing, family replacement or arbitrary transformed settings.

New `SettingCoordinateRegressionTests` has 11 authored cases (five cut-family coordinate cases and
six stale/flat-back/direct-edit cases), not executed. Final source syntax check: 803 files, zero parse
errors; repository static checks and existing phase validators pass. Actual solution/plugin builds,
domain/application tests and Rhino launch were reattempted and blocked by missing `dotnet`/`Rhino`.
Full Phase01–44 requirement closure, remaining automation, live provider integration and real Rhino
runtime acceptance remain outstanding. This follow-up does not claim that all pending work is done.

### Pending-work follow-up — explicit channel count and three-prong editor

Removed the channel generator's hidden 12 mm available-length/count heuristic. Channel configuration
now has an explicit `StoneCount` (1–24), propagated through wire mapping, native conversion and
setting persistence. Missing/invalid counts fail validation; old saved recipes are not silently
assigned a row size. The built-in Default fixture explicitly declares three proposed stones; this
is not a user measurement or evidence of three actual gemstone objects. Template rendering reads
its existing `channelStones` parameter. Desktop channel controls require explicit count input and
label it layout-only. The former hard-coded implicit count cannot claim association with real stones.

Remote channel creation/regeneration is deliberately refused by the named-pipe client until an
explicit-count-aware host capability is negotiated: old plugin versions could ignore the new field
and create a different row. Preview/count persistence is implemented in source; updated-protocol
negotiation and actual multi-stone association are NOT implemented. Other setting-family transport,
channel inspection/removal and existing geometry sources remain preserved. Do not call this a
completed channel or pavé automation workflow.

The existing native round-prong compiler/editor now also allows three prongs using the already
supported domain generator, while preserving 4/6/8 counts and six-side-pairs validation. This adds no
new prong style or individual-prong editing claim. Existing compiler tests were updated to accept
three and reject two for the round-prong adapter. Nine new channel count tests are authored for
transport/persistence, invalid/missing count and family-preserving scalar editing; not executed.

Current source syntax: 804 files, no parse errors. Phase source-validator sweep and repository static
checks pass; these do not prove C# compilation or Rhino execution. Remaining multi-stone identity,
curve/surface pavé, advanced editing, Smart dependencies, reviewed AI plans and historical audit
are still pending. No runtime or blanket completion claim is made.

### Channel transport follow-up — connection-local capability negotiation

This supersedes the temporary blanket named-pipe channel mutation refusal described above.
`IpcFeatureCapabilities.ExplicitChannelCount` identifies the explicit-count wire semantics only,
not runtime geometry correctness or multistone association. A channel create/regenerate request
asks for this capability in its hello on the SAME connection. The server advertises only the
intersection of requested and explicitly supported feature names. The client refuses before writing
the mutation frame unless the welcome confirms the feature and a setting-capable minor protocol.
The server independently refuses dispatch when its negotiated welcome lacks that feature.
No feature state is cached or borrowed from another connection/session.

Optional requested/advertised capability lists are bounded, copied and duplicate/control-character
validated. For old/non-channel clients, null lists are omitted using existing JSON options, so
ordinary hello frames retain their legacy shape. Strict old servers may reject a channel feature
hello, but no mutation frame has been sent. New clients must not interpret transport failure as
successful conversion or retry a mutation automatically. Existing session/correlation/deadline
checks and final geometry approvals remain in force.

Added 15 authored `ChannelCapabilityNegotiationTests`: feature intersection/missing support,
connection isolation, legacy JSON shape, invalid lists, JSON round trips, failed hello and minimum
protocol semantics. They are NOT executed here. 806 source files parse without syntax errors;
39 phase source validators and repository checks pass. Solution/plugin builds, infrastructure and
application C# tests and Rhino launch were attempted but blocked by absent dotnet/Rhino executables.
No named-pipe or Rhino runtime success is claimed. This removes one source-level transport blocker,
not the remaining channel/pavé actual-stone references, placement, editing or manufacturing gaps.

## Phase45 initial implementation — Advanced Ring Design Studio (PARTIAL)

Architecture audit located and preserved `RingDesignParameters`, `RingShankParameters`,
`RingShoulderParameters`, `RingHeadParameters`, `StoneArrangementParameters`, `RingSize`,
`RingDesignTemplate`, `IRingDesignModellingService`, `NativeRingAssemblyCommand`,
`NativeRingAssemblyTool`, `NativeRingTool` and the existing AI jewellery specification/compiler.
These are the existing engine paths, not grounds for claiming a complete ring studio. In particular,
the native connected assembly is a narrow oval-centre/prong recipe with explicit supports, not a
Phase44 arbitrary-setting assembler. Phase42 patterns and Phase43 decorations remain separate
reviewed tools; no silent live dependency link is claimed.

`RingStudio/RingSpecification` adds a schema-v1 planning envelope over existing ring parameters,
with explicit design/revision/measurement-standard and four unique logical component IDs. Its
conservative affected-component closure is planning metadata, NOT a mapping to Rhino objects.
Resize preserves logical IDs and unchanged parameter objects, increments revision and rejects stale
expected revisions. Domain validation delegates to the original parameter validation. No storage,
undo stack, global geometry regeneration, object migration or AI schema allowlist extension is
implied. Head/gallery/stone replacement and per-gem identities are not yet represented here.

`RingSizeStandard` accepts bounded user-provided, provenance-labelled discrete diameter tables.
Labels use ordinal matching; missing labels are refused, never interpolated or equated across
international systems. Circumference reuses `RingSize.InnerCircumference`; table values are in mm.
No new authoritative national chart is bundled. Existing ISO/US formula conversions are unchanged.
Manual diameter remains authoritative in the existing ring parameters. Standards UI/storage is pending.

Rhino command `JJRINGSTUDIO` is a bounded modal launcher into the existing new/edit connected-ring
and flat/rounded/edit-shank tools. Opening/cancelling creates no geometry; selected tool retains its
own parameter, preview and approval path. The active document is checked before navigation. This
is NOT the requested complete contextual/top-menu studio. No substitute viewport or geometry
executor was introduced. New planning envelope and standards service are not yet wired to its editors.

Authored `RingStudioTests` cover identity-preserving/stale resize, untouched parameter objects,
component dependency closures, unsupported schema, separate standards, missing labels, invalid
measurements and defensive table copies. These tests are unexecuted. Next: compile on the qualified
Windows SDK, persist the envelope using existing versioned storage and actual host mappings, integrate
selected-ring editing, then connect galleries/side settings with explicit placements and validation.

## Phase47 initial continuation — pendant/necklace audit and chain safeguards

Status: SOURCE CODE ONLY, partial. Inspected Phase09 OrnamentConfiguration/Definition,
PendantGenerator, NecklaceGenerator, OrnamentRepetition, OrnamentClaspBuilder, native ornament
tool and Rhino ornament conversion/instancing. Existing pendant/chain commands and engines are
preserved. No replacement geometry engine, Smart store, provider integration or simulated viewport.

Found and addressed two previous-phase chain validation gaps: NaN/infinite numeric dimensions
could evade comparison-only validation; oversized length/pitch could silently hit the 600-link cap.
Both now report explicit errors before generation. No geometry accuracy or physical interlocking
is inferred from those checks. Existing alternating placements rotate about planar Z, so they must
NOT be advertised as validated spatial cable-chain interlocking.

A further audit found AddClasp appended singular clasp/end meshes to the repeated source-part table,
causing one clasp/end per link. Generation now explicitly refuses AddClasp until singular endpoint
placement is implemented; it does not silently drop the requested fittings. Existing defaults may
request AddClasp and now fail clearly. Native chain creation already explicitly requests no clasp.
Standalone clasp builder source is preserved, not certified as a working mechanism.

`NecklaceStudio/NecklaceSpecification` schema-v1 wraps the existing OrnamentComponent; validates
its existing chain configuration and preserves component/attachment/link identity on revision-checked
length changes. Generation delegates to NecklaceGenerator. This is an in-memory recipe, NOT yet
persisted source relationships, per-link Rhino identities, a new AI allowlisted schema or a complete
necklace studio. PendantSpecification, arbitrary paths, bail compatibility, connected pendant/body,
clasps, stations/drops, multistrand and traditional configurable assemblies remain pending. Existing
ornament persistence/component manager should be reused, not duplicated, for subsequent integration.

Seven new necklace dimension/count regression cases authored, unexecuted. All 41 phase source
validators and repository gate passed; 812 C# files parse without syntax errors. Build solution,
domain C# tests and Rhino launch attempted: dotnet/Rhino missing. No executed C# tests, actual
Rhino model/save/reopen/undo, mechanical certification or AI generation evidence is available.
Next: separate singular endpoint geometry from repeated sources across domain/host, add full
regression coverage, implement 3D frame placement using existing pattern path services, then expose
reviewed necklace edits through existing native executor/persistence before adding broader UI.

## Phase48 initial implementation — Bracelet, Bangle & Kada (PARTIAL)

Status: SOURCE CODE ONLY. Inspected Phase10 wristwear definitions/configurations, dimensions,
bangle/kada generators, band mesh builder, sizing validator, engine snapshots, persistence, and
existing native bangle/kada/link-bracelet tools. These remain the geometry/execution/storage paths.
No competing component manager, geometry engine or database schema was introduced.

Implemented source safeguards:
- Bracelet and kada validation rejects missing sizing/dimensions and nonfinite link/bead/stone/wall
  dimensions; positive link dimensions required before division/count calculation.
- Multi-row unit-cap validation includes all rows before the generator's 600-unit cap; no silently
  truncated rows may pass this guard.
- Hinge/clasp alignment policy tolerances must be finite and in (0,2] mm.
- Two kada messages no longer claim casting survivability or physical flexibility from dimensions.
  Other historical generators/comments still require a manufacturing-claim audit.

`BraceletStudio/BraceletDesignSession` is schema-v1 DETACHED RECIPE editing over existing
WristwearDesign/WithConfiguration/Replace and WristwearPersistence. It keeps component IDs,
attachments and declared connections, refuses stale revisions and cross-family replacement,
validates configuration before acceptance, supports bounded 32-state undo/redo with revisions,
and can compare its original serialized baseline against a recaptured source recipe. Undo/redo
uses existing serialized recipes, NOT Rhino document undo or a new persistent project store.
Snapshots are in-memory. This is not yet connected to the native editor/host, Smart replacement,
geometry approval, relationship regeneration or AI operation allowlist. Shared mutable custom
profile lists in existing record configurations remain a limitation; do not call it a deep immutable
transaction system. Configuration validation is not full geometry, self-intersection or mechanical proof.

Rhino command `JJBRACELETSTUDIO` opens a bounded modal launcher for existing bangle, solid-kada
and link-bracelet native workflows. Opening/cancelling creates nothing; each selected tool retains
its own dimensions, parameter review, detached prepared-geometry approval and existing executor.
Active-document serial is checked before navigation. This is not yet the requested top menu,
contextual right panel or advanced hinge/clasp/articulation UI. No simulated viewport was created.

Authored 14 test cases cover recipe edit/undo/redo identity, stale edits, recaptured baseline changes,
cross-family refusal, NaN/infinite fields, invalid alignment tolerances and multi-row overflow.
They are unexecuted. Executed: 815 C# files parse with zero syntax errors; all 42 phase source
validators pass; repository gate passes (95 command handlers); whitespace diff check clean.
Solution/plugin build, Domain/Application test commands and Rhino launch attempted: dotnet and
Rhino executables absent. No generated model, save/reopen, undo, fit, AI or host-runtime evidence.

Known inherited gaps: oval sizing currently uses circular circumference properties; oval centreline
ratio/inner envelope needs explicit geometric measurement/correction before exact sizing claims.
Open/tapered forms use existing fixed opening angles; no interactive opening editor added. Advanced
hinges/clasps, per-link live identity, actual stone-setting association and pattern/decoration live
relationships are pending. Existing Phase42/43/44 tools are not automatically assembled here.
Next: execute compile/tests in qualified Windows Rhino SDK environment; finish profile/oval sizing
regressions, persist selected-host recipe mappings, wire session edits to detached preview plus final
approval, then implement validated dependent assembly before expanding preset/UI promises.

## Phase49 initial implementation — multi-design organization (PARTIAL)

Inspected `Components/ComponentAssembly`, SmartComponent `JewelleryAssemblyPlanValidator`, native
ring assembly, pattern connector tools, native prepared geometry, document revision/undo paths and
prior Phase45/47/48 planning additions. Existing physical mating/Smart parameter validation is
preserved, not duplicated. General Smart assembly remains proposal-only. A jewellery SET may be
spatially disconnected, unlike a physically connected assembly; grouping must never be presented
as mating, manufacturing validation or successful dependency regeneration.

`DesignWorkspace/JewellerySetSpecification` is a schema-v1 bounded reference proposal for 1–256
existing Rhino object IDs in one document/revision. It checks unique nonempty IDs, bounded labels,
missing hierarchy parents and cycles. MissingObjects and Descendants support reference inspection
and scoped selection planning. Logical parentage is NOT a geometric dependency. This in-memory
proposal does not replace gemstone/setting/component recipes, Smart library storage or document
identity. It does not yet persist its hierarchy or support linked shared-parameter regeneration.

Rhino command `JJJEWELLERYWORKSPACE` captures actual selected editable/visible/nonreference valid
objects, shows their exact IDs for explicit grouping approval, then rechecks active document,
revision and object protections. It creates one native Rhino group with a GUID-bearing JJ-Set name,
verifies exact membership and wraps it in a native undo record. Failed creation/membership attempts
delete the newly created group; undo/failure uncertainty is reported. Existing object geometry,
source identity, attributes/layers and existing group memberships are not replaced. No transformation,
Boolean, source deletion or copy is performed. Geometry validation here is only IsValid, not collision,
solid/closure or fit certification. Review dialog itself changes no document geometry.

Official 8.x source API signature check (`rhino3dm/src/dotnet/rhino/rhinosdkgroup.cs`) confirms
GroupTable.Add(string,IEnumerable<Guid>), Delete(int), GroupMembers(int). This is API source evidence,
NOT compiled SDK or executed Rhino evidence. The created native group is expected to use Rhino's
normal file/undo machinery but save/reopen/undo/redo MUST still be tested. Repeated user-approved
invocations can create additional organization groups; this is not automatic duplicate-assembly
merging. There is no hierarchy/tree panel, dedicated top menu, layer manager or isolate/lock UI yet.

Eight authored specification tests cover duplicate IDs, missing parents, cycles, document/revision,
missing references, descendant scope and empty/oversized sets. Not executed. Existing native command
allows arbitrary valid selected jewellery/custom geometry, but does not generate matching jewellery,
move managed engine geometry or claim coordinated regeneration. Such transforms must first account
for each source engine's pose/identity restrictions, rather than stale its saved recipe silently.

Current evidence: 818 C# files parse with zero syntax errors; all 43 phase source validators pass;
repository gate passes including 95 routed handlers; diff whitespace check clean. Solution/plugin
builds, Domain/Application test commands and Rhino launch attempted but dotnet/Rhino absent. No
provider-to-set-to-approved-Rhino execution, runtime group, screenshot or 3dm evidence was fabricated.
Next: qualified Windows build/tests and group cancel/create/failure/undo/save/reopen scenarios;
wire native group membership inspection/selection to contextual panel; integrate persisted hierarchy
using actual group/object references before shared parameters/controlled transformations and AI.

## Phase50 initial implementation — unified planning/routing (PARTIAL)

### Critical existing AI re-audit

- Desktop Customer/Owner shipped appsettings provider lists are empty. Native Rhino configuration
  additionally loads a bounded per-user RhinoAiProviders.json via RhinoAiBridge; missing config means
  no providers. No secret content or user configuration was read in this audit. Configuration presence
  is NOT a successful authentication/connection test.
- AiPlanService generic route exists, but is NOT the only AI route: JewelleryProposalService,
  NativeToolProposal, scoped editing/inspection/optimization and native review adapters exist in source.
  Thus the historical claim that all AI geometry is only points/spheres is no longer an accurate
  description of source coverage. Full cross-family integration remains incomplete.
- JewelleryVision builds bounded PNG data-URL image_url content and separates visible/estimated/
  unknown fields. This is actual transport source, not proof of selected-provider vision support or
  image understanding. No live request was run.
- AI DI still registers InMemoryAiConversationService. Rhino Workshop AddHistory retains 40 session
  messages and labels them not persisted. Durable private history/retention/recovery remains pending;
  no unencrypted chat file or credentials were added as a shortcut.
- RhinoAiBridge reuses provider/parser/DPAPI services, HTTPS endpoint/config validation and serialized
  requests. Existing consent/target/revision/native review paths remain required. No live provider,
  model selection, credential authentication or provider-to-Rhino result was verified.

### Implemented source

`JewelleryOperationPlanner` consumes trusted capability registrations (tool enum, host availability,
input requirements, output description). Missing/unavailable routes refuse. It accepts 1–32 existing
closed NativeToolProposal JSON operations with local IDs and explicit dependencies; reparses strict
schema, rejects tool/payload mismatch, unknown dimensions, unreviewed assumptions, missing/self/
duplicate dependencies and cycles, and returns deterministic topological ordering with cancellation.
Invalid plans return no executable order. Provider JSON cannot create new tool kinds or routes.
This planner does not evaluate full geometric constraints or automatically bind outputs to inputs.

NativeToolProposalExecutor now runs that gate before existing single-tool local review. The trusted
adapter registers ONLY its existing supported tools, excludes generic ParameterEdit (separate scoped
context required), and binds availability to actual active-document/revision/selection context.
HostAvailable means the local REVIEW adapter is present, not that its geometry has passed runtime
acceptance. This source integration does not automatically execute multi-step plans. Planner's
assumption-review flag at this stage permits entering the actual local review; it grants no approval.
Existing local assumption checkbox, final geometry/material review, target checks and executor
remain unchanged. No AI scripts, commands, paths, target IDs or approval tokens were introduced.

Previous-phase correction: NativeToolProposal.Parse now invokes NativePatternParameters.Validate,
so invalid pitch/copies/etc. are rejected at the provider-schema boundary as well as native review.
Other tool-specific compiler validation still follows locally; parsing alone is not full validation.

### Evidence, gaps and next actions

13 authored planner regression cases cover capability availability/registration, ordering, cycles,
missing dependencies, duplicates, missing information, assumptions, mismatch, invalid pattern values,
cancellation and bounds. Unexecuted. Current source checks: 820 C# files, zero syntax errors; all 44
phase source validators and repository gate pass, including 95 existing routed handlers. Whitespace
check clean. Solution/plugin builds, Customer/Application tests and Rhino launch attempted: dotnet
and Rhino missing. Provider network access is also not available to configured external AI endpoints
under this environment's host allowlist; no connection test claimed. No credentials requested.

Full Phase50 remains incomplete: generalized specification/migration, intent/requirement resolution,
registered engine introspection UI, multi-step execution with output refs/atomicity/rollback/progress,
durable private conversation/history, style profiles, actual provider capability tests and contextual
specialized-engine editing. Ring/setting/pattern/decorative/assembly source limitations from prior
phases are not magically covered by this routing gate. No runtime success/AI orchestration claim.
Next: compile/run tests in qualified Windows .NET/Rhino environment; expose trusted route availability
and limitations in AI Workshop, implement durable consented encrypted history/retention using secure
storage, then one transaction-aware multi-step adapter with actual output identity mapping and final
whole-plan preview/approval. Verify configured provider and Rhino E2E with real evidence separately.

## Phase52 initial implementation — protected motif design exploration (PARTIAL)

### Prior-phase re-audit and preservation fix

Rechecked existing OriginalMotifHost, RadialMotifDesign/Edit, OriginalDesignCompiler, AI Workshop
variation selector, NativePreparedGeometry/FinishingReview and existing Phase50 planner. Existing
motif variations were parameter proposals; with a selected managed motif, later generic execution
could regenerate the original. Selected-source exploration now routes to a separate CREATE-ONLY
workflow; no ReplacementId is assigned. Ordinary explicit selected edits remain separate. Existing
no-selection proposal variation UI remains available, not rebranded as full creative AI.

Earlier audit findings remain: typed native jewellery proposal/scoped edit and bounded image transport
source exist; shipped provider lists empty, native per-user configuration/DPAPI exists but is not
connection proof, conversation/history is non-durable, full cross-engine orchestration is missing.
No Phase51 authorized implementation/evidence was identified. Historical phase check success is
not actual geometry acceptance. Complete Phase01–52 requirement closure remains outstanding.

### Supported Design DNA and proposals

`DesignExploration/MotifDesignExploration` schema-v1 describes ONE existing polar-annular motif
recipe: original identity/revision, dimensions, explicit ratios, recipe-evidence statement, and an
initial Unclassified descriptor. User correction changes only the style descriptor; it does not infer
cultural authenticity or turn labels into geometry. Proposal generation reuses RadialMotifEdit,
requires 1–5 distinct explicit dimension values, rejects no-ops/invalid dimensions, assigns separate
variation IDs and preserves untouched fields. Protected XY silhouette allows thickness changes only.
No arbitrary jewellery visual interpretation, gemstone arrangement exploration, numerical visual
similarity score, AI style reasoning, style-to-dimension defaults or universal presets are claimed.

### Native/AI Workshop path

`JJDESIGNEXPLORATION` (also selected-source route from existing AI Workshop motif-variation control)
captures one actual editable origin-based managed motif in mm; reconstructs and compares its Brep
with actual geometry; refuses moved/manual/unsupported/protected source; displays recipe DNA and
user style correction with three explicit thickness choices. Choosing one builds an actual detached
solid using the existing compiler/converter, rechecks source/document/revision and enters the
existing NativeFinishingReview preview/final approval/commit executor. No source replacement,
source metadata update or automatic transform occurs. New geometry remains world-origin based and
may overlap the source; side-by-side placement is NOT implemented. Separate new IDs come from the
existing create executor. Managed motif recipe, variation provenance and corrected DNA are stored
on the NEW object under existing Smart user-string conventions, not a second component library.
Exact existing source/recipe duplicates are refused before review; invalid oversized provenance
refuses instead of being trusted. No bulk creation, per-request auto-retry or AI script execution.

Original needs no restore because it is not mutated. Existing motif editor can edit a variation
while its origin-based baseline remains intact; moving it manually still invalidates that baseline.
Changing/deleting the original can break provenance: there is no live linked regeneration/repair
claim. Normal Rhino undo/save machinery is reused but must be runtime tested. Native group/library
members are not duplicated as linked assemblies. DNA is recipe metadata, not measured solid analysis.

### Tests, evidence, blockers, remaining work

13 authored test cases cover DNA evidence/ratios, style corrections, distinct proposal identities,
original preservation, protected silhouette, duplicate/no-op/invalid dimensions, count bounds,
cancellation and existing mesh generation. These C# tests are NOT executed. Source syntax checks
cover 823 C# files (zero parse errors); 45 phase source validators and repository static checks pass.
Initial repository gate caught a static arity false positive for a bare Eto Label constructor; fixed
its explicit initializer, then reran successfully. No static result is compilation/runtime evidence.

Actual solution/plugin build and Domain/Customer test commands plus Rhino launch attempted: dotnet
and Rhino executables absent. Syntax dependencies were installed from the pinned source-check
requirements and source checks executed. No provider request or model/vision/AI-to-Rhino E2E was
performed. No screenshots, 3dm, generated response or save/reopen evidence fabricated.

Remaining: broad jewellery DNA extraction, provider-generated constrained multi-variation schema,
style presets with reviewed geometry effects, gemstone/setting/Smart component alternatives,
contextual workspace/comparison/history, durable source/variation recovery, spatial placement with
managed recipe transforms, comprehensive locked-component constraints, actual generation/edit/undo/
save/reopen acceptance. Phase52 is SOURCE CODE ONLY, incomplete; do not advance to Phase53.
Next: compile/run new and historical tests on qualified Windows .NET/Rhino SDK; execute the explicit
motif source→DNA→three proposals→one approved NEW solid→independent edit→save/reopen scenario,
verify original geometry/attributes/IDs unchanged, then extend existing typed provider proposals
with constrained variation plans and whole-plan preview/approval rather than invent a new executor.

## Phase53 initial implementation — explicit CAD preference core (PARTIAL)

### Audit and scope

Rechecked current Phase50 planner/typed native execution, Phase52 motif preservation workflow and
existing AI conversation/DI/configuration paths. No existing preference/profile store was identified
in this checkout. Existing source limitations remain: generalized orchestration not implemented,
visual transport is not verified reconstruction (no identified Phase51 implementation), Phase52
supports bounded deterministic motif recipes rather than general AI style reasoning. Nothing here
changes those classifications or provides provider/Rhino execution evidence. Previous Phase52
source work and preservation guards remain intact.

### Schema, resolution and suggestion rules

`Personalization/DesignPreferenceProfile` schema1 is immutable, bounded to 64 enumerated category/
facet preferences, with stable GUID and explicit monotonic version. Initial supported facets are
style descriptor, gemstone shape, symmetry and complexity only. Weights None/Optional/Normal/
Strong/Avoid are suggestions, not geometric constraints. Free-text preference instructions and
duplicate category/facet entries are refused. Ring/earring/pendant/necklace/bracelet/bangle/kada/
gemstone/setting/decoration contexts plus optional global scope are represented.

Resolver selects relevant global/category values, with category overrides (including None),
explicit/protected facets taking priority, profile/request disable, and concise applied/ignored
explanations. It has no geometry mutation API and cannot infer exact dimensions. Explicit facet
extraction must be supplied by trusted request handling; it is not inferred from arbitrary prompt
text here. `Suggest` consumes at most100 deliberately supplied in-app choices; fewer than3 or
conflicting choices produce nothing. Repeated identical choices yield ONLY a suggestion, not a
profile edit/save. No listeners/background monitoring, private activity collection, fabricated
confidence score or automatic permanent learning were introduced.

### Local preference persistence and provider boundary

`AI/DesignPreferenceStore` is an opt-in caller-selected local directory store, not a competing CAD
project/Smart component database. Files use canonical GUID filenames; schema constructor validation,
strict JSON/unmapped-member and32KB bounds apply. Approved save requires expected stored version
and next version; exclusive per-profile lock file coordinates processes, temporary write + atomic
replacement preserves the last published profile on failure. Contention throws a recoverable IO
error, not silent last-writer-wins. Approved deletion is also version-checked. Files contain bounded
profile metadata and enumerated preferences, not conversations, credentials or activity logs. They
are plaintext local files: no encrypted-history claim. Local directory privacy/OS access policy and
symlink protections are NOT implemented beyond the caller-controlled path. Empty lock files may
remain after deletion; they contain no preference content. No cloud/Supabase write performed.

ProviderContext requires separate explicit sharing consent and resolves the active profile/category/
protected facets before emitting bounded optional context (profile ID/version + applied preferences).
Disabled/empty resolution returns no context. Profile name, history and feedback choices are NOT
included. This helper is NOT wired to network requests or AI Workshop yet; no automatic external
sharing occurs. Existing provider selection, DPAPI secrets, consent and final native approval paths
are untouched. No fallback provider, key, script or geometry execution was added.

### Evidence and remaining tasks

18 authored C# test cases cover explicit priority, category overrides/isolation, None suppression,
disable/avoid semantics, suggestion-only repetition, stale updates/reset and value injection refusal,
plus actual filesystem save/reload/delete test definitions, approval/refusal, stale save and consent
context. NOT executed. Executed: 827-file C# parse sweep zero errors, all46 phase source guards and
repository gate pass (95 existing handlers), whitespace diff check clean. Solution/plugin builds,
Domain/Customer test commands and Rhino launch attempted but dotnet/Rhino executables absent.
No provider, persistence runtime, personalized variation or Rhino E2E evidence is claimed.

Pending: AI Workshop profile CRUD/switch/feedback/sharing UI and DI composition; current explicit
core APIs are not user-facing controls. Project-specific active profile/version receipts and history/
restore/import/export/migration beyond schema1 remain pending. Persistent store publishes latest
version only; earlier versions must NOT be claimed recoverable. Phase52 personalized versus neutral
variation comparison, trusted explicit-request facet extraction, actual provider context integration,
engine-compatibility checks and mandatory real CAD E2E scenario are unimplemented. Other requested
facets (shank/prong/arrangements/patterns/proportions) remain pending rather than free-text guessed.
Next: compile/run tests in qualified environment; wire local profile editor and consent separately
from provider generation, persist chosen immutable profile snapshot with proposal receipt, then
connect existing constrained variation/planner/preview/approval flow. Verify no geometry changes
before approval and explicit instructions win through real provider→Rhino→save/reopen. Phase53
SOURCE CODE ONLY, incomplete; Phase54 not started.

## Phase54 initial implementation — dimensional recipe checks (PARTIAL)

### Existing infrastructure audit and reuse

Inspected Length (canonical mm, explicit cm/m/in/ft conversion, finite/overflow guards),
ModellingPrecision (separate tolerance/display rounding), ParametricParameterDefinition/Value,
ParametricDesignModel (dependency ordering, cycle checks, derived recomputation, atomic update),
and snapshots/restore. Reused this model rather than adding a second dependency solver. Prior
setting/wristwear validators and Smart attachment checks remain limited source paths; no claim
that general collision/contact/tangency is implemented. Phase50 orchestration,51 reconstruction,
52 motif variations,53 preference limitations documented above remain unchanged. Full historical
requirements closure is still not achieved.

### Implemented scalar support

Added RadiusFromDiameter and DiameterFromRadius to the END of ParameterFormulaKind (existing
ordinals preserved). Existing formula metadata/evaluator now permits these unary length derivations;
canonical Length.Multiply handles the factor and overflow. Existing circumferences and dimensionless
arithmetic retain their paths. There is no duplicate unit system or automatic document-unit change.

`Constraints/DimensionalConstraintReview` evaluates at most256 unique length-only Fixed, Minimum,
Maximum, Equal and Proportional rules against existing typed parameter values. Explicit caller
ModellingPrecision tolerance applies in mm; display rounding never changes validation inputs.
Missing/nonlength relationships and overflow are Unresolved, not invented dimensions. Finite
positive ratios are required. Explicit fixed/min/max interval contradictions are Conflicting;
other mismatches are Violated. Original values/constraints are never relaxed or overwritten.
Findings identify rule/parameter and state scalar-recipe evidence, not actual Rhino geometry.
UnconstrainedParameters lists lengths untouched by rules; this is NOT full geometric DOF/rank
analysis. ScalarRulesSatisfied can be true with no rules, and is NEVER a geometry-solvability signal.

PreviewUpdate restores an existing model snapshot into a candidate, applies a revision-checked
single value using the original dependency model and evaluates rules on the candidate. Failed
updates cannot mutate the original. A violated candidate is returned for inspection, NOT permission
to commit. No actual Rhino executor, AI allowlist, UI or approval is bypassed/automatically called.
The caller still needs source recapture, actual geometry validation, preview and explicit approval.

### Evidence, known limitations and next actions

12 authored C# regression tests cover explicit unit equivalence, tolerance, incompatible fixed
values/bounds, missing lengths, radius proportion, free inputs, duplicate rules, cancellation,
derived candidate recomputation/source preservation, fixed-rule conflict and stale revisions.
These tests are unexecuted. Current executed checks:829 C# files parse without errors; all47 phase
source validators and repository gate pass, including95 existing routed handlers; whitespace clean.
Solution/plugin build, Domain tests and Rhino launch attempted: dotnet/Rhino executables absent.
No real constraints/geometry/provider/persistence E2E evidence is claimed or fabricated.

Remaining: general geometric constraint solving/DOF analysis, symmetry/concentricity/attachment/
angles/tangency and moving-component constraints, actual Rhino clearance/contact/collision rules,
shape-aware stone/seat fit, per-engine constraint adapters, AI instruction schema/request extraction,
live contextual dimensional inspection and issue navigation, approved geometry updates/undo/reopen,
constraint persistence/migration. No generic engineering limit or manufacturing certification added.
The scalar rule schema is in-memory only, not a persisted native design definition. Phase54 SOURCE
CODE ONLY, incomplete. Phase55 not started. Next: qualified C# compile/test; integrate a supported
ring parameter clone into existing native preview/approval adapter with explicit units/revision,
verify centre-stone→setting dependencies on actual geometry, introduce/review a conflict, then
save/reopen and verify source IDs/constraints. Geometric solver integrations must stay explicit
about unsupported rules instead of converting them into scalar checks or a universal solved flag.

## Phase55 initial implementation — read-only geometry inspection extension (PARTIAL)

### Prior-phase audit/reuse

Inspected JewelleryGeometryInspector, JewelleryInspectorControls, RhinoMeshPreparationService,
RhinoManufacturingInspector, validation command services, evidence snapshots/comparison and bounded
AI explanation parser. Existing inspector already performs actual-object validity/world bounds,
Brep solidity/naked/nonmanifold edges, volumes, curve length/closure, reused mesh diagnostics,
exact duplicates, component identity ambiguity and bounded Brep boundary intersections. Existing
LEFT inspector provides finding selection/zoom, consented commentary and narrow scoped scalar
correction review. Those paths are preserved, not replaced by a new validation engine. Prior
Phase54 scalar checks do not establish actual geometric constraints or contact/clearance. No new
runtime acceptance is inferred for any previous phase; full historical closure remains incomplete.

### Implemented source changes

Existing inspector now adds read-only BrepSolidOrientation findings and CurveSelf event counts for
valid curves within4096 spans, disposing returned intersection events. Zero events is only the
result of that specific tolerance/probe, not general watertightness/continuity/self-intersection
certification. Invalid/oversized/null-result curves explicitly get NotEvaluated coverage. Intentional
curve crossings/open surfaces remain review findings, not automatically manufacturing defects.

Pair bounding-box rejection now includes document absolute tolerance, avoiding broad-phase omission
of nearly touching boundaries within tolerance. Existing Intersection.BrepBrep remains the actual
narrow-phase probe; contact is not automatically volume penetration or unintended collision.
Absolute mm tolerance/angular radians/document units are reported from the real document, never
modified. Cancellation checkpoints and per-object progress hooks were added; they are optional
synchronous API hooks. They cannot interrupt an in-flight RhinoCommon call. Expensive background
snapshot evaluation and UI cancellation controls are NOT implemented; no non-blocking claim.

`JJGEOMETRYINSPECTION` opens a bounded read-only report using the SAME inspector on the actual
selected1–64 objects, with IDs, evidence, severity and method. Empty selection never means entire
document. It is labelled not comprehensive and points to existing LEFT inspector for navigation
and consented AI explanation. No repair, new overlay, geometry creation/deletion or source mutation.
Report is ephemeral; no saved inspection-history claim. No new report file is generated in repo.

Previous-phase evidence correction: JewelleryInspectionComparison now requires matching probe
Method before classifying a prior warning as resolved by repeated check; a same-key NotEvaluated
finding blocks such resolution. CurveSelf method includes actual absolute tolerance so changing
tolerance cannot masquerade as repair. This strengthens evidence semantics, not geometry repair.
Other existing probes must encode any future variable inspection settings in their Method string.

### Tests/evidence and remaining work

Five synthetic finding regression cases authored: changed method/tolerance not cleared, unavailable
probe not cleared, identical repeated probe semantics, mixed successful/failed coverage not cleared,
different boundary refusal. These are NOT Rhino fixtures or executed tests. Executed:831 C# files
parse with zero syntax errors; all48 phase source guards and repository checks pass,95 existing
handlers; whitespace clean. Actual solution/plugin builds, Domain tests and Rhino launch attempted:
dotnet/Rhino absent. No runtime validity/mesh/curve/intersection, AI defect explanation, repair,
post-repair, saved design or diagnostic screenshot evidence exists from this continuation.

Still pending: full trim/loop/face consistency, NURBS G0/G1/G2 transition/curvature analysis,
surface/solid self-intersections/containment/clearance, stone-seat/prong contact, represented-component
attachment analysis, generalized repair proposals/postconditions, actual diagnostic edge/region
overlays, profiles/async caching with invalidation, persistent reports and mandatory E2E inspection→
explanation→approved repair→recheck→save/reopen. Structural integrity means supported CAD geometry
checks only, never mechanical/strength/safety certification. Phase55 SOURCE CODE ONLY, incomplete.
Next: qualified Windows .NET/Rhino build/tests; actual open/closed/invalid Brep and crossing-curve
fixtures, mesh topology and tolerance cases; verify read-only source geometry/attributes unchanged;
then add ONE evidence-linked supported repair adapter through existing preview/approval/undo and
post-repair same-scope inspection before expanding repair coverage. Phase56 not started.

### Pending-work follow-up — one evidence-linked approved orientation repair

Extended existing LEFT JewelleryInspectorControls, not a second repair engine. Selecting one
`brep.orientation` GeometryCheck WARNING now enables a separate reviewed workflow for ONE valid,
closed, inward-oriented independent Brep. NativeOrientationRepair rechecks actual source, active
document/revision, editability and current inward-solid conditions. Any JJ.JewelCad-tagged geometry
is refused: managed settings/components require engine-scoped regeneration, not a generic source
rewrite that stales their recipes. Open/invalid/non-Brep/locked/reference sources are not repaired.

Preparation duplicates the source and flips the detached Brep; valid/solid/outward conditions are
checked before review. Existing NativeFinishingReview supplies actual display preview, explicit
approval, final source/revision checks, same-object replacement, attributes preservation, rollback
and undo path. Nothing changes on cancel. Success triggers SAME-scope reinspection and existing
comparison; the repair method itself is not accepted as post-repair evidence. Failure/cancel does
not claim success or silently retry. Orientation-only change may alter normals/parameterization/
material appearance; no topology/shape/clearance/strength or general invalid-Brep repair claim.

Two additional synthetic evidence cases authored for orientation repeated-check semantics, not
Rhino repair fixtures. Executed:832 C# files parse without errors;48 phase source validators and
repository gate pass; diff whitespace clean. Reattempted solution/plugin builds, Domain tests and
Rhino launch: dotnet/Rhino absent. Repair/undo/reinspection/save/reopen remains SOURCE CODE ONLY,
not runtime verified. Other pending Phase01–55 requirements remain open; this is not blanket closure.
Next actual host scenario: independent valid closed inward Brep → inspect → cancel (unchanged) →
review/approve → verify same ID, outward geometry, preserved unrelated objects/attributes → same-scope
inspection → undo/redo → save/reopen. Also test managed/invalid/open sources and stale approval refusal.

### Integration follow-up — explicit preference UI/provider boundary and bounded diagnostics

Existing LEFT AI Workshop now constructs DesignPreferenceControls using the Phase53 store/resolver.
Users can approve save/update, load/switch by visible GUID, disable profile, select category and
approve deletion. Only global style is editable here; other loaded facets are preserved locally but
NOT sent. Profile files live under current-user LocalApplicationData/JJ-JEWEL-CAD/DesignPreferences
and remain bounded plaintext enum profiles, not conversations or secrets. Latest-version-only,
manual GUID reload and no historical recovery limitations remain. No automatic selection monitoring.
Async save/load operations handle contention/errors; identity changes during load/save are refused
before applying an active context. A completed save can survive UI-selection changes; user must reload.

For the existing typed-tool proposal request ONLY, optional RequestContext appends the approved,
resolved style plus profile ID/version after separate one-request sharing consent. Consent resets
after use/change. Explicit-style protection defaults ON; protected/disabled/None contexts are empty.
Profiles must be saved/loaded first. This closes a specific persistence/UI/provider wiring gap, not
full personalization or multi-engine orchestration. Ring-specification, vision/scoped-edit, rendering
and animation requests do not auto-share this profile. Loaded shape/symmetry/complexity preferences
are not uploaded by this editor. No automatic inference or geometric dimension changes are made.
Provider compliance with explicit prompt precedence still needs actual E2E verification; this is
optional style context, not hard dimension enforcement or complete profile receipt persistence.

Existing inspector now reports bounded curve DOMAIN-INTERIOR G1 discontinuities with actual
GetNextDiscontinuity calls. It uses Rhino API default continuity criteria explicitly labelled as
NOT document angular tolerance; no G2, surface join, curve seam/end or general continuity claim.
Invalid/oversized/nonadvancing/128-event-budget cases cannot produce a complete-clear result.
Brep pair envelope separation now yields a numerical AABB gap LOWER BOUND in mm when boxes
separate beyond tolerance. This is not exact surface clearance, a minimum-clearance rule pass or
attachment validation. Overlapping envelopes still use existing bounded boundary probes, not a
universal collision solver. Neither new diagnostic repairs geometry.

Executed source checks:833files,0parse errors;48phase source guards and repository gate passed;
whitespace clean. Solution/plugin build, Customer/Domain tests and Rhino launch reattempted:
dotnet/Rhino missing. No new executed C# UI/persistence/provider/continuity/clearance test or Rhino
runtime evidence. Qualified runtime blockers remain. Next concrete checks: profile save/load/
concurrent selection/delete, consent absent/present/protected/disabled provider requests (inspect
actual outbound context without secrets), verify no profile leaked to unrelated request modes;
actual joined versus kinked curves and separated/nested/intersecting solids, then full repair E2E.
Full AI integration, broad repairs, exact clearance/surface continuity, project persistence and
historical requirement closure are STILL incomplete; this follow-up is not blanket completion.

### Common executor persistence follow-up — bounded object-write receipts

Common NativeFinishingReview now writes schema-v1 ExecutionHistory on the actual created/replaced
Rhino object's Smart user-string namespace after its geometry matches the approved prepared output.
The record contains operation/object IDs, baseline document/revision, time, local operation title,
units/tolerance, create-vs-replace and explicit object-write evidence scope. No prompts, provider
credentials, conversation or personal preference values are captured. All tools using this common
executor benefit; tools with separate executors are NOT falsely included. No competing project
file/store was introduced. Normal 3dm attributes/undo are reused, but save/reopen is unverified.

History is capped at8records/32000characters, preserves prior replacement history, rejects corrupt/
oversized/duplicate/unsupported receipt data and fails the mutation into existing rollback when
metadata writing fails. This is not an interrupted-transaction recovery log, whole-transaction
completion record, durable conversation, signed proof or physical validation certificate. EndUndoRecord
can still fail AFTER object writes; record wording explicitly excludes undo/transaction success.
Manual later changes do not invalidate or authenticate historical records automatically. Current
geometry must always be inspected anew. Retained history is a rolling window, not full design backup.

CadExecutionReceiptTests adds6 authored cases for roundtrip, cap, invalid evidence, duplicate,
size and schema. Unexecuted.835 C# files parse0errors,48phase source guards/repository checks pass,
whitespace clean. Reattempted solution/plugin builds, Customer/Domain tests and Rhino launch:
dotnet/Rhino missing. No actual history/save-reopen/provider/geometry outcome claimed. Next actual
host tests: create/replace receipt association and prior-history cap, injected metadata failure
rollback, undo/redo, final undo-record failure reporting, save/reopen and manual geometry changes.

The remaining requested full multi-engine AI transactions, broad repair families, exact Brep
clearance/contact, surface G1/G2 joins and full historical requirement closure are not implemented
by this receipt follow-up. They remain open—not silently approximated by scalar rules, AABB bounds,
curve-only G1 or metadata. Runtime verification cannot be completed in this environment. No new
phase is started and no blanket completion is asserted.

### Bounded multi-engine execution, planar capping and analytic sphere separation follow-up

`JJMULTIENGINEPLAN` and a LEFT Workshop button now accept a bounded JSON array of1–8 EXISTING
NativeToolProposal objects. Only OriginalMotif and Connector are registered for this batch adapter.
Existing strict parser/planner/compilers/builders/converter are reused. Unknowns, unsupported tools,
invalid/fallback connector output, duplicate output geometry and repeated identical batch recipes
refuse the entire preparation. Empty selection/mm/revision/active-document checks protect sources.
All outputs prepare before ONE whole-batch native preview/final approval and common insertion
executor with receipts/rollback/undo. No scripts/target IDs from providers, per-step document writes
or chained tool-dialog commits. All outputs at world origin, possibly overlapping; NOT a physically
connected assembly. This batch creates independent solids with aggregate recipe, not per-engine
linked editable dependencies. Input is explicitly pasted typed proposal JSON, not a newly connected
provider multi-plan request. No generic output-reference binding or general multi-engine transaction
claim. Existing executor can report PARTIAL/UNCERTAIN failures; it is not certified atomic recovery.

Broader supported repair: LEFT inspector can review capping on one actual `brep.naked` warning.
Only independent editable valid OPEN Breps with naked edges qualify; any managed JJ recipe tag is
refused. CapPlanarHoles uses unchanged document tolerance. Detached result must become valid,
closed, outward with zero naked/nonmanifold edges or the entire repair is refused. Explicit risk:
ALL eligible planar openings are capped, including potentially intentional ones. No arbitrary gap/
nonplanar/invalid-Brep repair. Existing final preview/replacement/attributes/receipts/undo/rollback
and same-scope reinspection are reused. Cancelling modifies nothing. Actual repair remains untested.

Analytic clearance specialization: for valid single-face solid Breps whose actual surfaces Rhino
recognizes as spheres within document tolerance, existing inspector computes center distance and
radii then calls SphericalSolidClearance. This yields minimum BALL/SOLID separation max(0,d-r1-r2)
and separated/contact-within-tolerance/overlapping-interiors status. Containment has zero solid
separation, not shell-surface clearance or penetration depth. Recognition/classification are tolerance
based; intentional overlap still needs review. Non-spherical Breps remain under existing boundary
intersection/envelope coverage, not falsely cleared. Existing exact duplicates are reported before
this specialization. Official8.x surface source confirms TryGetSphere(out Sphere,double); this is
API-source evidence only, not installed Rhino API/runtime validation.

Seven analytic sphere tests authored, NOT executed.838 C# files parse0errors;48phase source validators,
repository gate and whitespace checks pass. Builds, Domain/Customer tests and Rhino launch attempted:
dotnet/Rhino missing. No live provider, batch insertion/rollback, capping, sphere recognition or
save/reopen runtime success. Next actual cases: invalid/unknown/unsupported second step must create
nothing; cancel whole preview; injection failure at later AddBrep/receipt must rollback created IDs;
verify original objects untouched; cap planar cylinder vs nonplanar/open/managed refusal; separated,
tangent, nested, coincident and near-tolerance sphere fixtures. Then undo/redo/save/reopen.

Full cross-engine AI-dependent transactions, broader arbitrary repairs and exact general NURBS/Brep
clearance/contact remain incomplete. No full pending-work closure or manufacturing certification.

## Phase56 — intelligent command preflight, initial increment (SOURCE CODE ONLY)

### Reuse and current pipeline

Existing Workshop natural-language input → configured consented authenticated JewelleryProposalService
→ strict NativeToolProposal parser → JewelleryOperationPlanner → native adapter review → detached
geometry preview/explicit approval → existing executor/undo/rollback/receipt remains the execution
path. No parallel executor or arbitrary Rhino command dispatcher has been introduced. Existing
JJ native commands remain separate entry points, not freely provider-callable commands. This increment
adds deterministic local preflight, NOT a new natural-language model or general command compiler.

IntelligentCommandContext captures active document serial/revision/units/absolute tolerance and at
most64selected objects with ID/type/bounded name/layer/editability on existing UI-thread review path.
No full-model enumeration, geometry serialization, object metadata or provider upload. Names/layers
are shown only locally. Hierarchy, parametric relations and measurements still require existing
specialized scoped workflows; this snapshot does not infer them. Oversized selection refuses.

IntelligentCadCommandReview validates bounds, schema/unknowns, unchanged document/revision/units/
tolerance and selection records, required target presence, one-target scalar edits, target protection
and explicit target/create-only intent. It grants NO execution authority. The existing generic tool
review now shows local context with an initially-unchecked target confirmation in addition to the
assumptions checkbox. Both are required, followed by fresh local context recheck before native
adapter dispatch. Final adapter type/geometry/approval guards remain mandatory. Selection alone
is never target consent. This cannot detect semantic ambiguity in arbitrary natural language; users
must clarify and inspect proposals. No default dimensions are supplied here.

### Supported/unsupported command boundary

| Route | Current implementation | Status |
|---|---|---|
| Existing strict typed single-tool local review | Existing fixed tool allowlist; new local context/target checks | SOURCE CODE ONLY |
| Natural language → proposal | Existing provider architecture; unknowns/assumptions reviewed; not new interpreter | SOURCE CODE ONLY |
| Local multi-engine batch | Existing independent create-only motif/connector adapter; no dependent object binding | SOURCE CODE ONLY |
| Scalar selected parameter change | Existing specialized scoped edit route, not generic adapter | SOURCE CODE ONLY |
| Read-only selected geometry inspection | Existing Phase55 bounded inspector | SOURCE CODE ONLY |
| Universal transforms/surfaces/solids through one AI registry | Not supplied by this increment; do not expose as verified | NOT IMPLEMENTED |
| Selected gemstone → compatible setting E2E | Existing engines not a proven context-aware chain | NOT IMPLEMENTED |
| Dependency-bound multi-engine rollback/recovery | No general executor or recovery log | NOT IMPLEMENTED |
| Full instruction/approval/result history and validated replay | Rolling object receipts are insufficient | NOT IMPLEMENTED |
| Qualified build, provider/Rhino E2E, undo and save/reopen | dotnet and Rhino executables absent | BLOCKED BY EXTERNAL DEPENDENCY |

No operation is newly IMPLEMENTED AND RUNTIME VERIFIED. Adapter availability is not runtime
verification. Significant mutations always retain explicit local native approval; no low-risk bypass.

### Safety, history, errors and remaining integration

Context snapshots are temporary and never reused as approvals or replay tokens. Existing stale
revision/one-use approval/document/source guards remain. Generic ParameterEdit is still refused;
its existing specialized baseline path must be used. Cancel before native execution changes nothing.
Cancellation tokens in pure preflight do not interrupt RhinoCommon calls. No new scheduler/worker
thread touches Rhino. Provider cancellation/queue limits remain existing service behavior, not full
CAD operation queue management. Failures remain failures; receipt evidence excludes transaction
completion. No historic operation is automatically replayed. Recipe/receipt retention does not
satisfy original-instruction/approval/validated-replay requirements. Original user instruction and
sensitive context are intentionally not newly persisted without an explicit retention design.

Phase54 is a length-only scalar review, not a geometric constraint solver. Phase55 remains bounded
and incomplete: no general clearance/contact/surface continuity/structural assurance. The new
preflight does not bypass or pretend to expand either. Native output validation still runs in each
adapter. Common post-execution automated whole-design inspection integration remains incomplete.

### Evidence and next qualified tests

Added12pure preflight cases: target confirmation, stale revision, wrong document, changed tolerance,
selection changes, empty required target, locked target, units, duplicate IDs, cancellation, missing
inputs, valid review-only entry. Authored, NOT executed. New Phase56 source guard checks wiring,
bounds, target gates and bridge links; no mock result is called Rhino evidence. Final current run:
841 C# files parsed,0syntax errors;49phase source guards passed; repository/static gates passed.
Solution/plugin builds and Domain/Customer tests reattempted, blocked by missing dotnet; Rhino
launch blocked by missing Rhino. Parser dependencies reinstalled from pinned project requirements
into temporary workspace tooling after temporary cache absence. No provider contact/secret read.

Next actual host tests: inspect real names/layers/targets; change selection/revision/tolerance during
review and confirm refusal; confirm both checkboxes required; test cancelled native preview; invalid
parameters/unknowns/protected objects; actual editable output; inspect through Phase55; check source
and unrelated geometry preservation; undo/redo/save/reopen. Full mandatory gemstone-setting scenario
and broad test matrix remain outstanding. Phase56 is partial; Phase57 not started.

## Phase57 initial workflow definition/dependency review increment

SOURCE CODE ONLY. Existing Phase01–56 inventory/audit, planner, typed proposals, Phase56 context
preflight, batch preparation and native review/commit were re-inspected. General output binding,
full project recovery, qualified host acceptance and historical requirement closure remain open.
No prior source guard is treated as runtime verification. The batch adapter was refactored to expose
ReviewProposals so workflow review reuses the SAME preparation/approval/commit path, not a duplicate
executor. It now preserves caller-reviewed order with a sequential preparation dependency chain;
previous random operation IDs could reorder independent caller inputs. No geometry dependencies
are inferred from ordering.

### Definition and review schema

CadWorkflowDefinition schema1: workflowId/version/name/description/nodes. Each node has nodeId/name/
proposalJson/dependencies/enabled. Every exact field is required, extras and duplicate JSON keys
refused. At most8nodes and240000characters; each existing typed proposal bounded at32000characters.
Only motif/connector registered for this adapter. Unknown commands/scripts are not interpreted.
Import parses DATA only. No Rhino runtime objects, provider credentials, approval tokens or scripts
are serialized as workflow configuration. Version is explicit metadata, not automatic version history.

Definitions are copied through bounded serialization before review. Existing JewelleryOperationPlanner
handles ordering/cycles/missing dependencies/unknowns/assumptions. Enabled nodes cannot depend on
disabled nodes. Disabled node proposals must still be valid and in the allowlist. Disabled-only cycles
are not runnable and are not globally scheduled; enabled execution graph must be acyclic. No geometry
input/output ports, typed variable bindings, conditional branches or safe-parallel analysis. This is
an independent-create preparation graph, not a complete workflow engine. SHA256 definition digest
plus active document/revision check invalidates changed-definition approval association. It does NOT
grant permission; native final approval and existing source/unit/document guards still run.

### Rhino UI and truthful timeline

LEFT Workshop opens a dedicated modal definition editor with editable JSON, enabled/dependency
listing, topological order, errors/warnings, review checkbox and final native-batch review action.
It is NOT a node-drag visual designer; no arbitrary operation categories/templates are shown.
Import/export uses user-selected JSON files, bounded size, exact schema and validation. Import
never restores execution state or approvals. Export is definition-only; not project persistence,
version history, 3dm workflow association or interrupted-run recovery. Export can overwrite a user-
selected file; normal file-dialog confirmation applies. Live runtime objects are never serialized.

The local timeline retains at most128actual timestamped events: import/export, validation result,
submission to batch review and returned host result/refusal. No simulated percentages/per-node success,
no planning event marked geometry completion. Batch failure/cancellation remain incomplete and tell
users to inspect Rhino rollback/uncertain diagnostics. Host success is not inferred Phase55 post-
validation or overall phase completion. Timeline is ephemeral; closing loses it. No original instruction,
run-state or approval persistence is claimed. Definition edits clear review; each attempt consumes UI
review state and requires fresh validation. No automatic retry/replay/resume.

### Supported workflow matrix and remaining scope

| Area | Current boundary | Status |
|---|---|---|
| Bounded schema, dependency validation and digest | Existing planner reused, enabled motif/connector nodes only | SOURCE CODE ONLY |
| JSON editor/dependency view/import/export | Same active Rhino document; final common preview/approval | SOURCE CODE ONLY |
| Timeline | Bounded local actual review/submission/return events, not per-node execution evidence | SOURCE CODE ONLY |
| Graphical node designer/ports/properties | No drag/connect editor | NOT IMPLEMENTED |
| Natural-language workflow generation | Existing single-tool provider route is not a workflow graph provider | NOT IMPLEMENTED |
| Ring/halo/pendant/earring/repair templates | Not faked using independent motifs | NOT IMPLEMENTED |
| Step selected/from-node/pause/resume/conditions | No general scheduler or output-reference binding | NOT IMPLEMENTED |
| Phase54/55 node checkpoints | Existing services retained, not checkpoint-node orchestration | NOT IMPLEMENTED |
| Full workflow states/version history/project persistence/recovery | Digest and JSON definition files are insufficient | NOT IMPLEMENTED |
| Runtime workflow geometry/UI/save-reopen | No installed dotnet/Rhino available | BLOCKED BY EXTERNAL DEPENDENCY |

### Tests and evidence

19workflow tests authored (schema, serialization, digests, duplicate IDs/fields, missing field, dependency
ordering/cycles/disabled/missing parents, changed context, cancellation), NOT executed. 844 C# files
parse with0syntax errors. All50phase source guards, repository/static gate and whitespace check pass.
Solution/plugin builds, Customer/Domain tests and Rhino launch attempted: FileNotFoundError dotnet/
Rhino. No runtime geometry/AI/workflow/pause/recovery/save-reopen evidence recorded. Next actual
host test: imported valid/invalid definitions, node edits invalidate review, changed selection/units/
revision refused, cancel actual preview, batch insertion and injected later-step failure rollback,
check actual editable output/IDs, inspector results, undo/redo/3dm reopen. Mandatory natural-language
ring workflow E2E cannot pass with this partial adapter and remains open. Phase58 not started.

## Phase58 initial typed parameter-node increment

SOURCE CODE ONLY. Reuses ParametricDesignModel/ParametricParameterDefinition/Length and existing
formula enum. Phase56/57 typed command/planner/batch paths and prior audit limits were rechecked;
this increment does not replace them with another document/workflow executor. No historical phase
is retroactively accepted by a source guard. Full Phase01–57 requirement-level closure remains open.

### Current node catalogue and typed ports

| Node | Inputs | Output |
|---|---|---|
| Number | explicit finite dimensionless value | Number |
| Length | explicit finite value + supported LengthUnit | Length, canonical mm |
| Add/Subtract/Multiply/Divide | two ordered Number source ports | Number |
| RadiusFromDiameter/DiameterFromRadius | one Length source port | Length |

VisualParameterGraph compiles1–128bounded unique nodes into EXISTING parameter definitions/model.
No new arithmetic evaluator, geometry scheduler or C#/Python interpreter. Only enum-registered
operations; incompatible ports reject before model creation. No implicit scalar/length conversion.
Existing engine handles cycles, missing dependencies, divide-by-zero/overflow and atomic updates.
Inputs are cloned; read-only output dictionary holds immutable parameter values. Derived inputs
cannot be changed directly. Same-source repeated multiport connections currently refused by the
underlying dependency model; use distinct input nodes. Length inputs are dimensional quantities,
NOT automatically positive ring dimensions; jewellery-specific limits require downstream validation.
Unconnected independent parameters are allowed; no unreachable-output analysis yet. Cancellation,
incremental dependency caching and selective recomputation are not added; existing bounded model
recomputes derived scalar values. No geometry or runtime object references enter this graph.

### Scripting-free form and safety boundary

LEFT Workshop opens a dedicated parameter-node laboratory form. Users choose a registered operation,
name/value/unit, and ordered source dropdown ports; incompatible connections refuse. Add/delete,
update input values/names, evaluate and bounded edit undo/redo are supported. Deleting a referenced
node refuses rather than silently breaking connections. Invalid candidate edits validate before
replacing the existing editor graph. Evaluated values display node IDs, kind and mm/dimensionless
units. Active-document identity checked; document geometry/settings are NEVER modified by this form.
It is NOT a drag-canvas with movable nodes, live geometry preview or production custom tool editor.
UI actions rebuilding the small graph are synchronous. Closing discards this temporary graph.

No unrestricted scripts/files/provider requests. No AI graph generation, geometry nodes, Rhino
preview/commit, component generators, reusable groups, tool library, persistence, graph-to-workflow
binding, zoom/pan, multi-workspace or export/import in this increment. Existing final native geometry
approval cannot be bypassed because these parameter nodes have NO geometry commit operation.
Custom tools and graph persistence remain NOT IMPLEMENTED; do not advertise form undo as Rhino undo.
All UI uses genuine existing Rhino integration; no substitute 3D viewport introduced.

### Tests, blockers and next acceptance steps

14 authored Domain tests cover catalogue/ports, add, unit normalization, updates, invalid connections,
missing inputs, cycles, unknown nodes, duplicates/bounds, derived edit protection and failed atomic
updates. NOT executed.847 C# files parse0syntax errors;51availablephase source guards and repository
static checks pass; diff whitespace clean. Reattempted solution/plugin builds, Customer/Domain tests
and Rhino launch: missing dotnet/Rhino (FileNotFoundError). No actual UI/evaluation/geometry/provider/
preview/persistence runtime evidence. Source parser does not resolve .NET/Rhino/Eto APIs.

Next: qualified build/tests, open actual Rhino form, exercise compatible/incompatible connections,
invalid edits/division, input updates and editor undo/redo. Then implement/test graph persistence,
canvas and explicit jewellery-operation ports through existing workflow/approval paths, detached
preview and mandatory ring+gemstone+setting E2E. Full Phase58 is incomplete; Phase59 not started.

## Phase59 initial component-instance dependency intelligence

SOURCE CODE ONLY. Existing ComponentAssembly/AssemblyNode/AssemblyConnection/ComponentPlacement,
SmartJewelleryComponent/SmartComponentConfiguration, JewelleryAssemblyPlanValidator (including
AffectedNodes), JewellerySetSpecification and SmartComponentHost were re-inspected. Existing
systems are distinct: catalogue definitions are not document instances, assembly anchors are not
physical mating evidence, and a set/group is not a finished assembly. Existing assembly plan
validator already handles canonical-anchor kind/pose checks, graph order and proposal limitations;
this increment does not replace it or introduce an assembly geometry generator.

### Persistence evidence and source-level prior gaps

SmartComponentHost writes Smart.Configuration.v1 and definition/version into actual object's
attributes through common reviewed insertion/replacement. Configuration contains InstanceId,
DefinitionId/Version, explicit numeric values, mm pose and instance dependencies. Parsing goes
through existing SmartComponentJson and catalogue validation; read invalid state fails rather than
silently omitting it. Common object receipts retain bounded edit evidence. This establishes SOURCE
storage paths only: actual save/reopen, missing-reference recovery and persistence of a complete
assembly's mating/history are NOT verified. Definition IDs and object GUIDs are different identities.
No new geometry is duplicated merely to store metadata.

Prior feasible safety gap fixed: smart-host bounded insert/edit now audits both captured and proposed
instance-dependency graphs before generating output. Previously direct requested dependencies and
selected target checks did not establish global acyclicity/resolution/identity uniqueness. Any corrupt,
missing, duplicated or cyclic captured graph now blocks mutation, including unrelated graph damage;
this conservative policy requires deliberate recovery, not automatic deletion or silent repair.
Existing no-unplanned-dependent-edit, baseline-geometry, editable-target, compatible-category/anchor
signature and final native approval protections remain. No dependent geometry is automatically
updated; unaffected geometry is not regenerated by this index, though validation calls existing
catalogue generators for configuration checks.

### Instance index and read-only Rhino browser

SmartComponentDependencyIndex accepts up to2000existing validated configurations, validates exact
catalogue versions and builds a directed index of instance dependencies. It rejects duplicates,
missing endpoints, self-dependencies (via existing config validation) and cycles, computes stable
topological order and exposes affected downstream closure including the changed source. Iterative
traversal avoids recursion. Empty index is valid as an empty document inventory, NOT a complete
assembly. Read-only results; index freezes dependency edges for its capture. No new fit rule table,
anchor solver, assembly evaluator, unit reinterpretation or geometry mutation engine introduced.

LEFT Workshop opens an actual smart-component/dependency browser: captures objects carrying the
existing configuration key (max2000), displays definition/version/category, actual Rhino GUID,
instance GUID, saved pose, dependencies, canonical anchor names, material disclaimer/editability.
Selected-object navigation uses actual RhinoObject.Select after active-document/revision/protection
checks. Refresh required after changed document. The browser is a flat reference view, NOT the
full assembly tree; no hide/isolate/lock/rename/explode actions or automatic synchronization.
Non-smart ring/gemstone/native objects are not silently treated as registered smart instances.
Snapshot references may be stale after edits; no cached baseline validity or fit conclusion.

### Boundaries and evidence

| Capability | Current result | Status |
|---|---|---|
| Existing exact catalogue/configuration/anchor metadata | Reused, not newly runtime-proven | SOURCE CODE ONLY |
| Instance graph integrity and affected scope | Index wired into existing smart host and read-only browser | SOURCE CODE ONLY |
| Full component geometric compatibility/recommendations | Canonical anchor declarations insufficient | NOT IMPLEMENTED |
| Automatic multi-category assembly/alignment/parametric updates | No generic assembly generator or dependent regeneration | NOT IMPLEMENTED |
| Full synchronized tree/exploded views/replacement history/recovery | Existing bounded replacements/receipts do not fulfill all requirements | NOT IMPLEMENTED |
| AI assembly planning integration with workflows/visual programming | Not added by this index | NOT IMPLEMENTED |
| Actual builds/tests/Rhino ring-setting-update-reopen acceptance | Missing dotnet/Rhino | BLOCKED BY EXTERNAL DEPENDENCY |

12 dependency tests authored: empty index, topological order, affected/unrelated/leaf/diamond scopes,
duplicates, missing/self/cyclic dependencies, unknown changed target/version and budget refusal.
NOT executed.850 C# files parse0syntax errors;52phase source guards, repository/static gates and
whitespace checks pass. Solution/plugin builds, Customer/Domain tests and Rhino launch reattempted:
FileNotFoundError dotnet/Rhino. Official8.x object source confirms RhinoObject.Select(bool) returns int;
API-source evidence only. No real host insertion/edit, browser, persistence, compatibility or assembly
success. No provider contact or Supabase/storage changes. User data preserved.

Performance limit: capture/validation is synchronous on Rhino UI path, up to2000smart objects and
existing bounded generators. No cancellation/async/caching guarantee; large scans may block UI.
Next qualified tests: existing valid/empty docs, duplicate identity from copying, removed dependencies,
manual cycles/corrupt metadata, revision change while dialog open, protected selection; verify no
mutation on refusal; actual insertion/replacement baseline and undo; save/reopen metadata and
missing recovery. Full Phase59 mandatory gemstone→setting→dependent update→replacement→exploded
view E2E remains open. Previous-phase requirement closure incomplete; Phase60 not started.

### Pending-work continuation — parameter graph definition persistence

SOURCE CODE ONLY. Closed one feasible Phase58 gap: the scripting-free parameter form now opens
and saves validated parameter graph definitions. New SavedParameterGraph schema1 stores graphId,
explicit version, name and existing typed node DTOs (IDs, values, units, ordered source ports).
VisualParameterGraphJson is linked into existing net8 bridge and uses the EXISTING graph compiler/
parametric evaluator to reject missing/incompatible/cyclic/invalid graphs. No geometry or approval
is loaded. Exact required root/node fields, duplicate/extra fields, string-only closed enums, depth,
128node/160000character budgets enforced. Files bounded at640000bytes before reading. No file path
or code is evaluated from imported graph content. Import/reopen preserves definition identity and
version; opening resets editor undo/redo to prevent crossing graph-document identity boundaries.

Save validates before asking a destination, encodes to a same-directory unique temporary file,
flushes and renames/replaces the user-selected path; updates version only after successful move.
Failures preserve the previous editor graph; temp cleanup attempted. Version counter is NOT archived
version history. No automatic graph-name UI, custom-tool library, project-linked geometry/history,
recovery or protected-template publishing implied. Explicit filename selection is user-controlled
local persistence, not unrestricted graph-directed file IO. Source JSON is definition-only and must
be freshly evaluated after loading. Existing save dialog overwrite behavior is not runtime-verified.

12new serialization/security tests authored, unexecuted: identity/unit roundtrip, schema/version/
identity/size refusal, script/duplicate/missing fields, integer enum refusal, cycle/unknown-node refusal
and absence of cached execution fields.852 C# files parse0errors;all52phase guards/repository gate and
whitespace pass. Build/tests/plugin/Rhino reattempted: missing dotnet/Rhino. No actual dialog/save/open
or generated geometry result. Next qualified checks: roundtrip node values/units/IDs, invalid import
leaves current graph intact, disk-write/move failure leaves old file intact, imported graph resets
undo and no mutation occurs. Full pending-work completion is not claimed; broad geometry, assembly,
AI graph planning, canvas, checkpoint/replay/recovery and actual runtime acceptance remain open.

## Phase60 initial Master Design Studio integration hub

SOURCE CODE ONLY. Existing solution/project split, WPF customer shell, Rhino panel lifecycle,
NativeCadCommandCatalog/dispatcher, IPC registry, AI integration audit and Phase56–59 context,
workflow, parameter graph, dependency browser paths re-inspected. No whole-application runtime
acceptance or exhaustive Phase01–59 requirement closure established. Existing backend limits
remain visible, not hidden behind a new studio title. No replacement viewport/desktop rewrite.

### Entry point and composition

`JJMASTERSTUDIO` opens the newly registered native MasterDesignStudioPanel plus existing AI Workshop
and Jewellery Properties. Properties also links back to Studio. It does NOT install a permanent
ribbon or programmatically enforce left/right/top docking; use Rhino docking. The actual Rhino
viewport stays authoritative. Existing native panel lifecycle handles visible-only UI-thread refresh
and disposal. The studio is a dockable integration hub, not a second CAD modelling workspace.

Studio links existing AI, properties, library, setting, surface, patterns, decoration, rendering,
animation, file/export and preparation panels. The same existing modal workflow editor, parameter
graph form and dependency browser are callable against the active document. These are honest
bounded launch points; opening a panel does not imply its backend is complete or runtime-tested.
No new provider adapter, duplicate operation engine, fake render or simulated viewport introduced.

### Shared command access and context

Tool search enumerates existing NativeCadCommandCatalog directly; no parallel list of modelling
commands or copied schemas. Availability uses its existing document/category/unit rules. Immediately
before dispatch, active selection/category/units are recaptured and availability rechecked rather
than trusting timer-cached state. Existing NativeCadCommandDispatcher still owns forms, dimensions,
validation and approval. No raw command strings/scripts are invoked. This does not unify the separate
IPC, AI tool, workflow and visual-parameter registries into one universal registry yet.

The bounded selected-object summary uses actual IDs/types/names/protection flags. Revision/selection
cache invalidates on changed document serial/revision/selected GUIDs; max16objects are displayed,
17thsentinel discloses truncation. Geometry validity, constraints, attachment, assembly, render/export
readiness are explicitly NOT CHECKED HERE. No inferred green statuses. Existing detailed contextual
properties remains the native panel; no fake editable dimension widgets. Its stale blanket claim
that all edits are unavailable was replaced with guidance to the actual registered edit controls.

### Actual stored receipt view

One earlier feasible history visibility gap is closed: Studio reads existing common-executor
ExecutionHistory.v1 strings from actual selected objects, via bounded strict receipt reader. At most
16objects ×8records; absent/corrupt receipts are explicitly distinguished. Copied-object receipt ID
mismatch is flagged, not treated as execution evidence for that copied object. Original runtime
DocumentId in receipts is historical, not a persistent design identity. Read-only text view; not full
project chronology, history filters/navigation/replay or provider conversation history. It performs
no independent undo and does not modify attributes. Use native Rhino Undo/Redo/Save.

### Scope matrix

| Area | Current increment | Status |
|---|---|---|
| Registered Studio hub/entry point | Existing native panels and same Rhino document | SOURCE CODE ONLY |
| Shared native command search/availability/dispatch | Existing catalogue reused; fresh context check | SOURCE CODE ONLY |
| Live selection and stored receipt display | Bounded, cache invalidation; no fit/readiness inference | SOURCE CODE ONLY |
| Complete permanent top/left/right/bottom workspace and saved presets | Rhino docking manual, no new ribbon/layout persistence | NOT IMPLEMENTED |
| Unified versioned design-document/lifecycle/history/recovery | Existing separate stores/3dm metadata not fully coordinated | NOT IMPLEMENTED |
| One registry across AI/workflow/visual programming/IPC | Native catalogue reuse only; broader unification open | NOT IMPLEMENTED |
| Full assembly/AI graph/geometry/rendering/animation automation | Prior implementations/limits remain, not completed by hub | NOT IMPLEMENTED |
| Desktop startup/Rhino/AI/rendering/save-reopen evidence | Missing dotnet/Rhino; no actual provider/host run | BLOCKED BY EXTERNAL DEPENDENCY |

Four new authored application tests check complete enum registry coverage, unit/selection gates and
names/categories/schemas. Unexecuted.854 C# files parse0syntax errors;53availablephase source guards,
repository/static gate and whitespace check pass. Solution/plugin builds, Application/Customer/Domain
tests and Rhino launch reattempted: FileNotFoundError dotnet/Rhino. No screenshots, successful CAD
changes, live providers or rendering fabricated. Existing historical AI audit supersession still
applies; empty checked-in provider configuration does not prove all runtime overrides absent.

Next qualified acceptance: actual plugin/panel loading; command search matches registry; live
selection/unit/category changes disable matching tools; document switch clears selection/history;
copy an object and verify receipt mismatch; corrupt receipts display warning; source edits invalidate
snapshot; launch each existing panel; real approval/cancel/edit/inspection/undo/save/reopen. Mandatory
full Master Studio E2E remains open. Previous backlog is NOT completed. Phase61 not started.

### Phase60 pending continuation — document-linked reference bookmark

SOURCE CODE ONLY. Studio now opens a bounded document-reference bookmark dialog. This deliberately
small addition does NOT introduce another geometry/project store or claim unified recovery. It uses
Rhino StringTable for ONE 3dm-local key, no secondary geometry copy. Schema1 stores bookmark ID,
version, timestamp, capture units and1–256existing object GUIDs, maximum16000characters. Exact fields,
duplicate keys, identity/version/units/IDs validated; no code, paths, geometry, prompts, credentials,
approvals or cached success state. Existing Studio native panel is the entry point.

Read resolves each saved GUID against active document, explicitly reports missing references and
capture/current units. Existence is not geometry validity or physical attachment. Missing references
are never silently deleted, recreated or retargeted. Snapshot identity is a bookmark, NOT a universal
project identity; SaveAs/copy may copy metadata. Original component metadata/receipts remain on actual
objects. This format doesn't persist conversation, rendering/animation, full specifications, hierarchy
or operation recovery. It is a reference visibility increment, not full document unification.

Write captures explicit current selection only; shows IDs and asks consent to replace the previous
bookmark (latest-only, no archive). Active document/revision/selection/prior-key checks run AFTER
approval, before mutation. Metadata written/read back, document marked modified. Failure attempts
prior-key restoration, verifies absent/present state and explicitly reports RECOVERY REQUIRED if
restoration fails. No geometry operation and no native File Save is executed. Undo semantics for
StringTable changes are NOT established; UI warns accordingly. Users must Save/Reopen and resolve
references to verify actual persistence. No file outcome or recovery assurance fabricated.

Official McNeel8.x rhinosdkdoc.cs confirms StringTable.GetValue/SetString/Delete and RhinoDoc.Modified
setter. An initial guessed separate stringtable source path returned404; correct source inspected.
This is API source evidence, not installed SDK/build/runtime evidence.10serialization/reference tests
authored, unexecuted.857 C# files parse0errors;53phase source guards/repository checks and whitespace
pass. Temporary syntax dependencies reinstalled from pinned requirements when absent. Reattempted
solution/plugin build, Application/Customer/Domain tests and Rhino launch: dotnet/Rhino absent.
No actual metadata-save/reopen, full desktop, provider or geometry E2E. Next qualified checks:
create/cancel/replace, stale selection/revision refusal, corrupt metadata preservation, reference
delete/undo, injected write/rollback failure, SaveAs identity disclosure and actual Save/Reopen.

Permanent ribbon/layout presets, complete unified design model/history/recovery, full AI/workflow/
assembly automation and broader general geometry checks remain incomplete. No Phase61 started.

## Phase61 initial Design Intelligence dashboard increment

SOURCE CODE ONLY. Re-inspected existing Phase01–60 status inventory, Master Studio, visible-only
LiveWorkspacePanel lifecycle, DocumentRevisionTracker event subscriptions, Phase54 scalar rules,
Phase55 inspector, Phase59 dependency browser and AI audit limits. No historical requirement-level
closure, actual document synchronization or runtime analytics is asserted. The existing revision
tracker observes object add/delete/replace/undelete/attributes, document properties and selection;
this dashboard reuses its WorkspaceRevision rather than adding a second event monitor. Layer/
metadata event coverage still needs qualified tests; no universal invalidation guarantee.

### Scope, observations and measurement rules

New registered native DesignIntelligencePanel opens from Master Studio or LEFT AI Workshop. Its
read-only analytics snapshot is at most1000ObjectTable objects, using1001stsentinel to disclose
partial capture. Counts describe objects returned by Rhino ObjectTable, not block-definition children,
physical pieces or a complete assembly. Type distribution uses actual ObjectType. Geometry.IsValid
counts are explicitly not topology/continuity/clearance/structural certification. Mesh face count is
actual Mesh.Faces.Count; it excludes non-mesh tessellation. No fabricated engineering complexity score.

Only objects with existing parsed/validated Smart.Configuration get registered category labels.
Invalid records counted separately, arbitrary/native non-smart geometry remains UNKNOWN. Category
distribution is metadata-classified OBJECTS, not distinct physical components/stone/setting counts.
Duplicates of instance identities are not silently resolved; use dependency browser for graph checks.
Classification invokes existing catalogue/config validators; this can build domain meshes and is not
an inexpensive geometry-free metadata lookup. No independent component classifier or fit engine.

Dimensions are actual world-axis envelope of usable observed object bounding boxes, in current
document units. This is NOT exact jewellery width/diameter/radius/wall thickness. Missing bounds
are counted, making envelope incomplete; partial scope likewise not whole-design size. No area,
volume, gemstone spacing or constraints inferred from appearance. Design category, distinct stone/
setting counts, attachment, active constraints and unmeasured dimensions stay UNKNOWN/NOT MEASURED.

### Updates, inspection and privacy

Same revision/unit/tolerance key skips full metric recapture. Selection count is bounded independently.
Auto-refresh checkbox permits manual metric refresh; stale values withheld when refresh is disabled.
No worker thread touches Rhino. Existing visible-only0.75sUI timer observes revision changes; revision
comes from existing events. Changed serial/revision/units/tolerance invalidates metrics and explicit
inspection results. Active document absent clears summaries. Before publishing, capture key is checked
again; changed context discards results. Capture failures don't display a complete/clean claim.

Explicit selected1–64object mm inspection reuses JewelleryGeometryInspector and its exact bounded
findings/limitations. No geometry mutation. No green success before actual inspector return; stale
inspection discarded. Actual navigation/consented AI explanations remain existing AI Workshop
Inspector controls, reachable through the dashboard. Dependency browser is the existing Phase59
actual-instance tool, not a new assembly tree. This dashboard itself makes NO provider request or
geometry upload. No generated AI design summary, hidden consent or fabricated recommendation.

Performance limitation: synchronous bounded recapture scans up to1000objects on EACH changed revision,
which may include selection changes. No targeted incremental object cache/debounce/background analysis
or interruptible cancellation yet. Expensive IsValid/bounding-box/catalogue checks can block Rhino UI.
This does not satisfy full real-time large-document performance acceptance. No activity timeline,
custom widgets/layout persistence, complexity score, optimization actions or automatic recovery.

### Status and tests

| Area | Boundary | Status |
|---|---|---|
|Native bounded dashboard/basic metrics|Actual source reads, unknowns/partial/stale labelled|SOURCE CODE ONLY|
|Revision-key invalidation|Existing event revision + visible polling, not incremental analytics|SOURCE CODE ONLY|
|Phase55/59 entry points|Actual existing inspector/browser reused|SOURCE CODE ONLY|
|Full assembly/constraints/AI insight/activity/custom visualization/layout engine|Not implemented by snapshot summary|NOT IMPLEMENTED|
|Runtime metrics/UI/update/save-reopen acceptance|dotnet/Rhino absent|BLOCKED BY EXTERNAL DEPENDENCY|

10pure observation-summary tests authored/unexecuted: empty/type/metadata/invalid/unknown/partial
counts, duplicate/empty IDs, size and missing types.860 C# files parse0errors;54phase source guards,
repository/static checks and whitespace clean. Reattempted solution/plugin builds and Application/
Customer/Domain tests plus Rhino launch: dotnet/Rhino FileNotFoundError. No real counts/screenshots/
provider/geometry/dashboard E2E fabricated. Next actual fixtures: empty/mixed types/smart/non-smart,
block instances, invalid geometry,1001object partial scope, changing selection/units/attributes/layers,
active-document switch, stale inspector, invalid smart metadata, manual refresh off/on. Compare
Rhino object enumeration/boxes, then actual save/reopen and required AI explanations once supported.
Full Phase61 and prior backlog remain incomplete. Phase62 not started.

## Phase62 initial active-document object search

SOURCE CODE ONLY. Re-inspected existing Phase01–61 inventory/status, SmartComponentDiscovery vs
actual-instance metadata, Studio/dashboard, event-driven revision tracker and inspector navigation.
Catalogue discovery is definition search, not document-object retrieval; the new DocumentObjectSearchIndex
serves the latter without replacing catalogue search or geometry execution. Prior incomplete/runtime
requirements remain open. No exhaustive historical source/API/security audit claimed.

### Search model/API and local query specification

IndexedCadObject: actual ObjectId, bounded literal name/full layer path, recognized geometry enum,
Smart metadata state (absent/validated/invalid) and optional evidence-backed ComponentCategory.
DocumentObjectSearchIndex has active document runtime identity and revision key; at most2000unique
objects. Category is allowed only with validated Smart.Configuration, not appearance or a name guess.
No duplicate IDs or silently truncated names/layers. Oversized documents/fields refuse capture rather
than partial search marketed as whole-document. Full ObjectTable scope, not block-definition geometry.
Unsupported geometries are Other; raw Surface/pointcloud/instances are not automatically Brep/Point.

Find(ObjectSearchRequest,documentId,revision,token) deterministically retrieves immutable IDs/evidence
through closed filters; wrong/stale document rejects. Cancellation checks occur per indexed object.
LocalObjectSearchLanguage interprets ONLY these explicit case-insensitive phrases:

- find all objects/breps/curves/meshes/subd objects/extrusions/points
- find objects named <nonempty literal> (case-insensitive substring)
- find objects on layer <exact full path> (case-insensitive equality)
- find registered category <ComponentCategory enum name>
- find objects missing smart metadata
- find objects with invalid smart metadata

Names/layers are data, never expressions/scripts. Missing Smart metadata means absent specific
Smart.Configuration, not absence of every JJ/native/third-party metadata system. Invalid is distinct
from absent. Category labels are object metadata, not physical component counts or fit. Generic
Brep is never identified as a gemstone merely because its name says stone. Unsupported natural
language/shape/material/dimension/assembly intent asks for a supported explicit query, never broadens
silently. This is a closed LOCAL language subset, NOT new external AI semantic interpretation.

### Rhino integration and result lifecycle

Registered native DocumentObjectSearchPanel opens from Studio and AI Workshop. Explicit Capture/Search
reads actual object GUIDs, geometry types, names/layers and existing Smart config parser/catalogue.
No full geometry serialization, provider request, upload, automatic CAD modification or filesystem
access. Results show GUID/name/type with per-result match type/evidence. Empty/refused/stale states
explicit. Search edits discard old results. Existing revision key invalidates index/results on changed
active document/revision; captured key rechecked before publication. Same-revision queries reuse index.

Select one, select all matching and select+zoom use actual RhinoObject.Select and ZoomBoundingBox.
Every target re-resolves against current document, entire protected/deleted batch refuses before
selection change. Actual selection can still partially fail, explicitly reported; geometry unchanged.
Zoom bounds/viewport validated before changing selection. Opening contextual Properties uses existing
panel. Selection events may advance revision and invalidate results, requiring a fresh search.
No hide/isolate/delete/transform, fake highlight, thumbnail or arbitrary Rhino commands introduced.

### Similarity, performance and pending scope

No reliable general similarity algorithm is implemented here. No percentages/descriptors are invented.
Exact/approximate geometry similarity, shape recognition, material inference, dimensional filters,
registered gemstone/prong/assembly semantic filters remain NOT IMPLEMENTED. Approved-project file
search not implemented; no filesystem-wide scanning. Sorting/grouping/multi-select list UI not added;
select-all operates all actual matches, not a simulated subset. No durable search history/settings.

Index capture is synchronous UI-thread read, bounded2000objects and existing catalogue generators;
it can block. Existing event-based revision is POLLED by visible LiveWorkspacePanel; no second event
monitor. Revision invalidation/rebuild is NOT incremental indexing, async delivery, debounce, safe
worker geometry access or benchmarked scalability. Expensive metadata validation can generate domain
meshes; needs profiling. No measured timing/memory/performance benchmark available in this environment.

### Evidence, files and actual next verification

New core Search/DocumentObjectSearch.cs, native Workspace/DocumentObjectSearchPanel.cs, Domain.Tests/
DocumentObjectSearchTests.cs and tools/validate_phase62.py; plugin registration, Studio/Workshop links
and existing guide/audit updated.15tests authored/unexecuted: literal/exact-layer/category evidence,
unknown/invalid metadata distinctions, grammar/unsupported-code/shape refusal, duplicate/size checks,
stale/wrong document, cancellation, no ignored suffix and unvalidated category refusal.

863C# files parse0errors;55phase source guards, repository/static gate and whitespace pass. Solution/
plugin build, Domain tests and Rhino launch attempted: FileNotFoundError dotnet/Rhino. Actual runtime
verification, benchmark numbers, provider responses/screenshots NOT supplied. Next qualified host
fixtures: mixed native/smart/invalid metadata, duplicate GUID prevention, layer nesting, hidden/locked/
reference results,2001object refusal, create/delete/replace/selection/units/doc switching invalidation,
select/zoom each actual ID, selection failure disclosure. Then real performance/semantic/AI/project
permission tests as those features are added. Full Phase62 acceptance and earlier backlog remain
incomplete. No newly IMPLEMENTED AND RUNTIME VERIFIED work; Phase63 not started.

## Phase63 initial evidence-backed knowledge graph

SOURCE CODE ONLY. Prior Phase01–62 inventory/status and actual Smart configuration/dependency index,
assembly validator/set hierarchy, Studio/search/dashboard and revision/navigation paths re-inspected.
No prior phase accepted merely by source existence; full historical requirement-by-requirement audit
and backlog closure remain open. This graph reuses existing SmartComponentHost.Read/catalogue rules
and event-derived revisions. It does not replace the component dependency safety index, planner,
assembly compatibility validator or geometry executor.

### Schema, identity and evidence

DesignKnowledgeGraph schema1 is an immutable bounded per-document/revision snapshot (max1000objects).
Supported nodes ONLY: RhinoObject and Layer, keyed object:<actual GUID> and layer:<actual GUID> with
distinct namespaces. Object references remain real Rhino GUIDs; layer reference is actual Layer.Id.
Only two relationship schemas currently supported:

- RhinoObject BELONGS_TO Layer — evidence RhinoLayerReference, actual attributes/layer table.
- RhinoObject DEPENDS_ON RhinoObject — evidence DeclaredSmartInstanceDependency, validated saved
  Smart.Configuration dependency instance resolved to one unique actual object.

No broad enum of unimplemented attachment/support/stone/setting/material/parameter relationships.
No geometry proximity, AI guesses, mechanical/structural permanence or compatibility implied.
Confidence is categorical: direct document reference or declared metadata, never invented numerical
confidence. Direction dependent→prerequisite is documented; not assembly parent→child. Node IDs
unique; hash-set edge records prevent duplicates. Input dependency arrays copied. Strict bounds,
empty/duplicate IDs/dependencies, missing layer and unbacked dependencies refused.

Missing/ambiguous instance references generate UnresolvedKnowledgeReference rows, not phantom
valid nodes/edges. Duplicate instance identity blocks dependency discovery from those ambiguous
source objects and to ambiguous targets; object/layer references remain. Self-dependency reported
invalid. Runtime metadata parser can reject invalid Smart config earlier; panel counts omitted
invalid records explicitly instead of falsely claiming complete relationship discovery.

### Query and native UI

Traverse takes an existing node, closed relation enum, incoming/outgoing direction, depth1–32,
expected document/revision and cancellation token. BFS is cycle-safe and excludes start node;
cycle-safe traversal is NOT an acyclic/valid assembly verdict. Queries return only actual graph
nodes. Full global cycle validation remains existing dependency index, reachable via other panels.
No unrestricted query expressions/scripts or external provider requests.

Registered DesignKnowledgePanel opens from Studio and AI Workshop. Explicit rebuild captures actual
objects, layers and validated metadata;1001stobject refuses oversized graph rather than partial
complete claim. After capture, key checked again. UI lists nodes, incident edges/evidence, unresolved
references and invalid record count; queries show prerequisites/dependents up to32hops. This is a
list-based inspector, NOT scalable interactive graph canvas, semantic natural-language interpreter,
relationship confirmation editor, filtered graph visualization or graph migration/persistence engine.

Select object re-resolves actual object ID after active-document/revision check; hidden/locked/
reference targets refuse before selection changes. Layer nodes cannot select unrelated geometry.
RhinoObject.Select is actual native selection, not simulated. Existing revision invalidation clears
graph/results on changed doc. Rebuild is explicit; no incremental graph maintenance or automatic
re-query. Selection may change revision and require recapture. No model/metadata mutation, reattachment
or automated regeneration. No replacement 3D viewport or provider upload.

### Remaining scope/performance and evidence

Schema version1 is defined; historical migrations/version history/durable graph storage not implemented.
Remaining node/edge types, explicit assembly/prong/gemstone/parameter evidence adapters, user-confirmed
uncertain links, AI typed-query orchestration and full canvas exploration are NOT IMPLEMENTED.
Synchronous capture/traversal uses bounded arrays and existing catalogue generators; no background
capture/incremental cache or measured scalability. No benchmark numbers supplied. Query adjacency
rebuilt per traversal; correct bounded implementation, not claimed large-graph optimized.

New core Knowledge/DesignKnowledgeGraph.cs, native Workspace/DesignKnowledgePanel.cs,
Domain.Tests/DesignKnowledgeGraphTests.cs and tools/validate_phase63.py; plugin registration,
Studio/Workshop links and existing docs updated.12tests authored/unexecuted: layer evidence/shared
layer uniqueness, dependency resolution, missing/duplicate instance handling, duplicate objects,
unbacked dependencies, traversal direction, stale query, cancellation, cycle termination and budget.
866C# files parse0errors;56availablephase source guards/repository/static gate and whitespace pass.
Solution/plugin builds, Domain tests and Rhino launch attempted: dotnet/Rhino FileNotFoundError.
No live graph counts/selection/provider/screenshots or actual runtime performance fabricated.

Next qualified Rhino checks: empty/mixed-layer/smart/invalid metadata, copied duplicate instances,
deleted/missing references, object modification/replacement/doc switch invalidation, actual native
selection/protected refusal, cycle-safe traversal versus explicit dependency errors, and1001object
budget. Mandatory full knowledge graph acceptance is incomplete; no newly IMPLEMENTED AND RUNTIME
VERIFIED work. Earlier backlog not complete. Phase64 not started.

## Phase64 initial conservative smart-parameter impact preview

SOURCE CODE ONLY. Re-inspected prior Phase01–63 status/inventory, SmartComponentDependencyIndex,
configuration validation/generation, existing scoped SmartComponentHost replacement/receipt path,
Phase54 clone-preview and Phase63 evidence/direction limits. Prior unfinished tasks remain binding;
no exhaustive historical requirement closure or live regeneration evidence. Uses the existing
instance dependency source also consumed by knowledge graph, not a second dependency graph engine.

### Implemented impact model and evaluation

SmartParameterChangeImpact.Preview captures max2000configurations, invokes existing dependency index
for unique/resolved/acyclic graph integrity/topological order, requires one exact registered editable
numeric source parameter and explicit changed finite value. Candidate clones source values and
Dependency array, then uses existing catalogue definition/config generator to validate dimensions.
No original DTO/model/document is changed by preview. Cancellation checked before/after bounded
analysis; not interruptible inside catalogue generation/index validation.

SmartParameterImpact contains parameter, previous/proposed numeric values, candidate configuration,
ordered affected instance IDs with reasons/manual-intervention flags, and independent-update eligibility.
All downstream declared-instance dependencies conservatively affected regardless of which parameter
changes, because parameter-specific dependency rules are UNKNOWN. No false mapping from gemstone size
to prong length/seat/wall geometry. Upstream and downstream dependency presence blocks the bounded
independent-source execution route. Unrelated instances excluded from affected set. Existing global
missing/duplicate/cycle errors refuse preview; no geometry generated into document on failure.

This does NOT implement full typed source→target parameter rules, priorities, conflicts, last-evaluated
versions, material/curve/surface rules or per-rule update statuses. No unsafe placeholders masquerade
as automatic regeneration instructions. A conservative affected scope is not a certified exhaustive
physical impact analysis; unrecorded relations remain unknown. Exact dependency-path UI not added.

### Native preview/approval and update boundary

Studio and LEFT Workshop open explicit selected-smart numeric impact form. Exactly one actual,
editable smart object required; captured selected definition lists real numeric parameters/current
values. Invalid/empty value Capture lists schema; exact parameter and proposed value then required.
Pose/units preserved; canonical length parameters in mm, Number dimensionless. Shows old/new values,
ordered affected instances/reasons, source prerequisites and block/manual status. Edits invalidate
review. No source parameter inferred from natural-language wording or appearance.

Only an independent instance enters EXISTING SmartComponentHost.Execute with same object/instance ID.
Before dispatch, selection, saved configuration and revision rechecked. Host rechecks all dependency
safety, baseline geometry, target editability and detached valid Brep, then existing final native preview/
approval/replace/undo/rollback/receipt postconditions. No new transaction executor, script or arbitrary
Rhino command. Stored scoped receipt includes parameter, old/new values and affected IDs; common
object-write receipt retains its limited evidence wording. Failed/cancelled host result is not reported
as successful update. Existing host rollback uncertainty still must be inspected; no new recovery log.
Source with dependencies is NOT allowed to update alone and silently invalidate related geometry.

### Acceptance and missing scope

| Area | Status | Actual boundary |
|---|---|---|
|Numeric candidate/impact/safe refusal|SOURCE CODE ONLY|Existing Smart index/catalogue; affected metadata closure only|
|Actual source context/form/native update integration|SOURCE CODE ONLY|Independent source only; native preview/approval remains|
|General dependency rules/dependent geometry regeneration|NOT IMPLEMENTED|No automatic gemstone-setting/prong/ring assembly recalculation|
|Full inspector/tree/AI explanations/history/recovery|NOT IMPLEMENTED|Existing browser/knowledge graph/receipts insufficient for complete phase|
|Incremental/background/large-assembly benchmarks|NOT IMPLEMENTED|Synchronous bounded index/generator work; may block UI|
|Actual build/C# tests/Rhino/undo acceptance|BLOCKED BY EXTERNAL DEPENDENCY|dotnet/Rhino missing; mandatory dependent assembly case not run|

New SmartParameterChangeImpact.cs, Workspace/SmartChangeImpactControls.cs, Domain.Tests/
SmartParameterChangeImpactTests.cs and tools/validate_phase64.py; existing Studio/Workshop links/docs
updated.9tests authored/unexecuted: independent clone, downstream/manual/upstream blocks, unknown/
unchanged/invalid parameters, cancellation, unrelated preservation at data level and cycle refusal.
869C# files parse0errors;57phase source guards/repository/static gate and whitespace pass. Reattempted
solution/plugin builds, Domain tests and Rhino launch: FileNotFoundError dotnet/Rhino. No actual geometry
update/undo/recovery or performance benchmark fabricated. Next qualified test: valid independent
catalogue instance edit/cancel/stale/manual baseline failure/invalid dimensions; verify same GUID and
unrelated object geometry/attributes, metadata receipts, undo/redo and save/reopen. Then implement
explicit supported assembly regeneration rules and mandatory source→dependent assembly host test.
Full Phase64 and earlier backlog incomplete. Phase65 not started.

## Phase65 initial measured-circle geometric constraint evaluation

SOURCE CODE ONLY. Re-inspected prior Phase01–64 inventory/status, Phase54 scalar dimensional rules,
parametric dependency/evaluation model, Phase64 conservative impact and existing native update guards.
No historical requirement closure or working general constraint solver inferred. New evaluator covers
actual geometric evidence unavailable to scalar parameter rules, without replacing the parameter
model, dependency index, geometry inspector or approved mutation executor.

### Supported typed catalogue / applicability

Only TWO distinct recognized circle CURVES, canonical mm centers/radii and explicit linear/angular
tolerances. MeasuredCircle carries actual ObjectId, center, radius and axis. Values finite/bounded,
positive radius/nonzero axis. CircleConstraint contains unique ID/type/target/tolerances; max64rules.
CircleConstraintResult contains status, linear residual mm, unoriented-axis angle radians and method.
No fake active constraint/priority/version/graph links for unsupported relations.

- Concentric: center distance <= linear tolerance AND unoriented axes angle <= angular tolerance.
  Opposite normals are equivalent axes; same center with perpendicular circle planes fails.
- EqualRadius: absolute radius difference <= linear tolerance, independent of center/alignment.
- CenterDistance: abs(measured center distance-target) <= linear tolerance; target >=0mm.

Zero target required for concentric/equal-radius; no silently ignored target. Host uses unchanged
actual document absolute/angular tolerances and currently requires mm document (explicit refusal,
not reinterpretation of other units). Circle recognition uses actual Curve.TryGetCircle(out circle,
ModelAbsoluteTolerance), never gemstone bounding box/metadata or an arbitrary curve guess. This
is recognition within tolerance, not exact algebraic shape proof. No Brep/surface tangency/offset,
prong/seat/clearance/axis/symmetry/orientation fixing support implied.

### Algorithm/conflict semantics and safety

Analytic center norm and radius difference; normalized axes and atan2(norm(cross),abs(dot)) give
stable unoriented angle without acos rounding near parallel. Same-pair center-distance target
intervals intersect; concentric supplies target0. Empty intersection marks involved distance rules
Conflicting even if one currently meets its own target. No iterative solver, Jacobian, convergence
loop, degree-of-freedom/rank/under-/overconstraint or global satisfiability claim. Equal-radius plus
concentric is not automatically contradictory. Bounded inputs/rule count, cancellation before and
per evaluation. Domain code independent of Rhino/UI; synthetic test descriptors aren't live geometry.

### Native UI / integration boundary

Studio and LEFT Workshop open read-only circle relationship evaluation form. Exactly2actual selected
curves; invalid/inapplicable geometry refuses. Shows actual IDs, type/status, residual, axis angle,
tolerances and evaluation revision. Document checked before/after evaluation. Edits discard displayed
rule result; after document changes previous result is explicitly labelled historical snapshot and
requires manual reevaluation. No permanent rule creation, geometry movement or generation, imported
scripts, provider request or automatic design-intent imposition. No viewport markers/canvas, constraint
discovery, persistence/edit/delete library, automatic maintenance or undo claims. Existing geometry
remains valid/unchanged because this path does not mutate it, not because a regeneration test passed.

### Status and actual evidence

| Area | Status | Actual boundary |
|---|---|---|
|65typed analytic evaluator/residual/conflict detection|SOURCE CODE ONLY|Three predicates on recognized circles only|
|Native selected-curve adapter/form|SOURCE CODE ONLY|Actual circle API/tolerances, read-only snapshot|
|General solver/jewellery constraints/dependency graph/AI/markers/maintenance|NOT IMPLEMENTED|Not substituted by scalar rules or read-only predicates|
|Actual build/C# tests/Rhino/accuracy benchmarks|BLOCKED BY EXTERNAL DEPENDENCY|dotnet/Rhino absent; no measured host results|

New Constraints/CircleConstraintEvaluation.cs, Workspace/CircleConstraintControls.cs,
Domain.Tests/CircleConstraintEvaluationTests.cs and tools/validate_phase65.py, plus Studio/Workshop
links.12tests authored/unexecuted: concentric/displaced/perpendicular/opposite-axis behavior, radius
residual, center distance, contradictory intervals, invalid axis/same ID/tolerance and cancellation.
872C# files parse0errors;58availablephase source guards/repository gate and whitespace pass. Reattempted
solution/plugin builds, Domain tests and Rhino launch: dotnet/Rhino FileNotFoundError. No runtime
accuracy measurements, geometry changes, performance numbers or undo evidence fabricated.

Next qualified tests: actual planar circles (parallel/antiparallel/perpendicular/displaced), near-
tolerance arcs versus circles, invalid units/axes/parameters, stale-document checks, compare Rhino
measurements and analytic residuals. Then implement explicit supported regeneration/approval and
required gemstone-setting/prong/ring/failed-proposal runtime suite. Full Phase65 and previous backlog
remain incomplete. No newly IMPLEMENTED AND RUNTIME VERIFIED work. Phase66 not started.

## Phase66 initial saved-native-archive revision comparison

SOURCE CODE ONLY. Re-inspected previous Phase01–65 inventory/status, existing ProjectSnapshotStore,
NativeCadFileExchange inspection/export/reparse path, Studio reference bookmark and graph/constraint
limits. Existing snapshot store supports immutable closed/quiesced project files, not live Rhino
snapshots; bookmark is not geometry snapshot. New comparison reads saved native archives and does
not replace those stores, manufacture revision history or perform live-document restoration.
Full historical requirement closure and earlier backlog remain incomplete.

### Version identity, correspondence and integrity

Studio and LEFT Workshop open explicit local file chooser for two saved3DM files. Read approval is
explicit, no recursive filesystem scan/provider upload. Files bounded32bytes–256MiB each; max1000
objects/file; equal unit systems required. Both File3dm instances disposed after comparison. Retained
FileShare.Read handles and before/after SHA256 checks detect changed captured file contents. Hashes
identify saved bytes, NOT stable project lineage or human version numbers; matching hashes don't
replace parse/object analysis. OS/symlink/adversarial-path atomicity not certified. No write/overwrite.

Correspondence is stable ObjectAttributes.ObjectId ONLY. Duplicates/empty IDs/incomplete match evidence
refuse. Changed GUID replacement reported added+removed, not silently matched using names/proximity.
VersionObjectComparison separates Added/Removed, ExactGeometryAndComparedMetadataEqual,
GeometryRepresentationChanged, ComparedMetadataChanged and combined change. These are evidence
classifications, not a claimed general shape-distance solver. Pure tests supply synthetic equality
facts and do NOT execute Rhino geometry comparisons.

### Geometry, metadata and dimensions

For common GUIDs, actual GeometryBase.GeometryEquals reads both native geometries. False means
representation difference; significance at document tolerance remains UNRESOLVED. No geometry change
is automatically labelled physically meaningful from this alone. Exact equality also does not prove
same metadata/appearance. Archive invalid geometry is not globally certified as valid by comparison.

Compared metadata explicitly limited to name, layer INDEX, material INDEX and selected JJ identity/
category/Smart.Configuration/recipe keys. Index equality does NOT establish equal layer/material table
contents, topology, display appearance, parameter meaning or physical material. Differing Smart JSON
is literal metadata change, not jewellery-aware parsed dimension/constraint diff. No full attribute,
block/group/layer/material/render/animation/validation/assembly comparison implied.

WorldAABB Min/Max corner maximum axis-coordinate delta computed for matched usable boxes, in archive
units. Only deltas exceeding max(previous absolute tolerance,current absolute tolerance) listed.
Different units refuse, no silent scaling. Invalid/unavailable boxes explicitly reported. No deltas
is not whole-geometry equivalence. Envelope/position changes are NOT ring diameter/wall/prong thickness,
volume/area/clearance. No percentages or invented engineering measurements. Results timestamped and
bound to saved hashes, not unsaved current-document state. Recompare after changing file choices.

### UI, safety and missing features

Read-only text result lists saved hashes, tolerances, actual object IDs/change categories, dimension
evidence and exact coverage limits. No live geometry insertion/selection/move, fake overlay, restoration
button or full snapshot/restore-point claim. No unrestricted command/executable scripts. Explicit
file reads may block UI; no async/incremental storage/cache/interruptible native read or benchmark.

| Area | Status | Boundary |
|---|---|---|
|66saved archive read/stable-ID/classification|SOURCE CODE ONLY|Native file APIs, actual geometry-equality calls; unexecuted|
|Limited metadata/AABB deltas/UI|SOURCE CODE ONLY|Named coverage and tolerance caveats, saved-file scope only|
|Full version capture/lineage/migration/restore/checkpoint|NOT IMPLEMENTED|Existing snapshot store not live complete recovery|
|Jewellery semantic/constraint/material/impact diff/AI/PDF/visual overlays|NOT IMPLEMENTED|No absent feature presented as complete|
|Actual C# build/tests/Rhino revision/restore/benchmark acceptance|BLOCKED BY EXTERNAL DEPENDENCY|dotnet/Rhino absent; required scenarios unexecuted|

New Revisions/VersionObjectComparison.cs, Workspace/NativeVersionComparison.cs,
Workspace/VersionComparisonControls.cs, Domain.Tests/VersionObjectComparisonTests.cs and source guard;
Studio/Workshop links and existing docs updated.8tests authored/unexecuted: added/removed IDs, equality,
representation/metadata distinction, exact evidence coverage, duplicate identity and cancellation.
876C# files parse0errors;59phase source guards/repository gate and whitespace passed. Reattempted
solution/plugin builds, Domain tests and Rhino launch: dotnet/Rhino FileNotFoundError. No actual saved
comparison/geometry/restore success, performance numbers or screenshots fabricated. Next qualified
host fixtures: saved two versions with same-ID ring/gemstone edits, unchanged geometry, material index
reorder caveat, replacement GUID, tolerance-scale edits, invalid archives, inconsistent units, ID
ambiguity, file-write contention; inspect actual equality/envelope results. Full mandatory restore
requires separately implemented checkpoint/preview/approved recovery pipeline and is NOT supported
here. Phase66 and previous backlog incomplete. Phase67 not started.

## Phase67 initial native undo review and observed-event history

SOURCE CODE ONLY. Re-inspected Phase01–66 inventory/status, DocumentRevisionTracker bounded feed,
common native Begin/EndUndoRecord/rollback path, scoped/object receipts, ProjectSnapshotStore and
read-only archive comparison. Existing receipts do not identify native undo records or certify
whole-transaction completion. Existing project snapshots are not automatic live recovery. No full
historical requirement closure or actual recovery verification established. Native Rhino stack
remains authoritative; no second undo manager, unrestricted scripts or custom geometry replay.

### Native undo/redo entry and preflight

NativeUndoReview typed request permits only UndoLast/RedoLast. Context contains document/revision,
NextUndoRecordSerialNumber, recording enabled/active and native undo/redo-active states. Validate
rejects changed document/revision/native serial, active/disabled recording or busy undo/redo. Native
panel additionally rejects InCommand(false)>0 before review AND at recapture after approval.
Exact official8.x RhinoDoc source confirms Undo()/Redo() bool, recording/active/next-serial APIs and
InCommand(bool); installed SDK/build/runtime not available, API source isn't execution evidence.

Registered OperationHistoryPanel asks explicit native sequential-action approval, displays document
and warns last action may be external/non-JJ, NOT the selected event. Fresh capture/preflight after
approval prevents stale request. Calls doc.Undo()/Redo() directly, reads bool outcome. False is not
success; true means Rhino API reports action, NOT independently validated geometry/parameter/constraint
postconditions. No new BeginUndoRecord, stack clearing or forced recording toggle. No arbitrary
selected-history reversal. Undo/redo stack availability remains UNKNOWN until response; buttons
permit reviewed attempts, not promise availability. Native rules decide the actual supported action.

### Actual observation feed, UI and retention

Plugin exposes existing revision tracker ReadChanges through WorkspaceChanges, scoped to actual
document and200event pages. Existing event subscriptions/lifecycle reused—no duplicate listener.
Panel retains200events/session for current document, displays sequence/time/kind/ID count, truncation
and remaining-page indicators. Active document switch clears rows/cursor/details; visible-only timer
reads next page. Source feed is bounded2048globalevents and max64IDs/event; lost/truncated evidence
reported, not reconstructed. Not persisted or represented as full operation chronology.

Select event shows actual recorded document/revision/IDs, explicitly labels observational nature.
Event is NOT successful operation, approval, parameter delta or reversible native-record evidence.
Navigation re-resolves historical IDs in current correct doc, refuses missing/protected targets;
partial native selection failure explicit. Selection events are observations too, no external activity
monitoring. Studio/Workshop links open this actual feed/native review panel. AI does not interpret
or perform recovery from these records; no provider request/upload.

### Missing recovery and dependency scope

No dependency-safe nonsequential undo, custom redo, operation↔native-record mapping, before/after
geometry references, auto/manual live checkpoint creation, checkpoint retention/compression, crash
journal, interruption detection, verified restoration or AI history-query interpreter. Existing graph/
impact/constraints/comparison are preserved, not claimed unified into history recovery. No automatic
checkpoint preceding native Undo is promised. Actual geometry must be inspected after action, and
native Save/Undo behavior tested on the qualified host. No per-event success/undo availability lights.

| Area | Status | Actual scope |
|---|---|---|
|67typed native action preflight/approval|SOURCE CODE ONLY|Native last-action calls; stale/busy/document guards|
|Observed session history/navigation|SOURCE CODE ONLY|Existing actual change feed,200retained rows, explicit truncation|
|Intelligent selective undo/recovery/checkpoints/unified operation model|NOT IMPLEMENTED|Receipts/events are not recovery snapshots or native stack mapping|
|Actual native undo/redo/geometry/recovery/performance tests|BLOCKED BY EXTERNAL DEPENDENCY|dotnet/Rhino absent; no success/benchmark evidence|

New History/NativeUndoReview.cs, Workspace/OperationHistoryPanel.cs, Domain.Tests/NativeUndoReviewTests.cs,
tools/validate_phase67.py; plugin feed accessor/panel registration, Studio/Workshop links and existing
docs updated.8tests authored/unexecuted: stable review-only context, wrong doc/revision/serial,
active/disabled recording, active undo and undefined action.879C# files parse0errors;60availablephase
source guards/repository gate and whitespace pass. Solution/plugin builds, Domain tests and Rhino
launch attempted: dotnet/Rhino FileNotFoundError. No actual operation undo/redo/recovery/logs/screenshots
fabricated. Next qualified host checks: native create/edit→review undo→geometry validation→redo,
active command/recording refusal, switched doc/stale serial after approval, empty stack bool=false,
external action warning, change-feed paging/truncation, deleted/protected navigation, controlled
existing batch rollback. Full interrupted recovery needs separately implemented verified checkpoints.
Phase67 and prior backlog incomplete. No newly IMPLEMENTED AND RUNTIME VERIFIED work. Phase68 not started.

## Phase68 initial authorized CAD review service core

SOURCE CODE ONLY. Re-inspected prior Phase01–67 inventory/status, IUserIdentityService/UserIdentity,
current application project boundary, existing proposal/approval guards, history/receipt/snapshot and
native update limitations. No existing collaboration session service found in inspected source.
New Application/Collaboration/CadReviewService.cs is an independent data-review core, NOT another
CAD executor or live network. Previous backlog/full requirement-level audit remain open.

### Trust, authentication and authorization boundary

Every service method resolves current verified identity through EXISTING IUserIdentityService; no
caller-supplied author/owner ID accepted. ICadReviewDocumentAuthority MUST be supplied by trusted
server implementation, authorizing current subject/document and reading authoritative revision/
object scope/owner-edit rights. Adapter data validated/bounded and object scope copied. No adapter,
server hosting/DI endpoint, transport or real authentication handshake wired in this increment.
A client-constructed authority is NOT a server security boundary; do not advertise deployed RBAC.
No Supabase migrations/RLS/credentials/network/provider operations performed. Enabling an app is
not authorization to deploy arbitrary shared geometry schema or use privileged credentials.

Current service instance serializes session mutations under one lock; fresh auth/authority lookup
before each request, fresh membership/version/role inside lock. Owner management/proposal decisions
recheck current document owner/editor privilege; revoked owner cannot keep writing by session identity.
Owner can read if document authority still allows reading. Geometry execution would require another
fresh authoritative check AT mutation, and this service intentionally cannot perform it.

### Implemented contracts and policies

Session: generated GUID, explicit document key, identity-derived owner, CAS version, ended flag,
participant-role map, notes/proposals and duplicate-command set. Roles Designer/Reviewer/Viewer,
with owner tracked separately. Create requires document owner/edit right. Session management owner-
only; owner cannot self-remove/downgrade via member API. Membership cannot grant document read access:
each invited subject must independently pass document authority on every request. No invitations,
join/leave/presence/connected-state/reconnect claims. Ended/revoked session access denied.

Notes: GUID, target actual authoritative object GUID, identity-derived author, UTC, bounded2000char
technical text and status. Viewer cannot annotate. Owner or current non-viewer author may change
status; supported open/reopened→resolved/rejected/archived and resolved/rejected→reopened/archived;
archived terminal. Comments are records, never Rhino annotation geometry. Deleted references preserved
as historical data, not silently remapped. No point/curve/surface attachment coordinates yet.

Numeric proposal: GUID/target/author/baseline revision/exact parameter/claimed previous/proposed finite
numbers/status. Designer or owner only. Target/revision checked at submit; overlapping pending or
approved-for-review proposals for SAME OBJECT refused, even different parameters (conservative).
Owner approval repeats target/revision checks; stale proposal requires reject/fresh submission.
Revoking/downgrading designer rejects their outstanding pending/approved-for-review proposals.
Approval = ApprovedForLocalReview ONLY. No actual parameter schema/value/baseline geometry validation,
dependency/constraint impact, native preview, executable token or Rhino mutation authority. Claimed
previous value is untrusted proposal text/data, not an actual measurement. Rejection safe even stale.
Existing native typed proposal/baseline/approval paths MUST be used by a future sync adapter.

All writes require expected session version and unique command ID; stale request/duplicate replay
refused rather than overwrite. Refused requests do not commit new version. Cancellation before
mutations; async identity/authority calls avoid holding monitor during awaits. No network retries,
ack protocol, durable idempotency or distributed lock claim. Snapshots return copied arrays/immutable
records, no mutable store dictionaries leaked.

### Bounds, missing capabilities and actual evidence

Single-process in-memory limits:32sessions,64participants/session,256notes,128proposals,4096commands.
No silent eviction; budget exhaustion refuses. Ended sessions retained (no cleanup/retention yet),
server restart loses ALL state. No audit event history, secure persistence/encryption, message ordering,
real-time delivery, geometry synchronization, UI, AI summaries, shared view/selection or multi-user
Rhino runtime. No simulation panel displayed as real collaboration.

| Area | Status | Actual boundary |
|---|---|---|
|68identity/authority-gated review core|SOURCE CODE ONLY|Dependency-injected auth/ACL boundary; not deployed server RBAC|
|Roles/revocation/notes/numeric review proposals/CAS conflicts|SOURCE CODE ONLY|In-memory bounded data, approved-for-local-review only|
|Real transport/server ACL adapter/UI/AI/geometry synchronization|NOT IMPLEMENTED|No connected participants or automatic native changes claimed|
|Actual builds/tests/multi-user Rhino/security/performance|BLOCKED BY EXTERNAL DEPENDENCY|dotnet/Rhino absent; no authorized real server/multi-host execution|

13auth/document-fixture tests authored/unexecuted; explicitly synthetic in-process services, NOT
real auth/server/network/Rhino evidence. Cover unauthenticated/doc denial, object notes, viewers,
revocation, CAS conflicts, duplicate commands, overlapping proposals, stale approvals, review-only
approval, end-session and revoked owner privilege.881C# files parse0errors;61phase source guards/
repository gate and whitespace pass. Reattempted solution/plugin builds, Application tests and Rhino
launch: dotnet/Rhino FileNotFoundError. No throughput, latency, security certification, concurrent
network results or geometry-sync success invented. Next implement/test trusted server ACL adapter,
durable CAS/event store, transport auth/revocation/duplicate acknowledgements, then explicit local
native preview/approval integration and mandatory actual second-user Rhino scenario. Phase68 and
previous backlog incomplete. No newly IMPLEMENTED AND RUNTIME VERIFIED work. Phase69 not started.

### AI Workshop: registered Rhino command reference
The Workshop now has a read-only registry browser and separate opt-in to send command names with its typed-tool/specification requests. Each capture uses `Rhino.Commands.Command.GetCommandNames(true, false)` on the UI thread: English registered names, including unloaded registrations, excluding Rhino Test/Alpha/System commands. It is not an exhaustive list of commands from uninstalled/unregistered plug-ins. Names may reveal installed plug-ins, so sharing is off by default and explicitly labelled. No geometry is added by this reference. Names are validated, deduplicated and sorted; empty/invalid/oversized captures fail rather than invent or silently truncate entries. The bounded provider brief budget is now 128,000 characters to accommodate the optional reference (reference budget 100,000); provider token limits still apply, without automatic retries.

The local typed native catalogue is included separately and is not conflated with the provider tool enum. Registry presence conveys neither options, license availability nor AI execution permission. Existing closed JSON schemas, approval, target/revision checks and typed executors remain authoritative; no raw Rhino macro execution was introduced. Only the Workshop's main specification and typed-tool request paths attach this reference, not every other AI subsystem. Source syntax/static checks are not Rhino runtime verification; browsing, provider interpretation and installed plug-in behaviour require Windows/Rhino testing.
