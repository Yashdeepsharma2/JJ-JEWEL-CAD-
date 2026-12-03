# Phase 16 — Measurement, Dimensioning, Annotation and Technical Drawing

**Status: in progress. Tasks 01–04 and 06 have domain source; 05 and 07 are partial; 08 is partial; 09 is partial; 10 is not
complete. Nothing in this phase has been compiled, tested with `dotnet test`, rendered in WPF, or executed inside Rhino 8.**

This report states what exists, what was measured, and what remains. It does not claim the phase is finished.

---

## 1. The one requirement everything else serves

The phase brief states it directly: *"Never fabricate dimensions or present approximate measurements as exact."* Every
decision below is downstream of that.

| Failure | How this engine prevents it |
|---|---|
| A number with no provenance | `Measurement` cannot be constructed without a `Method` and a `MeasurementSource`; the domain refuses an empty one |
| An approximation printed as exact | Every measurement carries a `MeasurementCertainty`; a mesh volume is `Tessellated`, an extent is `BoundingEstimate`, and the drawing prints the label |
| A measurement invented when geometry does not support it | The operation returns a failure with a reason. There is no path from an unsupported request to a number |
| A stale dimension that looks current | `DimensionAssociation` marks `Stale` and `Orphaned`; the drawing reports both and the renderer must distinguish them |
| An oval measured as a round stone | Only `GemstoneShape.Round` has a single diameter; every other shape needs length and width, and the missing one is absent rather than zero |
| A width quoted without where it was taken | `ShankWidth` refuses a measurement with no position label |

The central design decision: **measurement, dimension, and drawing are three separate types that cannot compute each other.**
`Dimension` cannot measure; `TechnicalDrawing` cannot project. Everything descends from a `Measurement` that the host produced,
so the UI can never derive a figure the engine did not take.

---

## 2. What exists, by task

| Task | State | What is actually there |
|---|---|---|
| 01 Measurement architecture | **Source, uncompiled** | `Measurement` (kind, dimension, value, unit, method, source, certainty), `MeasurementUnits` with derived area/volume factors, `MeasurementPrecision` with per-dimension decimals, `MeasurementResult` as a typed result rather than an exception, `MeasurementSource` provenance |
| 02 Jewellery measurements | **Source, uncompiled** | Ring inner/outer diameter with a circularity guard, shank width with a position, setting clearance that refuses interference, stone spacing between surfaces, gemstone size by shape, curve/arc/radius/diameter/angle/area/volume/extents in the Rhino adapter |
| 03 Dimensioning engine | **Source, uncompiled** | Eight dimension kinds, `DimensionStyle` immutable with `With(...)`, `DimensionPlacement` in sheet coordinates, association with `Bound`/`Stale`/`Orphaned`/`Manual`, `Remeasure` that distinguishes a real change from a rounding artefact |
| 04 Annotation engine | **Source, uncompiled** | Notes, leaders, multi-leaders, gemstone/component/material/manufacturing labels, section and detail callouts, text styles and alignment, conservative width estimate for collision checks |
| 05 Automatic drawing views | **Partial** | `DrawingView` with seven orthographic/isometric directions plus section and detail, scale with a documented direction, placement, freshness tracking, overlap detection. **No host projection yet**: generating hidden-line geometry from a Brep is not implemented |
| 06 Sections and details | **Domain source, uncompiled** | `SectionPlane.CutMesh` with edge deduplication, closed-outline detection, a plane that misses the body failing rather than returning empty, and `TraceOutline` reporting the island count |
| 07 Sheets and title blocks | **Source, uncompiled** | ISO A4–A1 plus US Letter/Tabloid, orientation, margins, `TitleBlock` with every field the brief names, revision and date formatting |
| 08 Drawing validation and export | **Validation source; export not started** | `TechnicalDrawing.Validate()` reports eleven fault kinds including overlapping views, views outside margins, stale and orphaned dimensions, text collisions, unreadable text, unresolved detail callouts. **No PDF or DXF export** |
| 09 WPF and Rhino integration | **Partial** | `RhinoMeasurementCommandService` with per-kind guards and refusals, `measurement.operation.execute` at protocol minor 12, `MeasurementWorkspaceViewModel` that cannot compute a figure. **No XAML view, no AI view recommendations, no locate-in-Rhino command** |
| 10 Completeness sweep | **Not complete** | See §4 |

---

## 3. What was actually measured

No .NET toolchain, WPF, or Rhino 8 exists in this environment. Everything below is a Python port of the C# logic or a static
check over the source. **No C# was compiled and no C# test was executed.**

### API verification: better than authored, short of verified

`docs/development/Phase-16-RhinoMeasurementApiVerification.md` records every Rhino geometry API this phase calls. Signatures
were read from McNeel's published OpenNURBS C# binding source (`mcneel/rhino3dm`, branch 9.x), which is reachable from this
environment where NuGet is not. That raises the rows from **authored** to **signature-checked**.

It does not raise them to verified. Specifically:

- `Brep.IsValid` is **inconclusive**. `opennurbs_brep.cs` declares `IsValidTopology`, `IsValidGeometry` and
  `IsValidTolerancesAndFlags` but not a plain `IsValid`, and the rhino3dm binding's `GeometryBase` does not declare it either.
  That absence is **not** evidence that RhinoCommon lacks it, because rhino3dm is a reduced subset. Phase 16 therefore adds no
  new reliance on it and guards new paths with `IsSolid`, which was verified.
- `BrepEdge.EdgeIndex` was used in the first draft and **removed** when it could not be found in the inspected source. The
  radius identifies the edge for the purpose; an unverified property is not worth a compile risk for a description string.

### Mirrored behaviour — `tools/mirror_phase16.py`, 151 checks, 0 failures

| Group | Checks | What it measures |
|---|---:|---|
| Units | 21 | Exact inch/centimetre/metre/micrometre factors, area and volume factors derived from the linear one, round trips, angle and count conversions refused |
| Geometry | 31 | 3-4-5 distance, the atan2-vs-acos small-angle claim measured rather than asserted, unit-cube volume, annular shell volume against its closed form, 2D and 3D polygon areas, planarity and collinearity refusals |
| Jewellery | 18 | Ring size against ISO 8653, oval refusal, interference refusal, surface-to-surface stone spacing, shape-determined gemstone dimensions |
| Dimensions | 18 | The association state machine, the printed-precision staleness rule, radius/diameter prefixes, scale direction and non-integer scales |
| Annotations | 10 | Label composition, "size not measured" rather than 0.00, section indicators, width-estimate boundary |
| Drawing | 21 | Sheet orientation, printable area, margin violations, overlap including the touching-not-overlapping case, freshness, text collision boundary |
| Sections | 17 | Cube and ring cuts, plane-misses-body, grazing plane, oblique cut, edge deduplication |
| Discipline | 7 | Each approximation labelled, each derived value recording its derivation |

### A defect found by writing the mirror, not after it

`GeometryMeasurements.PolygonArea` used `MeasurementVector3.Between`, which normalises. The shoelace formula needs edge
vectors, so every area was divided by the square of its edge lengths: a 2 mm square reported 1 mm², and a 96-gon disc of radius
10 reported 1.54 instead of 310.

The mirror's first run showed area = expected/4 on a square with 2 mm edges. Fixed with an explicit `DisplacementTo` that says
in its doc comment why it must not be normalised; reintroducing the normalisation fails five named checks.

### A fixture defect found before it could hide a code defect

The annular shell fixture had its cap triangles wound inward while the walls were wound outward, so the volume came out at
exactly one third. A consistently wrong winding is invisible in the triangle count and only shows in the number. Fixed, and the
winding is commented at the line. A unit cube is now a second, smaller known-answer volume, with a check that all twelve of its
triangles face outward.

### Static validation — `validate_phase16.py`

Roughly 70 checks over eleven domain files, the wire contract and the Rhino adapter. The load-bearing one:

**The payload union is derived, not trusted.** Phase 12's defect was `payloadCount` stopping at `Surface`, so every component
and text request was rejected before its handler ran. Here the payload set is read from the property declarations and compared
against the constructor parameters and the count, and every operation guard must reject a stray `Measurement` payload — fifteen
of them, counted rather than eyeballed.

### Mutation testing

| Mutation | Caught by |
|---|---|
| Revert the cap winding in the shell fixture | Three named mirror checks, volume 116.16 against 348.47 |
| Reintroduce normalisation in the shoelace | Five named mirror checks, areas a quarter of the truth |
| Remove the channel aggregation (Phase 15) | Two named validator checks |

---

## 4. What is not done

| Gap | Consequence | Why it is not done |
|---|---|---|
| No host projection for drawing views | `DrawingView` describes a view; nothing generates its hidden-line geometry from a Brep | Rhino's `HiddenLineDrawing` API is **not** in the inspected OpenNURBS source, and guessing at it is what this phase forbids. The projection seam exists; the implementation needs the real SDK |
| No PDF or DXF export | A drawing can be validated but not issued as a file | PDF export needs a verified API or a rendering path; DXF writing needs a verified writer. Neither is available to inspect |
| No XAML view for the workspace | The view model exists and compiles in principle; nothing renders it | The repository has no XAML for the validation workspace either; adding one for measurement alone would be inconsistent |
| No AI view recommendations | Task 9's AI items are not implemented | Depends on the drawing view generator that does not exist yet |
| No locate-in-Rhino command | A measurement cannot be selected back into the viewport | The object id is carried on every measurement; the command needs the Rhino host to implement selection, which is authored elsewhere in the repo and would be a small addition |
| Section views are domain-only | A section is a plane cut through a triangle mesh; no Rhino Brep is meshed and cut | The mesh path exists; the host adapter that meshes a Brep into it is not written |
| Nothing is compiled or executed | Every C# claim in this report is a source claim | No .NET SDK, MSBuild or Rhino 8 in this environment |

---

## 5. Phase exit decision

**Phase 16 is not complete and is not signed off.**

What is genuinely done: the measurement model, units, precision, geometry arithmetic, jewellery-specific measurements with
their guards, the dimensioning engine with association, the annotation engine, sheet formats and title blocks, drawing
validation, section cutting, the wire contract complete in all three places, the Rhino adapter, and the workspace view model.
That is a defensible measurement and dimensioning engine that has never been run.

What blocks sign-off, in order:

1. **No compile, no test run.** Three quarters of this repository's verification story is static. A single `dotnet build` on a
   Windows host with Rhino 8 installed would settle the `Brep.IsValid` question and a dozen unverified signatures at once.
2. **No drawing view generation.** Task 5's core deliverable — a projected view of a 3D body — does not exist. The system can
   describe and validate a drawing; it cannot make one.
3. **No export.** Task 8's final deliverable does not exist.

Items 2 and 3 depend on Rhino drawing APIs that could not be inspected from this environment. That is a genuine external
boundary, recorded here with what it blocks rather than presented as done.
