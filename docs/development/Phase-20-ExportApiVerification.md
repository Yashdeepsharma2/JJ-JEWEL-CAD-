# Phase 20 — Export, Interoperability and Manufacturing API Verification

**Purpose.** Tasks 2, 3 and 6 require format support to be verified before it is claimed. This document records what the published
Rhino source actually declares, what it does not, and — the part that matters — which claim in the Phase 20 source depends on each
answer.

**Method.** Same as Phases 17–19: McNeel publishes `rhino3dm` source; `api.github.com` is reachable with
`Accept: application/vnd.github.raw`; `raw.githubusercontent.com` and `api.nuget.org` are not. RhinoCommon-only members are checked
against the published Python API reference in the same repository, which is generated from the RhinoCommon surface.

**Bottom line.** The export path is **better than Phase 19's capture path**, and in a way that changes the design: `RhinoDoc.Export`,
`RhinoDoc.ExportSelected` and `RhinoDoc.SaveAs` are all verified public members that drive *every format Rhino installs*, with dialog
boxes and all user input suppressed by `FileWriteOptions`. That means Phase 20 does not have to drive export through command scripts,
which was the risk `RhinoApp.RunScript` carried.

---

## 1. Native document write — verified

Source: `src/dotnet/rhino/rhinosdkdoc.cs`.

| Member | Verified signature | `since` | Phase 20 use |
|---|---|---|---|
| `RhinoDoc.SaveAs` | `public bool SaveAs(string file3dmPath)` | — | Native 3DM save |
| `RhinoDoc.SaveAs` | `public bool SaveAs(string file3dmPath, int version, bool saveSmall, bool saveTextures, bool saveGeometryOnly, bool savePluginData, bool useCompression)` | — | 3DM with version and compression control |
| **`RhinoDoc.Export`** | **`public bool Export(string filePath)`** | **7.0** | **Every non-native format** |
| **`RhinoDoc.Export`** | **`public bool Export(string filePath, ArchivableDictionary options)`** | **7.0** | **Format options** |
| **`RhinoDoc.ExportSelected`** | **`public bool ExportSelected(string filePath)`** | **7.0** | **Selected-object export** |
| **`RhinoDoc.ExportSelected`** | **`public bool ExportSelected(string filePath, ArchivableDictionary options)`** | **7.0** | **Selected export with options** |
| `RhinoDoc.ExportWithOrigin` | `public bool ExportWithOrigin(string filePath, Point3d Origin)` | — | Origin at a chosen point, for print placement |
| `RhinoDoc.ReadFile` | `public static bool ReadFile(string path, FileReadOptions options)` | — | Re-import for round-trip verification |

**The decisive doc comment, verbatim:**

> `/// Export the entire document to a file. All file formats that Rhino can export to are supported by this function.`

and, for `ExportSelected`:

> `/// Export selected geometry to a file. All file formats that Rhino can export to are supported by this function.`

**Why this matters for honesty.** The set of supported formats is not something this code can enumerate — it is whatever the running
Rhino has installed. So Phase 20 does **not** hardcode "we support STEP". It asks the document to export and reads the returned `bool`,
and the format matrix records what was actually achieved on the machine that ran it. A format that is not installed returns `false`
and is reported as unavailable *with that evidence*, not asserted to work.

**Implementation detail that matters.** The published body of `Export` constructs:

```csharp
new FileWriteOptions
{
    UpdateDocumentPath = false,     // exporting must not retarget the user's document
    SuppressAllInput = true,        // no command-line prompts
    SuppressDialogBoxes = true,     // no modal dialogs
    WriteSelectedObjectsOnly = false,
}
```

`UpdateDocumentPath = false` is the one that protects the source design: a plain `SaveAs` would repoint the document at the export
path, and a subsequent Ctrl+S would overwrite an STL with a 3dm. `Export` does not do that.

---

## 2. Format options — verified but not enumerable

Source: `src/dotnet/rhino/rhinosdkfileoptions.cs`.

`FileWriteOptions` declares: `UpdateDocumentPath`, `WriteSelectedObjectsOnly`, `IncludeRenderMeshes`, `IncludePreviewImage`,
`IncludeBitmapTable`, `IncludeHistory`, `WriteAsTemplate`, `SuppressDialogBoxes`, `SuppressAllInput`,
`AllowUserInterfaceWithHeadlessDocument`, `WriteGeometryOnly`, `WriteUserData`, `CreateBackupFiles`, `CreateOtherBackupFiles`,
`UseCompression`, `FileVersion`, `Xform`, `DestinationFileName`, `BackupFileFolder`, `RhinoDoc`, `OptionsDictionary`,
`Rhino3dmVersion`, `FileTypeIndex`, `FileTypeId`, `FileTypeIs3dm`, `FileTypeIsComplete3dm`.

`FileReadOptions` adds `ImportMode`, `OpenMode`, `NewMode`, `InsertMode`, `ImportReferenceMode`, `BatchMode`, `UseScaleGeometry`,
`ScaleGeometry`.

**What is not available:** there is no public, enumerable catalogue of file-type indices. `FileTypeIndex` and `FileTypeId` are
properties on an options object, but nothing public lists which index maps to which format. So Phase 20 selects a format by **file
extension**, which `Export` resolves internally, and does not pretend to know an index.

**Consequence for format-specific options.** STL chord height, angle tolerance and binary/ASCII are Rhino *exporter* options reached
through `OptionsDictionary`, whose keys are not published in this binding. Phase 20 therefore:

- Drives mesh **density** through `MeshingParameters`, which *is* fully published and settable, before export;
- Records the export as "Rhino's own exporter defaults for this format", and says so in the UI;
- Does **not** claim to set chord height on the file when it has not been able to verify the key that would do it.

That is the honest split: the geometry density is ours and verified; the file-level options belong to an exporter whose key names are
not inspectable here.

---

## 3. Mesh generation and validation — verified

Sources: `src/dotnet/opennurbs/opennurbs_mesh.cs`, and the generated Python API reference
(`docs/python/api/_sources/reference/rhino3dm/`) for member lists.

| Member | Verified signature | Phase 20 use |
|---|---|---|
| `Mesh.CreateFromBrep` | `public static Mesh[] CreateFromBrep(Brep brep, MeshingParameters meshingParameters)` | Solid → mesh for STL |
| `Mesh.CreateFromSurface` | `public static Mesh CreateFromSurface(Surface surface, MeshingParameters meshingParameters)` | Open surface → mesh |
| `Mesh.IsClosed` | `public bool IsClosed { get; }` | Watertightness, first test |
| `Mesh.IsManifold` | `public bool IsManifold()` and `public bool IsManifold(bool topologicalTest, out bool isOriented, out bool hasBoundary)` | Non-manifold detection, orientation |
| `Mesh.GetNakedEdges` | `public Polyline[] GetNakedEdges()` | **Naked/open-edge count and location, directly** |
| `Mesh.HasNakedEdges` | `public bool HasNakedEdges(int faceIndex)` | Per-face highlighting |
| `Mesh.Volume` | `public double Volume()` | Solid volume, signed |
| `Mesh.IsValid` | `public bool IsValid()` / `public uint IsValid(int index, TextLog textLog)` | Degenerate geometry |
| `Mesh.TopologyEdges` | `public Collections.MeshTopologyEdgeList TopologyEdges { get; }` | Edge adjacency for non-manifold counting |
| `MeshTopologyEdgeList.Count` | property, `int` | Edge total |
| `MeshTopologyEdgeList.GetConnectedFaces` | `IEnumerable<int> GetConnectedFaces(int topologyEdgeIndex)` | A face-count of 3+ is non-manifold |
| `MeshTopologyEdgeList.EdgeLine` | `Line EdgeLine(int topologyEdgeIndex)` | Locating a bad edge |
| `Mesh.Faces` / `Mesh.Vertices` / `Mesh.Normals` | `MeshFaceList` / `MeshVertexList` / `MeshVertexNormalList` | Face and vertex inspection |
| `Mesh.Weld` | family of overloads | Repair *suggestion* only, never silent |
| `Mesh.UnweldEdge` / `Mesh.UnweldVertices` | — | Repair suggestion |
| `Mesh.HealNakedEdges` | `public bool HealNakedEdges(double distance)` | Repair suggestion |

**`GetNakedEdges()` is better than deriving from topology**, and the earlier plan to compute naked edges from
`GetConnectedFaces().Count() == 1` is kept only as the non-manifold test. Using the purpose-built member where one exists is the whole
lesson of the previous phases.

**`CreateFromBrep` overload note.** The single-argument overload is `[Obsolete]` since 6.0. Phase 20 calls the
`MeshingParameters` overload only.

**`MeshingParameters` — verified, settable members:** `Tolerance`, `MinimumTolerance`, `RelativeTolerance`, `MinimumEdgeLength`,
`RefineAngle`, `GridAmplification`, `GridAspectRatio`, `ClosedObjectPostProcess`, `ComputeCurvature`, `SimplePlanes`, `JaggedSeams`,
`DoublePrecision`, `TextureRange`.

**What is NOT in `MeshingParameters`:** there is no `Density`, `ChordHeight`, `MaximumEdgeLength` or `AngleToleranceDegrees` member.
The draft/standard/high presets are therefore built from **tolerance, minimum edge length and refine angle**, which are the members
that exist, and the UI labels them by what they do rather than by a Rhino UI name they do not have.

---

## 4. Driving commands — verified, and deliberately not used for export

`RhinoApp.RunScript` has four verified overloads, including `RunScript(uint documentSerialNumber, string script, bool echo)` and
`RunScript(string script, bool echo)`. `RhinoApp.ExecuteCommand(RhinoDoc document, string commandName)` returns `Commands.Result`.

**Phase 20 uses `Export`/`ExportSelected` instead, for export.** A command script is a string executed inside Rhino's command
interpreter: it has to be escaped, it fails silently on a typo, it can be diverted by a dialog or an unexpected prompt, and its
success is a `bool` from the script runner rather than from the exporter. `Export` returns the exporter's own answer.

`RunScript` remains the fallback for operations with no `RhinoDoc` member — and where it is used, the command string is built from a
typed enum, never from user text or AI output.

---

## 5. What cannot be verified here, and is therefore not claimed

| Item | Status | Consequence |
|---|---|---|
| Which formats the running Rhino can export | **Not enumerable.** `FileTypeIndex`/`FileTypeId` exist as options but no public catalogue lists them. | Format support is *tested at run time* by calling `Export` and reading the result. The matrix records what happened. |
| STL chord height / angle tolerance / ASCII-vs-binary as exporter options | Key names not published | Mesh density is set through `MeshingParameters` (ours, verified). File-level exporter options are Rhino's defaults and are described as such. |
| DWG support | Depends on the installed AutoCAD-format importer and its licence | Attempted, result recorded. Never asserted. |
| 3MF support | Not in this binding at all | Attempted via `Export`; if Rhino has no 3MF exporter it returns `false` and the report says so. |
| SAT support | Depends on the installed ACIS translator | As DWG. |
| Slicing / printer-ready jobs | **No slicer integration exists** | Phase 20 prepares a build layout and exports geometry. It does **not** claim a sliced job. Task 4 says this explicitly and the UI repeats it. |
| PDF drawing export | Needs a PDF writer | DXF is produced directly. PDF is only claimed through a verified path, which this phase records as not established. |
| Self-intersection testing | `Mesh` has no self-intersection member in this binding | Reported as **not evaluated**, never as a pass. Same rule Phase 13 used for unevaluated rules. |

---

## 6. What a machine with Rhino would check first

1. `doc.Export(path.stl)` on a real ring returns `true`, and the file opens in a separate STL viewer.
2. The same on `.step`, `.igs`, `.obj`, `.dxf`, `.3mf`, `.sat`, `.dwg` — recording which return `true`. This is the only honest way to
   produce the format matrix the brief asks for.
3. `doc.SaveAs` on a copy leaves the original document's path unchanged afterwards.
4. `Mesh.CreateFromBrep(brep, mp)` returns a closed mesh for a closed solid, and `GetNakedEdges()` is empty.
5. Reopening an exported STEP with `RhinoDoc.ReadFile` produces geometry whose bounding box matches the source within tolerance.

---

## 7. Members verified later, while writing the host services

Reading the C# source to write `RhinoExportService`, `RhinoMeshPreparationService` and `RhinoManufacturingValidationService` turned up
members this record had not yet listed, and **one correction to §5**. They are recorded here so the next phase inherits the verified list
rather than re-deriving it.

| Member | Signature | Verified in | Used for |
|---|---|---|---|
| `Mesh.GetBoundingBox` | `GetBoundingBox(bool accurate)` (on `GeometryBase`) | `GeometryBase.rst.txt` | Build-fit extent, duplicate detection |
| `File3dmObjectTable.GetBoundingBox` | `GetBoundingBox()` | `File3dmObjectTable.rst.txt` | Reopening a written 3dm |
| `Mesh.ClosestPoint` | `ClosestPoint(Point3d, out Point3d, out Vector3d, double)` → `int` | `opennurbs_mesh.cs` | Wall-thickness sampled measurement |
| `Mesh.CreateBooleanIntersection` | `CreateBooleanIntersection(IEnumerable<Mesh>, IEnumerable<Mesh>)` → `Mesh[]` | `opennurbs_mesh.cs` | Component-overlap detection |
| `Mesh.CreateFromExtrusion` | `CreateFromExtrusion(Extrusion, MeshingParameters)` → `Mesh` | `opennurbs_mesh.cs` | Meshing extrusions |
| `Vector3d` operator set | `CrossProduct`, `Multiply(Vector3d, Vector3d)`, `operator -`(Point3d, Point3d), `Unitize()`, `Length` | `opennurbs_point.cs` | Face normals and centroids, computed by hand because `MeshFace` has only `A/B/C/D` |
| `RhinoDoc.Objects` selection | `Select(Guid)`, `UnselectAll()`, `GetSelectedObjects(bool, bool)`, `FindId(Guid)` | `rhinosdkdoc.cs` | Scoped exports, restored afterwards |
| `RhinoDoc` document facts | `Name`, `Path`, `ModelUnitSystem`, `ModelAbsoluteTolerance` | `rhinosdkdoc.cs` | Manifest and snapshot |
| `Transform.Rotation` / `BoundingBox.Transform` | `Rotation(Vector3d, double, Point3d)`; `Transform(Transform)` → `bool` | `Transform.rst.txt`, `BoundingBox.rst.txt` | Rotated extents rather than an axis swap |

### Correction to §5: chord height and maximum edge length **do exist**

§5 said "STL chord height / angle tolerance as exporter options — key names not published" and an earlier version of this record concluded from
the *Python* binding documentation that `MeshingParameters` had no chord-height and no maximum-edge-length member. **That conclusion was
wrong.** The C# source settles it:

| Member | What it actually is |
|---|---|
| `MeshingParameters.Tolerance` | *"the maximum allowed edge deviation… measured between the center of the mesh edge and the surface"* — **this is chord height** |
| `MeshingParameters.RefineAngleInDegrees` | angle tolerance, in degrees (a radians member exists alongside it) |
| `MeshingParameters.MaximumEdgeLength` | maximum edge length, directly |

So all three controls the brief asks for are settable, and `MeshPreparationSettings` sets all three by those names. The lesson is recorded
because it is the same lesson as the `GetNakedEdges` miss: **the Python binder is a partial surface, and absence from it is not absence from
RhinoCommon.** A member must be confirmed against `opennurbs_*.cs` or the `.rst.txt` reference before it is either used or declared missing.

### A member that genuinely is not there

`Intersection.MeshRay` is absent from `Intersection` in this runtime — the documented methods are `ArcArc`, `CircleCircle`, `LineBox`,
`LineCircle`, `LineCylinder`, `LineLine`, `LinePlane`, `LineSphere`, `PlaneCircle`, `PlanePlane`, `PlanePlanePlane`, `PlaneSphere`,
`SphereSphere`. `BoundingBox.Empty` and `BoundingBox.Union` are likewise absent from the inspected surface and are not used.

Wall thickness therefore uses `ClosestPoint` with a normal out-parameter, and the finding says plainly that it is a **sampled** estimate and
that a thin fin can be overstated because the nearest opposite face lies along it rather than through it.
