namespace JJ.JewelCad.Domain;

/// <summary>Validated shoulder pair between shank and head. Left/right shoulders may be edited together (Both) or independently.</summary>
public sealed class RingShoulderParameters
{
    public RingShoulderParameters(
        RingShoulderKind kind,
        Length width,
        Length height,
        Length thickness,
        Length headHeight,
        double headPosition = 0d,
        RingSide side = RingSide.Both,
        bool symmetric = true)
    {
        if (!Enum.IsDefined(typeof(RingShoulderKind), kind))
            throw new DomainValidationException("Shoulder kind is unsupported.", nameof(kind));
        Kind = kind;
        Width = width;
        Height = height;
        Thickness = thickness;
        HeadHeight = headHeight;
        if (double.IsNaN(headPosition) || double.IsInfinity(headPosition) || headPosition is < -1d or > 1d)
            throw new DomainValidationException("Head position ratio must be finite and between -1 and 1 (fraction of the shank top arc, sign picks the side offset).", nameof(headPosition));
        HeadPosition = headPosition;
        if (!Enum.IsDefined(typeof(RingSide), side))
            throw new DomainValidationException("Shoulder side selection is unsupported.", nameof(side));
        Side = side;
        Symmetric = symmetric;
    }

    public RingShoulderKind Kind { get; }
    public Length Width { get; }
    public Length Height { get; }
    public Length Thickness { get; }
    public Length HeadHeight { get; }
    /// <summary>Normalized head offset along the band top arc (-1 = left edge, 0 = centred, 1 = right edge).</summary>
    public double HeadPosition { get; }
    public RingSide Side { get; }
    public bool Symmetric { get; }

    public GeometryValidationResult Validate(ModellingPrecision precision)
    {
        if (precision is null) throw new ArgumentNullException(nameof(precision));
        var issues = new List<GeometryValidationIssue>();
        ValidateDimension(Width, "shoulder.width", nameof(Width), precision, issues);
        ValidateDimension(Height, "shoulder.height", nameof(Height), precision, issues);
        ValidateDimension(Thickness, "shoulder.thickness", nameof(Thickness), precision, issues);
        if (!HeadHeight.IsFinite || HeadHeight.Millimeters < 0d)
            issues.Add(new GeometryValidationIssue("shoulder.head_height.invalid", "Head height must be finite and non-negative.", GeometryValidationSeverity.Error, nameof(HeadHeight)));
        if (Width.IsFinite && Width.Millimeters > 30d)
            issues.Add(new GeometryValidationIssue("shoulder.width.too_large", "Shoulder width exceeds the 30 mm safety limit.", GeometryValidationSeverity.Error, nameof(Width)));
        if (Height.IsFinite && Height.Millimeters > 30d)
            issues.Add(new GeometryValidationIssue("shoulder.height.too_large", "Shoulder height exceeds the 30 mm safety limit.", GeometryValidationSeverity.Error, nameof(Height)));
        if (Kind is RingShoulderKind.Pave or RingShoulderKind.StoneSet or RingShoulderKind.Channel or RingShoulderKind.Bezel)
            issues.Add(new GeometryValidationIssue("shoulder.stones.required", "A stone-set shoulder carries stones; provide the centre/side-stone arrangement so clearance can be validated.", GeometryValidationSeverity.Warning, nameof(Kind)));
        return new GeometryValidationResult(issues);
    }

    private static void ValidateDimension(Length value, string code, string name, ModellingPrecision precision, ICollection<GeometryValidationIssue> issues)
    {
        if (!value.IsFinite)
        {
            issues.Add(new GeometryValidationIssue(code + ".non_finite", "Dimension must be finite.", GeometryValidationSeverity.Error, name));
            return;
        }
        if (value.Millimeters <= 0d)
            issues.Add(new GeometryValidationIssue(code + ".non_positive", "Dimension must be greater than zero.", GeometryValidationSeverity.Error, name));
        else if (value.Millimeters <= precision.Tolerance.Millimeters)
            issues.Add(new GeometryValidationIssue(code + ".below_tolerance", "Dimension must exceed the active model tolerance.", GeometryValidationSeverity.Error, name));
    }
}
