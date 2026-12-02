namespace JJ.JewelCad.Domain;

/// <summary>
/// Facet-count arrangement for one cut family. Counts are configurable but constrained by the
/// active <see cref="GemstoneCutProfile"/>; non-symmetric arrangements are rejected for the
/// brilliant families so the generated mesh stays valid.
/// </summary>
public sealed record FacetArrangement(
    int MainFacetCount,
    int StarFacetCount,
    int BezelFacetCount,
    int UpperGirdleFacetCount,
    int LowerGirdleFacetCount,
    int CuletFacetCount)
{
    public static FacetArrangement RoundBrilliantDefault { get; } = new(8, 8, 8, 16, 16, 1);
    public static FacetArrangement StepCutDefault { get; } = new(8, 0, 0, 0, 0, 0);
    public static FacetArrangement MixedCutDefault { get; } = new(8, 8, 8, 8, 8, 1);
    public static FacetArrangement RoseCutDefault { get; } = new(0, 0, 0, 0, 0, 0);
    public static FacetArrangement SingleCutDefault { get; } = new(0, 0, 8, 0, 0, 1);
    public static FacetArrangement CabochonDefault { get; } = new(0, 0, 0, 0, 0, 0);

    public static FacetArrangement For(GemstoneCut cut) => cut switch
    {
        GemstoneCut.RoundBrilliant => RoundBrilliantDefault,
        GemstoneCut.StepCut => StepCutDefault,
        GemstoneCut.MixedCut => MixedCutDefault,
        GemstoneCut.RoseCut => RoseCutDefault,
        GemstoneCut.SingleCut => SingleCutDefault,
        GemstoneCut.Cabochon => CabochonDefault,
        _ => throw new DomainValidationException("The gemstone cut is unsupported.", nameof(cut))
    };
}

/// <summary>
/// Per-cut-family parameter limits and defaults. The engine never assumes one universal standard:
/// each cut family carries its own envelope, and user values outside an envelope are rejected with
/// explicit, user-visible errors rather than silently clamped.
/// </summary>
public sealed record GemstoneCutProfile(
    GemstoneCut Cut,
    double TablePercentageDefault, double TablePercentageMin, double TablePercentageMax,
    double CrownHeightPercentageDefault, double CrownHeightPercentageMin, double CrownHeightPercentageMax,
    double CrownAngleDegreesDefault, double CrownAngleDegreesMin, double CrownAngleDegreesMax,
    double PavilionDepthPercentageDefault, double PavilionDepthPercentageMin, double PavilionDepthPercentageMax,
    double PavilionAngleDegreesDefault, double PavilionAngleDegreesMin, double PavilionAngleDegreesMax,
    double GirdleThicknessPercentageDefault, double GirdleThicknessPercentageMin, double GirdleThicknessPercentageMax,
    double CuletPercentageDefault, double CuletPercentageMin, double CuletPercentageMax,
    double TotalDepthPercentageMin, double TotalDepthPercentageMax,
    double LengthToWidthRatioMin, double LengthToWidthRatioMax,
    double ReferenceMaterialDensityGramsPerCubicCentimeter)
{
    public GemstoneCutParameters CreateDefaults() => new(
        TablePercentageDefault, CrownHeightPercentageDefault, CrownAngleDegreesDefault,
        PavilionDepthPercentageDefault, PavilionAngleDegreesDefault,
        GirdleThicknessPercentageDefault, CuletPercentageDefault,
        FacetArrangement.For(Cut));
}

public static class GemstoneCutProfiles
{
    // Defaults are GIA-family "excellent" reference envelopes, widened slightly for engineering freedom.
    // They are starting points, not gemological certification standards.
    public static readonly GemstoneCutProfile RoundBrilliant = new(
        GemstoneCut.RoundBrilliant,
        TablePercentageDefault: 57d, TablePercentageMin: 50d, TablePercentageMax: 68d,
        CrownHeightPercentageDefault: 15d, CrownHeightPercentageMin: 9d, CrownHeightPercentageMax: 20d,
        CrownAngleDegreesDefault: 34.5d, CrownAngleDegreesMin: 25d, CrownAngleDegreesMax: 40d,
        PavilionDepthPercentageDefault: 43d, PavilionDepthPercentageMin: 38d, PavilionDepthPercentageMax: 48d,
        PavilionAngleDegreesDefault: 40.8d, PavilionAngleDegreesMin: 36d, PavilionAngleDegreesMax: 45d,
        GirdleThicknessPercentageDefault: 3d, GirdleThicknessPercentageMin: 1d, GirdleThicknessPercentageMax: 6d,
        CuletPercentageDefault: 0d, CuletPercentageMin: 0d, CuletPercentageMax: 15d,
        TotalDepthPercentageMin: 54d, TotalDepthPercentageMax: 66d,
        LengthToWidthRatioMin: 1d, LengthToWidthRatioMax: 1d,
        ReferenceMaterialDensityGramsPerCubicCentimeter: 3.52d);

    public static readonly GemstoneCutProfile StepCut = new(
        GemstoneCut.StepCut,
        TablePercentageDefault: 66d, TablePercentageMin: 55d, TablePercentageMax: 80d,
        CrownHeightPercentageDefault: 12d, CrownHeightPercentageMin: 7d, CrownHeightPercentageMax: 17d,
        CrownAngleDegreesDefault: 14d, CrownAngleDegreesMin: 5d, CrownAngleDegreesMax: 25d,
        PavilionDepthPercentageDefault: 46d, PavilionDepthPercentageMin: 38d, PavilionDepthPercentageMax: 55d,
        PavilionAngleDegreesDefault: 44d, PavilionAngleDegreesMin: 35d, PavilionAngleDegreesMax: 52d,
        GirdleThicknessPercentageDefault: 3d, GirdleThicknessPercentageMin: 1d, GirdleThicknessPercentageMax: 6d,
        CuletPercentageDefault: 0d, CuletPercentageMin: 0d, CuletPercentageMax: 10d,
        TotalDepthPercentageMin: 56d, TotalDepthPercentageMax: 70d,
        LengthToWidthRatioMin: 1d, LengthToWidthRatioMax: 3d,
        ReferenceMaterialDensityGramsPerCubicCentimeter: 2.71d);

    public static readonly GemstoneCutProfile MixedCut = new(
        GemstoneCut.MixedCut,
        TablePercentageDefault: 60d, TablePercentageMin: 52d, TablePercentageMax: 70d,
        CrownHeightPercentageDefault: 14d, CrownHeightPercentageMin: 9d, CrownHeightPercentageMax: 19d,
        CrownAngleDegreesDefault: 25d, CrownAngleDegreesMin: 15d, CrownAngleDegreesMax: 35d,
        PavilionDepthPercentageDefault: 43d, PavilionDepthPercentageMin: 37d, PavilionDepthPercentageMax: 48d,
        PavilionAngleDegreesDefault: 40.5d, PavilionAngleDegreesMin: 35d, PavilionAngleDegreesMax: 45d,
        GirdleThicknessPercentageDefault: 3d, GirdleThicknessPercentageMin: 1d, GirdleThicknessPercentageMax: 6d,
        CuletPercentageDefault: 0d, CuletPercentageMin: 0d, CuletPercentageMax: 10d,
        TotalDepthPercentageMin: 54d, TotalDepthPercentageMax: 68d,
        LengthToWidthRatioMin: 1d, LengthToWidthRatioMax: 3d,
        ReferenceMaterialDensityGramsPerCubicCentimeter: 3.52d);

    public static readonly GemstoneCutProfile RoseCut = new(
        GemstoneCut.RoseCut,
        TablePercentageDefault: 0d, TablePercentageMin: 0d, TablePercentageMax: 0d, // no table facet
        CrownHeightPercentageDefault: 28d, CrownHeightPercentageMin: 16d, CrownHeightPercentageMax: 45d,
        CrownAngleDegreesDefault: 45d, CrownAngleDegreesMin: 25d, CrownAngleDegreesMax: 60d,
        PavilionDepthPercentageDefault: 0d, PavilionDepthPercentageMin: 0d, PavilionDepthPercentageMax: 0d, // flat base
        PavilionAngleDegreesDefault: 0d, PavilionAngleDegreesMin: 0d, PavilionAngleDegreesMax: 0d,
        GirdleThicknessPercentageDefault: 3d, GirdleThicknessPercentageMin: 1d, GirdleThicknessPercentageMax: 6d,
        CuletPercentageDefault: 0d, CuletPercentageMin: 0d, CuletPercentageMax: 0d,
        TotalDepthPercentageMin: 18d, TotalDepthPercentageMax: 50d,
        LengthToWidthRatioMin: 1d, LengthToWidthRatioMax: 3d,
        ReferenceMaterialDensityGramsPerCubicCentimeter: 3.52d);

    public static readonly GemstoneCutProfile SingleCut = new(
        GemstoneCut.SingleCut,
        TablePercentageDefault: 50d, TablePercentageMin: 35d, TablePercentageMax: 62d,
        CrownHeightPercentageDefault: 14d, CrownHeightPercentageMin: 8d, CrownHeightPercentageMax: 20d,
        CrownAngleDegreesDefault: 28d, CrownAngleDegreesMin: 15d, CrownAngleDegreesMax: 37d,
        PavilionDepthPercentageDefault: 38d, PavilionDepthPercentageMin: 30d, PavilionDepthPercentageMax: 46d,
        PavilionAngleDegreesDefault: 38d, PavilionAngleDegreesMin: 30d, PavilionAngleDegreesMax: 45d,
        GirdleThicknessPercentageDefault: 3d, GirdleThicknessPercentageMin: 1d, GirdleThicknessPercentageMax: 6d,
        CuletPercentageDefault: 0d, CuletPercentageMin: 0d, CuletPercentageMax: 15d,
        TotalDepthPercentageMin: 42d, TotalDepthPercentageMax: 62d,
        LengthToWidthRatioMin: 1d, LengthToWidthRatioMax: 3d,
        ReferenceMaterialDensityGramsPerCubicCentimeter: 3.52d);

    public static readonly GemstoneCutProfile Cabochon = new(
        GemstoneCut.Cabochon,
        TablePercentageDefault: 0d, TablePercentageMin: 0d, TablePercentageMax: 0d,
        CrownHeightPercentageDefault: 35d, CrownHeightPercentageMin: 20d, CrownHeightPercentageMax: 60d,
        CrownAngleDegreesDefault: 90d, CrownAngleDegreesMin: 90d, CrownAngleDegreesMax: 90d, // smooth dome
        PavilionDepthPercentageDefault: 30d, PavilionDepthPercentageMin: 10d, PavilionDepthPercentageMax: 45d,
        PavilionAngleDegreesDefault: 90d, PavilionAngleDegreesMin: 90d, PavilionAngleDegreesMax: 90d, // rounded or flat base
        GirdleThicknessPercentageDefault: 2d, GirdleThicknessPercentageMin: 0.5d, GirdleThicknessPercentageMax: 8d,
        CuletPercentageDefault: 0d, CuletPercentageMin: 0d, CuletPercentageMax: 0d,
        TotalDepthPercentageMin: 25d, TotalDepthPercentageMax: 95d,
        LengthToWidthRatioMin: 1d, LengthToWidthRatioMax: 3d,
        ReferenceMaterialDensityGramsPerCubicCentimeter: 3.52d);

    public static GemstoneCutProfile For(GemstoneCut cut) => cut switch
    {
        GemstoneCut.RoundBrilliant => RoundBrilliant,
        GemstoneCut.StepCut => StepCut,
        GemstoneCut.MixedCut => MixedCut,
        GemstoneCut.RoseCut => RoseCut,
        GemstoneCut.SingleCut => SingleCut,
        GemstoneCut.Cabochon => Cabochon,
        _ => throw new DomainValidationException("The gemstone cut is unsupported.", nameof(cut))
    };

    public static IReadOnlyList<GemstoneCutProfile> All { get; } = Array.AsReadOnly(new[]
    { RoundBrilliant, StepCut, MixedCut, RoseCut, SingleCut, Cabochon });
}

/// <summary>
/// One concrete, user-editable cut parameter set. Instances are immutable; edits create new instances
/// (the WPF panel rebuilds the object on every accepted change — see the ring-design pattern).
/// </summary>
public sealed record GemstoneCutParameters(
    double TablePercentage,
    double CrownHeightPercentage,
    double CrownAngleDegrees,
    double PavilionDepthPercentage,
    double PavilionAngleDegrees,
    double GirdleThicknessPercentage,
    double CuletPercentage,
    FacetArrangement Facets)
{
    /// <summary>Overall depth as a percentage of the girdle diameter/width axis (crown + girdle + pavilion; rose/cabochon have no pavilion cone).</summary>
    public double TotalDepthPercentage => CrownHeightPercentage + GirdleThicknessPercentage + PavilionDepthPercentage;
}
