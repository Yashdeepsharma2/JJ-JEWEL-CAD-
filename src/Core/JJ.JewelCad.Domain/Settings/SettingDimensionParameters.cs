namespace JJ.JewelCad.Domain;

/// <summary>
/// Shared dimensional envelope for every setting family. All values are millimetres (or degrees) and are
/// validated against physically sane bounds so a hostile or typo'd value can never reach the generator.
/// </summary>
public sealed record SettingDimensions
{
    public const double MaximumMillimeters = 200d;
    public const double MinimumMillimeters = 0.01d;

    public SettingDimensions(
        double wallThickness,
        double height,
        double clearance,
        double tolerance,
        double baseThickness)
    {
        WallThickness = GuardDimension(wallThickness, nameof(wallThickness));
        Height = GuardDimension(height, nameof(height));
        Clearance = GuardDimension(clearance, nameof(clearance), allowZero: true);
        Tolerance = GuardDimension(tolerance, nameof(tolerance), allowZero: true);
        BaseThickness = GuardDimension(baseThickness, nameof(baseThickness));
    }

    /// <summary>Radial metal thickness around the stone (0.2 mm is a typical fine-jewellery minimum).</summary>
    public double WallThickness { get; }

    /// <summary>Overall setting height above the seat plane.</summary>
    public double Height { get; }

    /// <summary>Nominal gap between stone and metal. Never negative; zero means "touching by design".</summary>
    public double Clearance { get; }

    /// <summary>Manufacturing tolerance added to the clearance for seat cut-outs.</summary>
    public double Tolerance { get; }

    /// <summary>Thickness of the base plate or channel floor.</summary>
    public double BaseThickness { get; }

    /// <summary>Effective gap the generator must reserve between stone surface and metal.</summary>
    public double EffectiveGap => Clearance + Tolerance;

    public static SettingDimensions Classic { get; } = new(0.9d, 3.2d, 0.05d, 0.02d, 1.0d);

    private static double GuardDimension(double value, string parameterName, bool allowZero = false)
    {
        if (!Guard.IsFiniteValue(value) || value < (allowZero ? 0d : MinimumMillimeters) || value > MaximumMillimeters)
            throw new DomainValidationException(
                allowZero
                    ? $"Setting dimension '{parameterName}' must be finite and within [0, {MaximumMillimeters}] mm."
                    : $"Setting dimension '{parameterName}' must be finite and within ({MinimumMillimeters}, {MaximumMillimeters}] mm.",
                parameterName);
        return value;
    }
}

/// <summary>
/// One prong's independent dimensions. Counts are resolved by the prong configuration; these values describe
/// each individual prong so a per-prong override remains possible in the future without changing the schema.
/// </summary>
public sealed record ProngDimensions(
    double DiameterMillimeters,
    double BaseDiameterMillimeters,
    double HeightAboveGirdleMillimeters,
    double AngleDegrees,
    double TipLengthMillimeters)
{
    public static ProngDimensions Default { get; } = new(0.8d, 1.1d, 2.4d, 12d, 0.45d);

    public ProngDimensions Validated()
    {
        GuardRange(DiameterMillimeters, 0.15d, 4d, nameof(DiameterMillimeters), "prong diameter");
        GuardRange(BaseDiameterMillimeters, 0.2d, 6d, nameof(BaseDiameterMillimeters), "prong base diameter");
        GuardRange(HeightAboveGirdleMillimeters, 0.2d, 12d, nameof(HeightAboveGirdleMillimeters), "prong height");
        GuardRange(AngleDegrees, -45d, 60d, nameof(AngleDegrees), "prong angle", allowZero: true);
        GuardRange(TipLengthMillimeters, 0.05d, 3d, nameof(TipLengthMillimeters), "prong tip length");
        if (BaseDiameterMillimeters < DiameterMillimeters * 0.5d)
            throw new DomainValidationException("A prong base cannot be less than half the prong diameter.", nameof(BaseDiameterMillimeters));
        return this;
    }

    internal static void GuardRange(double value, double minimum, double maximum, string parameterName, string label, bool allowZero = false)
    {
        if (!Guard.IsFiniteValue(value) || value < minimum || value > maximum || (allowZero is false && value <= minimum && minimum <= 0d))
            throw new DomainValidationException($"{label} must be finite and within [{minimum}, {maximum}].", parameterName);
    }
}

/// <summary>
/// Fully describes how the stone and the metal meet. The seat engine derives concrete geometry from this and
/// from the stone's actual outline, so nothing here is a screen-space approximation.
/// </summary>
public sealed record StoneSeatParameters(
    StoneSeatMode Mode,
    double SeatDepthMillimeters,
    double BearingWidthMillimeters,
    double GirdleOverlapMillimeters,
    bool AddReliefCutout)
{
    public static StoneSeatParameters DefaultFor(StoneSeatMode mode) => mode switch
    {
        StoneSeatMode.FullBezel => new StoneSeatParameters(mode, 0.7d, 0.35d, 0.05d, AddReliefCutout: false),
        StoneSeatMode.ChannelGroove => new StoneSeatParameters(mode, 0.45d, 0.3d, 0.05d, AddReliefCutout: true),
        StoneSeatMode.PressureContact => new StoneSeatParameters(mode, 0.35d, 0.2d, 0.02d, AddReliefCutout: false),
        _ => new StoneSeatParameters(mode, 0.6d, 0.3d, 0.05d, AddReliefCutout: true)
    };

    public StoneSeatParameters Validated()
    {
        if (!Enum.IsDefined(typeof(StoneSeatMode), Mode))
            throw new DomainValidationException("The stone seat mode is unsupported.", nameof(Mode));
        ProngDimensions.GuardRange(SeatDepthMillimeters, 0.05d, 4d, nameof(SeatDepthMillimeters), "seat depth");
        ProngDimensions.GuardRange(BearingWidthMillimeters, 0.05d, 3d, nameof(BearingWidthMillimeters), "bearing width");
        ProngDimensions.GuardRange(GirdleOverlapMillimeters, 0d, 0.5d, nameof(GirdleOverlapMillimeters), "girdle overlap", allowZero: true);
        return this;
    }
}
