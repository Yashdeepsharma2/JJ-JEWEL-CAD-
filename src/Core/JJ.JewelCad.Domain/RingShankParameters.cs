namespace JJ.JewelCad.Domain;

/// <summary>Validated parametric shank definition. Width/thickness are the centre-section dimensions; taper and twist vary along the band.</summary>
public sealed class RingShankParameters
{
    public RingShankParameters(
        RingShankKind kind,
        Length width,
        Length thickness,
        double taperRatio = 0d,
        Length? splitDistance = null,
        double twistDegrees = 0d,
        double curvatureRatio = 0d,
        bool symmetric = true,
        JewelleryProfileDefinition? customProfile = null)
    {
        if (!Enum.IsDefined(typeof(RingShankKind), kind))
            throw new DomainValidationException("Shank kind is unsupported.", nameof(kind));
        Kind = kind;
        Width = width;
        Thickness = thickness;
        if (double.IsNaN(taperRatio) || double.IsInfinity(taperRatio) || taperRatio is < 0d or >= 0.9d)
            throw new DomainValidationException("Shank taper ratio must be finite and between zero and 0.9.", nameof(taperRatio));
        TaperRatio = taperRatio;
        var split = splitDistance ?? Length.Zero;
        if (!split.IsFinite || split.Millimeters < 0d)
            throw new DomainValidationException("Shank split distance must be finite and non-negative.", nameof(splitDistance));
        SplitDistance = split;
        if (double.IsNaN(twistDegrees) || double.IsInfinity(twistDegrees) || Math.Abs(twistDegrees) > 360d)
            throw new DomainValidationException("Shank twist must be finite and within ±360 degrees.", nameof(twistDegrees));
        TwistDegrees = twistDegrees;
        if (double.IsNaN(curvatureRatio) || double.IsInfinity(curvatureRatio) || curvatureRatio is < 0d or > 1d)
            throw new DomainValidationException("Shank curvature ratio must be finite and between zero and one.", nameof(curvatureRatio));
        CurvatureRatio = curvatureRatio;
        Symmetric = symmetric;
        if (kind == RingShankKind.CustomProfile && customProfile is null)
            throw new DomainValidationException("A custom-profile shank requires an explicit cross-section profile.", nameof(customProfile));
        if (kind != RingShankKind.CustomProfile && customProfile is not null)
            throw new DomainValidationException("Only a custom-profile shank may provide a cross-section profile.", nameof(customProfile));
        if ((kind is RingShankKind.Tapered or RingShankKind.ReverseTapered) && taperRatio <= 0d)
            throw new DomainValidationException("A tapered shank requires a positive taper ratio.", nameof(taperRatio));
        if ((kind is RingShankKind.Split or RingShankKind.Double) && split.Millimeters <= 0d)
            throw new DomainValidationException("A split or double shank requires a positive split distance.", nameof(splitDistance));
        if (kind == RingShankKind.Twisted && twistDegrees == 0d)
            throw new DomainValidationException("A twisted shank requires a non-zero twist angle.", nameof(twistDegrees));
        CustomProfile = customProfile;
    }

    public RingShankKind Kind { get; }
    public Length Width { get; }
    public Length Thickness { get; }
    public double TaperRatio { get; }
    public Length SplitDistance { get; }
    public double TwistDegrees { get; }
    /// <summary>Arch/rise factor (0 = flat top line, 1 = maximal cathedral arch or bypass offset).</summary>
    public double CurvatureRatio { get; }
    public bool Symmetric { get; }
    public JewelleryProfileDefinition? CustomProfile { get; }

    public GeometryValidationResult Validate(ModellingPrecision precision)
    {
        if (precision is null) throw new ArgumentNullException(nameof(precision));
        var issues = new List<GeometryValidationIssue>();
        ValidateDimension(Width, "shank.width", nameof(Width), precision, issues);
        ValidateDimension(Thickness, "shank.thickness", nameof(Thickness), precision, issues);
        if (Width.IsFinite && Width.Millimeters > 20d)
            issues.Add(new GeometryValidationIssue("shank.width.too_large", "Shank width exceeds the 20 mm safety limit.", GeometryValidationSeverity.Error, nameof(Width)));
        if (Thickness.IsFinite && Thickness.Millimeters > 12d)
            issues.Add(new GeometryValidationIssue("shank.thickness.too_large", "Shank thickness exceeds the 12 mm safety limit.", GeometryValidationSeverity.Error, nameof(Thickness)));
        if ((Kind is RingShankKind.Split or RingShankKind.Double) &&
            Width.IsFinite && SplitDistance.IsFinite && SplitDistance.Millimeters >= Width.Millimeters)
            issues.Add(new GeometryValidationIssue("shank.split.exceeds_width", "Split distance must be smaller than the shank width.", GeometryValidationSeverity.Error, nameof(SplitDistance)));
        if (Kind == RingShankKind.Split && SplitDistance.Millimeters < precision.Tolerance.Millimeters * 4d)
            issues.Add(new GeometryValidationIssue("shank.split.below_tolerance", "The split gap must remain visible at the active model tolerance.", GeometryValidationSeverity.Error, nameof(SplitDistance)));
        if (Kind == RingShankKind.Tapered && TaperRatio < 0.05d)
            issues.Add(new GeometryValidationIssue("shank.taper.negligible", "A tapered shank with a negligible taper is indistinguishable from a straight shank.", GeometryValidationSeverity.Warning, nameof(TaperRatio)));
        if (Kind == RingShankKind.Bypass && !Symmetric && CurvatureRatio <= 0d)
            issues.Add(new GeometryValidationIssue("shank.bypass.asymmetry", "An asymmetric bypass shank needs a positive curvature ratio.", GeometryValidationSeverity.Warning, nameof(CurvatureRatio)));
        if (Kind == RingShankKind.CustomProfile && CustomProfile is not null)
            issues.AddRange(CustomProfile.Validate().Issues);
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
