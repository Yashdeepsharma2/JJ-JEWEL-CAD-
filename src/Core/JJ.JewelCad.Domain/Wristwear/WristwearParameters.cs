namespace JJ.JewelCad.Domain;

/// <summary>
/// The size envelope of a band. Bangle and kada dimensions are given as the INNER diameter, because that is
/// what a customer is measured for; the generated centreline is derived from it plus the band thickness.
/// </summary>
public sealed record BandDimensions
{
    public const double MaximumMillimetres = 200d;
    public const double MinimumWidth = 0.5d;
    public const double MinimumThickness = 0.2d;

    public BandDimensions(
        double innerDiameterMillimeters,
        double widthMillimeters,
        double thicknessMillimeters,
        double ovalRatio = 1d,
        double taperRatio = 1d)
    {
        if (!Guard.IsFiniteValue(innerDiameterMillimeters) || innerDiameterMillimeters <= 0d ||
            innerDiameterMillimeters > MaximumMillimetres)
            throw new DomainValidationException(
                $"An inner diameter must be finite and within (0, {MaximumMillimetres}] mm.",
                nameof(innerDiameterMillimeters));
        if (!Guard.IsFiniteValue(widthMillimeters) || widthMillimeters < MinimumWidth || widthMillimeters > 100d)
            throw new DomainValidationException(
                $"A band width must be within [{MinimumWidth}, 100] mm.", nameof(widthMillimeters));
        if (!Guard.IsFiniteValue(thicknessMillimeters) || thicknessMillimeters < MinimumThickness ||
            thicknessMillimeters > 40d)
            throw new DomainValidationException(
                $"A band thickness must be within [{MinimumThickness}, 40] mm.", nameof(thicknessMillimeters));
        // An oval band is measured across its major axis; the ratio drives the minor axis.
        if (!Guard.IsFiniteValue(ovalRatio) || ovalRatio <= 0.2d || ovalRatio > 1d)
            throw new DomainValidationException("An oval ratio must be within (0.2, 1].", nameof(ovalRatio));
        if (!Guard.IsFiniteValue(taperRatio) || taperRatio <= 0d || taperRatio > 1d)
            throw new DomainValidationException("A taper ratio must be within (0, 1].", nameof(taperRatio));

        InnerDiameterMillimeters = innerDiameterMillimeters;
        WidthMillimeters = widthMillimeters;
        ThicknessMillimeters = thicknessMillimeters;
        OvalRatio = ovalRatio;
        TaperRatio = taperRatio;
    }

    public double InnerDiameterMillimeters { get; }
    public double WidthMillimeters { get; }
    public double ThicknessMillimeters { get; }
    public double OvalRatio { get; }

    /// <summary>1.0 means no taper. A tapered band shrinks to this fraction at its ends.</summary>
    public double TaperRatio { get; }

    public double InnerRadiusMillimeters => InnerDiameterMillimeters * 0.5d;

    /// <summary>The radius of the band centreline: the inner radius plus half the metal.</summary>
    public double CentrelineRadiusMillimeters => InnerRadiusMillimeters + ThicknessMillimeters * 0.5d;

    public double InnerCircumferenceMillimeters => Math.PI * InnerDiameterMillimeters;

    /// <summary>The finished outer circumference, which is what the band actually measures.</summary>
    public double OuterCircumferenceMillimeters =>
        Math.PI * (InnerDiameterMillimeters + ThicknessMillimeters * 2d);

    public double CrossSectionArea => WidthMillimeters * ThicknessMillimeters;

    public static BandDimensions Default(WristwearCategory category) => category switch
    {
        WristwearCategory.Kada => new BandDimensions(60d, 26d, 6d),
        WristwearCategory.Bracelet => new BandDimensions(58d, 8d, 3d),
        _ => new BandDimensions(65d, 10d, 4d)
    };
}

/// <summary>
/// Bracelet sizing. A bracelet length is the developed length of the finished piece; it is not the wrist
/// circumference. The fit allowance is the difference, and it is a configurable property rather than a
/// constant hidden in the generator.
/// </summary>
public sealed record BraceletSizing
{
    public const double MinimumLength = 120d;
    public const double MaximumLength = 300d;
    public const double MaximumFitAllowance = 60d;

    public BraceletSizing(double lengthMillimeters, double fitAllowanceMillimeters = 12d,
        double widthMillimeters = 8d)
    {
        if (!Guard.IsFiniteValue(lengthMillimeters) || lengthMillimeters < MinimumLength ||
            lengthMillimeters > MaximumLength)
            throw new DomainValidationException(
                $"A bracelet length must be within [{MinimumLength}, {MaximumLength}] mm.",
                nameof(lengthMillimeters));
        if (!Guard.IsFiniteValue(fitAllowanceMillimeters) || fitAllowanceMillimeters < 0d ||
            fitAllowanceMillimeters > MaximumFitAllowance)
            throw new DomainValidationException(
                $"A fit allowance must be within [0, {MaximumFitAllowance}] mm.",
                nameof(fitAllowanceMillimeters));
        if (!Guard.IsFiniteValue(widthMillimeters) || widthMillimeters < 0.5d || widthMillimeters > 60d)
            throw new DomainValidationException("A bracelet width must be within [0.5, 60] mm.",
                nameof(widthMillimeters));

        LengthMillimeters = lengthMillimeters;
        FitAllowanceMillimeters = fitAllowanceMillimeters;
        WidthMillimeters = widthMillimeters;
    }

    public double LengthMillimeters { get; }
    public double FitAllowanceMillimeters { get; }
    public double WidthMillimeters { get; }

    /// <summary>
    /// The wrist circumference this bracelet is sized for. LENGTH is the finished piece, so the wrist it fits
    /// is the length minus the allowance. Keeping this explicit is what stops a 180 mm bracelet being sold as
    /// fitting a 180 mm wrist.
    /// </summary>
    public double WristCircumferenceMillimeters => LengthMillimeters - FitAllowanceMillimeters;

    public double RequiredLinkCount(double pitchMillimeters)
    {
        if (!Guard.IsFiniteValue(pitchMillimeters) || pitchMillimeters <= 0d)
            throw new DomainValidationException("A link pitch must be positive.", nameof(pitchMillimeters));
        return Math.Floor(LengthMillimeters / pitchMillimeters);
    }
}

/// <summary>A hinge: two arms, an axle, and the geometry that lets both states be modelled.</summary>
public sealed record HingeParameters : IWristwearConfiguration
{
    public WristwearCategory Category => WristwearCategory.Accessory;

    public const double MaximumBarrels = 8;

    public HingeParameters(
        HingeMechanism mechanism,
        double knuckleDiameterMillimeters,
        double knuckleLengthMillimeters,
        double pinDiameterMillimeters,
        int knuckleCount = 2,
        double openingAngleDegrees = 0d,
        double alignmentToleranceMillimeters = 0.05d,
        double axialClearanceMillimeters = 0.1d,
        double axisAngleRadians = 0d,
        double limitingAngleDegrees = 0d)
    {
        if (!Enum.IsDefined(typeof(HingeMechanism), mechanism))
            throw new DomainValidationException("The hinge mechanism is unsupported.", nameof(mechanism));
        if (!Guard.IsFiniteValue(knuckleDiameterMillimeters) || knuckleDiameterMillimeters < 0.6d ||
            knuckleDiameterMillimeters > 12d)
            throw new DomainValidationException("A knuckle diameter must be within [0.6, 12] mm.",
                nameof(knuckleDiameterMillimeters));
        if (!Guard.IsFiniteValue(knuckleLengthMillimeters) || knuckleLengthMillimeters < 1d ||
            knuckleLengthMillimeters > 40d)
            throw new DomainValidationException("A knuckle length must be within [1, 40] mm.",
                nameof(knuckleLengthMillimeters));
        if (!Guard.IsFiniteValue(pinDiameterMillimeters) || pinDiameterMillimeters <= 0d ||
            pinDiameterMillimeters >= knuckleDiameterMillimeters)
            throw new DomainValidationException(
                "A hinge pin must be positive and smaller than the knuckle it turns in.",
                nameof(pinDiameterMillimeters));
        if (knuckleCount < 1 || knuckleCount > MaximumBarrels)
            throw new DomainValidationException($"A hinge supports 1 to {MaximumBarrels} knuckles.",
                nameof(knuckleCount));
        if (!Guard.IsFiniteValue(openingAngleDegrees) || openingAngleDegrees < 0d || openingAngleDegrees > 180d)
            throw new DomainValidationException("An opening angle must be within [0, 180] degrees.",
                nameof(openingAngleDegrees));
        if (!Guard.IsFiniteValue(alignmentToleranceMillimeters) || alignmentToleranceMillimeters < 0d ||
            alignmentToleranceMillimeters > 1d)
            throw new DomainValidationException("An alignment tolerance must be within [0, 1] mm.",
                nameof(alignmentToleranceMillimeters));
        if (!Guard.IsFiniteValue(axialClearanceMillimeters) || axialClearanceMillimeters < 0d ||
            axialClearanceMillimeters > 2d)
            throw new DomainValidationException("An axial clearance must be within [0, 2] mm.",
                nameof(axialClearanceMillimeters));
        if (!Guard.IsFiniteValue(axisAngleRadians) || Math.Abs(axisAngleRadians) > Math.PI * 2d)
            throw new DomainValidationException("A hinge axis angle must be within one turn.",
                nameof(axisAngleRadians));
        if (!Guard.IsFiniteValue(limitingAngleDegrees) || limitingAngleDegrees < 0d || limitingAngleDegrees > 180d)
            throw new DomainValidationException("A limiting angle must be within [0, 180] degrees.",
                nameof(limitingAngleDegrees));

        Mechanism = mechanism;
        KnuckleDiameterMillimeters = knuckleDiameterMillimeters;
        KnuckleLengthMillimeters = knuckleLengthMillimeters;
        PinDiameterMillimeters = pinDiameterMillimeters;
        KnuckleCount = knuckleCount;
        OpeningAngleDegrees = openingAngleDegrees;
        AlignmentToleranceMillimeters = alignmentToleranceMillimeters;
        AxialClearanceMillimeters = axialClearanceMillimeters;
        AxisAngleRadians = axisAngleRadians;
        LimitingAngleDegrees = limitingAngleDegrees;
    }

    public HingeMechanism Mechanism { get; }
    public double KnuckleDiameterMillimeters { get; }
    public double KnuckleLengthMillimeters { get; }
    public double PinDiameterMillimeters { get; }
    public int KnuckleCount { get; }
    public double OpeningAngleDegrees { get; }

    /// <summary>
    /// How far two knuckles may be off a shared axis before the hinge is rejected. This is a geometric
    /// alignment rule, not a statement about the hinge's durability.
    /// </summary>
    public double AlignmentToleranceMillimeters { get; }

    /// <summary>The gap between neighbouring knuckles along the hinge axis.</summary>
    public double AxialClearanceMillimeters { get; }

    /// <summary>Where the hinge sits around the band; 0 is at +X, measured counter-clockwise.</summary>
    public double AxisAngleRadians { get; }

    /// <summary>
    /// The angle a geometric stop limits the hinge to, or 0 when it opens freely. A modelled stop is not a
    /// load-bearing stop and is never reported as one.
    /// </summary>
    public double LimitingAngleDegrees { get; }

    /// <summary>The clearance between the pin and the bore it turns in.</summary>
    public double RadialClearanceMillimeters => (KnuckleDiameterMillimeters - PinDiameterMillimeters) * 0.5d;

    public static HingeParameters Default(HingeMechanism mechanism = HingeMechanism.Barrel) => new(
        mechanism, 3.2d, 5d, 1.4d,
        mechanism is HingeMechanism.Double or HingeMechanism.HingedKada ? 4 : 2,
        mechanism == HingeMechanism.OpenableBangle ? 25d : 0d);

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (RadialClearanceMillimeters < 0.15d)
            issues.Add(OrnamentIssues.Error("wristwear.hinge.clearance",
                $"A {KnuckleDiameterMillimeters:0.00} mm knuckle on a {PinDiameterMillimeters:0.00} mm pin leaves " +
                $"{RadialClearanceMillimeters:0.000} mm of radial clearance; below 0.15 mm the hinge is a press fit."));
        if (KnuckleCount > 1 && KnuckleLengthMillimeters * KnuckleCount > 60d)
            issues.Add(OrnamentIssues.Warning("wristwear.hinge.length",
                $"{KnuckleCount} knuckles of {KnuckleLengthMillimeters:0.0} mm exceed a 60 mm hinge span."));
        if (Mechanism == HingeMechanism.SpringLoaded)
            issues.Add(OrnamentIssues.Warning("wristwear.hinge.spring_not_modelled",
                "The spring is represented by its housing only; no spring force is modelled or certified."));
        return issues.AsReadOnly();
    }
}

/// <summary>A clasp: a geometric fit, never a strength claim.</summary>
public sealed record LockingParameters : IWristwearConfiguration
{
    public WristwearCategory Category => WristwearCategory.Accessory;

    public LockingParameters(
        LockingMechanism mechanism,
        double bodyLengthMillimeters,
        double bodyWidthMillimeters,
        double bodyThicknessMillimeters,
        double alignmentToleranceMillimeters = 0.1d)
    {
        if (!Enum.IsDefined(typeof(LockingMechanism), mechanism))
            throw new DomainValidationException("The locking mechanism is unsupported.", nameof(mechanism));
        if (!Guard.IsFiniteValue(bodyLengthMillimeters) || bodyLengthMillimeters < 2d || bodyLengthMillimeters > 40d)
            throw new DomainValidationException("A clasp body length must be within [2, 40] mm.",
                nameof(bodyLengthMillimeters));
        if (!Guard.IsFiniteValue(bodyWidthMillimeters) || bodyWidthMillimeters < 1d || bodyWidthMillimeters > 30d)
            throw new DomainValidationException("A clasp body width must be within [1, 30] mm.",
                nameof(bodyWidthMillimeters));
        if (!Guard.IsFiniteValue(bodyThicknessMillimeters) || bodyThicknessMillimeters < 0.6d ||
            bodyThicknessMillimeters > 15d)
            throw new DomainValidationException("A clasp body thickness must be within [0.6, 15] mm.",
                nameof(bodyThicknessMillimeters));
        if (!Guard.IsFiniteValue(alignmentToleranceMillimeters) || alignmentToleranceMillimeters < 0d ||
            alignmentToleranceMillimeters > 2d)
            throw new DomainValidationException("A clasp alignment tolerance must be within [0, 2] mm.",
                nameof(alignmentToleranceMillimeters));

        Mechanism = mechanism;
        BodyLengthMillimeters = bodyLengthMillimeters;
        BodyWidthMillimeters = bodyWidthMillimeters;
        BodyThicknessMillimeters = bodyThicknessMillimeters;
        AlignmentToleranceMillimeters = alignmentToleranceMillimeters;
    }

    public LockingMechanism Mechanism { get; }
    public double BodyLengthMillimeters { get; }
    public double BodyWidthMillimeters { get; }
    public double BodyThicknessMillimeters { get; }
    public double AlignmentToleranceMillimeters { get; }

    public static LockingParameters Default(LockingMechanism mechanism = LockingMechanism.Box) => new(
        mechanism, 12d, 8d, 3d);

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        // Stated on every clasp, every time: this is a fit check.
        issues.Add(OrnamentIssues.Warning("wristwear.clasp.geometric_only",
            "Clasp geometry is validated for fit and clearance only; it is not a mechanical strength certification."));
        if (Mechanism == LockingMechanism.Magnetic)
            issues.Add(OrnamentIssues.Warning("wristwear.clasp.magnetic_shell_only",
                "A magnetic clasp is modelled as its shell; the magnet and its holding force are not modelled."));
        if (Mechanism == LockingMechanism.Safety)
            issues.Add(OrnamentIssues.Warning("wristwear.clasp.safety_not_modelled",
                "The safety latch is represented by its housing; the catch engagement is not simulated."));
        return issues.AsReadOnly();
    }
}

/// <summary>A decoration applied to a band: depth, spacing, repetition and the gems it may carry.</summary>
public sealed record DecorationParameters : IWristwearConfiguration
{
    public WristwearCategory Category => WristwearCategory.Accessory;

    public const int MaximumRepeats = 240;

    public DecorationParameters(
        DecorationPattern pattern,
        BandSurface surface,
        double depthMillimeters,
        int repeatCount,
        double spacingDegrees = 0d,
        bool symmetric = true,
        bool carriesGemstones = false,
        double gemstoneDiameterMillimeters = 0d)
    {
        if (!Enum.IsDefined(typeof(DecorationPattern), pattern))
            throw new DomainValidationException("The decoration pattern is unsupported.", nameof(pattern));
        if (!Enum.IsDefined(typeof(BandSurface), surface))
            throw new DomainValidationException("The band surface is unsupported.", nameof(surface));
        if (!Guard.IsFiniteValue(depthMillimeters) || depthMillimeters < 0.05d || depthMillimeters > 6d)
            throw new DomainValidationException("A decoration depth must be within [0.05, 6] mm.",
                nameof(depthMillimeters));
        if (repeatCount < 1 || repeatCount > MaximumRepeats)
            throw new DomainValidationException(
                $"A decoration repeats 1 to {MaximumRepeats} times.", nameof(repeatCount));
        if (!Guard.IsFiniteValue(spacingDegrees) || spacingDegrees < 0d || spacingDegrees > 180d)
            throw new DomainValidationException("A decoration spacing must be within [0, 180] degrees.",
                nameof(spacingDegrees));
        if (carriesGemstones && (!Guard.IsFiniteValue(gemstoneDiameterMillimeters) ||
                                 gemstoneDiameterMillimeters <= 0d || gemstoneDiameterMillimeters > 20d))
            throw new DomainValidationException(
                "A gemstone decoration requires a stone diameter within (0, 20] mm.",
                nameof(gemstoneDiameterMillimeters));

        Pattern = pattern;
        Surface = surface;
        DepthMillimeters = depthMillimeters;
        RepeatCount = repeatCount;
        SpacingDegrees = spacingDegrees;
        Symmetric = symmetric;
        CarriesGemstones = carriesGemstones;
        GemstoneDiameterMillimeters = gemstoneDiameterMillimeters;
    }

    public DecorationPattern Pattern { get; }
    public BandSurface Surface { get; }
    public double DepthMillimeters { get; }
    public int RepeatCount { get; }

    /// <summary>Zero means even distribution around the band.</summary>
    public double SpacingDegrees { get; }

    public bool Symmetric { get; }
    public bool CarriesGemstones { get; }
    public double GemstoneDiameterMillimeters { get; }

    public bool IsRaised => Pattern is DecorationPattern.Raised or DecorationPattern.RepeatedMotif;
    public bool IsEngraved => Pattern is DecorationPattern.Engraved or DecorationPattern.Recessed;
    public bool IsStoneSet => Pattern is DecorationPattern.DiamondSet or DecorationPattern.Pave
        or DecorationPattern.ChannelSet;

    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        // Reuse the constructor's invariant checks; fit to the actual band is checked by the builder.
        _ = new DecorationParameters(Pattern, Surface, DepthMillimeters, RepeatCount, SpacingDegrees,
            Symmetric, CarriesGemstones, GemstoneDiameterMillimeters);
        return Array.Empty<GeometryValidationIssue>();
    }

    public static DecorationParameters Default(DecorationPattern pattern = DecorationPattern.Engraved) =>
        new(pattern, BandSurface.Outer, 0.25d, 48, 0d, true,
            pattern is DecorationPattern.DiamondSet or DecorationPattern.Pave or DecorationPattern.ChannelSet,
            2d);
}
