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
