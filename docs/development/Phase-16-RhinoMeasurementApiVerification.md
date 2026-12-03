# Phase 16 — RhinoCommon measurement API verification

**Recorded:** 2026-12-03
**Scope:** every Rhino geometry API the Phase 16 measurement and dimensioning engine calls.
**Status:** signatures **inspected against published OpenNURBS source**, not compiled or executed.

## What "verified" means here, and what it does not

There is no .NET SDK, MSBuild, Rhino 8 installation, or `RhinoCommon.dll` in this environment, and `api.nuget.org` is not
reachable. Nothing in Phase 16 has been compiled or run, and no measurement has been executed against a live document.

What *was* possible: McNeel publish the C# OpenNURBS binding source at `github.com/mcneel/rhino3dm` (branch `9.x`), and that
source is the same managed surface `RhinoCommon` exposes for geometry. Every signature below was read from that source. This
raises the rows from **authored** to **signature-checked** — the method exists with that name, arity and return type — but it
does **not** establish runtime behaviour on the installed Rhino 8 build, tolerance interaction, or performance.

The distinction matters for measurement specifically: a wrong *signature* is a compile error and costs nothing, but a wrong
*assumption* about what a number means produces a drawing that is confidently wrong. Each row below therefore separates what
the signature says from what still needs a live check.

| API | Verified signature | Phase 16 use | Still needs a live host |
|---|---|---|---|
| `Curve.GetLength()` | `public double GetLength()`, plus `GetLength(double fractionalTolerance)` and `GetLength(Interval subdomain)` | Curve and arc length | That the value matches a construction of known length (a 100 mm line, a 40 mm arc) within document tolerance |
| `Curve.IsClosed` | `public bool IsClosed` | Circle detection before radius measurement | That a seam-split circle still reports true |
| `Curve.TryGetCircle(out Circle circle)` | `public bool TryGetCircle(out Circle circle)` and `TryGetCircle(out Circle, double tolerance)` | Radius and diameter measurement | That a circle drawn in Rhino, and a circle exported from the ring band engine, both succeed at document tolerance, and that a near-circle (a 96-gon NURBS) reports **false** rather than rounding to a radius |
| `Curve.TryGetArc(out Arc arc)` | `public bool TryGetArc(out Arc arc)` and overloads with `Plane` / `double tolerance` | Arc length and radius | That an arc reports its true radius at a coarse tolerance where it should still pass, and fails where it should not |
| `Arc.Radius`, `Arc.AngleDegrees`, `Arc.Length` | `public double Radius`, `public double AngleDegrees`, `public double Length` | Radius, angular and length measurement | Values on a 45° arc of radius 10 |
| `Vector3d.VectorAngle(Vector3d a, Vector3d b)` | `public static double VectorAngle(Vector3d a, Vector3d b)` | Angle between two directions | Behaviour for parallel, antiparallel and zero-length vectors — the last must be refused, not reported as 0° |
| `Point3d.DistanceTo(Point3d other)` | `public double DistanceTo(Point3d other)` | Point-to-point distance | Exactness on axis-aligned points; that document tolerance does not round the result |
| `AreaMassProperties.Compute(Curve closedPlanarCurve)` | `public static AreaMassProperties Compute(Curve)` plus `Compute(Brep)`, `Compute(Mesh)` | Surface area of a closed planar region and of a Brep | That a 10 mm-radius disc reports 314.159, and that a non-planar curve is refused rather than projected |
| `VolumeMassProperties.Compute(Brep brep)` | `public static VolumeMassProperties Compute(Brep)` and `Compute(Mesh)` | Solid volume | That a boolean union of two solids reports the sum, and that an open Brep is refused |
| `Brep.IsSolid` | `public bool IsSolid` | Guard before volume | Already used by Phase 15; confirm on a shell with one face removed |
| `Brep.IsValid` | **Inconclusive.** `opennurbs_brep.cs` declares `IsValidTopology(out string)`, `IsValidGeometry(out string)` and `IsValidTolerancesAndFlags(out string)`, but not a plain `IsValid`. `GeometryBase` in the rhino3dm binding does not declare `IsValid` either — so its absence is **not** evidence that RhinoCommon lacks it, because rhino3dm is a deliberately reduced subset of RhinoCommon. RhinoCommon's `GeometryBase` is widely documented as exposing `IsValid` | Guard before measuring the Brep | Must be settled at the first compile. Phase 16 adds no new reliance on it: new guards use `IsSolid` (declared on `Brep`, verified above). Existing Phase 15 calls are left untouched |
| `Brep.GetBoundingBox(bool)` | Not re-examined this session; Phase 15 uses the object bounding box through `RhinoObject` | Overall object dimensions | Live check with a rotated body: a bounding box in world axes is the overall size, an oriented box is not |


## Additional APIs used by the host adapter

These were verified during the adapter's implementation and added to the list the static validator checks against.

| API | Verified signature | Use | Still needs a live host |
|---|---|---|---|
| `AreaMassProperties : IDisposable` | `public class AreaMassProperties : IDisposable` in `opennurbs_massprop.cs` | The adapter disposes every `AreaMassProperties` it obtains, so a per-object measure does not leak native memory in a long Rhino session | Confirm disposal is safe on a `Compute` that returned an object, and on repeat calls |
| `AreaMassProperties.Compute(Mesh)` | `public static AreaMassProperties Compute(Mesh mesh)` | Mesh area | That the value equals the sum of the triangle areas |
| `Mesh.IsClosed` | `public bool IsClosed` in `opennurbs_mesh.cs` | Guard before a mesh volume | That a mesh exported from a Brep reports closed when the Brep is solid |
| `Brep.Edges`, `BrepEdge.DuplicateCurve()` | Not re-examined this session; `Brep.Edges` is already used by `RhinoSurfaceCommandService` | Ring inner and outer diameter from the circular edges of a body | Compile, and confirm that a ring band built by Phase 05 has exactly two circular edges |
| `Curve.TryGetCircle(out Circle, double)` | `public bool TryGetCircle(out Circle circle, double tolerance)` | Radius and diameter | As above: a 96-sided NURBS profile must **fail** this call, or the ring diameter will be reported for a shape that has none |

### Deliberate omissions, and why

Two things the adapter does **not** do, recorded so a later reader does not add them thinking they were forgotten:

1. **`EdgeIndex` is not used.** It appeared in the first draft to describe which edge a diameter came from, but it is not in the
   inspected OpenNURBS source and nothing in this repository uses it. The edge's radius identifies it uniquely for the purpose,
   and an unverified property is not worth a compile risk for a description string.
2. **No unit conversion is written locally.** The adapter calls `LengthUnitConverter`, which Phases 05–15 already use to read
   `ModelUnitSystem`. A second interpretation of document units here would let the measurement system disagree with the
   validation system about the size of the same document, and neither would be obviously wrong.


## Drawing projection — verified, which changes the phase's scope

My first pass recorded drawing view generation as blocked because Rhino's hidden-line API "could not be inspected". That was
wrong: `opennurbs_hiddenlinedrawing.cs` is in the published source, 2,373 lines of it, and every symbol below was read from
there. Task 5's core deliverable is therefore implementable, and `RhinoViewProjectionService` implements it.

| API | Verified signature | Use |
|---|---|---|
| `HiddenLineDrawingParameters.AbsoluteTolerance` | `public double AbsoluteTolerance` | Model tolerance for the projection, taken from the document |
| `HiddenLineDrawingParameters.Flatten` | `public bool Flatten` | False: the projection is measured in model space, not flattened to a plane |
| `HiddenLineDrawingParameters.IncludeTangentEdges` / `IncludeTangentSeams` | `public bool` | False: a tangent edge is not a drawn edge on a turned ring, and including them fills the sheet with lines |
| `HiddenLineDrawingParameters.IncludeHiddenCurves` | `public bool` | **True.** The property is `IncludeHiddenCurves`, not `IncludeHiddenLines` — I used the latter first and it does not exist |
| `HiddenLineDrawingParameters.SetViewport(ViewportInfo)` | `public void SetViewport(ViewportInfo viewport)` | The projection direction |
| `HiddenLineDrawingParameters.AddGeometry(GeometryBase, object tag)` | `public bool AddGeometry(GeometryBase geometry, object tag)` | Adds a body, tagging it with its object id so a segment traces back |
| `HiddenLineDrawing.Compute(HiddenLineDrawingParameters, bool)` | `public static HiddenLineDrawing Compute(HiddenLineDrawingParameters parameters, bool multipleThreads)` | Runs the projection |
| `HiddenLineDrawing : IDisposable` | `public sealed class HiddenLineDrawing : IDisposable` with `public void Dispose()` | Disposed in a `finally`; it wraps native memory |
| `HiddenLineDrawing.Segments` | `public IEnumerable<HiddenLineDrawingSegment> Segments` | The line work. **Not** an enumerator over object curves — that was my invention and does not match the source |
| `HiddenLineDrawingSegment.CurveGeometry` | `public Curve CurveGeometry` | The segment's geometry, converted to a polyline |
| `HiddenLineDrawingSegment.SegmentVisibility` | `public Visibility SegmentVisibility` with `enum Visibility { Unset, Visible, Hidden, Duplicate, Projecting, Clipped }` | Decides visible against hidden. `Duplicate`, `Projecting` and `Clipped` are **not** visible and are treated as hidden |
| `HiddenLineDrawing.BoundingBox(bool)` | `public BoundingBox BoundingBox(bool includeHidden)` | The projected extents, which size the view. The 3D bounding box would size a front view to the body's depth |
| `ViewportInfo.CameraUp`, `ChangeToParallelProjection(bool)`, `SetCameraLocations(Point3d, Point3d)` | Not re-examined in the hidden-line file; `ViewportInfo` is a RhinoCommon type outside the OpenNURBS geometry binding | Camera setup |

### What is still unverified in the projection

`ViewportInfo` is not in the inspected source — it is a RhinoCommon viewport type, not an OpenNURBS geometry type. The
camera setup (`CameraUp`, `ChangeToParallelProjection`, `SetCameraLocations`) is authored from the documented RhinoCommon
viewport API and carries no signature check. This is recorded as such rather than folded in with the verified rows: the
projection maths is checked, the camera is not.

A parallel projection is used deliberately. A perspective one gives a front view in which a nearer edge is longer than a
farther edge of the same true length, which makes the drawing unmeasurable — the opposite of what a technical drawing is for.

## The `IsValid` question, recorded rather than assumed

`Brep.IsValid` did not appear as a property declaration inside `opennurbs_brep.cs`. In OpenNURBS `IsValid` belongs to the base
`GeometryBase`, and the repository already calls it on Breps in Phases 05–15. Two possibilities:

1. It resolves through `GeometryBase` and everything compiles unchanged.
2. The RhinoCommon `Brep` shadows or hides it differently and the call is wrong.

I cannot distinguish these without the assembly, so Phase 16 **does not add new reliance on `Brep.IsValid`**: every new
measurement path guards with `IsSolid` (which is declared on `Brep` and was verified above) and treats validity through the
three explicit `IsValid*` methods where a diagnostic is wanted. The existing Phase 15 uses are left alone — changing working
code on a suspicion would be worse than the suspicion.

## Rules this file imposes on Phase 16 code

1. No measurement API may be called that is not listed above or newly verified and recorded here.
2. A measurement whose geometry does not support it returns an **error**, never a zero and never a different measurement.
   A circle that fails `TryGetCircle` has no radius; reporting the length of its bounding box as a "diameter" is the exact
   fabrication the phase forbids.
3. Every measurement records which API produced it, so a figure on a drawing can be traced to the calculation.
4. The static validator asserts that only verified APIs appear in the measurement sources, and that each has a row here.
