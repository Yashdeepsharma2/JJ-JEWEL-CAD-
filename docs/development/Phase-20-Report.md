# Phase 20 — Export architecture, format interoperability, manufacturing validation

**Branch:** `arena/8e830bad-jj-jewel-cad` · **Validator:** `tools/validate_phase20.py` (101 checks) · **API record:**
`docs/development/Phase-20-ExportApiVerification.md`

---

## 1. Why nothing here is `COMPLETED AND VERIFIED`

No C# in this repository has ever been compiled. There is no .NET SDK, no WPF runtime and no Rhino in the environment this phase was built
in. Every check is either a static read of the source or a Python port of the rules; none of them compiles the C#, loads the plugin, writes a
file, or reopens one.

That matters here more than in any earlier phase, because **the deliverable is a file another company will manufacture from**. A rendering
feature that writes nothing produces a picture a customer cannot use. An export feature that writes nothing, or writes a truncated STL and
reports success, produces a casting that goes to a supplier, gets made, and is wrong — and nobody finds out until the metal is poured.

So the phase is built so that it **cannot claim more than it has**:

* A format is `Untested` until an export returned success **and** a non-empty file was found on disk. There is no tick a build is born with.
* A zero-byte file is a failure carrying the reason, never a success with a caveat.
* A check that did not run is a `NotEvaluated` finding with a sentence, never an absence a reader fills in as a pass.
* A profile with no stated limit produces `NoLimitInProfile`, never a pass against nothing.
* Nothing reopens its own output to prove itself except 3DM, and that path says which format it verified and which it did not.

What that leaves unproven is stated in §6.

---

## 2. Task-by-task status

### Task 1 — Export architecture · `IMPLEMENTED BUT NOT FULLY VERIFIED`

The domain separates *what to export* from *how Rhino writes it*. Nothing in `Domain/Export/` references Rhino, so the rules are testable
without a host, and the plugin holds only the calls that need one.

| Component | File | What it does |
|---|---|---|
| Formats | `ExportFormats.cs` | Nine formats with family (`EditableModel`/`Mesh`/`Drawing`/`Package`), extensions, and support state starting `Unknown`. |
| Request | `ExportRequest.cs` | Rooted path, name/extension must agree with the format, scope must name objects if it claims to. `ForFormat` builds the path from the format so they cannot disagree. |
| Outcome | `ExportRequest.cs` | `Completed` **requires** an `ExportedFile`. `Cancelled` records that it may have written partially. |
| File record | `ExportRequest.cs` | `ExportedFile.Record` refuses zero bytes. |
| Matrix | `ExportFormatMatrix.cs` | Every format with its evidence; `EditableRows` / `MeshRows` separate as the brief requires. `ExplainHandoff` says what a recipient can do with the file. |
| Host | `RhinoExportService.cs` | `Export`/`ExportSelected` only — **never `SaveAs`** (see §3). Every write is followed by a `FileInfo` read. |

### Task 2 — Format interoperability · `IMPLEMENTED BUT NOT FULLY VERIFIED`

`ExportFormatMatrix` starts every row `Untested` and only moves to `Verified` when the host reports a real write. The desktop shows
"not yet tested" beside each format on a fresh session. That is the accurate state and the screen does not soften it.

### Task 3 — STL and mesh preparation · `IMPLEMENTED BUT NOT FULLY VERIFIED`

`MeshPreparation.cs` sets all three controls the brief names, using the members that were verified against the C# source:

| Brief requirement | Member used | Note |
|---|---|---|
| Chord height | `MeshingParameters.Tolerance` | McNeel's own doc comment defines it as the maximum edge deviation measured between the mesh edge centre and the surface. |
| Angle tolerance | `RefineAngleInDegrees` | The degrees member, not the radians one, so 57.3× cannot appear unnoticed. |
| Maximum edge length | `MaximumEdgeLength` | Set by the `High` preset and settable by a user. |

> **A correction this phase had to make.** An earlier pass read the *Python* binding documentation and concluded these members did not exist.
> That was wrong, and wrong in the direction that costs a user money: the UI would have told a jeweller their casting service's requirement
> could not be met. The API record now says so explicitly and warns that the Python binder is a partial surface.

Meshes are built with `Mesh.CreateFromBrep(brep, mp)` / `CreateFromExtrusion` / `CreateFromSurface`. A solid that meshes into several pieces
is joined, and the join is **reported** because it can change watertightness.

### Task 4 — 3D-print preparation · `IMPLEMENTED BUT NOT FULLY VERIFIED`

`BuildPlatform.cs` computes rotated extents from `|R|` and the half-extents rather than swapping X and Y, which is wrong at any angle that is
not a right angle. It carries `SlicingRefusal`, and the host's build-fit path returns no sliced job.

### Task 5 — Manufacturing validation · `IMPLEMENTED BUT NOT FULLY VERIFIED`

`ManufacturingValidation.cs` has five results, not two: `Passed`, `Failed`, `NotSupportedBySdk`, `NoLimitInProfile`, `NotEvaluated`. The last
three are the point. `GuaranteeRefusal` travels with every report, every manifest and every screen.

| Check | How it is answered |
|---|---|
| Minimum wall thickness | Sampled `ClosestPoint` measurement with a normal out-parameter. Says it is sampled and that a thin fin can read thick. |
| Mesh watertightness | From the mesh report's own naked-edge and manifold checks. |
| Solid integrity | From the mesh report's validity and empty-mesh findings. |
| Bounding dimensions | Compared axis by axis against the profile's build volume — a box, not a diagonal. |
| Component intersections | `Mesh.CreateBooleanIntersection`; a null result is the answer, not an error. |
| Stone-seat clearance | `NotSupportedBySdk`. This build does not model gemstones. |
| Prong geometry / strength | `NotSupportedBySdk`. Depends on alloy and wear. |
| Small unsupported details | `NotSupportedBySdk`. Depends on process and orientation, which are not modelled. |
| Fragile geometry | `NotSupportedBySdk`. Depends on how the piece is worn. |

### Task 6 — Production profiles · `IMPLEMENTED BUT NOT FULLY VERIFIED`

`ManufacturingProfile` makes provenance required. `ManufacturerDocumented` is refused without a `SourceNote`. Every limit is `double?`, so
"not stated" and "zero" cannot be confused. The shipped library contains an explicitly unspecified profile and a castable-resin **template**
with blanks — deliberately no numbers, because inventing a process specification is the failure mode this phase exists to prevent.

### Task 7 — DXF and 2D drawing export · `IMPLEMENTED BUT NOT FULLY VERIFIED`

DXF is in the catalogue as a `Drawing` format and exports through the same path. `ConfirmationWarnings` states that a drawing format taken
from the whole document carries the 3D geometry too, because that is what Rhino's exporter writes, and points a user at projecting curves for
a true flat drawing. The drawing workspace shown in Phase 13 already produces the curves; this phase exports them.

### Task 8 — Presets, batch and production packages · `IMPLEMENTED BUT NOT FULLY VERIFIED`

`ProductionPackage.cs` holds the contents, the manifest and the integrity problems. `PackageManifest` is hand-built from an explicit field
list rather than serialised from a document graph, so a future field cannot leak into a package by existing. `ForbiddenContent` names the
files a package must never carry. A package with no files is refused; a path that climbs out of the folder is refused.

### Task 9 — AI-assisted export · `IMPLEMENTED BUT NOT FULLY VERIFIED`

`ExportPlan.cs` holds a closed set of eight operations. There is no string that reaches a command interpreter, no script, no path: a step
names a **file**, and the folder comes from the user. The plan validates every format reference before it is shown, carries the
manufacturing refusal, and reports partial application rather than calling a half-run plan a success.

### Task 10 — Audit, build, test, sign-off · `NOT RUN`

There is no toolchain. `validate_phase20.py` runs 101 static checks and the repository gate runs it with the other twenty validators. That is
not a build, a test run, or a sign-off, and this report says so in §6.

---

## 3. The decision that changed the design

`RhinoDoc.Export` and `ExportSelected` are public since 7.0 and their doc comments state they drive **every format the running Rhino can export
to**. The published bodies construct `FileWriteOptions` with `UpdateDocumentPath = false`, `SuppressAllInput = true`, `SuppressDialogBoxes =
true`.

`RhinoDoc.SaveAs` — every overload — sets `UpdateDocumentPath = **true**`. It repoints the live document at the file it just wrote.

The consequence is not cosmetic. A user who exports `ring.stl` through `SaveAs` has their session now *pointed at* `ring.stl`. Their next
Ctrl+S writes the model into the STL, or writes the STL over the model, depending which came after — and either way the user has lost work
without being told.

So **3DM exports go through `Export` as well**, giving up the file-version and strip options `SaveAs` offers. A user who genuinely wants
"save a copy as Rhino 7" wants Save As from Rhino's own menu, which is a document operation and not an export. An export that cannot damage
the open document is worth more than an export that can pick a file version.

---

## 4. What was invented, caught, and removed

This is the dominant failure mode without a compiler, and the count is worth recording rather than hiding. Each was a member that looked
right and does not exist:

| Invented | Reality | Fix |
|---|---|---|
| `RhinoDoc.FileVersion` | Absent; only `ReadFileVersion()` returns the *file's* version, not the app's | Not needed once `SaveAs` was dropped |
| `Intersection.MeshRay` | Absent. The documented methods are arc/circle/line/plane/sphere pairs | `ClosestPoint` with a normal out-parameter |
| `BoundingBox.Empty` | Not on the surface | Min/max accumulation |
| `BoundingBox.Union` | Not on the surface | Min/max accumulation |
| `MeshFace.Center()` / `.NormalAt()` | `MeshFace` has only `A/B/C/D` | Computed from vertices and a cross product |
| `File3dmObjectTable.BoundingBox` | It is `GetBoundingBox()` | Method call |
| `ManufacturingProfile.MaximumDimensionMm` | It is `BuildVolumeXmm/Ymm/Zmm` | Axis-by-axis box comparison |
| `ManufacturingProfile.ProvenanceNote` | It is `ProvenanceDescription` | Renamed |
| `ExportRequest.Create(...)` | The constructor takes a `documentId`; a `ForFormat` factory was added | Factory added, call sites fixed |
| `MeshingParameters` chord height "missing" | **`Tolerance` is chord height**; `MaximumEdgeLength` exists | Type rewritten to use all three |

`validate_phase20.py` grew a check for exactly this class: every risky member the host calls must appear in the API record or in a domain
file, and four members known not to exist must not appear in code at all.

---

## 5. Files

| Area | Files |
|---|---|
| Domain | `Export/ExportFormats.cs`, `ExportRequest.cs`, `MeshValidation.cs`, `MeshPreparation.cs`, `ManufacturingProfile.cs`, `ManufacturingProfileLibrary.cs`, `ManufacturingValidation.cs`, `BuildPlatform.cs`, `ExportFormatMatrix.cs`, `ExportPlan.cs`, `ProductionPackage.cs` |
| Contracts | `RhinoExportContracts.cs`, plus `Export` slot in `RhinoToolRequest`/`RhinoToolResponse`, `ExportOperationExecute` in `RhinoIpcOperations` |
| Host | `RhinoExportService.cs`, `RhinoMeshPreparationService.cs`, `RhinoManufacturingValidationService.cs`, `RhinoIpcDispatcher.Export.cs` |
| Desktop | `ExportWorkspaceViewModel.cs`, `ExportWorkspaceView.xaml(.cs)`, `CustomerMainViewModel.Export.cs` |
| Tooling | `validate_phase20.py`; `check_ipc_dispatch.py` gained the export route |

---

## 6. What is not proven, stated plainly

1. **Nothing was compiled.** The C# may not build. `check_csharp_arity.py` and `check_csharp_duplicates.py` catch two classes of error and
   neither is a compiler.
2. **No file was written or reopened.** Every claim about `Export` returning true and leaving a file is a claim about what the code *will*
   do, resting on the published body of the member, not on an observed run.
3. **Which formats this Rhino can write is unknown.** It depends on installed exporters and there is no public catalogue. The first export to
   each format is the test, and the matrix records the result.
4. **Wall thickness is sampled.** It can miss a thin patch smaller than the sample spacing and can overstate a fin.
5. **Self-intersection is never tested.** No member was found. It is reported as not evaluated every time.
6. **No slicer exists.** A build layout is a layout. The refusal is on screen permanently.
7. **No printer, resin or alloy specification is asserted anywhere.** Every limit comes from a user or a provider, and a profile that
   claims otherwise must name its document.
