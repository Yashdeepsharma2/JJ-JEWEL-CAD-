namespace JJ.JewelCad.Domain;

/// <summary>Unit-normalized, validated inputs for a regenerable ring band component.</summary>
public sealed class RingBandParameters
{
    public RingBandParameters(
        Length innerDiameter,
        Length bandWidth,
        Length radialThickness,
        JewelleryProfileDefinition profile,
        string? displayName = null,
        int parameterVersion = 1)
    {
        InnerDiameter = innerDiameter;
        BandWidth = bandWidth;
        RadialThickness = radialThickness;
        Profile = profile ?? throw new ArgumentNullException(nameof(profile));
        DisplayName = (displayName is null || string.IsNullOrWhiteSpace(displayName))
            ? "Ring band"
            : Guard.Required(displayName, nameof(displayName), 160);
        if (parameterVersion is < 1 or > 1000)
            throw new DomainValidationException("Ring parameter version must be between 1 and 1000.", nameof(parameterVersion));
        ParameterVersion = parameterVersion;
    }

    public Length InnerDiameter { get; }
    public Length InnerCircumference => RingSize.InnerCircumference(InnerDiameter);
    public Length BandWidth { get; }
    public Length RadialThickness { get; }
    public Length OuterDiameter => Length.Add(InnerDiameter, Length.Multiply(RadialThickness, 2d));
    public JewelleryProfileDefinition Profile { get; }
    public string DisplayName { get; }
    public int ParameterVersion { get; }

    public RingSize GetRingSize(RingSizeScale scale) => RingSize.FromInnerDiameter(InnerDiameter, scale);

    public GeometryValidationResult Validate(ModellingPrecision precision)
    {
        if (precision is null) throw new ArgumentNullException(nameof(precision));
        var issues = new List<GeometryValidationIssue>();
        ValidateDimension(InnerDiameter, "ring.inner_diameter", nameof(InnerDiameter), precision, issues);
        ValidateDimension(BandWidth, "ring.band_width", nameof(BandWidth), precision, issues);
        ValidateDimension(RadialThickness, "ring.radial_thickness", nameof(RadialThickness), precision, issues);

        if (InnerDiameter.IsFinite && InnerDiameter.Millimeters <= precision.Tolerance.Millimeters * 2d)
            issues.Add(new GeometryValidationIssue("ring.inner_diameter.too_small", "Inner diameter must be greater than twice the active model tolerance.", GeometryValidationSeverity.Error, nameof(InnerDiameter)));
        if (InnerDiameter.IsFinite && InnerDiameter.Millimeters > 1000d)
            issues.Add(new GeometryValidationIssue("ring.inner_diameter.too_large", "Inner diameter exceeds the 1000 mm safety limit.", GeometryValidationSeverity.Error, nameof(InnerDiameter)));
        if (BandWidth.IsFinite && BandWidth.Millimeters > 200d)
            issues.Add(new GeometryValidationIssue("ring.band_width.too_large", "Band width exceeds the 200 mm safety limit.", GeometryValidationSeverity.Error, nameof(BandWidth)));
        if (RadialThickness.IsFinite && RadialThickness.Millimeters > 100d)
            issues.Add(new GeometryValidationIssue("ring.radial_thickness.too_large", "Radial thickness exceeds the 100 mm safety limit.", GeometryValidationSeverity.Error, nameof(RadialThickness)));

        if ((Profile.Kind is JewelleryProfileKind.Round or JewelleryProfileKind.Square) &&
            InnerDiameter.IsFinite && BandWidth.IsFinite && RadialThickness.IsFinite &&
            Math.Abs(BandWidth.Millimeters - RadialThickness.Millimeters) > precision.Tolerance.Millimeters)
        {
            issues.Add(new GeometryValidationIssue(
                Profile.Kind == JewelleryProfileKind.Round ? "ring.round_profile.equal_dimensions" : "ring.square_profile.equal_dimensions",
                Profile.Kind == JewelleryProfileKind.Round
                    ? "A circular cross-section requires band width and radial thickness to match within tolerance; use an oval profile for unequal dimensions."
                    : "A square cross-section requires band width and radial thickness to match within tolerance; use a rectangular profile for unequal dimensions.",
                GeometryValidationSeverity.Error,
                nameof(BandWidth)));
        }

        var profileValidation = Profile.Validate();
        issues.AddRange(profileValidation.Issues);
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
            issues.Add(new GeometryValidationIssue(code + ".below_tolerance", "Dimension must be greater than the active model tolerance.", GeometryValidationSeverity.Error, name));
    }
}
