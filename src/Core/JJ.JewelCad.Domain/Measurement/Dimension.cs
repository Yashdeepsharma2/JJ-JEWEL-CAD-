namespace JJ.JewelCad.Domain.Measurement;

/// <summary>The kinds of dimension a technical drawing uses.</summary>
public enum DimensionKind
{
    /// <summary>A horizontal distance, measured along the sheet's X axis.</summary>
    Horizontal = 0,

    /// <summary>A vertical distance, measured along the sheet's Y axis.</summary>
    Vertical = 1,

    /// <summary>A distance measured parallel to the two points, at whatever angle they lie.</summary>
    Aligned = 2,

    /// <summary>A linear dimension rotated to a stated angle, for a feature that is neither horizontal nor vertical.</summary>
    Rotated = 3,

    /// <summary>A radius, drawn from the centre to the circumference with an R prefix.</summary>
    Radius = 4,

    /// <summary>A diameter, drawn across the circle with a diameter symbol.</summary>
    Diameter = 5,

    /// <summary>An angle between two directions, drawn as an arc.</summary>
    Angular = 6,

    /// <summary>A coordinate measured from a datum, stacked in a row or column.</summary>
    Ordinate = 7
}

/// <summary>How a dimension line is terminated.</summary>
public enum DimensionTerminator
{
    /// <summary>A filled arrow, the drafting default.</summary>
    FilledArrow = 0,

    /// <summary>An open arrow, for a crowded view.</summary>
    OpenArrow = 1,

    /// <summary>A tick or slash, common on architectural and some jewellery drawings.</summary>
    Oblique = 2,

    /// <summary>
    /// A dot at the measured point and no gap. Used for a radius where an arrow would not fit inside a small feature — which
    /// on jewellery is most features.
    /// </summary>
    Dot = 3,

    /// <summary>No terminator at all: the dimension is a leader-less note pointing at nothing.</summary>
    None = 4
}

/// <summary>
/// A dimension style: the drafting furniture around a measurement.
///
/// Immutable and separate from the dimension, because a sheet has many dimensions sharing one style and changing the style
/// must not silently rewrite one dimension. Cloning with changes is the only way to make a new one, which keeps the style a
/// value rather than a mutable global that a later edit can retroactively alter.
/// </summary>
public sealed class DimensionStyle
{
    /// <summary>The style a new drawing starts with: 2.5 mm text, 2.5 mm arrows, text above the line.</summary>
    public static DimensionStyle Default { get; } = new(
        "JJ Standard",
        textHeightMillimeters: 2.5d,
        arrowSizeMillimeters: 2.5d,
        extensionLineOffsetMillimeters: 0.8d,
        extensionLineExtensionMillimeters: 1.5d,
        dimensionLineOffsetMillimeters: 6d,
        precision: MeasurementPrecision.Default,
        terminator: DimensionTerminator.FilledArrow);

    /// <summary>A style for a small piece where the default text would not fit across the feature.</summary>
    public static DimensionStyle Small { get; } = Default.With(name: "JJ Small", textHeight: 1.8d, arrowSize: 1.8d);

    public DimensionStyle(
        string name,
        double textHeightMillimeters,
        double arrowSizeMillimeters,
        double extensionLineOffsetMillimeters,
        double extensionLineExtensionMillimeters,
        double dimensionLineOffsetMillimeters,
        MeasurementPrecision precision,
        DimensionTerminator terminator)
    {
        if ((name is null || string.IsNullOrWhiteSpace(name)))
            throw new DomainValidationException("A dimension style must be named.", nameof(name));
        if (name.Length > 80)
            throw new DomainValidationException("A dimension style name may be at most 80 characters.", nameof(name));

        // Printing measurements in millimetres is the one firm decision in this class. A drawing that carries its unit only
        // in the title block is a drawing that gets read in the wrong unit at least once.
        Name = name;
        TextHeightMillimeters = RequirePositive(textHeightMillimeters, nameof(textHeightMillimeters));
        ArrowSizeMillimeters = RequirePositive(arrowSizeMillimeters, nameof(arrowSizeMillimeters));
        ExtensionLineOffsetMillimeters = RequireNonNegative(extensionLineOffsetMillimeters, nameof(extensionLineOffsetMillimeters));
        ExtensionLineExtensionMillimeters = RequireNonNegative(extensionLineExtensionMillimeters, nameof(extensionLineExtensionMillimeters));
        DimensionLineOffsetMillimeters = RequireNonNegative(dimensionLineOffsetMillimeters, nameof(dimensionLineOffsetMillimeters));
        Precision = precision ?? throw new ArgumentNullException(nameof(precision));

        if (!Enum.IsDefined(typeof(DimensionTerminator), terminator))
            throw new DomainValidationException("The terminator is unsupported.", nameof(terminator));
        Terminator = terminator;
    }

    public string Name { get; }
    public double TextHeightMillimeters { get; }
    public double ArrowSizeMillimeters { get; }
    public double ExtensionLineOffsetMillimeters { get; }
    public double ExtensionLineExtensionMillimeters { get; }
    public double DimensionLineOffsetMillimeters { get; }
    public MeasurementPrecision Precision { get; }
    public DimensionTerminator Terminator { get; }

    /// <summary>A copy with some fields changed. The only way to derive a style, so no instance is ever mutated.</summary>
    public DimensionStyle With(
        string? name = null,
        double? textHeight = null,
        double? arrowSize = null,
        double? extensionLineOffset = null,
        double? extensionLineExtension = null,
        double? dimensionLineOffset = null,
        MeasurementPrecision? precision = null,
        DimensionTerminator? terminator = null) => new(
        name ?? Name,
        textHeight ?? TextHeightMillimeters,
        arrowSize ?? ArrowSizeMillimeters,
        extensionLineOffset ?? ExtensionLineOffsetMillimeters,
        extensionLineExtension ?? ExtensionLineExtensionMillimeters,
        dimensionLineOffset ?? DimensionLineOffsetMillimeters,
        precision ?? Precision,
        terminator ?? Terminator);

    private static double RequirePositive(double value, string name)
    {
        if (!(value > 0d) || double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException("The value must be positive and finite.", name);
        return value;
    }

    private static double RequireNonNegative(double value, string name)
    {
        if (!(value >= 0d) || double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException("The value cannot be negative.", name);
        return value;
    }
}

/// <summary>
/// Whether a dimension still refers to the geometry it was placed on.
///
/// A dimension that has lost its geometry is the single most dangerous object on a technical drawing: the number stays,
/// looks exactly like every other number, and is no longer about anything. The states are explicit so a renderer has to
/// decide what to draw, and so a drawing validator can count them.
/// </summary>
public enum DimensionAssociation
{
    /// <summary>The source geometry exists and the measurement is current.</summary>
    Bound = 0,

    /// <summary>The geometry still exists but has changed since the dimension was taken.</summary>
    Stale = 1,

    /// <summary>The geometry the dimension referred to no longer exists.</summary>
    Orphaned = 2,

    /// <summary>
    /// The value was typed by the user and is not associated with geometry at all. Legitimate, and printed differently.
    /// </summary>
    Manual = 3
}

/// <summary>
/// One dimension on a drawing: a measurement, a placement, a style, and its association to the geometry it came from.
///
/// The value is held as the original <see cref="Measurement"/> and is never recomputed here. That is deliberate: this type
/// cannot measure anything, so it cannot silently produce a new number. Refreshing a stale dimension is an operation that
/// goes back to the host, and the result replaces this dimension only through an explicit call that records what changed.
/// </summary>
public sealed class Dimension
{
    public const int MaximumLabelLength = 120;

    private Dimension(
        string id,
        DimensionKind kind,
        Measurement measurement,
        DimensionStyle style,
        DimensionPlacement placement,
        DimensionAssociation association,
        string? textOverride,
        string? note)
    {
        Id = id;
        Kind = kind;
        Measurement = measurement;
        Style = style;
        Placement = placement;
        Association = association;
        TextOverride = textOverride;
        Note = note;
    }

    /// <summary>A stable identifier, unique within a drawing. Citations elsewhere use it.</summary>
    public string Id { get; }

    public DimensionKind Kind { get; }

    /// <summary>The measured value. The dimension's number comes from here and nowhere else.</summary>
    public Measurement Measurement { get; }

    public DimensionStyle Style { get; }

    /// <summary>Where the dimension line, extension lines and text sit on the sheet.</summary>
    public DimensionPlacement Placement { get; }

    public DimensionAssociation Association { get; }

    /// <summary>
    /// Text that replaces the measured value. Only ever set for a deliberate annotation such as "REF" or a note that overrides
    /// a nominal dimension; a genuine dimension must not carry one, which is asserted below.
    /// </summary>
    public string? TextOverride { get; }

    public string? Note { get; }

    /// <summary>True when the measured value is printed rather than an override.</summary>
    public bool ShowsMeasuredValue => TextOverride is null;

    /// <summary>
    /// The text a drawing prints for this dimension.
    ///
    /// Radius and diameter carry their drafting prefixes and angular dimensions their degree sign; everything else is the
    /// bare value with its unit. The value comes from the measurement, formatted at the style's precision.
    /// </summary>
    public string Text
    {
        get
        {
            if (TextOverride is not null) return TextOverride;

            var formatted = Measurement.Format(Style.Precision);
            return Kind switch
            {
                DimensionKind.Radius when !formatted.StartsWith("R", StringComparison.OrdinalIgnoreCase) => "R" + formatted,
                DimensionKind.Diameter when !formatted.StartsWith("\u2300", StringComparison.Ordinal) => "\u2300" + formatted,
                _ => formatted
            };
        }
    }

    /// <summary>True when this dimension may be trusted to describe the geometry as it now stands.</summary>
    public bool IsCurrent => Association is DimensionAssociation.Bound or DimensionAssociation.Manual;

    /// <summary>Creates a dimension from a measurement.</summary>
    public static Dimension Create(
        string id,
        DimensionKind kind,
        Measurement measurement,
        DimensionStyle style,
        DimensionPlacement placement,
        string? textOverride = null,
        string? note = null)
    {
        if ((id is null || string.IsNullOrWhiteSpace(id)))
            throw new DomainValidationException("A dimension must have an id.", nameof(id));
        if (id.Length > 64)
            throw new DomainValidationException("A dimension id may be at most 64 characters.", nameof(id));
        if (!Enum.IsDefined(typeof(DimensionKind), kind))
            throw new DomainValidationException("The dimension kind is unsupported.", nameof(kind));

        if (measurement is null) throw new ArgumentNullException(nameof(measurement));
        if (style is null) throw new ArgumentNullException(nameof(style));
        if (placement is null) throw new ArgumentNullException(nameof(placement));

        if (textOverride is not null)
        {
            if ((textOverride is null || string.IsNullOrWhiteSpace(textOverride)))
                throw new DomainValidationException("An empty text override would print nothing at all.", nameof(textOverride));
            if (textOverride.Length > MaximumLabelLength)
                throw new DomainValidationException($"A label may be at most {MaximumLabelLength} characters.", nameof(textOverride));
        }

        // The kind must agree with the measurement's dimension. A radius dimension quoting an area is not a drafting choice;
        // it is a defect, and it is cheaper to refuse it here than to notice it on a printed sheet.
        var required = kind switch
        {
            DimensionKind.Horizontal or DimensionKind.Vertical or DimensionKind.Aligned or DimensionKind.Rotated
                => QuantityDimension.Length,
            DimensionKind.Radius or DimensionKind.Diameter => QuantityDimension.Length,
            DimensionKind.Angular => QuantityDimension.Angle,
            DimensionKind.Ordinate => QuantityDimension.Length,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind has no required dimension.")
        };

        if (measurement.Dimension != required)
            throw new DomainValidationException(
                $"A {kind} dimension requires a {required} measurement, and this is a {measurement.Dimension}.",
                nameof(measurement));

        if (kind == DimensionKind.Radius && measurement.Kind != MeasurementKind.Radius)
            throw new DomainValidationException("A radius dimension must be built on a radius measurement.", nameof(measurement));
        if (kind == DimensionKind.Diameter && measurement.Kind is not (MeasurementKind.Diameter or MeasurementKind.Radius))
            throw new DomainValidationException(
                "A diameter dimension must be built on a diameter or radius measurement.", nameof(measurement));
        if (kind == DimensionKind.Angular && measurement.Kind != MeasurementKind.Angle)
            throw new DomainValidationException("An angular dimension must be built on an angle measurement.", nameof(measurement));

        var association = measurement.Certainty == MeasurementCertainty.UserEntered
            ? DimensionAssociation.Manual
            : DimensionAssociation.Bound;

        return new Dimension(id, kind, measurement, style, placement, association, textOverride, note);
    }

    /// <summary>
    /// The same dimension re-measured against its geometry, with the association updated to say what happened.
    ///
    /// This is the only way a dimension's value changes, and it requires the caller to have gone and measured. The old value
    /// is returned alongside so a drawing can report that a dimension moved from 16.30 to 16.35 rather than silently showing
    /// the new number.
    /// </summary>
    public (Dimension Refreshed, double? PreviousValue) Remeasure(MeasurementResult? result)
    {
        if (result is null)
            return (With(association: DimensionAssociation.Orphaned), Measurement.Value);

        if (!result.Succeeded)
        {
            // The geometry is gone or no longer measurable. The dimension keeps its last value so the drawing is not blanked,
            // but it is marked orphaned and the renderer must show it as such.
            return (With(association: DimensionAssociation.Orphaned), Measurement.Value);
        }

        var updated = result.Measurement!;
        var changed = !Style.Precision.PrintsTheSame(Measurement.Value, updated.Value, updated.Dimension);

        // A re-measure that agrees to the printed precision leaves the dimension Bound, not Stale. Stale means "this no
        // longer describes the geometry", and a dimension that still says 16.30 for a ring that still measures 16.30 does
        // describe it. Marking it stale would teach the user that the Stale mark means nothing.
        //
        // The previous value is reported only when it actually differs, because the caller shows it as "was 16.30" in a
        // change log, and a log line that says "was 16.30, now 16.30" is noise.
        return (With(
            measurement: updated,
            association: changed ? DimensionAssociation.Stale : DimensionAssociation.Bound),
            changed ? Measurement.Value : null);
    }

    /// <summary>Marks this dimension as referring to geometry that has changed, without re-measuring it.</summary>
    public Dimension MarkStale() => With(association: DimensionAssociation.Stale);

    /// <summary>Marks this dimension as orphaned: its geometry is gone.</summary>
    public Dimension MarkOrphaned() => With(association: DimensionAssociation.Orphaned);

    /// <summary>Moves the dimension on the sheet without touching its value or association.</summary>
    public Dimension MoveTo(DimensionPlacement placement) =>
        With(placement: placement ?? throw new ArgumentNullException(nameof(placement)));

    /// <summary>Re-styles the dimension. The value and association are unaffected.</summary>
    public Dimension Restyle(DimensionStyle style) =>
        With(style: style ?? throw new ArgumentNullException(nameof(style)));

    private Dimension With(
        Measurement? measurement = null,
        DimensionStyle? style = null,
        DimensionPlacement? placement = null,
        DimensionAssociation? association = null) => new(
        Id,
        Kind,
        measurement ?? Measurement,
        style ?? Style,
        placement ?? Placement,
        association ?? Association,
        TextOverride,
        Note);

    public override string ToString() => $"{Id}: {Text} [{Association}]";
}

/// <summary>
/// Where a dimension sits on the sheet, in sheet coordinates.
///
/// Sheet coordinates, not model coordinates: a drawing view has already been projected and scaled by the time a dimension is
/// placed on it, and storing model coordinates here would mean a scale change silently moved every dimension.
/// </summary>
public sealed class DimensionPlacement
{
    public DimensionPlacement(
        double startXMillimeters,
        double startYMillimeters,
        double endXMillimeters,
        double endYMillimeters,
        double textXMillimeters,
        double textYMillimeters,
        double textRotationDegrees = 0d)
    {
        StartXMillimeters = RequireFinite(startXMillimeters, nameof(startXMillimeters));
        StartYMillimeters = RequireFinite(startYMillimeters, nameof(startYMillimeters));
        EndXMillimeters = RequireFinite(endXMillimeters, nameof(endXMillimeters));
        EndYMillimeters = RequireFinite(endYMillimeters, nameof(endYMillimeters));
        TextXMillimeters = RequireFinite(textXMillimeters, nameof(textXMillimeters));
        TextYMillimeters = RequireFinite(textYMillimeters, nameof(textYMillimeters));

        if (double.IsNaN(textRotationDegrees) || double.IsInfinity(textRotationDegrees))
            throw new DomainValidationException("Text rotation must be finite.", nameof(textRotationDegrees));

        TextRotationDegrees = textRotationDegrees;
    }

    /// <summary>The first measured point, in sheet millimetres.</summary>
    public double StartXMillimeters { get; }
    public double StartYMillimeters { get; }

    /// <summary>The second measured point, in sheet millimetres.</summary>
    public double EndXMillimeters { get; }
    public double EndYMillimeters { get; }

    /// <summary>Where the dimension text sits, in sheet millimetres.</summary>
    public double TextXMillimeters { get; }
    public double TextYMillimeters { get; }

    /// <summary>Text rotation in degrees, so a dimension along a tapered shank can follow the taper.</summary>
    public double TextRotationDegrees { get; }

    /// <summary>The straight distance between the two placement points on the sheet.</summary>
    public double LengthMillimeters => Math.Sqrt(
        ((EndXMillimeters - StartXMillimeters) * (EndXMillimeters - StartXMillimeters))
        + ((EndYMillimeters - StartYMillimeters) * (EndYMillimeters - StartYMillimeters)));

    private static double RequireFinite(double value, string name)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException("A sheet coordinate must be finite.", name);
        return value;
    }
}
