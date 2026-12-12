using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Measurement;
using Microsoft.Extensions.Logging;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Measures live Rhino geometry and reports the figures in wire form.
///
/// This is the only place a version of this application will ever take a measurement from a real model, so it is written to do
/// one thing: go to Rhino, ask it a question, and report the answer or the reason there is no answer. It does not modify the
/// document, it does not open an undo record, and it has no path that adds or deletes an object.
///
/// Every API called here was checked against McNeel's published OpenNURBS binding source and is recorded in
/// <c>docs/development/Phase-16-RhinoMeasurementApiVerification.md</c>. That is a signature check, not a runtime check: the
/// values have never been compared against a live Rhino 8 document, and the verification document says so.
/// </summary>
internal sealed class RhinoMeasurementCommandService
{
    private const string MeasurementMethod = "RhinoCommon measurement (rhino-measurement/1.0.1)";

    /// <summary>Beyond this many objects in one request the response would be unusable, so it is refused outright.</summary>
    private const int MaximumObjectsPerRequest = RhinoMeasurementRequest.MaximumTargets;

    private readonly ILogger<RhinoMeasurementCommandService> _logger;

    public RhinoMeasurementCommandService(ILogger<RhinoMeasurementCommandService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Executes a measurement request against a live document.
    ///
    /// Returns the result, or an error explaining why no result could be produced at all. A request that names a missing
    /// object is an error rather than a partial result, on the same reasoning as validation: a result covering only the
    /// objects that still exist would be read as covering everything the user selected.
    /// </summary>
    public (RhinoMeasurementResult? Result, string? Error) Execute(RhinoDoc document, RhinoMeasurementRequest request)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (request is null) throw new ArgumentNullException(nameof(request));

        var requestError = request.Validate();
        if (requestError is not null) return (null, requestError.Message);

        var documentUnits = document.ModelUnitSystem.ToString();
        if (!LengthUnitConverter.TryFromDocumentUnits(documentUnits, out _))
            return (null, "Document units are unknown or unsupported. Set an explicit supported model scale before measuring; no millimetre values were inferred.");
        if (double.IsNaN(document.ModelAbsoluteTolerance) || double.IsInfinity(document.ModelAbsoluteTolerance) ||
            document.ModelAbsoluteTolerance <= 0d)
            return (null, "Document tolerance must be finite and positive before measuring.");

        double toleranceMillimeters;
        try { toleranceMillimeters = ToMillimeters(document.ModelAbsoluteTolerance, document.ModelUnitSystem); }
        catch (DomainValidationException)
        {
            return (null, "Document tolerance cannot be represented in millimetres. Nothing was measured.");
        }

        if (request.TargetObjectIds.Count > MaximumObjectsPerRequest)
            return (null, $"At most {MaximumObjectsPerRequest} objects can be measured in one request.");

        // Every named object is resolved before anything is measured. Reporting on the subset that still exists would
        // produce a partial result that reads as a complete one.
        var objects = new List<RhinoObject>(request.TargetObjectIds.Count);
        foreach (var idText in request.TargetObjectIds)
        {
            if (!Guid.TryParse(idText, out var id))
                return (null, $"'{idText}' is not a Rhino object id.");

            var item = document.Objects.FindId(id);
            if (item is null)
                return (null,
                    $"Object {idText} was not found in this document. Nothing was measured, because a result covering only " +
                    "the objects that still exist would be read as a result covering all of them.");

            objects.Add(item);
        }

        var measurements = new List<RhinoMeasurementDto>();
        var refusals = new List<RhinoMeasurementRefusalDto>();
        var sequence = 0;

        try
        {
            switch (request.Operation)
            {
                case RhinoMeasurementOperationKind.MeasureDistance:
                    MeasureDistance(request, measurements, refusals, ref sequence);
                    break;

                case RhinoMeasurementOperationKind.MeasureAngle:
                    MeasureAngle(request, measurements, refusals, ref sequence);
                    break;

                case RhinoMeasurementOperationKind.MeasureSelection:
                    foreach (var item in objects)
                        MeasureEverything(item, measurements, refusals, ref sequence);
                    break;

                default:
                    foreach (var item in objects)
                        MeasureOne(request.Operation, item, request, measurements, refusals, ref sequence);
                    break;
            }

            // Rhino geometry APIs return model-unit values, not millimetres. Scale area
            // and volume by the square/cube, preserving certainty and provenance.
            for (var index = 0; index < measurements.Count; index++)
                measurements[index] = RhinoMeasurementUnitConversion.FromDocumentUnits(measurements[index], documentUnits);
        }
        catch (Exception exception)
        {
            // A failure while measuring is a failure to measure. It must not surface as a result with no measurements that a
            // caller could read as "nothing to report".
            _logger.LogError(new EventId(4301, "MeasurementFailed"), exception, "A measurement failed.");
            return (null, "The measurement could not complete, so nothing is known about this geometry. " + exception.Message);
        }

        if (measurements.Count == 0 && refusals.Count == 0)
            return (null,
                "The selection contained no geometry that could be measured. Nothing was measured rather than reporting a " +
                "clean result, because an empty result would read as a measurement of zero.");

        var units = UnitName(document.ModelUnitSystem);

        var result = new RhinoMeasurementResult(
            document.RuntimeSerialNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
            units,
            toleranceMillimeters,
            MeasurementMethod,
            measurements,
            refusals,
            DateTimeOffset.UtcNow);

        _logger.LogInformation(new EventId(4300, "MeasurementComplete"),
            "Measured {Measured} value(s) with {Refused} refusal(s).", measurements.Count, refusals.Count);

        return (result, null);
    }

    // ---------------------------------------------------------------- selection: measure everything that applies

    /// <summary>
    /// Takes every measurement the object supports, and reports what it does not support.
    ///
    /// This is what lets the workspace offer a user only the measurements that are real for their selection. Reporting the
    /// unsupported ones as refusals rather than silence means the UI can explain why "diameter" is greyed out, instead of the
    /// user concluding the tool is broken.
    /// </summary>
    private void MeasureEverything(
        RhinoObject item,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence)
    {
        var objectId = item.Id.ToString("D");

        if (item is CurveObject curveObject)
        {
            MeasureCurveLength(curveObject, measurements, refusals, ref sequence);
            MeasureRadiusOrDiameter(curveObject, wantDiameter: false, measurements, refusals, ref sequence);
            return;
        }

        if (item is BrepObject brepObject)
        {
            MeasureBrep(brepObject, measurements, refusals, ref sequence);
            return;
        }

        if (item is MeshObject meshObject)
        {
            MeasureMesh(meshObject, measurements, refusals, ref sequence);
            return;
        }

        refusals.Add(new RhinoMeasurementRefusalDto(
            "measurement.geometry.unsupported",
            objectId,
            $"A {item.ObjectType} has no length, radius, area or volume to measure.",
            "Select a curve, a surface, a solid or a mesh."));
    }

    private void MeasureOne(
        RhinoMeasurementOperationKind operation,
        RhinoObject item,
        RhinoMeasurementRequest request,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence)
    {
        var objectId = item.Id.ToString("D");

        switch (operation)
        {
            case RhinoMeasurementOperationKind.MeasureCurveLength:
                if (item is CurveObject curve) MeasureCurveLength(curve, measurements, refusals, ref sequence);
                else RefuseNotACurve(objectId, operation, refusals);
                return;

            case RhinoMeasurementOperationKind.MeasureRadius:
                if (item is CurveObject radiusCurve) MeasureRadiusOrDiameter(radiusCurve, false, measurements, refusals, ref sequence);
                else RefuseNotACurve(objectId, operation, refusals);
                return;

            case RhinoMeasurementOperationKind.MeasureDiameter:
                if (item is CurveObject diameterCurve) MeasureRadiusOrDiameter(diameterCurve, true, measurements, refusals, ref sequence);
                else RefuseNotACurve(objectId, operation, refusals);
                return;

            case RhinoMeasurementOperationKind.MeasureArea:
                MeasureArea(item, measurements, refusals, ref sequence);
                return;

            case RhinoMeasurementOperationKind.MeasureVolume:
                MeasureVolume(item, measurements, refusals, ref sequence);
                return;

            case RhinoMeasurementOperationKind.MeasureExtents:
                MeasureExtents(item, measurements, refusals, ref sequence);
                return;

            case RhinoMeasurementOperationKind.MeasureRing:
                MeasureRing(item, request, measurements, refusals, ref sequence);
                return;

            case RhinoMeasurementOperationKind.MeasureJewellery:
                // Jewellery overall dimensions are the extents of the selection plus an explicit statement that a bounding
                // box is what they are. Anything more specific needs geometry the host can identify, not merely bound.
                MeasureExtents(item, measurements, refusals, ref sequence);
                return;

            default:
                refusals.Add(new RhinoMeasurementRefusalDto(
                    "measurement.operation.unsupported", objectId,
                    $"The operation {operation} is not implemented for a single object."));
                return;
        }
    }

    // ---------------------------------------------------------------- curve measurements

    private void MeasureCurveLength(
        CurveObject curveObject,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence)
    {
        var curve = curveObject.CurveGeometry;
        var objectId = curveObject.Id.ToString("D");

        if (curve is null)
        {
            refusals.Add(new RhinoMeasurementRefusalDto("measurement.geometry.missing", objectId,
                "The curve object has no curve geometry."));
            return;
        }

        try
        {
            var length = curve.GetLength();
            if (!(length > 0d) || double.IsNaN(length) || double.IsInfinity(length))
            {
                refusals.Add(new RhinoMeasurementRefusalDto(
                    "measurement.geometry.degenerate", objectId,
                    "Rhino reports a curve length of zero or a non-finite value, so the curve is degenerate.",
                    "Check the curve for coincident control points."));
                return;
            }

            Add(measurements, ref sequence, MeasurementKind.CurveLength, length, curveObject,
                "Curve.GetLength()", MeasurementCertainty.ToleranceBounded,
                "Rhino integrates the curve's length to the document tolerance; a degree-1 polyline is exact.");
        }
        catch (Exception exception)
        {
            refusals.Add(new RhinoMeasurementRefusalDto(
                "measurement.curve.length_failed", objectId,
                "Rhino could not compute the curve length: " + exception.Message));
        }
    }

    /// <summary>
    /// Measures a radius or diameter, and refuses rather than approximating when the curve is not a circle.
    ///
    /// <c>Curve.TryGetCircle</c> is the only honest source of a radius. A curve with a bounding box that happens to be square is
    /// not a circle, and reporting half its bounding box as a radius is the fabrication this phase forbids.
    /// </summary>
    private void MeasureRadiusOrDiameter(
        CurveObject curveObject,
        bool wantDiameter,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence)
    {
        var curve = curveObject.CurveGeometry;
        var objectId = curveObject.Id.ToString("D");

        if (curve is null)
        {
            refusals.Add(new RhinoMeasurementRefusalDto("measurement.geometry.missing", objectId,
                "The curve object has no curve geometry."));
            return;
        }

        // The tolerance passed is deliberately the default (RhinoMath.ZeroTolerance means "use the document's own"): a looser
        // tolerance would let a 96-sided polygon pass as a circle and produce a radius the shape does not have.
        if (!curve.TryGetCircle(out var circle) || !(circle.Radius > 0d))
        {
            refusals.Add(new RhinoMeasurementRefusalDto(
                "measurement.geometry.not_circular", objectId,
                "The curve is not a circle or a circular arc, so it has no radius or diameter.",
                "A shaped profile has extents, not a diameter. Measure its overall width and height instead."));
            return;
        }

        if (wantDiameter)
        {
            Add(measurements, ref sequence, MeasurementKind.Diameter, circle.Radius * 2d, curveObject,
                "Curve.TryGetCircle() radius, doubled", MeasurementCertainty.Exact,
                null);
            return;
        }

        Add(measurements, ref sequence, MeasurementKind.Radius, circle.Radius, curveObject,
            "Curve.TryGetCircle()", MeasurementCertainty.Exact, null);
    }

    // ---------------------------------------------------------------- solid measurements

    private void MeasureBrep(
        BrepObject brepObject,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence)
    {
        var brep = brepObject.Brep;
        var objectId = brepObject.Id.ToString("D");

        if (brep is null)
        {
            refusals.Add(new RhinoMeasurementRefusalDto("measurement.geometry.missing", objectId,
                "The Brep object has no Brep geometry."));
            return;
        }

        // Area is defined for any surface, open or closed.
        MeasureBrepArea(brepObject, brep, measurements, refusals, ref sequence);

        // Volume needs a closed solid. A number from an open Brep corresponds to no solid, so it is refused rather than
        // computed and caveated: a caveat does not survive being read off a drawing.
        if (!brep.IsSolid)
        {
            refusals.Add(new RhinoMeasurementRefusalDto(
                "measurement.geometry.open", objectId,
                "The body is not a closed solid, so it bounds no volume.",
                "Join the surfaces into a closed solid, then measure. A volume from an open body is the volume of a shape " +
                "that does not exist."));
        }
        else
        {
            var volume = VolumeOf(brep);
            if (volume > 0d && !double.IsNaN(volume) && !double.IsInfinity(volume))
            {
                Add(measurements, ref sequence, MeasurementKind.Volume, volume, brepObject,
                    "VolumeMassProperties.Compute(brep)", MeasurementCertainty.ToleranceBounded,
                    "Computed from the NURBS surfaces by Rhino's own mass properties.");
            }
            else
            {
                refusals.Add(new RhinoMeasurementRefusalDto(
                    "measurement.brep.volume_failed", objectId,
                    "Rhino reports a zero or non-finite volume for this closed solid."));
            }
        }

        MeasureExtentsOf(brepObject, measurements, refusals, ref sequence);
    }

    private void MeasureBrepArea(
        RhinoObject item,
        Brep brep,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence)
    {
        try
        {
            var properties = AreaMassProperties.Compute(brep);
            if (properties is null)
            {
                RefuseArea(item, "Rhino could not compute the area of this Brep.", refusals);
                return;
            }

            using (properties)
            {
                var area = properties.Area;
                if (!(area > 0d) || double.IsNaN(area) || double.IsInfinity(area))
                {
                    RefuseArea(item, "Rhino reports a zero or non-finite area for this Brep.", refusals);
                    return;
                }

                Add(measurements, ref sequence, MeasurementKind.Area, area, item,
                    "AreaMassProperties.Compute(brep)", MeasurementCertainty.ToleranceBounded,
                    "The total surface area of every face, not the projected area of the body.");
            }
        }
        catch (Exception exception)
        {
            RefuseArea(item, "Rhino could not compute the area: " + exception.Message, refusals);
        }
    }

    private void MeasureMesh(
        MeshObject meshObject,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence)
    {
        var mesh = meshObject.Mesh;
        var objectId = meshObject.Id.ToString("D");

        if (mesh is null)
        {
            refusals.Add(new RhinoMeasurementRefusalDto("measurement.geometry.missing", objectId,
                "The mesh object has no mesh geometry."));
            return;
        }

        try
        {
            var properties = AreaMassProperties.Compute(mesh);
            if (properties is not null)
            {
                using (properties)
                {
                    if (properties.Area > 0d)
                        Add(measurements, ref sequence, MeasurementKind.Area, properties.Area, meshObject,
                            "AreaMassProperties.Compute(mesh)", MeasurementCertainty.Tessellated,
                            "Computed from the mesh triangles, so the value depends on the mesh density.");
                }
            }
        }
        catch (Exception exception)
        {
            RefuseArea(meshObject, "Rhino could not compute the mesh area: " + exception.Message, refusals);
        }

        // A mesh volume is only meaningful for a closed mesh.
        if (!mesh.IsClosed)
        {
            refusals.Add(new RhinoMeasurementRefusalDto(
                "measurement.geometry.open", objectId,
                "The mesh is not closed, so it bounds no volume.",
                "Weld and close the mesh, then measure."));
        }
        else
        {
            try
            {
                var volumeProperties = VolumeMassProperties.Compute(mesh);
                if (volumeProperties is not null)
                {
                    using (volumeProperties)
                    {
                        if (volumeProperties.Volume > 0d)
                            Add(measurements, ref sequence, MeasurementKind.Volume, volumeProperties.Volume, meshObject,
                                "VolumeMassProperties.Compute(mesh)", MeasurementCertainty.Tessellated,
                                "Computed from the mesh triangles, so the value depends on the mesh density.");
                    }
                }
            }
            catch (Exception exception)
            {
                refusals.Add(new RhinoMeasurementRefusalDto(
                    "measurement.mesh.volume_failed", objectId,
                    "Rhino could not compute the mesh volume: " + exception.Message));
            }
        }

        MeasureExtentsOf(meshObject, measurements, refusals, ref sequence);
    }

    private void MeasureArea(
        RhinoObject item,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence)
    {
        if (item is BrepObject brepObject && brepObject.Brep is { } brep)
        {
            MeasureBrepArea(item, brep, measurements, refusals, ref sequence);
            return;
        }

        if (item is MeshObject meshObject && meshObject.Mesh is { } mesh)
        {
            try
            {
                var properties = AreaMassProperties.Compute(mesh);
                if (properties is not null)
                {
                    using (properties)
                    {
                        if (properties.Area > 0d)
                        {
                            Add(measurements, ref sequence, MeasurementKind.Area, properties.Area, item,
                                "AreaMassProperties.Compute(mesh)", MeasurementCertainty.Tessellated,
                                "Computed from the mesh triangles, so the value depends on the mesh density.");
                            return;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Falls through to the shared refusal below.
            }
        }

        RefuseArea(item, $"{item.ObjectType} has no surface area to measure.", refusals);
    }

    private void MeasureVolume(
        RhinoObject item,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence)
    {
        if (item is BrepObject brepObject && brepObject.Brep is { } brep)
        {
            if (!brep.IsSolid)
            {
                refusals.Add(new RhinoMeasurementRefusalDto("measurement.geometry.open", item.Id.ToString("D"),
                    "The body is not a closed solid, so it bounds no volume."));
                return;
            }

            var volume = VolumeOf(brep);
            if (volume > 0d)
            {
                Add(measurements, ref sequence, MeasurementKind.Volume, volume, item,
                    "VolumeMassProperties.Compute(brep)", MeasurementCertainty.ToleranceBounded, null);
                return;
            }

            refusals.Add(new RhinoMeasurementRefusalDto("measurement.brep.volume_failed", item.Id.ToString("D"),
                "Rhino reports a zero or non-finite volume for this closed solid."));
            return;
        }

        if (item is MeshObject meshObject && meshObject.Mesh is { } mesh && mesh.IsClosed)
        {
            try
            {
                var properties = VolumeMassProperties.Compute(mesh);
                if (properties is not null)
                {
                    using (properties)
                    {
                        if (properties.Volume > 0d)
                        {
                            Add(measurements, ref sequence, MeasurementKind.Volume, properties.Volume, item,
                                "VolumeMassProperties.Compute(mesh)", MeasurementCertainty.Tessellated, null);
                            return;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Falls through to the refusal below.
            }
        }

        refusals.Add(new RhinoMeasurementRefusalDto("measurement.geometry.unsupported", item.Id.ToString("D"),
            $"A {item.ObjectType} does not bound a volume that can be measured."));
    }

    /// <summary>
    /// Overall extents from the object's bounding box.
    ///
    /// Labelled <see cref="MeasurementCertainty.BoundingEstimate"/> in every case. A bounding box is exact for the box, but the
    /// box is larger than the object, so these are upper bounds and are not any object's diameter. Reporting them as exact is
    /// the specific fabrication the phase names.
    /// </summary>
    private void MeasureExtentsOf(
        RhinoObject item,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence)
    {
        var bounds = item.Geometry?.GetBoundingBox(true);
        if (bounds is null || !bounds.Value.IsValid)
        {
            refusals.Add(new RhinoMeasurementRefusalDto("measurement.bounds.invalid", item.Id.ToString("D"),
                "The object has no valid bounding box, so its extents cannot be measured."));
            return;
        }

        var box = bounds.Value;
        var (width, depth, height) = (box.Max.X - box.Min.X, box.Max.Y - box.Min.Y, box.Max.Z - box.Min.Z);

        // The largest of the three is the "overall size" a drawing quotes as an envelope; the individual extents are reported
        // alongside so a reader can see which axis was which.
        var largest = Math.Max(width, Math.Max(depth, height));

        Add(measurements, ref sequence, MeasurementKind.Extent, width, item,
            "GeometryBase.GetBoundingBox(true).X", MeasurementCertainty.BoundingEstimate,
            $"Overall width along X. Depth {depth:0.###} mm, height {height:0.###} mm, envelope {largest:0.###} mm. " +
            "These are axis-aligned bounding-box sizes, which are upper bounds and not the diameter of anything.");
    }

    private void MeasureExtents(
        RhinoObject item,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence) =>
        MeasureExtentsOf(item, measurements, refusals, ref sequence);

    // ---------------------------------------------------------------- ring measurement

    /// <summary>
    /// Measures a ring: inner and outer diameter from the circular profile edges, and the extents as a fallback.
    ///
    /// A jewellery ring is a solid, so it has no single curve to call a circle. The diameters come from the circular edges of
    /// the Brep, which is what a jeweller means by the ring's inner and outer diameter, and they are only reported when an edge
    /// really is a circle. When no circular edge is found, the extents are reported and the diameters are refused with a
    /// reason, rather than reporting the bounding box as a diameter.
    /// </summary>
    private void MeasureRing(
        RhinoObject item,
        RhinoMeasurementRequest request,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence)
    {
        var objectId = item.Id.ToString("D");
        var brep = (item as BrepObject)?.Brep;

        if (brep is null)
        {
            refusals.Add(new RhinoMeasurementRefusalDto("measurement.ring.not_a_solid", objectId,
                $"A {item.ObjectType} is not a solid, so it has no inner or outer diameter.",
                "Select the ring's solid body. A curve profile has a length, not a ring diameter."));
            return;
        }

        var circles = new List<(double Radius, bool IsInner, string Description)>();

        foreach (var edge in brep.Edges)
        {
            var curve = edge.DuplicateCurve();
            if (curve is null) continue;

            using (curve)
            {
                if (!curve.TryGetCircle(out var circle) || !(circle.Radius > 0d)) continue;
                circles.Add((circle.Radius, false, "duplicated edge curve"));
            }
        }

        if (circles.Count == 0)
        {
            refusals.Add(new RhinoMeasurementRefusalDto(
                "measurement.ring.no_circular_profile", objectId,
                "No circular edge was found on this body, so it has no inner or outer diameter that can be measured.",
                "Measure the overall extents instead. A shaped or ornamented band has extents, not a diameter."));
            MeasureExtentsOf(item, measurements, refusals, ref sequence);
            return;
        }

        // The smallest circular edge is the inner profile and the largest is the outer; both are ordered by radius, and with
        // more than two the intermediate ones are ornamentation and are reported as such rather than dropped.
        circles.Sort((first, second) => first.Radius.CompareTo(second.Radius));
        var inner = circles[0];
        var outer = circles[circles.Count - 1];

        Add(measurements, ref sequence, MeasurementKind.Radius, inner.Radius, item,
            "Brep edge Curve.TryGetCircle(), innermost", MeasurementCertainty.Exact,
            "Taken from the smallest circular edge on the body.");
        Add(measurements, ref sequence, MeasurementKind.Diameter, inner.Radius * 2d, item,
            "Brep edge Curve.TryGetCircle(), innermost, doubled", MeasurementCertainty.Exact,
            "The ring's inner diameter.");

        if (circles.Count > 1)
        {
            Add(measurements, ref sequence, MeasurementKind.Radius, outer.Radius, item,
                "Brep edge Curve.TryGetCircle(), outermost", MeasurementCertainty.Exact,
                "Taken from the largest circular edge on the body.");
            Add(measurements, ref sequence, MeasurementKind.Diameter, outer.Radius * 2d, item,
                "Brep edge Curve.TryGetCircle(), outermost, doubled", MeasurementCertainty.Exact,
                "The ring's outer diameter.");
        }

        if (circles.Count > 2)
        {
            refusals.Add(new RhinoMeasurementRefusalDto(
                "measurement.ring.ambiguous_profile", objectId,
                $"{circles.Count} circular edges were found. The smallest and largest were reported as the inner and outer " +
                "diameters; the rest are ornamentation."));
        }

        // The shank width is the wall between the two profiles, which is an honest derived figure and is labelled as derived.
        if (circles.Count > 1)
        {
            var wall = outer.Radius - inner.Radius;
            if (wall > 0d)
            {
                Add(measurements, ref sequence, MeasurementKind.Length, wall, item,
                    "outer radius minus inner radius", MeasurementCertainty.Exact,
                    "The radial wall of the band, derived from the two circular edges." +
                    (request.PositionLabel is null ? string.Empty : $" Measured at the {request.PositionLabel}."));
            }
        }
    }

    // ---------------------------------------------------------------- explicit point measurements

    private void MeasureDistance(
        RhinoMeasurementRequest request,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence)
    {
        var first = Point(request.FirstPoint);
        var second = Point(request.SecondPoint);

        if (first is null || second is null)
        {
            refusals.Add(new RhinoMeasurementRefusalDto("measurement.request.points", "(none)",
                "A distance measurement needs two complete points."));
            return;
        }

        var distance = first.Value.DistanceTo(second.Value);
        Add(measurements, ref sequence, MeasurementKind.Length, distance, null,
            "Point3d.DistanceTo()", MeasurementCertainty.Exact,
            $"Between ({first.Value.X:0.###}, {first.Value.Y:0.###}, {first.Value.Z:0.###}) and " +
            $"({second.Value.X:0.###}, {second.Value.Y:0.###}, {second.Value.Z:0.###}).");
    }

    private void MeasureAngle(
        RhinoMeasurementRequest request,
        List<RhinoMeasurementDto> measurements,
        List<RhinoMeasurementRefusalDto> refusals,
        ref int sequence)
    {
        var first = Point(request.FirstPoint);
        var second = Point(request.SecondPoint);

        if (first is null || second is null)
        {
            refusals.Add(new RhinoMeasurementRefusalDto("measurement.request.points", "(none)",
                "An angle measurement needs two complete points, each interpreted as a direction from the origin."));
            return;
        }

        // The two points are read as directions from the document origin. A zero-length direction has no angle, so it is
        // refused rather than reported as zero degrees.
        try
        {
            var a = new Vector3d(first.Value.X, first.Value.Y, first.Value.Z);
            var b = new Vector3d(second.Value.X, second.Value.Y, second.Value.Z);

            if (!a.Unitize() || !b.Unitize())
            {
                refusals.Add(new RhinoMeasurementRefusalDto("measurement.angle.degenerate", "(none)",
                    "A direction with zero length has no angle.",
                    "Supply two non-zero direction vectors."));
                return;
            }

            var radians = Vector3d.VectorAngle(a, b);
            var degrees = radians * (180d / Math.PI);

            Add(measurements, ref sequence, MeasurementKind.Angle, degrees, null,
                "Vector3d.VectorAngle()", MeasurementCertainty.Exact, null);
        }
        catch (Exception exception)
        {
            refusals.Add(new RhinoMeasurementRefusalDto("measurement.angle.failed", "(none)",
                "Rhino could not compute the angle: " + exception.Message));
        }
    }

    private static MeasurementPoint3? Point(IReadOnlyList<double>? values) =>
        values is { Count: 3 } ? new MeasurementPoint3(values[0], values[1], values[2]) : null;

    // ---------------------------------------------------------------- result assembly

    private static void Add(
        List<RhinoMeasurementDto> measurements,
        ref int sequence,
        MeasurementKind kind,
        double value,
        RhinoObject? item,
        string method,
        MeasurementCertainty certainty,
        string? note)
    {
        sequence++;

        // An angle is in degrees and a count has no unit; every other kind maps onto its own unit. Building the unit here
        // rather than at the call site is what stops a length being labelled in millimetres squared.
        var unit = kind switch
        {
            MeasurementKind.Angle => "°",
            MeasurementKind.Area => "mm²",
            MeasurementKind.Volume => "mm³",
            MeasurementKind.Count => "count",
            MeasurementKind.Mass => "g",
            _ => "mm"
        };

        measurements.Add(new RhinoMeasurementDto(
            $"m{sequence}",
            Map(kind),
            value,
            unit,
            method,
            Map(certainty),
            objectId: item?.Id.ToString("D"),
            reference: method,
            geometryKind: item?.ObjectType.ToString(),
            componentId: item?.Attributes.GetUserString("jj.component.id"),
            label: item?.Attributes.Name,
            note: note));
    }

    private static RhinoMeasurementKind Map(MeasurementKind kind) => kind switch
    {
        MeasurementKind.Length => RhinoMeasurementKind.Length,
        MeasurementKind.CurveLength => RhinoMeasurementKind.CurveLength,
        MeasurementKind.ArcLength => RhinoMeasurementKind.ArcLength,
        MeasurementKind.Radius => RhinoMeasurementKind.Radius,
        MeasurementKind.Diameter => RhinoMeasurementKind.Diameter,
        MeasurementKind.Angle => RhinoMeasurementKind.Angle,
        MeasurementKind.Area => RhinoMeasurementKind.Area,
        MeasurementKind.Volume => RhinoMeasurementKind.Volume,
        MeasurementKind.Extent => RhinoMeasurementKind.Extent,
        MeasurementKind.Coordinate => RhinoMeasurementKind.Coordinate,
        MeasurementKind.Count => RhinoMeasurementKind.Count,
        MeasurementKind.Mass => RhinoMeasurementKind.Mass,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The measurement kind has no wire equivalent.")
    };

    private static RhinoMeasurementCertainty Map(MeasurementCertainty certainty) => certainty switch
    {
        MeasurementCertainty.Exact => RhinoMeasurementCertainty.Exact,
        MeasurementCertainty.ToleranceBounded => RhinoMeasurementCertainty.ToleranceBounded,
        MeasurementCertainty.Tessellated => RhinoMeasurementCertainty.Tessellated,
        MeasurementCertainty.BoundingEstimate => RhinoMeasurementCertainty.BoundingEstimate,
        MeasurementCertainty.UserEntered => RhinoMeasurementCertainty.UserEntered,
        _ => throw new ArgumentOutOfRangeException(nameof(certainty), certainty, "The certainty has no wire equivalent.")
    };

    private static void RefuseArea(RhinoObject item, string reason, List<RhinoMeasurementRefusalDto> refusals) =>
        refusals.Add(new RhinoMeasurementRefusalDto("measurement.area.unavailable", item.Id.ToString("D"), reason));

    private static void RefuseNotACurve(
        string objectId,
        RhinoMeasurementOperationKind operation,
        List<RhinoMeasurementRefusalDto> refusals) =>
        refusals.Add(new RhinoMeasurementRefusalDto(
            "measurement.geometry.not_a_curve", objectId,
            $"{operation} needs a curve, and this object is not one."));

    /// <summary>The volume of a closed Brep, or zero when Rhino cannot compute one.</summary>
    private static double VolumeOf(Brep brep)
    {
        try
        {
            var properties = VolumeMassProperties.Compute(brep);
            if (properties is null) return 0d;

            using (properties)
            {
                var volume = properties.Volume;
                return double.IsNaN(volume) || double.IsInfinity(volume) ? 0d : volume;
            }
        }
        catch (Exception)
        {
            // A body Rhino cannot compute a volume for is reported by the caller as a refusal. Returning zero here rather
            // than throwing keeps the distinction between "no volume" and "could not measure" at the caller, which is where
            // it can be explained to the user.
            return 0d;
        }
    }

    /// <summary>The document's unit system as a symbol a drawing can print.</summary>
    private static string UnitName(Rhino.DocObjects.UnitSystem system) => system switch
    {
        Rhino.DocObjects.UnitSystem.Millimeters => "mm",
        Rhino.DocObjects.UnitSystem.Centimeters => "cm",
        Rhino.DocObjects.UnitSystem.Meters => "m",
        Rhino.DocObjects.UnitSystem.Inches => "in",
        Rhino.DocObjects.UnitSystem.Feet => "ft",
        // An unknown unit is named rather than guessed. Guessing "mm" for a unit this build does not recognise would put a
        // wrong scale on every figure in the result.
        _ => system.ToString()
    };

    /// <summary>
    /// Converts a length in the document's units to millimetres using the application's existing converter.
    ///
    /// Deliberately not a private switch: <see cref="LengthUnitConverter"/> is what Phases 05 to 15 use to interpret the
    /// document's units, and a second, subtly different interpretation here would let the measurement system disagree with the
    /// validation system about the size of the same document.
    /// </summary>
    private static double ToMillimeters(double value, Rhino.DocObjects.UnitSystem system)
    {
        return LengthUnitConverter.FromDocumentUnits(value, system.ToString()).In(LengthUnit.Millimeters);
    }
}
