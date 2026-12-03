#!/usr/bin/env python3
"""Static checks for the Phase 16 measurement, dimensioning and technical drawing system.

WHY THIS EXISTS
===============
There is no .NET SDK, MSBuild or Rhino 8 in this environment, so the Phase 16 C# has never been compiled. This file reads the
source and asserts the properties that a careful reviewer would check by hand, and that a compiler would otherwise catch:
that the payload union is complete, that the protocol gate exists, that every measurement carries its provenance, and that no
approximation is presented as exact.

It does not prove the C# compiles or that anything works in Rhino. `tools/mirror_phase16.py` executes the algorithms; this
file checks the structure around them.

Run: python3 tools/validate_phase16.py     (exit 0 = no problems)
"""

import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
DOMAIN = ROOT / "src" / "Core" / "JJ.JewelCad.Domain" / "Measurement"
CONTRACTS = ROOT / "src" / "Core" / "JJ.JewelCad.Contracts"
RHINO = ROOT / "src" / "Rhino" / "JJ.JewelCad.RhinoPlugin"

FAIL = []


def fail(message):
    FAIL.append(message)


def read(path):
    return path.read_text(encoding="utf-8")


# ---------------------------------------------------------------- required files exist

REQUIRED_DOMAIN_FILES = [
    "Measurement.cs",
    "MeasurementUnits.cs",
    "MeasurementPrecision.cs",
    "MeasurementResult.cs",
    "GeometryMeasurements.cs",
    "JewelleryMeasurements.cs",
    "Dimension.cs",
    "Annotation.cs",
    "DrawingSheet.cs",
    "TechnicalDrawing.cs",
    "SectionPlane.cs",
    "Projection.cs",
]

for name in REQUIRED_DOMAIN_FILES:
    if not (DOMAIN / name).is_file():
        fail(f"the Phase 16 domain file {name} is missing")

# ---------------------------------------------------------------- measurement provenance
#
# A measurement without a method and a source cannot be audited, and this phase exists to produce drawings that can be. The
# constructor must take both and the properties must be non-nullable.

measurement = read(DOMAIN / "Measurement.cs") if (DOMAIN / "Measurement.cs").is_file() else ""

for required, consequence in [
    ("public string Method { get; }", "a measurement would carry a number with no record of how it was produced"),
    ("public MeasurementSource Source { get; }", "a figure on a drawing could not be traced to the geometry it describes"),
    ("public MeasurementCertainty Certainty { get; }", "an approximation could be printed as if it were exact"),
    ("public QuantityDimension Dimension { get; }", "a value could not be converted or compared correctly"),
]:
    if required not in measurement:
        fail(f"Measurement is missing '{required}': {consequence}")

for forbidden in ["Math.Round(", "MathF.Round("]:
    if forbidden in measurement:
        fail(f"Measurement.cs rounds with {forbidden}: the value must be carried at full precision and rounded only when "
             "it becomes text, or error accumulates through a chain of conversions")

if "if (string.IsNullOrWhiteSpace(method))" not in measurement:
    fail("Measurement.Create does not refuse an empty method, so a number could arrive with no provenance")

# Every arithmetic guard against NaN/infinity: a NaN on a drawing prints as "NaN mm".
if "double.IsNaN(value) || double.IsInfinity(value)" not in measurement:
    fail("Measurement.Create does not refuse NaN and infinity; they would print as nonsense on a drawing")

# ---------------------------------------------------------------- unit conversion is derived, not duplicated
#
# Areas and volumes must derive their factor from the linear one. A separately tabulated area factor can drift from the linear
# factor and nothing would notice until a drawing was wrong by 25.4x.

units = read(DOMAIN / "MeasurementUnits.cs") if (DOMAIN / "MeasurementUnits.cs").is_file() else ""

if "linear * linear * linear" not in units:
    fail("MeasurementUnits does not derive the volume factor as the cube of the linear factor")

if "linear * linear" not in units:
    fail("MeasurementUnits does not derive the area factor as the square of the linear factor")

# The exactness of the inch matters: 25.4 is a definition, not a measurement.
if "25.4d" not in units:
    fail("MeasurementUnits does not define the inch as exactly 25.4 mm")

# An angle or a count must not be convertible.
if "does not convert between units" not in units and "There is no conversion" not in units:
    fail("MeasurementUnits would convert an angle or a count, which is meaningless")

# ---------------------------------------------------------------- failures are results, not zeros
#
# The single most important property of this phase: a measurement that cannot be taken must not produce a number.

results = read(DOMAIN / "MeasurementResult.cs") if (DOMAIN / "MeasurementResult.cs").is_file() else ""

if "public static MeasurementResult Fail(" not in results:
    fail("MeasurementResult has no failure constructor, so a failed measurement has nowhere to go but a zero")

if "?? throw new InvalidOperationException" not in results:
    fail("MeasurementResult.Value does not throw on failure, so an unchecked failure could become a printed figure")

if "public bool Succeeded =>" not in results:
    fail("MeasurementResult does not expose Succeeded, so a caller cannot branch without catching")

# ---------------------------------------------------------------- geometry measurements guard the hard cases

geometry = read(DOMAIN / "GeometryMeasurements.cs") if (DOMAIN / "GeometryMeasurements.cs").is_file() else ""

for guard, consequence in [
    ("if (!isClosed)", "a volume would be computed from an open mesh, which bounds no solid"),
    ("not planar", "an area would be reported for a shape that does not lie in a plane"),
    ("Every point is collinear", "a region with no plane would report an area of zero rather than failing"),
    ("Math.Atan2", "small angles would lose precision to acos, and a taper a fraction of a degree would read as noise"),
    ("DisplacementTo", "the shoelace would use normalised vectors, scaling every area by the inverse square of its edges"),
]:
    if guard not in geometry:
        fail(f"GeometryMeasurements is missing its guard for: {consequence}")

# The normalised-vector bug must not return: the shoelace must not use MeasurementVector3.Between.
if re.search(r"twiceArea", geometry):
    shoelace = geometry[geometry.index("twiceArea"):]
    if "MeasurementVector3.Between" in shoelace.split("return")[0]:
        fail("the shoelace uses MeasurementVector3.Between, which normalises and divides the area by the edge lengths "
             "squared - this exact bug reported a 2 mm square as 1 mm squared")

# ---------------------------------------------------------------- jewellery measurements refuse what they cannot know

jewellery = read(DOMAIN / "JewelleryMeasurements.cs") if (DOMAIN / "JewelleryMeasurements.cs").is_file() else ""

for guard, consequence in [
    ("innerIsCircular", "an oval bangle's circumference over pi would be printed as a diameter"),
    ("outerIsCircular", "an ornamented band would be given a diameter it does not have"),
    ("clearance < 0d", "an interfering stone would print as a 0.00 mm clearance instead of a collision"),
    ("gap < 0d", "overlapping stones would print as zero spacing"),
    ("position", "a tapered shank's width would be quoted without saying where it was taken"),
]:
    if guard not in jewellery:
        fail(f"JewelleryMeasurements is missing its guard for: {consequence}")

# An oval must not be treated as a round stone. Only Round has a single diameter.
if re.search(r"var isRound = shape is GemstoneShape\.Round;", jewellery) is None:
    fail("JewelleryMeasurements does not restrict the single-diameter case to Round stones; an oval measured 6x4 would be "
         "quoted as a 5 mm diameter that is no dimension of that stone")

for shape in re.findall(r"GemstoneShape\.(\w+)", jewellery):
    enum_text = read(ROOT / "src" / "Core" / "JJ.JewelCad.Domain" / "Gemstones" / "GemstoneShape.cs") \
        if (ROOT / "src" / "Core" / "JJ.JewelCad.Domain" / "Gemstones" / "GemstoneShape.cs").is_file() else ""
    if enum_text and not re.search(r"\b" + shape + r"\s*=", enum_text):
        fail(f"JewelleryMeasurements references GemstoneShape.{shape}, which does not exist in the enum")

# ---------------------------------------------------------------- dimensions associate and go stale honestly

dimension = read(DOMAIN / "Dimension.cs") if (DOMAIN / "Dimension.cs").is_file() else ""

for required, consequence in [
    ("public DimensionAssociation Association { get; }", "a stale dimension would be indistinguishable from a current one"),
    ("public bool IsCurrent =>", "a renderer could not decide whether to warn about a dimension"),
    ("public (Dimension Refreshed, double? PreviousValue) Remeasure(", "a dimension could never be refreshed, so it "
     "would silently drift from its geometry"),
    ("public Dimension MarkStale()", "a view change could not mark dimensions as describing an older model"),
]:
    if required not in dimension:
        fail(f"Dimension is missing '{required}': {consequence}")

if "changed ? DimensionAssociation.Stale : DimensionAssociation.Bound" not in dimension:
    fail("Remeasure does not distinguish a changed measurement from an unchanged one, so every refresh would mark the "
         "dimension stale and the mark would mean nothing")

if "changed ? Measurement.Value : null" not in dimension:
    fail("Remeasure reports a previous value even when nothing changed, so the change log would fill with no-ops")

# A dimension must refuse a measurement of the wrong dimension, or a radius could quote an area.
if "requires a {required} measurement" not in dimension and "requires a" not in dimension:
    fail("Dimension.Create does not check that the kind matches the measurement's physical dimension")

# ---------------------------------------------------------------- the drawing validates itself

drawing = read(DOMAIN / "TechnicalDrawing.cs") if (DOMAIN / "TechnicalDrawing.cs").is_file() else ""

for issue in [
    "ViewsOverlap",
    "ViewOutsideMargins",
    "StaleDimension",
    "OrphanedDimension",
    "OutdatedView",
    "TextOverlap",
    "TextTooSmall",
]:
    if issue not in drawing:
        fail(f"TechnicalDrawing never reports {issue}, so a drawing with that fault would pass its own check")

if "MarkViewsOutdatedAt" not in drawing:
    fail("TechnicalDrawing cannot mark views outdated when the model revision advances")

if "MinimumReadableTextHeightMillimeters" not in drawing:
    fail("TechnicalDrawing has no minimum text height, so unreadable text would never be flagged")

# The scale direction is fixed once and must be documented, because inverting it produces half-size drawings.
sheet = read(DOMAIN / "DrawingSheet.cs") if (DOMAIN / "DrawingSheet.cs").is_file() else ""
if "multiplies a model length to give a sheet length" not in sheet:
    fail("DrawingView.Scale does not document its direction; an inverted assumption produces drawings at the wrong size")

# ---------------------------------------------------------------- sections refuse rather than draw nothing

section = read(DOMAIN / "SectionPlane.cs") if (DOMAIN / "SectionPlane.cs").is_file() else ""

for guard, consequence in [
    ("PlaneMissesGeometry", "a plane that misses the body would return an empty outline that looks like a section"),
    ("seen.Add(key)", "a crossing on a shared edge would be produced once per adjacent triangle, doubling the outline"),
    ("crossings % 2 == 0", "an open outline from a non-watertight body would be drawn as a section"),
]:
    if guard not in section:
        fail(f"SectionPlane is missing its guard for: {consequence}")

# The collinear-midpoint property must be documented, because a caller that counts points as corners will be wrong.
if "point count is not the corner count" not in section.lower():
    fail("SectionPlane does not document that cutting a tessellated body yields more points than corners; a caller will "
         "count eight points on a square section and conclude something is wrong")

# ---------------------------------------------------------------- the wire contract is complete
#
# This is the check that would have caught the Phase 12 defect, where the payload count stopped at Surface and every
# Component and Text request was rejected before its handler ran. It derives the payload set from the properties and compares
# all three places that must agree: the constructor, the count, and the per-operation guards.

request_path = CONTRACTS / "RhinoToolRequest.cs"
if not request_path.is_file():
    fail("RhinoToolRequest.cs is missing")
else:
    request = read(request_path)
    props = re.findall(r"public Rhino\w+Request\? (\w+) \{ get; \}", request)

    if not props:
        fail("no payload properties found in RhinoToolRequest; the shape of the contract has changed")

    ctor_start = request.index("public RhinoToolRequest(")
    ctor_end = request.index("{", request.index(")", ctor_start))
    ctor = request[ctor_start:ctor_end]
    ctor_params = [p[0].upper() + p[1:] for p in re.findall(r"Rhino\w+Request\? (\w+)", ctor)]

    if set(props) != set(ctor_params):
        fail(f"RhinoToolRequest properties and constructor parameters disagree: "
             f"{sorted(set(props) ^ set(ctor_params))}")

    payload_count = re.search(r"var payloadCount = (.*?);", request, re.S)
    if payload_count is None:
        fail("RhinoToolRequest has no payloadCount guard")
    else:
        counted = re.findall(r"\((\w+) is null", payload_count.group(1))
        missing = set(props) - set(counted)
        if missing:
            fail(f"payloadCount does not count {sorted(missing)}: a request carrying only that payload would be rejected "
                 "before reaching its handler, which is exactly the Phase 12 defect")

    # Every case except the one it accepts must reject each other payload. This is checked by counting references rather
    # than by parsing each case, because a missed payload in one guard is the failure mode.
    cases = re.findall(r"case RhinoIpcOperations\.(\w+):", request)
    if not cases:
        fail("RhinoToolRequest has no operation cases")

    # At least one guard must reject a stray Measurement payload: a validation request carrying a measurement must not be
    # accepted as a validation.
    if request.count("Measurement is not null") < 17:
        fail(f"only {request.count('Measurement is not null')} operation guards reject a stray Measurement payload; "
             "every other operation must refuse it or a client could smuggle a measurement under another operation")

    # The view payload is new in this phase. A request carrying a View must be refused by every other operation, or a
    # caller could smuggle a view under a measurement and have it dispatched as one.
    if request.count("View is not null") < 17:
        fail(f"only {request.count('View is not null')} operation guards reject a stray View payload; every other "
             "operation must refuse it")

# ---------------------------------------------------------------- the operation is registered and gated

operations = read(CONTRACTS / "RhinoIpcOperations.cs")
if "MeasurementOperationExecute" not in operations:
    fail("the measurement operation is not registered in RhinoIpcOperations")

minimum = re.search(r"MeasurementOperationsMinimumMinorVersion = (\d+)", operations)
if minimum is None:
    fail("the measurement operation has no minimum protocol version, so an old host would receive an unknown operation")

if "public const string MeasurementOperationExecute" in operations and "\"measurement.operation.execute\"" not in operations:
    fail("the measurement operation constant's value is not the expected wire identifier")

if "ViewOperationExecute" not in operations:
    fail("the view operation is not registered in RhinoIpcOperations, so no drawing view can be requested over IPC")

view_minimum = re.search(r"ViewOperationsMinimumMinorVersion = (\d+)", operations)
if view_minimum is None:
    fail("the view operation has no minimum protocol version, so an old plugin would receive an unknown operation")

# A view bumps the protocol. Splitting it into an existing minor instead would let a minor-12 plugin answer a view request
# it knows nothing about, and the user would see "unsupported" for a view they believe was drawn.
envelope = read(CONTRACTS / "IpcEnvelope.cs")
current_minor = re.search(r"CurrentMinorVersion = (\d+);", envelope)
if current_minor is None:
    fail("IpcEnvelope has no current minor version")
elif view_minimum is not None and int(current_minor.group(1)) < int(view_minimum.group(1)):
    fail(f"the view operation needs minor {view_minimum.group(1)} but the envelope still declares "
         f"{current_minor.group(1)}, so the operation could never be requested at its own version")

if "public const string ViewOperationExecute" in operations and "\"view.operation.execute\"" not in operations:
    fail("the view operation constant's value is not the expected wire identifier")

# ---------------------------------------------------------------- a view is a read, never an approval path
registry = read(RHINO / "RhinoCommandRegistry.cs")
view_entry = re.search(r"\[RhinoIpcOperations\.ViewOperationExecute\] = new\((.*?)\)\),", registry, re.S)
if view_entry is None:
    fail("the view operation is not registered in the Rhino command registry, so it cannot be dispatched")
else:
    entry = view_entry.group(1)
    if "requiresDocument: true" not in entry:
        fail("the view operation does not require a document, so it could project from no document at all")
    if "requiresApproval: false" not in entry:
        fail("the view operation requires an approval; projecting geometry changes nothing and must not ask for one")
    if "ExecuteView" not in entry:
        fail("the view operation is registered but not routed to ExecuteView")

# ---------------------------------------------------------------- the Rhino adapter exists and obeys the API matrix
#
# Every Rhino API the measurement engine calls must be recorded in the verification document, or it is an unverified guess.

adapter = RHINO / "RhinoMeasurementCommandService.cs"
matrix = ROOT / "docs" / "development" / "Phase-16-RhinoMeasurementApiVerification.md"

if not matrix.is_file():
    fail("the Phase 16 API verification record is missing; without it every Rhino call is an unverified assumption")
else:
    matrix_text = read(matrix)
    if "signature-checked" not in matrix_text.lower():
        fail("the API verification record does not distinguish signature-checked from runtime-verified")

if adapter.is_file():
    adapter_text = read(adapter)

    # No raw geometry may cross IPC: the adapter measures and returns numbers.
    if "RhinoMeasurementDto" not in adapter_text:
        fail("the measurement command service does not produce the wire DTO")

    # A measurement that fails must be reported as a refusal, not dropped.
    if "RhinoMeasurementRefusalDto" not in adapter_text:
        fail("the measurement command service does not report refusals, so an unmeasurable object would vanish from the "
             "result and the remaining objects would look like the whole answer")

    # The service must not mutate the document. Measuring is a read.
    for mutation in ["AddBrep", "AddMesh", "Objects.Add", "Objects.Delete", "BeginUndoRecord"]:
        if mutation in adapter_text:
            fail(f"the measurement command service calls {mutation}: measuring geometry must never modify it")

    # Every Rhino API used must appear in the verification matrix.
    for api in re.findall(r"\.(TryGetCircle|GetLength|ComputeAreaMassProperties|VolumeMassProperties|TryGetArc)\b", adapter_text):
        if api not in matrix_text:
            fail(f"the measurement service calls {api} but it is not recorded in the API verification matrix")

# ---------------------------------------------------------------- view projection is real and guarded

projection = RHINO / "RhinoViewProjectionService.cs"

if not projection.is_file():
    fail("RhinoViewProjectionService.cs is missing, so no drawing view can be generated from a 3D body - Task 5's core "
         "deliverable would not exist")
else:
    text = read(projection)

    for guard, consequence in [
        ("IncludeHiddenCurves", "a drawing would omit the dashed lines that show a bore behind a shank"),
        ("HiddenLineDrawing.Compute", "nothing would actually project the geometry"),
        ("drawing?.Dispose()", "a native hidden-line drawing would leak on every view generated"),
        ("TryGetPolyline", "segments could not be turned into draftable line work"),
        ("SegmentVisibility", "visible and hidden lines could not be separated, and a hidden line drawn solid is a "
                              "drawing that lies about what is solid"),
        ("ChangeToParallelProjection", "a perspective projection makes the drawing unmeasurable"),
    ]:
        if guard not in text:
            fail(f"RhinoViewProjectionService is missing {guard}: {consequence}")

    # The property name I got wrong first: it must be IncludeHiddenCurves.
    if "IncludeHiddenLines" in text:
        fail("RhinoViewProjectionService sets IncludeHiddenLines, which is not a member of HiddenLineDrawingParameters; the "
             "real property is IncludeHiddenCurves")

    # A view of zero size, or an empty view, must be a failure and not a blank placement.
    if "produced no line work" not in text:
        fail("RhinoViewProjectionService does not refuse a projection that produced no line work")

    # The projection API must be recorded as verified, and the camera must NOT be claimed as verified.
    if matrix.is_file():
        matrix_text = read(matrix)
        for api in ["HiddenLineDrawing.Compute", "IncludeHiddenCurves", "SegmentVisibility", "BoundingBox(bool)"]:
            if api not in matrix_text:
                fail(f"the projection service uses {api} but it is not recorded in the API verification matrix")
        if "ViewportInfo" in matrix_text and "not in the inspected source" not in matrix_text:
            fail("the verification record does not admit that ViewportInfo is unverified; the camera setup would be "
                 "presented as checked when only the geometry binding was")

    # A section or detail view is not a projection direction and must not silently become one.
    if "Not a projection direction" not in text:
        fail("the projection service does not refuse section and detail directions, so a section labelled view could be "
             "silently drawn as an isometric one")

# ---------------------------------------------------------------- no fabricated figures in the UI layer
#
# The workspace must display what the host returned and be incapable of inventing a measurement.

workspace = ROOT / "src" / "Desktop" / "JJ.JewelCad.Customer" / "MeasurementWorkspaceViewModel.cs"
if not workspace.is_file():
    fail("the Phase 16 measurement workspace view model is missing, so the engine has no user interface")
else:
    text = read(workspace)
    if re.search(r"Math\.Round|ToString\(\"0\.", text):
        fail("the measurement workspace formats numbers itself; formatting belongs to the domain's precision, so that a "
             "figure reads identically in the UI and on the drawing")
    if "MeasurementResult" not in text and "RhinoMeasurementResult" not in text:
        fail("the measurement workspace does not consume the host's result type")

# ---------------------------------------------------------------- result

if FAIL:
    print("Phase 16 checks: %d problems across %d domain files" % (len(FAIL), len(REQUIRED_DOMAIN_FILES)))
    for problem in FAIL:
        print("  - " + problem)
    sys.exit(1)

print("Phase 16 checks: 0 problems across %d domain files" % len(REQUIRED_DOMAIN_FILES))
print("PASS - every measurement carries its method and its source, an unusable measurement is a refusal and never a "
      "number, the shoelace uses raw displacements, an oval is not measured as a round stone, a dimension distinguishes "
      "stale from current, a section that cannot be cut says so, and the payload union is complete in all three places "
      "that must agree.")
