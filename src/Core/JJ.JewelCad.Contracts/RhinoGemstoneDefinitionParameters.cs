namespace JJ.JewelCad.Contracts;

/// <summary>
/// Closed typed gemstone-definition payload for the Phase 07 `gemstone.operation.execute` operation.
/// Every physical value is a plain number with an explicit unit; there is no free-text parameter bag,
/// no path, and no command text anywhere in this shape. Deliberately named apart from the Phase 06
/// stone-sizing DTO <see cref="RhinoGemstoneParameters"/> used inside ring design arrangements.
/// </summary>
public sealed class RhinoGemstoneDefinitionParameters
{
    public const int MaximumCustomOutlinePoints = 256;
    public const double MaximumDimensionMillimeters = 80d;

    public RhinoGemstoneDefinitionParameters(
        RhinoGemstoneCategoryKind category,
        RhinoGemstoneShapeKind shape,
        RhinoGemstoneCutKind cut,
        string displayName,
        double lengthMillimeters,
        double widthMillimeters,
        double heightMillimeters,
        RhinoGemstoneCutParameters cutParameters,
        string? materialPresetId,
        double[]? customOutlineX = null,
        double[]? customOutlineY = null,
        int parameterVersion = 1)
    {
        Category = category;
        Shape = shape;
        Cut = cut;
        DisplayName = displayName;
        LengthMillimeters = lengthMillimeters;
        WidthMillimeters = widthMillimeters;
        HeightMillimeters = heightMillimeters;
        CutParameters = cutParameters;
        MaterialPresetId = materialPresetId;
        CustomOutlineX = customOutlineX is null ? null : (double[])customOutlineX.Clone();
        CustomOutlineY = customOutlineY is null ? null : (double[])customOutlineY.Clone();
        ParameterVersion = parameterVersion;
    }

    public RhinoGemstoneCategoryKind Category { get; }
    public RhinoGemstoneShapeKind Shape { get; }
    public RhinoGemstoneCutKind Cut { get; }
    public string DisplayName { get; }
    public double LengthMillimeters { get; }
    public double WidthMillimeters { get; }
    public double HeightMillimeters { get; }
    public RhinoGemstoneCutParameters CutParameters { get; }
    public string? MaterialPresetId { get; }
    public double[]? CustomOutlineX { get; }
    public double[]? CustomOutlineY { get; }
    public int ParameterVersion { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoGemstoneCategoryKind), Category))
            return "Gemstone category is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoGemstoneShapeKind), Shape))
            return "Gemstone shape is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoGemstoneCutKind), Cut))
            return "Gemstone cut is unsupported.";
        if ((DisplayName is null || string.IsNullOrWhiteSpace(DisplayName)) || DisplayName.Length > 160 || DisplayName.Any(char.IsControl))
            return "Gemstone display name must be 1 to 160 characters without control characters.";
        if (!IsDimension(LengthMillimeters) || !IsDimension(WidthMillimeters) || !IsDimension(HeightMillimeters))
            return "Gemstone dimensions must be finite and within (0, 80] mm.";
        var cutError = CutParameters?.Validate();
        if (cutError is not null) return cutError;
        if (MaterialPresetId is { Length: > 80 })
            return "The material preset identifier is too long.";

        if (Shape == RhinoGemstoneShapeKind.Custom)
        {
            if (CustomOutlineX is null || CustomOutlineY is null || CustomOutlineX.Length != CustomOutlineY.Length ||
                CustomOutlineX.Length is < 3 or > MaximumCustomOutlinePoints)
                return "A custom gemstone shape requires 3 to 256 matched outline X/Y points.";
            for (var index = 0; index < CustomOutlineX.Length; index++)
                if (!IsFinite(CustomOutlineX[index]) || !IsFinite(CustomOutlineY[index]) ||
                    Math.Abs(CustomOutlineX[index]) > 200d || Math.Abs(CustomOutlineY[index]) > 200d)
                    return "A custom outline point is outside the supported bounds.";
        }
        else if (CustomOutlineX is not null || CustomOutlineY is not null)
        {
            return "Only the Custom shape accepts outline points.";
        }

        if (ParameterVersion < 1 || ParameterVersion > 1000)
            return "Gemstone parameter version must be between 1 and 1000.";
        return null;
    }

    private static bool IsDimension(double value) => IsFinite(value) && value > 0d && value <= MaximumDimensionMillimeters;
    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}

/// <summary>Closed cut-parameter payload. Facet counts are integers; everything else is a percentage or an angle.</summary>
public sealed class RhinoGemstoneCutParameters
{
    public RhinoGemstoneCutParameters(
        double tablePercentage,
        double crownHeightPercentage,
        double crownAngleDegrees,
        double pavilionDepthPercentage,
        double pavilionAngleDegrees,
        double girdleThicknessPercentage,
        double culetPercentage,
        RhinoGemstoneFacetArrangement facets)
    {
        TablePercentage = tablePercentage;
        CrownHeightPercentage = crownHeightPercentage;
        CrownAngleDegrees = crownAngleDegrees;
        PavilionDepthPercentage = pavilionDepthPercentage;
        PavilionAngleDegrees = pavilionAngleDegrees;
        GirdleThicknessPercentage = girdleThicknessPercentage;
        CuletPercentage = culetPercentage;
        Facets = facets;
    }

    public double TablePercentage { get; }
    public double CrownHeightPercentage { get; }
    public double CrownAngleDegrees { get; }
    public double PavilionDepthPercentage { get; }
    public double PavilionAngleDegrees { get; }
    public double GirdleThicknessPercentage { get; }
    public double CuletPercentage { get; }
    public RhinoGemstoneFacetArrangement Facets { get; }

    public string? Validate()
    {
        if (!IsPercentage(TablePercentage, allowZero: true, maximum: 100d)) return "Table percentage must be within [0, 100].";
        if (!IsPercentage(CrownHeightPercentage, allowZero: true, maximum: 100d)) return "Crown height percentage must be within [0, 100].";
        if (!IsPercentage(PavilionDepthPercentage, allowZero: true, maximum: 100d)) return "Pavilion depth percentage must be within [0, 100].";
        if (!IsPercentage(GirdleThicknessPercentage, allowZero: true, maximum: 100d)) return "Girdle thickness percentage must be within [0, 100].";
        if (!IsPercentage(CuletPercentage, allowZero: true, maximum: 100d)) return "Culet percentage must be within [0, 100].";
        if (!IsFinite(CrownAngleDegrees) || CrownAngleDegrees < 0d || CrownAngleDegrees > 90d) return "Crown angle must be within [0, 90] degrees.";
        if (!IsFinite(PavilionAngleDegrees) || PavilionAngleDegrees < 0d || PavilionAngleDegrees > 90d) return "Pavilion angle must be within [0, 90] degrees.";
        return Facets?.Validate();
    }

    private static bool IsPercentage(double value, bool allowZero, double maximum) =>
        IsFinite(value) && (allowZero ? value >= 0d : value > 0d) && value <= maximum;

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}

/// <summary>Closed facet-count payload. Counts are bounded small integers; zero means "not present".</summary>
public sealed class RhinoGemstoneFacetArrangement
{
    public RhinoGemstoneFacetArrangement(int mainFacetCount, int starFacetCount, int bezelFacetCount,
        int upperGirdleFacetCount, int lowerGirdleFacetCount, int culetFacetCount)
    {
        MainFacetCount = mainFacetCount;
        StarFacetCount = starFacetCount;
        BezelFacetCount = bezelFacetCount;
        UpperGirdleFacetCount = upperGirdleFacetCount;
        LowerGirdleFacetCount = lowerGirdleFacetCount;
        CuletFacetCount = culetFacetCount;
    }

    public int MainFacetCount { get; }
    public int StarFacetCount { get; }
    public int BezelFacetCount { get; }
    public int UpperGirdleFacetCount { get; }
    public int LowerGirdleFacetCount { get; }
    public int CuletFacetCount { get; }

    public string? Validate() => Counts().All(count => count is >= 0 and <= 48)
        ? null
        : "Every facet count must be within [0, 48].";

    internal IEnumerable<int> Counts()
    {
        yield return MainFacetCount;
        yield return StarFacetCount;
        yield return BezelFacetCount;
        yield return UpperGirdleFacetCount;
        yield return LowerGirdleFacetCount;
        yield return CuletFacetCount;
    }
}
