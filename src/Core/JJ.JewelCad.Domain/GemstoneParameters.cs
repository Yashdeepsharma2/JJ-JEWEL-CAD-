namespace JJ.JewelCad.Domain;

/// <summary>Unit-normalized, validated definition of one gemstone silhouette used in an arrangement.</summary>
public sealed class GemstoneParameters
{
    public GemstoneParameters(
        StoneCutKind cut,
        Length diameter,
        Length width,
        Length height,
        double rotationDegrees = 0d)
    {
        if (!Enum.IsDefined(typeof(StoneCutKind), cut))
            throw new DomainValidationException("Stone cut is unsupported.", nameof(cut));
        Cut = cut;
        Diameter = GuardDimension(diameter, nameof(diameter));
        Width = GuardDimension(width, nameof(width));
        Height = GuardDimension(height, nameof(height));
        if (double.IsNaN(rotationDegrees) || double.IsInfinity(rotationDegrees) || Math.Abs(rotationDegrees) > 180d)
            throw new DomainValidationException("Stone rotation must be finite and within ±180 degrees.", nameof(rotationDegrees));
        RotationDegrees = rotationDegrees;
    }

    public StoneCutKind Cut { get; }
    /// <summary>Primary axis (girdle diameter for round stones).</summary>
    public Length Diameter { get; }
    /// <summary>Secondary axis; equal to Diameter for round stones.</summary>
    public Length Width { get; }
    public Length Height { get; }
    public double RotationDegrees { get; }

    public double GirdleRadiusMillimeters => Diameter.Millimeters / 2d;

    private static Length GuardDimension(Length value, string parameterName)
    {
        if (!value.IsFinite || value.Millimeters <= 0d)
            throw new DomainValidationException("A stone dimension must be finite and greater than zero.", parameterName);
        if (value.Millimeters > 30d)
            throw new DomainValidationException("A stone dimension exceeds the 30 mm safety limit.", parameterName);
        return value;
    }

    public GeometryValidationResult Validate(ModellingPrecision precision)
    {
        if (precision is null) throw new ArgumentNullException(nameof(precision));
        var issues = new List<GeometryValidationIssue>();
        if (Height.Millimeters < precision.Tolerance.Millimeters)
            issues.Add(new GeometryValidationIssue("stone.height.below_tolerance", "Stone height must exceed the active model tolerance.", GeometryValidationSeverity.Error, nameof(Height)));
        if (Height.Millimeters > Diameter.Millimeters * 1.2d)
            issues.Add(new GeometryValidationIssue("stone.height.disproportionate", "Stone height is disproportionate to its diameter (over 120%).", GeometryValidationSeverity.Warning, nameof(Height)));
        if (Cut == StoneCutKind.Round && Math.Abs(Diameter.Millimeters - Width.Millimeters) > precision.Tolerance.Millimeters)
            issues.Add(new GeometryValidationIssue("stone.round.width_mismatch", "A round stone requires width to equal diameter within tolerance.", GeometryValidationSeverity.Error, nameof(Width)));
        if (Width.Millimeters > Diameter.Millimeters + precision.Tolerance.Millimeters)
            issues.Add(new GeometryValidationIssue("stone.width.exceeds_diameter", "Stone width must not exceed its primary axis.", GeometryValidationSeverity.Error, nameof(Width)));
        return new GeometryValidationResult(issues);
    }
}
