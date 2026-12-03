using JJ.JewelCad.Domain.Gemstones;

namespace JJ.JewelCad.Domain.Measurement;

/// <summary>
/// The measurements a jewellery drawing actually needs, defined as named requests rather than ad-hoc numbers.
///
/// Each one states what it measures, what geometry it needs, and how the result is labelled. The point of naming them is that
/// the UI, the drawing generator and the AI workspace all ask for the same thing by the same name, so "ring inner diameter"
/// cannot mean three slightly different measurements in three places.
///
/// Every method takes a <see cref="MeasurementSource"/> and returns a <see cref="MeasurementResult"/>. Nothing here touches
/// Rhino: the host supplies the raw numbers it measured and this decides what they mean and whether they may be printed.
/// </summary>
public static class JewelleryMeasurements
{
    /// <summary>
    /// Ring inner diameter, from a measured inner circumference.
    ///
    /// Uses d = C/π. This is only valid for a circle, so it refuses a circumference measured on a non-circular inner profile
    /// rather than dividing anyway — an oval bangle's inner "circumference" divided by π is a number that corresponds to no
    /// diameter of anything.
    /// </summary>
    public static MeasurementResult RingInnerDiameter(
        Measurement innerCircumference,
        bool innerIsCircular,
        MeasurementSource source)
    {
        if (innerCircumference is null) throw new ArgumentNullException(nameof(innerCircumference));
        if (source is null) throw new ArgumentNullException(nameof(source));

        if (innerCircumference.Kind is not (MeasurementKind.CurveLength or MeasurementKind.ArcLength))
            return MeasurementResult.Fail(
                MeasurementFailure.InvalidRequest,
                $"A ring inner diameter needs an inner circumference, and this is a {innerCircumference.Kind}.");

        if (!innerIsCircular)
            return MeasurementResult.Fail(
                MeasurementFailure.PropertyNotPresent,
                "The inner profile is not circular, so its circumference divided by pi is not a diameter.",
                "Measure the inner width and depth as extents instead, or model a circular inner profile.");

        var millimeters = innerCircumference.ConvertTo(MeasurementUnit.Millimeter).Value;
        if (!(millimeters > 0d))
            return MeasurementResult.Fail(MeasurementFailure.GeometryInvalid, "The inner circumference is zero or negative.");

        return MeasurementResult.Ok(Measurement.Create(
            MeasurementKind.Diameter,
            millimeters / Math.PI,
            MeasurementUnit.Millimeter,
            "inner circumference divided by pi, from a circular inner profile",
            source,
            innerCircumference.Certainty,
            "Derived from the circumference rather than measured across the opening."));
    }

    /// <summary>
    /// Ring outer diameter from a measured outer circumference.
    ///
    /// The same circularity guard as the inner diameter, for the same reason: a ring with an ornamental outer profile has no
    /// single outer diameter, and the honest answer is to refuse rather than to average.
    /// </summary>
    public static MeasurementResult RingOuterDiameter(
        Measurement outerCircumference,
        bool outerIsCircular,
        MeasurementSource source)
    {
        if (outerCircumference is null) throw new ArgumentNullException(nameof(outerCircumference));
        if (source is null) throw new ArgumentNullException(nameof(source));

        if (!outerIsCircular)
            return MeasurementResult.Fail(
                MeasurementFailure.PropertyNotPresent,
                "The outer profile is not circular — an ornamented or shaped band has no single outer diameter.",
                "Measure the extents across the widest point instead, and label it as an overall width.");

        if (outerCircumference.Kind is not (MeasurementKind.CurveLength or MeasurementKind.ArcLength))
            return MeasurementResult.Fail(
                MeasurementFailure.InvalidRequest,
                $"A ring outer diameter needs an outer circumference, and this is a {outerCircumference.Kind}.");

        var millimeters = outerCircumference.ConvertTo(MeasurementUnit.Millimeter).Value;
        if (!(millimeters > 0d))
            return MeasurementResult.Fail(MeasurementFailure.GeometryInvalid, "The outer circumference is zero or negative.");

        return MeasurementResult.Ok(Measurement.Create(
            MeasurementKind.Diameter,
            millimeters / Math.PI,
            MeasurementUnit.Millimeter,
            "outer circumference divided by pi, from a circular outer profile",
            source,
            outerCircumference.Certainty,
            "Derived from the circumference rather than measured across the widest point."));
    }

    /// <summary>
    /// Shank width: the width of the band at a stated position, measured on the shank.
    ///
    /// Takes the value as measured by the host and merely labels it, because the host is what has the geometry. The reason
    /// this is a function at all is the position recording — a shank width without the position it was taken at is
    /// meaningless on a ring whose band tapers.
    /// </summary>
    public static MeasurementResult ShankWidth(
        double measuredMillimeters,
        string position,
        MeasurementSource source,
        MeasurementCertainty certainty = MeasurementCertainty.Exact)
    {
        if (string.IsNullOrWhiteSpace(position))
            return MeasurementResult.Fail(
                MeasurementFailure.InvalidRequest,
                "A shank width must record where on the band it was taken, because a tapered shank has many widths.");

        if (!(measuredMillimeters > 0d))
            return MeasurementResult.Fail(MeasurementFailure.GeometryInvalid, "The shank width is zero or negative.");

        return MeasurementResult.Ok(Measurement.Create(
            MeasurementKind.Length,
            measuredMillimeters,
            MeasurementUnit.Millimeter,
            $"band width at {position}",
            source,
            certainty,
            $"Measured at the {position}."));
    }

    /// <summary>
    /// The clearance between a stone's girdle and the metal of its setting, from the two radii the host measured.
    ///
    /// A negative result is reported as a collision rather than clamped to zero, because a stone that intersects its seat is
    /// a manufacturing defect and a drawing that shows "0.00 mm clearance" hides it.
    /// </summary>
    public static MeasurementResult SettingClearance(
        double stoneRadiusMillimeters,
        double seatRadiusMillimeters,
        MeasurementSource source)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (!(stoneRadiusMillimeters > 0d))
            return MeasurementResult.Fail(MeasurementFailure.InvalidRequest, "The stone radius must be positive.");

        var clearance = seatRadiusMillimeters - stoneRadiusMillimeters;

        if (clearance < 0d)
            return MeasurementResult.Fail(
                MeasurementFailure.GeometryInvalid,
                $"The stone interferes with its seat by {Math.Abs(clearance):0.###} mm: the seat radius is smaller than the stone.",
                "Enlarge the seat or reduce the stone. A negative clearance cannot be drawn as a dimension because there is no gap to dimension.");

        return MeasurementResult.Ok(Measurement.Create(
            MeasurementKind.Length,
            clearance,
            MeasurementUnit.Millimeter,
            "seat radius minus stone girdle radius",
            source,
            MeasurementCertainty.Exact,
            "Measured from the modelled seat, not from the stone's nominal size."));
    }

    /// <summary>
    /// The gap between two stones, refusing an overlap.
    ///
    /// The distance between stone surfaces, not between centres: a drawing quotes the gap a setter has to work with, and the
    /// centre distance would flatter an overly tight layout by the size of the stones.
    /// </summary>
    public static MeasurementResult StoneSpacing(
        double centreDistanceMillimeters,
        double firstRadiusMillimeters,
        double secondRadiusMillimeters,
        MeasurementSource source)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (!(firstRadiusMillimeters > 0d) || !(secondRadiusMillimeters > 0d))
            return MeasurementResult.Fail(MeasurementFailure.InvalidRequest, "Both stone radii must be positive.");
        if (!(centreDistanceMillimeters >= 0d))
            return MeasurementResult.Fail(MeasurementFailure.InvalidRequest, "The centre distance cannot be negative.");

        var gap = centreDistanceMillimeters - firstRadiusMillimeters - secondRadiusMillimeters;

        if (gap < 0d)
            return MeasurementResult.Fail(
                MeasurementFailure.GeometryInvalid,
                $"The stones overlap by {Math.Abs(gap):0.###} mm.",
                "Move or reduce the stones. An overlapping pair has no gap to dimension.");

        return MeasurementResult.Ok(Measurement.Create(
            MeasurementKind.Length,
            gap,
            MeasurementUnit.Millimeter,
            "centre distance minus both stone radii",
            source,
            MeasurementCertainty.Exact,
            "The clear gap between the stones, not the distance between their centres."));
    }

    /// <summary>
    /// A gemstone's overall dimensions, from the measurements the host took on its own geometry.
    ///
    /// A round brilliant has one diameter; a pear has a length and a width. Reporting a single "diameter" for a pear would be
    /// a fabrication, so the shape determines which figures exist and the ones that do not exist are simply absent rather
    /// than zero.
    /// </summary>
    public static GemstoneSizeResult GemstoneSize(
        GemstoneShape shape,
        double? diameterMillimeters,
        double? lengthMillimeters,
        double? widthMillimeters,
        double? depthMillimeters,
        MeasurementSource source)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));

        var notes = new List<string>();

        // Only a round stone has a single diameter that also serves as its length and width. An oval is measured by length
        // and width like any other elongated shape - treating it as round would let a 6x4 oval be quoted as a 5 mm diameter,
        // which is a stone that does not exist.
        var isRound = shape is GemstoneShape.Round;

        if (isRound && diameterMillimeters is null && (lengthMillimeters is null || widthMillimeters is null))
        {
            return GemstoneSizeResult.Fail(
                MeasurementFailure.PropertyNotPresent,
                $"A {shape} stone needs a diameter, or both a length and a width, before its size can be stated.");
        }

        if (!isRound && (lengthMillimeters is null || widthMillimeters is null))
        {
            return GemstoneSizeResult.Fail(
                MeasurementFailure.PropertyNotPresent,
                $"A {shape} stone needs both a length and a width; a single diameter does not describe it.",
                "Measure the stone's overall length and width separately.");
        }

        if (depthMillimeters is null)
            notes.Add("Depth was not measured; the drawing shows spread only.");

        return GemstoneSizeResult.Ok(new GemstoneDimensions(
            shape,
            diameterMillimeters,
            lengthMillimeters,
            widthMillimeters,
            depthMillimeters,
            notes,
            source));
    }
}

/// <summary>
/// The outcome of asking for a stone's size: either the dimensions, or a reason they cannot be stated.
///
/// A result rather than a nullable <see cref="GemstoneDimensions"/>, and a result rather than an exception: "this stone has
/// no measurable size" is a normal thing to find when a user selects a shell or a cluster, and the caller must say so on the
/// drawing rather than crash or draw a zero.
/// </summary>
public sealed class GemstoneSizeResult
{
    private GemstoneSizeResult(GemstoneDimensions? dimensions, MeasurementFailure failure, string? reason, string? guidance)
    {
        Dimensions = dimensions;
        Failure = failure;
        Reason = reason;
        Guidance = guidance;
    }

    public GemstoneDimensions? Dimensions { get; }
    public MeasurementFailure Failure { get; }
    public string? Reason { get; }
    public string? Guidance { get; }
    public bool Succeeded => Dimensions is not null;

    public static GemstoneSizeResult Ok(GemstoneDimensions dimensions) =>
        new(dimensions ?? throw new ArgumentNullException(nameof(dimensions)), MeasurementFailure.None, null, null);

    public static GemstoneSizeResult Fail(MeasurementFailure failure, string reason, string? guidance = null)
    {
        if (failure == MeasurementFailure.None)
            throw new DomainValidationException("A failure result must name a failure.", nameof(failure));
        return new GemstoneSizeResult(null, failure, reason, guidance);
    }
}

/// <summary>
/// A gemstone's stated size. Fields that do not apply to the shape are null rather than zero, so a renderer cannot print
/// "0.00 mm" for a measurement that was never taken.
/// </summary>
public sealed class GemstoneDimensions
{
    public GemstoneDimensions(
        GemstoneShape shape,
        double? diameterMillimeters,
        double? lengthMillimeters,
        double? widthMillimeters,
        double? depthMillimeters,
        IReadOnlyList<string> notes,
        MeasurementSource source)
    {
        Shape = shape;
        DiameterMillimeters = diameterMillimeters;
        LengthMillimeters = lengthMillimeters;
        WidthMillimeters = widthMillimeters;
        DepthMillimeters = depthMillimeters;
        Notes = notes;
        Source = source;
    }

    public GemstoneShape Shape { get; }
    public double? DiameterMillimeters { get; }
    public double? LengthMillimeters { get; }
    public double? WidthMillimeters { get; }
    public double? DepthMillimeters { get; }
    public IReadOnlyList<string> Notes { get; }
    public MeasurementSource Source { get; }

    /// <summary>True when at least one dimension was measured and the size can be quoted.</summary>
    public bool IsAvailable => DiameterMillimeters is not null
                               || (LengthMillimeters is not null && WidthMillimeters is not null);
}
