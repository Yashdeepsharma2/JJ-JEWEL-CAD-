namespace JJ.JewelCad.Domain.Measurement;

/// <summary>What kind of annotation this is.</summary>
public enum AnnotationKind
{
    /// <summary>Plain text placed on the drawing.</summary>
    Note = 0,

    /// <summary>Text attached to geometry by a leader line with an arrow.</summary>
    Leader = 1,

    /// <summary>One line of text pointing at several features, used where a set of identical stones shares one callout.</summary>
    MultiLeader = 2,

    /// <summary>A gemstone callout: shape, size, quantity, setting.</summary>
    GemstoneLabel = 3,

    /// <summary>A component callout, drawn from the Phase 12 component metadata.</summary>
    ComponentLabel = 4,

    /// <summary>A material callout, drawn from the Phase 15 material database.</summary>
    MaterialLabel = 5,

    /// <summary>A manufacturing note attached to a Phase 15 validation finding.</summary>
    ManufacturingNote = 6,

    /// <summary>A section indicator: a cut line with a letter at each end.</summary>
    SectionIndicator = 7,

    /// <summary>A detail view callout: a circle with a letter and a scale.</summary>
    DetailCallout = 8
}

/// <summary>Horizontal alignment of annotation text relative to its anchor.</summary>
public enum AnnotationAlignment
{
    Left = 0,
    Center = 1,
    Right = 2
}

/// <summary>
/// A point on the sheet, plus the model point it was projected from.
///
/// Keeping both is what makes "locate in Rhino" possible: the sheet point is where the text sits, the model point is where the
/// feature is in the document. Storing only one of them would mean either the annotation could not be selected on the sheet,
/// or the feature could not be found in the model.
/// </summary>
public sealed class AnnotationAnchor
{
    public AnnotationAnchor(double sheetXMillimeters, double sheetYMillimeters, MeasurementPoint3? modelPoint = null)
    {
        if (double.IsNaN(sheetXMillimeters) || double.IsInfinity(sheetXMillimeters) ||
            double.IsNaN(sheetYMillimeters) || double.IsInfinity(sheetYMillimeters))
            throw new DomainValidationException("An annotation anchor must have finite sheet coordinates.");

        SheetXMillimeters = sheetXMillimeters;
        SheetYMillimeters = sheetYMillimeters;
        ModelPoint = modelPoint;
    }

    public double SheetXMillimeters { get; }
    public double SheetYMillimeters { get; }

    /// <summary>The point in the model this annotation points at, when it points at one.</summary>
    public MeasurementPoint3? ModelPoint { get; }

    public bool IsBoundToModel => ModelPoint is not null;
}

/// <summary>
/// One annotation: text, where it sits, what it points at, and the metadata it draws its content from.
///
/// The content of a label is composed at creation and stored, rather than recomposed at render time from live data. That is
/// deliberate: a drawing is a record of what was asserted on a date, and if a gemstone's setting type changed afterwards the
/// drawing that was issued must not silently change with it.
/// </summary>
public sealed class Annotation
{
    public const int MaximumTextLength = 2000;
    public const int MaximumLines = 40;

    private Annotation(
        string id,
        AnnotationKind kind,
        string text,
        AnnotationAnchor anchor,
        AnnotationAlignment alignment,
        double textHeightMillimeters,
        double rotationDegrees,
        IReadOnlyList<AnnotationAnchor> leaderTargets,
        string? linkedId,
        string? modelObjectId)
    {
        Id = id;
        Kind = kind;
        Text = text;
        Anchor = anchor;
        Alignment = alignment;
        TextHeightMillimeters = textHeightMillimeters;
        RotationDegrees = rotationDegrees;
        LeaderTargets = leaderTargets;
        LinkedId = linkedId;
        ModelObjectId = modelObjectId;
    }

    public string Id { get; }
    public AnnotationKind Kind { get; }

    /// <summary>The text, which may contain line breaks. Composed once, at creation.</summary>
    public string Text { get; }

    /// <summary>Where the text sits.</summary>
    public AnnotationAnchor Anchor { get; }

    public AnnotationAlignment Alignment { get; }
    public double TextHeightMillimeters { get; }
    public double RotationDegrees { get; }

    /// <summary>The points a leader runs to. Empty for a note with no leader.</summary>
    public IReadOnlyList<AnnotationAnchor> LeaderTargets { get; }

    /// <summary>
    /// The id of what this annotation is about: a component id, a material id, a rule id, a gemstone id. Null for a free note.
    /// </summary>
    public string? LinkedId { get; }

    /// <summary>The Rhino object this annotation points at, so the WPF workspace can locate it. Null when unbound.</summary>
    public string? ModelObjectId { get; }

    /// <summary>The lines the text is made of, as a renderer needs them.</summary>
    public IReadOnlyList<string> Lines =>
        Text.Replace("\r\n", "\n").Split('\n');

    /// <summary>True when this annotation has a leader to at least one target.</summary>
    public bool HasLeader => LeaderTargets.Count > 0;

    /// <summary>
    /// The width the text occupies at its height.
    ///
    /// A deliberately conservative estimate: a drafting font at height h averages about 0.6 h per character for capitals and
    /// digits mixed. Used by the overlap check in drawing validation, where a false alarm is cheap and a missed collision is
    /// an unreadable sheet. Real font metrics would be better and the host has them; this keeps the domain free of a font.
    /// </summary>
    public double EstimatedWidthMillimeters
    {
        get
        {
            var longest = 0;
            foreach (var line in Lines)
                if (line.Length > longest) longest = line.Length;
            return longest * TextHeightMillimeters * 0.6d;
        }
    }

    /// <summary>The height the text block occupies.</summary>
    public double EstimatedHeightMillimeters => Lines.Count * TextHeightMillimeters * 1.4d;

    public static Annotation Create(
        string id,
        AnnotationKind kind,
        string text,
        AnnotationAnchor anchor,
        AnnotationAlignment alignment = AnnotationAlignment.Left,
        double textHeightMillimeters = 2.5d,
        double rotationDegrees = 0d,
        IEnumerable<AnnotationAnchor>? leaderTargets = null,
        string? linkedId = null,
        string? modelObjectId = null)
    {
        if ((id is null || string.IsNullOrWhiteSpace(id)))
            throw new DomainValidationException("An annotation must have an id.", nameof(id));
        if (id.Length > 64)
            throw new DomainValidationException("An annotation id may be at most 64 characters.", nameof(id));

        if (!Enum.IsDefined(typeof(AnnotationKind), kind))
            throw new DomainValidationException("The annotation kind is unsupported.", nameof(kind));

        // Empty text is refused rather than allowed as an invisible annotation: an annotation with nothing in it is either a
        // mistake or a deleted object, and both should be removed rather than carried around and rendered as nothing.
        if ((text is null || string.IsNullOrWhiteSpace(text)))
            throw new DomainValidationException("An annotation must have text.", nameof(text));
        if (text.Length > MaximumTextLength)
            throw new DomainValidationException($"An annotation may be at most {MaximumTextLength} characters.", nameof(text));

        if (anchor is null) throw new ArgumentNullException(nameof(anchor));

        if (!(textHeightMillimeters > 0d) || double.IsNaN(textHeightMillimeters))
            throw new DomainValidationException("Text height must be positive.", nameof(textHeightMillimeters));

        if (double.IsNaN(rotationDegrees) || double.IsInfinity(rotationDegrees))
            throw new DomainValidationException("Text rotation must be finite.", nameof(rotationDegrees));

        var targets = (leaderTargets ?? Array.Empty<AnnotationAnchor>()).ToList();
        if (targets.Count > 64)
            throw new DomainValidationException("An annotation may lead to at most 64 targets.", nameof(leaderTargets));

        // A leader kind with no target would draw a line to nowhere. A note with targets would draw a leader it did not
        // declare. Both are refused rather than silently repaired.
        var needsTargets = kind is AnnotationKind.Leader or AnnotationKind.MultiLeader
            or AnnotationKind.GemstoneLabel or AnnotationKind.ComponentLabel
            or AnnotationKind.MaterialLabel or AnnotationKind.ManufacturingNote;
        if (needsTargets && targets.Count == 0)
            throw new DomainValidationException($"A {kind} annotation needs at least one leader target.", nameof(leaderTargets));

        var built = text.Replace("\r\n", "\n");
        if (built.Split('\n').Length > MaximumLines)
            throw new DomainValidationException($"An annotation may have at most {MaximumLines} lines.", nameof(text));

        return new Annotation(id, kind, built, anchor, alignment, textHeightMillimeters, rotationDegrees,
            targets.AsReadOnly(), linkedId, modelObjectId);
    }

    /// <summary>The same annotation with different text, keeping its placement and links.</summary>
    public Annotation WithText(string text) =>
        Create(Id, Kind, text, Anchor, Alignment, TextHeightMillimeters, RotationDegrees, LeaderTargets, LinkedId, ModelObjectId);

    /// <summary>The same annotation moved to a new anchor.</summary>
    public Annotation MovedTo(AnnotationAnchor anchor) =>
        Create(Id, Kind, Text, anchor, Alignment, TextHeightMillimeters, RotationDegrees, LeaderTargets, LinkedId, ModelObjectId);
}

/// <summary>
/// Composes the label text for annotations that draw their content from elsewhere in the application.
///
/// Every composer is a pure function of data the caller supplies, so the text a drawing carries can be tested without a
/// drawing. The source wording is fixed here so a gemstone label reads identically everywhere, which is what makes a set of
/// sheets look like one document rather than several.
/// </summary>
public static class AnnotationLabels
{
    /// <summary>
    /// A gemstone callout, in the conventional order a jeweller reads it: quantity, shape, size, setting.
    ///
    /// The size wording adapts to the shape: a round stone is quoted by diameter, everything else by length by width. That
    /// distinction is not cosmetic — "6.50 mm" on a pear is ambiguous, "8.00 x 5.00 mm" is not.
    /// </summary>
    public static string Gemstone(
        int quantity,
        GemstoneShape shape,
        GemstoneDimensions? dimensions,
        string? settingDescription,
        string? grade = null)
    {
        if (quantity < 1)
            throw new DomainValidationException("A gemstone label needs a positive quantity.", nameof(quantity));

        var size = "size not measured";
        if (dimensions is not null && dimensions.IsAvailable)
        {
            size = dimensions.Shape == GemstoneShape.Round && dimensions.DiameterMillimeters is not null
                ? $"{dimensions.DiameterMillimeters.Value:0.00} mm"
                : dimensions.LengthMillimeters is not null && dimensions.WidthMillimeters is not null
                    ? $"{dimensions.LengthMillimeters.Value:0.00} \u00d7 {dimensions.WidthMillimeters.Value:0.00} mm"
                    : size;
        }

        var text = $"{quantity}\u00d7 {ShapeName(shape)}, {size}";
        if (!(settingDescription is null || string.IsNullOrWhiteSpace(settingDescription))) text += $", {settingDescription.Trim()}";
        if (!(grade is null || string.IsNullOrWhiteSpace(grade))) text += $"\n{grade!.Trim()}";
        return text;
    }

    /// <summary>
    /// A component callout from the Phase 12 metadata.
    ///
    /// The component id is included because it is what the owner application and the assembly tree use to identify the part;
    /// a drawing without it cannot be matched to a bill of materials.
    /// </summary>
    public static string Component(string name, string componentId, string? materialName = null, int quantity = 1)
    {
        if ((name is null || string.IsNullOrWhiteSpace(name)))
            throw new DomainValidationException("A component label needs a name.", nameof(name));
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId)))
            throw new DomainValidationException("A component label needs the component id.", nameof(componentId));
        if (quantity < 1)
            throw new DomainValidationException("A component label needs a positive quantity.", nameof(quantity));

        var text = quantity > 1 ? $"{quantity}\u00d7 {name.Trim()} [{componentId.Trim()}]" : $"{name.Trim()} [{componentId.Trim()}]";
        if (!(materialName is null || string.IsNullOrWhiteSpace(materialName))) text += $"\n{materialName!.Trim()}";
        return text;
    }

    /// <summary>
    /// A material callout from the Phase 15 material record.
    ///
    /// The density is included with its confidence, because a drawing that states a metal without saying whether the density
    /// behind its weight is a published figure or an estimate invites a weight dispute.
    /// </summary>
    public static string Material(Manufacturing.JewelleryMaterial material)
    {
        if (material is null) throw new ArgumentNullException(nameof(material));

        // The density is quoted with the confidence behind it, because a drawing that states a metal without saying whether
        // its density is a published nominal figure or a supplier certificate invites a weight dispute after the fact.
        var text = $"{material.Name.Trim()}, {material.DensityGramsPerCubicCentimeter:0.00} g/cm\u00b3";
        text += $"\n{material.Confidence}";
        return text;
    }

    /// <summary>
    /// A manufacturing note attached to a Phase 15 finding.
    ///
    /// Carries the rule id so the note can be traced back to the rule that raised it. A note that says only "wall too thin"
    /// cannot be argued with; one that says "wall.minimum: 0.52 mm against a 0.80 mm minimum" can.
    /// </summary>
    public static string Manufacturing(string ruleId, string title, string? measuredSummary, string severity)
    {
        if ((ruleId is null || string.IsNullOrWhiteSpace(ruleId)))
            throw new DomainValidationException("A manufacturing note must cite the rule that raised it.", nameof(ruleId));
        if ((title is null || string.IsNullOrWhiteSpace(title)))
            throw new DomainValidationException("A manufacturing note must have a title.", nameof(title));

        var text = $"{severity.Trim().ToUpperInvariant()}: {title.Trim()}\n[{ruleId.Trim()}]";
        if (!(measuredSummary is null || string.IsNullOrWhiteSpace(measuredSummary))) text += $"\n{measuredSummary!.Trim()}";
        return text;
    }

    /// <summary>
    /// A section indicator label: the letter that identifies the cut, in the conventional form "A-A".
    /// </summary>
    public static string Section(string letter, string? title = null, double? scale = null)
    {
        if ((letter is null || string.IsNullOrWhiteSpace(letter)))
            throw new DomainValidationException("A section needs a letter.", nameof(letter));
        if (letter.Trim().Length > 4)
            throw new DomainValidationException("A section letter may be at most four characters.", nameof(letter));

        var text = letter.Trim().ToUpperInvariant();
        text += "-" + text;
        if (!(title is null || string.IsNullOrWhiteSpace(title))) text += " " + title!.Trim();
        if (scale is not null) text += $"\nSCALE {FormatScale(scale.Value)}";
        return text;
    }

    /// <summary>A detail view callout: letter, title and scale.</summary>
    public static string Detail(string letter, string title, double scale)
    {
        if ((letter is null || string.IsNullOrWhiteSpace(letter)))
            throw new DomainValidationException("A detail view needs a letter.", nameof(letter));
        var text = letter.Trim().ToUpperInvariant();
        if (!(title is null || string.IsNullOrWhiteSpace(title))) text += " " + title.Trim();
        text += $"\nSCALE {FormatScale(scale)}";
        return text;
    }

    /// <summary>
    /// A scale, written as drafting writes it: 1:2, 2:1, 1:1.
    ///
    /// Only ratios with a unit numerator are written this way; 1:2.5 is written 1:2.5 rather than being forced to integers,
    /// because forcing it would print a scale the drawing is not actually at.
    /// </summary>
    public static string FormatScale(double scale)
    {
        if (!(scale > 0d) || double.IsNaN(scale) || double.IsInfinity(scale))
            throw new DomainValidationException("A scale must be positive and finite.", nameof(scale));

        if (Math.Abs(scale - 1d) < 1e-9) return "1:1";
        if (scale > 1d) return $"{Trim(scale)}:1";
        return $"1:{Trim(1d / scale)}";
    }

    private static string Trim(double value) =>
        Math.Abs(value - Math.Round(value)) < 1e-9
            ? Math.Round(value).ToString(System.Globalization.CultureInfo.InvariantCulture)
            : value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    private static string ShapeName(GemstoneShape shape) => shape switch
    {
        GemstoneShape.Round => "round",
        GemstoneShape.Oval => "oval",
        GemstoneShape.Princess => "princess",
        GemstoneShape.Emerald => "emerald cut",
        GemstoneShape.Pear => "pear",
        GemstoneShape.Marquise => "marquise",
        GemstoneShape.Cushion => "cushion",
        GemstoneShape.Radiant => "radiant",
        GemstoneShape.Heart => "heart",
        GemstoneShape.Asscher => "asscher",
        GemstoneShape.Baguette => "baguette",
        GemstoneShape.Trillion => "trillion",
        GemstoneShape.Hexagonal => "hexagonal",
        GemstoneShape.Octagonal => "octagonal",
        GemstoneShape.Custom => "custom cut",
        _ => shape.ToString().ToLowerInvariant()
    };
}
