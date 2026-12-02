namespace JJ.JewelCad.Domain;

/// <summary>
/// Unit-normalized, fully validated advanced ring design: style, shank, shoulders, head, stone
/// arrangement, material and display metadata. Every studio operation round-trips through this
/// aggregate; it is the only source of truth for what a ring comprises.
/// </summary>
public sealed class RingDesignParameters
{
    public const int MaximumDisplayNameCharacters = 160;
    public const int MaximumMaterialCharacters = 80;

    public const double MinimumInnerDiameterMillimeters = 10d;
    public const double MaximumInnerDiameterMillimeters = 45d;

    public RingDesignParameters(
        RingStyleKind style,
        Length innerDiameter,
        RingShankParameters shank,
        RingShoulderParameters shoulders,
        RingHeadParameters head,
        StoneArrangementParameters stones,
        string material,
        string displayName,
        int parameterVersion = 1)
    {
        if (!Enum.IsDefined(typeof(RingStyleKind), style))
            throw new DomainValidationException("Ring style is unsupported.", nameof(style));
        Style = style;
        if (!innerDiameter.IsFinite)
            throw new DomainValidationException("Inner diameter must be finite.", nameof(innerDiameter));
        if (innerDiameter.Millimeters < MinimumInnerDiameterMillimeters || innerDiameter.Millimeters > MaximumInnerDiameterMillimeters)
            throw new DomainValidationException("Inner diameter must be within [10, 45] mm.", nameof(innerDiameter));
        InnerDiameter = innerDiameter;
        Shank = shank ?? throw new ArgumentNullException(nameof(shank));
        Shoulders = shoulders ?? throw new ArgumentNullException(nameof(shoulders));
        Head = head ?? throw new ArgumentNullException(nameof(head));
        Stones = stones ?? throw new ArgumentNullException(nameof(stones));
        Material = Guard.Required(material, nameof(material), MaximumMaterialCharacters);
        ValidateMaterialCharacters(Material);
        DisplayName = Guard.Required(displayName, nameof(displayName), MaximumDisplayNameCharacters);
        if (parameterVersion is < 1 or > 1000)
            throw new DomainValidationException("Ring design parameter version must be between 1 and 1000.", nameof(parameterVersion));
        ParameterVersion = parameterVersion;
    }

    public RingStyleKind Style { get; }
    /// <summary>Authoritative finger size; ring-size scales are informational conversions only.</summary>
    public Length InnerDiameter { get; }
    public RingShankParameters Shank { get; }
    public RingShoulderParameters Shoulders { get; }
    public RingHeadParameters Head { get; }
    public StoneArrangementParameters Stones { get; }
    public string Material { get; }
    public string DisplayName { get; }
    public int ParameterVersion { get; }

    /// <summary>The stone arrangement the style previews by default; the style/arrangement coherence check allows custom overrides only when both sides are declared compatible.</summary>
    public static StoneArrangementKind RequiredArrangementFor(RingStyleKind style) => style switch
    {
        RingStyleKind.Solitaire => StoneArrangementKind.SingleCenter,
        RingStyleKind.Engagement => StoneArrangementKind.SingleCenter,
        RingStyleKind.Halo => StoneArrangementKind.CircularHalo,
        RingStyleKind.DoubleHalo => StoneArrangementKind.DoubleHalo,
        RingStyleKind.ThreeStone => StoneArrangementKind.ThreeStone,
        RingStyleKind.FiveStone => StoneArrangementKind.FiveStone,
        RingStyleKind.SevenStone => StoneArrangementKind.SevenStone,
        RingStyleKind.Eternity => StoneArrangementKind.FullEternity,
        RingStyleKind.HalfEternity => StoneArrangementKind.HalfEternity,
        RingStyleKind.WeddingBand => StoneArrangementKind.None,
        _ => StoneArrangementKind.None
    };

    public GeometryValidationResult Validate(ModellingPrecision precision)
    {
        if (precision is null) throw new ArgumentNullException(nameof(precision));
        var issues = new List<GeometryValidationIssue>();

        issues.AddRange(Shank.Validate(precision).Issues);
        issues.AddRange(Shoulders.Validate(precision).Issues);
        issues.AddRange(Head.Validate(precision).Issues);
        if (InnerDiameter.Millimeters <= precision.Tolerance.Millimeters * 2d)
            issues.Add(new GeometryValidationIssue("ring.inner_diameter.too_small", "Inner diameter must exceed twice the active model tolerance.", GeometryValidationSeverity.Error, nameof(InnerDiameter)));

        var innerRadius = InnerDiameter.Millimeters / 2d;
        issues.AddRange(Stones.Validate(precision, innerRadius, Shank.Thickness.Millimeters).Issues);

        // Style ↔ arrangement coherence.
        var requiredArrangement = RequiredArrangementFor(Style);
        if (Stones.Kind != requiredArrangement)
            issues.Add(new GeometryValidationIssue(
                "ring.design.style.arrangement_mismatch",
                $"The {Style} style expects a {requiredArrangement} arrangement; select the matching arrangement or change the style.",
                GeometryValidationSeverity.Error,
                nameof(Stones)));

        // Head ↔ arrangement coherence.
        var hasCentreStone = Stones.Kind is not StoneArrangementKind.None
            && Stones.Kind is not StoneArrangementKind.HalfEternity
            && Stones.Kind is not StoneArrangementKind.FullEternity
            && Stones.Kind is not StoneArrangementKind.StraightRow
            && Stones.Kind is not StoneArrangementKind.CurvedRow;
        if (hasCentreStone && Head.Kind == RingHeadKind.None)
            issues.Add(new GeometryValidationIssue(
                "ring.head.missing",
                "The selected arrangement requires a head to carry the centre stone; choose a head kind other than None.",
                GeometryValidationSeverity.Error,
                nameof(Head)));
        if (!hasCentreStone && Head.Kind != RingHeadKind.None)
            issues.Add(new GeometryValidationIssue(
                "ring.head.unexpected",
                "The selected arrangement does not use a centre stone; a head would float above empty band and must be removed.",
                GeometryValidationSeverity.Error,
                nameof(Head)));
        if (Stones.Kind == StoneArrangementKind.None && Style == RingStyleKind.WeddingBand && Shank.Kind == RingShankKind.CustomProfile && Shank.CustomProfile is null)
            issues.Add(new GeometryValidationIssue("ring.design.profile.missing", "A custom-profile shank requires an explicit profile.", GeometryValidationSeverity.Error, nameof(Shank)));

        // Shank width vs stone load: multi-stone centres expect a wider top section.
        if (Stones.Kind is StoneArrangementKind.SevenStone or StoneArrangementKind.FiveStone
            && Shank.Width.Millimeters < 3d)
            issues.Add(new GeometryValidationIssue(
                "ring.shank.width.too_narrow_for_stones",
                "The selected multi-stone arrangement needs a shank at least 3 mm wide to seat the side stones.",
                GeometryValidationSeverity.Error,
                nameof(Shank)));

        // Clearance: centre stone vs shank top must keep the head seat reachable.
        if (hasCentreStone && Head.HeightAboveShank.Millimeters < precision.Tolerance.Millimeters)
            issues.Add(new GeometryValidationIssue(
                "ring.head.seat.unreachable",
                "Head height above the shank is below tolerance; the head cannot seat the stones.",
                GeometryValidationSeverity.Error,
                nameof(Head)));

        return new GeometryValidationResult(issues);
    }

    private static void ValidateMaterialCharacters(string material)
    {
        foreach (var character in material)
        {
            if (char.IsLetterOrDigit(character) || character is ' ' or '-' or '(' or ')' or '+' or '.' or '/')
                continue;
            throw new DomainValidationException("Ring material contains unsupported characters.", nameof(material));
        }
    }
}
