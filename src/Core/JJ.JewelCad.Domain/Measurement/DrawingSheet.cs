namespace JJ.JewelCad.Domain.Measurement;

/// <summary>A standard sheet size, in millimetres, in both orientations.</summary>
public sealed class SheetFormat
{
    /// <summary>ISO A4, 210 × 297 mm.</summary>
    public static SheetFormat A4 { get; } = new("A4", 210d, 297d);

    /// <summary>ISO A3, 297 × 420 mm.</summary>
    public static SheetFormat A3 { get; } = new("A3", 297d, 420d);

    /// <summary>ISO A2, 420 × 594 mm.</summary>
    public static SheetFormat A2 { get; } = new("A2", 420d, 594d);

    /// <summary>ISO A1, 594 × 841 mm.</summary>
    public static SheetFormat A1 { get; } = new("A1", 594d, 841d);

    /// <summary>US Letter, 215.9 × 279.4 mm.</summary>
    public static SheetFormat Letter { get; } = new("Letter", 215.9d, 279.4d);

    /// <summary>US Tabloid, 279.4 × 431.8 mm.</summary>
    public static SheetFormat Tabloid { get; } = new("Tabloid", 279.4d, 431.8d);

    /// <summary>Every standard format, in the order a picker should list them: smallest first.</summary>
    public static IReadOnlyList<SheetFormat> Standard { get; } = new[] { A4, A3, A2, A1, Letter, Tabloid };

    public SheetFormat(string name, double shortSideMillimeters, double longSideMillimeters)
    {
        if ((name is null || string.IsNullOrWhiteSpace(name)))
            throw new DomainValidationException("A sheet format must be named.", nameof(name));

        // The sides are stored as short and long, and the orientation decides which is width. Storing them as width/height
        // would let a "portrait A4" be 297 wide and 210 tall, and every later margin calculation would be quietly wrong.
        if (!(shortSideMillimeters > 0d) || double.IsNaN(shortSideMillimeters))
            throw new DomainValidationException("A sheet short side must be positive.", nameof(shortSideMillimeters));
        if (!(longSideMillimeters > 0d) || double.IsNaN(longSideMillimeters))
            throw new DomainValidationException("A sheet long side must be positive.", nameof(longSideMillimeters));
        if (longSideMillimeters < shortSideMillimeters)
            throw new DomainValidationException(
                "The long side cannot be shorter than the short side; pass the sides in either order and choose an orientation.",
                nameof(longSideMillimeters));

        Name = name;
        ShortSideMillimeters = shortSideMillimeters;
        LongSideMillimeters = longSideMillimeters;
    }

    public string Name { get; }
    public double ShortSideMillimeters { get; }
    public double LongSideMillimeters { get; }

    /// <summary>The sheet width in the given orientation.</summary>
    public double WidthMillimeters(SheetOrientation orientation) =>
        orientation == SheetOrientation.Landscape ? LongSideMillimeters : ShortSideMillimeters;

    /// <summary>The sheet height in the given orientation.</summary>
    public double HeightMillimeters(SheetOrientation orientation) =>
        orientation == SheetOrientation.Landscape ? ShortSideMillimeters : LongSideMillimeters;

    /// <summary>A user-defined format from measured sides.</summary>
    public static SheetFormat Custom(string name, double widthMillimeters, double heightMillimeters) =>
        new(name, Math.Min(widthMillimeters, heightMillimeters), Math.Max(widthMillimeters, heightMillimeters));

    /// <summary>Resolves a format by name, case-insensitively, or null.</summary>
    public static SheetFormat? ByName(string? name) => (name is null || string.IsNullOrWhiteSpace(name))
        ? null
        : Standard.FirstOrDefault(format => string.Equals(format.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    public override string ToString() => $"{Name} ({ShortSideMillimeters:0.#} × {LongSideMillimeters:0.#} mm)";
}

/// <summary>Which way round a sheet is.</summary>
public enum SheetOrientation
{
    /// <summary>The short side is the width. A4 is 210 wide.</summary>
    Portrait = 0,

    /// <summary>The long side is the width. A4 is 297 wide.</summary>
    Landscape = 1
}

/// <summary>The printable area of a sheet after margins.</summary>
public sealed class SheetMargins
{
    /// <summary>15 mm on every side: enough to be bound on the left without losing the drawing.</summary>
    public static SheetMargins Standard { get; } = new(15d, 15d, 15d, 15d);

    /// <summary>A generous left margin for a stapled or ring-bound set.</summary>
    public static SheetMargins Bound { get; } = new(25d, 12d, 12d, 12d);

    public SheetMargins(double leftMillimeters, double topMillimeters, double rightMillimeters, double bottomMillimeters)
    {
        LeftMillimeters = Require(leftMillimeters, nameof(leftMillimeters));
        TopMillimeters = Require(topMillimeters, nameof(topMillimeters));
        RightMillimeters = Require(rightMillimeters, nameof(rightMillimeters));
        BottomMillimeters = Require(bottomMillimeters, nameof(bottomMillimeters));
    }

    public double LeftMillimeters { get; }
    public double TopMillimeters { get; }
    public double RightMillimeters { get; }
    public double BottomMillimeters { get; }

    private static double Require(double value, string name)
    {
        if (!(value >= 0d) || double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException("A margin cannot be negative.", name);
        // A margin larger than any standard sheet's half-side would leave no printable area at all; refusing here means no
        // later calculation has to guard against a negative width.
        if (value > 200d)
            throw new DomainValidationException("A margin above 200 mm is not usable on any supported sheet.", name);
        return value;
    }
}

/// <summary>The projection a drawing view uses.</summary>
public enum DrawingViewDirection
{
    Front = 0,
    Back = 1,
    Top = 2,
    Bottom = 3,
    Left = 4,
    Right = 5,
    Isometric = 6,
    /// <summary>A section view, produced by cutting with a plane.</summary>
    Section = 7,
    /// <summary>A detail view, an enlarged region of another view.</summary>
    Detail = 8
}

/// <summary>
/// Whether a view still matches the model it was generated from.
///
/// The same distinction as a dimension's association, and for the same reason: a view generated from a model that has since
/// changed is a picture of something that no longer exists, and it looks exactly like a current one.
/// </summary>
public enum ViewFreshness
{
    /// <summary>Generated from the model as it now stands.</summary>
    Current = 0,

    /// <summary>The model changed after this view was generated. It is a picture of the old model.</summary>
    Outdated = 1,

    /// <summary>The geometry the view was generated from no longer exists.</summary>
    Orphaned = 2
}

/// <summary>
/// One view on a sheet: a projection of the model, placed at a scale, with its own label.
///
/// The view stores the transform it was drawn with rather than recomputing one at render time. A drawing that recomputes its
/// projection from live geometry is not a drawing, it is a render, and two prints of the "same" sheet would differ.
/// </summary>
public sealed class DrawingView
{
    public const double MinimumScale = 0.01d;
    public const double MaximumScale = 100d;

    public DrawingView(
        string id,
        DrawingViewDirection direction,
        double scale,
        double originXMillimeters,
        double originYMillimeters,
        double widthMillimeters,
        double heightMillimeters,
        ViewFreshness freshness = ViewFreshness.Current,
        string? label = null,
        string? modelObjectId = null,
        string? sourceRevision = null)
    {
        if ((id is null || string.IsNullOrWhiteSpace(id)))
            throw new DomainValidationException("A view must have an id.", nameof(id));
        if (!Enum.IsDefined(typeof(DrawingViewDirection), direction))
            throw new DomainValidationException("The view direction is unsupported.", nameof(direction));

        // The scale bounds are wide but finite: a scale of zero would collapse the view to nothing and a scale of a thousand
        // would overflow any sheet. Both are more likely to be a parameter mix-up than an intention.
        if (!(scale >= MinimumScale) || scale > MaximumScale || double.IsNaN(scale))
            throw new DomainValidationException(
                $"A view scale must be between {MinimumScale} and {MaximumScale}.", nameof(scale));

        Id = id;
        Direction = direction;
        Scale = scale;
        OriginXMillimeters = Require(originXMillimeters, nameof(originXMillimeters));
        OriginYMillimeters = Require(originYMillimeters, nameof(originYMillimeters));
        WidthMillimeters = RequirePositive(widthMillimeters, nameof(widthMillimeters));
        HeightMillimeters = RequirePositive(heightMillimeters, nameof(heightMillimeters));
        Freshness = freshness;
        Label = label;
        ModelObjectId = modelObjectId;
        SourceRevision = sourceRevision;
    }

    public string Id { get; }
    public DrawingViewDirection Direction { get; }

    /// <summary>
    /// The scale as a ratio of sheet to model: 0.5 means 1:2.
    ///
    /// The direction is chosen deliberately: scale is what multiplies a model length to give a sheet length, so a sheet
    /// remarking "1:2" has <see cref="Scale"/> = 0.5. Inverting this convention is the classic source of drawings that are
    /// twice or half the size they claim.
    /// </summary>
    public double Scale { get; }

    /// <summary>The bottom-left corner of the view's bounding box on the sheet.</summary>
    public double OriginXMillimeters { get; }
    public double OriginYMillimeters { get; }

    /// <summary>The view's size on the sheet.</summary>
    public double WidthMillimeters { get; }
    public double HeightMillimeters { get; }

    public ViewFreshness Freshness { get; }

    /// <summary>A label such as "FRONT" or "SECTION A-A". Composed by the drawing, not by the view.</summary>
    public string? Label { get; }

    /// <summary>The Rhino object the view was generated from, when it is a single object.</summary>
    public string? ModelObjectId { get; }

    /// <summary>The document revision the view was generated at. A later revision makes the view outdated.</summary>
    public string? SourceRevision { get; }

    /// <summary>The scale written as drafting writes it.</summary>
    public string ScaleText => AnnotationLabels.FormatScale(Scale);

    /// <summary>True when this view may be trusted to depict the model as it now stands.</summary>
    public bool IsCurrent => Freshness == ViewFreshness.Current;

    /// <summary>The right edge of the view on the sheet.</summary>
    public double RightMillimeters => OriginXMillimeters + WidthMillimeters;

    /// <summary>The top edge of the view on the sheet.</summary>
    public double TopMillimeters => OriginYMillimeters + HeightMillimeters;

    /// <summary>True when two views overlap on the sheet, which no drawing should allow.</summary>
    public bool Overlaps(DrawingView other)
    {
        if (other is null) throw new ArgumentNullException(nameof(other));
        return OriginXMillimeters < other.RightMillimeters && other.OriginXMillimeters < RightMillimeters
            && OriginYMillimeters < other.TopMillimeters && other.OriginYMillimeters < TopMillimeters;
    }

    /// <summary>The same view marked as depicting a model that has since changed.</summary>
    public DrawingView MarkOutdated() => new(
        Id, Direction, Scale, OriginXMillimeters, OriginYMillimeters, WidthMillimeters, HeightMillimeters,
        ViewFreshness.Outdated, Label, ModelObjectId, SourceRevision);

    /// <summary>The same view moved on the sheet.</summary>
    public DrawingView MovedTo(double x, double y) => new(
        Id, Direction, Scale, x, y, WidthMillimeters, HeightMillimeters, Freshness, Label, ModelObjectId, SourceRevision);

    /// <summary>The same view at a new scale, with its size recalculated from the old one.</summary>
    public DrawingView Rescaled(double scale)
    {
        if (!(scale >= MinimumScale) || scale > MaximumScale || double.IsNaN(scale))
            throw new DomainValidationException(
                $"A view scale must be between {MinimumScale} and {MaximumScale}.", nameof(scale));

        var factor = scale / Scale;
        return new DrawingView(
            Id, Direction, scale, OriginXMillimeters, OriginYMillimeters,
            WidthMillimeters * factor, HeightMillimeters * factor,
            Freshness, Label, ModelObjectId, SourceRevision);
    }

    private static double Require(double value, string name)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException("A sheet coordinate must be finite.", name);
        return value;
    }

    private static double RequirePositive(double value, string name)
    {
        if (!(value > 0d) || double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException("The value must be positive and finite.", name);
        return value;
    }
}

/// <summary>
/// The title block: what any reader needs to know before looking at the drawing at all.
///
/// Every field the phase asks for is present and required, because a drawing without a revision or a scale is not traceable.
/// The one thing this deliberately does not hold is the measurements — those belong on the sheet, next to the geometry.
/// </summary>
public sealed class TitleBlock
{
    public const int MaximumFieldLength = 160;

    public TitleBlock(
        string projectName,
        string designName,
        string drawingNumber,
        DateTimeOffset drawingDate,
        string revision,
        string units,
        string? workshopName = null,
        string? drawnBy = null,
        string? approvedBy = null,
        string? notes = null)
    {
        ProjectName = Required(projectName, nameof(projectName));
        DesignName = Required(designName, nameof(designName));
        DrawingNumber = Required(drawingNumber, nameof(drawingNumber));
        DrawingDate = drawingDate;
        Revision = Required(revision, nameof(revision));

        // The units field is not free text. A title block that says "millimeters" in one drawing and "mm" in another makes a
        // set of sheets harder to read than it needs to be, and a typo there is a silent invitation to misread a dimension.
        if (!string.Equals(units, "mm", StringComparison.OrdinalIgnoreCase))
            throw new DomainValidationException(
                "Drawings are dimensioned in millimetres, and the title block must say so. Pass \"mm\".", nameof(units));
        Units = "mm";

        WorkshopName = Optional(workshopName, nameof(workshopName));
        DrawnBy = Optional(drawnBy, nameof(drawnBy));
        ApprovedBy = Optional(approvedBy, nameof(approvedBy));
        Notes = Optional(notes, nameof(notes), maximum: 600);
    }

    public string ProjectName { get; }
    public string DesignName { get; }
    public string DrawingNumber { get; }
    public DateTimeOffset DrawingDate { get; }
    public string Revision { get; }
    public string Units { get; }
    public string? WorkshopName { get; }
    public string? DrawnBy { get; }
    public string? ApprovedBy { get; }
    public string? Notes { get; }

    /// <summary>The date as a title block writes it: ISO, unambiguous across locales.</summary>
    public string DateText => DrawingDate.UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The revision as a title block writes it: "REV B", not "B".</summary>
    public string RevisionText => "REV " + Revision.Trim().ToUpperInvariant();

    private static string Required(string value, string name)
    {
        if ((value is null || string.IsNullOrWhiteSpace(value)))
            throw new DomainValidationException("This title-block field is required.", name);
        var trimmed = value.Trim();
        if (trimmed.Length > MaximumFieldLength)
            throw new DomainValidationException($"A title-block field may be at most {MaximumFieldLength} characters.", name);
        return trimmed;
    }

    private static string? Optional(string? value, string name, int maximum = MaximumFieldLength)
    {
        if ((value is null || string.IsNullOrWhiteSpace(value))) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > maximum)
            throw new DomainValidationException($"A title-block field may be at most {maximum} characters.", name);
        return trimmed;
    }
}
