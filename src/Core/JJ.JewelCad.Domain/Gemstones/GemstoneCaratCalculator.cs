namespace JJ.JewelCad.Domain;

/// <summary>
/// Carat-weight and density mathematics. Pure, deterministic, unit-tested — no I/O, no Rhino.
/// Rules: 1 metric carat = 0.2 g exactly; densities come from <see cref="GemstoneReferenceData"/>
/// (or a user-supplied, sourced value); estimates are always flagged, never presented as certified weights.
/// </summary>
public static class GemstoneCaratCalculator
{
    public const double GramsPerCarat = 0.2d;
    public const double MillimetersPerCubicCentimeter = 1000d; // 1 cm³ = 1000 mm³

    // Industry-standard approximate L×W×D coefficients (widely published by gemological laboratories and
    // appraisal references). These embed default per-shape proportions and are APPROXIMATE by construction.
    // They are used only when net geometry volume is unavailable, and results are always flagged approximate.
    private static readonly IReadOnlyDictionary<GemstoneShape, double> ShapeCoefficients =
        new Dictionary<GemstoneShape, double>
        {
            [GemstoneShape.Round] = 0.0061d,
            [GemstoneShape.Oval] = 0.0062d,
            [GemstoneShape.Princess] = 0.0083d,
            [GemstoneShape.Emerald] = 0.0080d,
            [GemstoneShape.Pear] = 0.0062d,
            [GemstoneShape.Marquise] = 0.0059d,
            [GemstoneShape.Cushion] = 0.0080d,
            [GemstoneShape.Radiant] = 0.0080d,
            [GemstoneShape.Heart] = 0.0059d,
            [GemstoneShape.Asscher] = 0.0083d,
            [GemstoneShape.Baguette] = 0.0080d,
            [GemstoneShape.Trillion] = 0.0057d,
            [GemstoneShape.Hexagonal] = 0.0080d,
            [GemstoneShape.Octagonal] = 0.0080d,
            [GemstoneShape.Custom] = 0.0061d // scaled by outline area fraction at calculation time
        };

    public static double GramsToCarats(double grams)
    {
        if (!Guard.IsFiniteValue(grams) || grams < 0d)
            throw new DomainValidationException("A weight in grams must be finite and non-negative.", nameof(grams));
        return grams / GramsPerCarat;
    }

    public static double CaratsToGrams(double carats)
    {
        if (!Guard.IsFiniteValue(carats) || carats < 0d)
            throw new DomainValidationException("A weight in carats must be finite and non-negative.", nameof(carats));
        return carats * GramsPerCarat;
    }

    public static double VolumeToGrams(double volumeCubicMillimeters, double densityGramsPerCubicCentimeter)
    {
        if (!Guard.IsFiniteValue(volumeCubicMillimeters) || volumeCubicMillimeters <= 0d)
            throw new DomainValidationException("A volume must be finite and greater than zero.", nameof(volumeCubicMillimeters));
        if (!Guard.IsFiniteValue(densityGramsPerCubicCentimeter) || densityGramsPerCubicCentimeter <= 0d || densityGramsPerCubicCentimeter > 25d)
            throw new DomainValidationException("Density must be finite and within (0, 25] g/cm³.", nameof(densityGramsPerCubicCentimeter));
        return volumeCubicMillimeters / MillimetersPerCubicCentimeter * densityGramsPerCubicCentimeter;
    }

    /// <summary>Best-effort estimate from a measured/generated net volume (cubic mm).</summary>
    public static GemstoneCaratEstimate FromGeometryVolume(
        double volumeCubicMillimeters,
        GemstoneCategory category,
        GemstoneDimensions dimensions,
        double? userDensityGramsPerCubicCentimeter = null,
        string? userDensitySource = null)
    {
        ValidateDimensions(dimensions);
        var (density, source, isEstimate) = ResolveDensity(category, userDensityGramsPerCubicCentimeter, userDensitySource);
        var warnings = new List<string>
        {
            "Estimated from solid volume and an approximate density. Not a gemological certification."
        };
        var grams = VolumeToGrams(volumeCubicMillimeters, density);
        return new GemstoneCaratEstimate(
            CaratEstimateMethod.GeometryVolume,
            volumeCubicMillimeters,
            density,
            source,
            isEstimate,
            grams,
            grams / GramsPerCarat,
            dimensions.LengthToWidthRatio,
            IsApproximation: true,
            "Net Rhino solid volume × density ÷ 0.2 g/ct.",
            warnings);
    }

    /// <summary>Fallback estimate using the published L×W×D×coefficient formula (approximate by construction).</summary>
    public static GemstoneCaratEstimate FromDimensions(
        GemstoneDefinition definition,
        double? userDensityGramsPerCubicCentimeter = null,
        string? userDensitySource = null,
        IReadOnlyList<OutlinePoint>? customOutline = null)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (!definition.Validate().IsValid) throw new DomainValidationException("A structurally valid gemstone definition is required before dimension-based estimation.");
        if (definition.Category != GemstoneCategory.Diamond)
            throw new DomainValidationException("Dimension-only coefficients are not qualified for this gemstone species. Supply net geometry volume with sourced density or record a measured weight.");
        var dimensions = definition.Dimensions;
        ValidateDimensions(dimensions);
        var depthMillimeters = definition.DerivedHeightMillimeters;
        var coefficient = ShapeCoefficients[definition.Shape];
        if (definition.Shape == GemstoneShape.Custom)
        {
            var outline = customOutline ?? definition.CustomOutline
                ?? throw new DomainValidationException("A custom outline is required for a custom-shape estimate.", nameof(customOutline));
            var area = GemstoneOutline.ComputeAreaSquareMillimeters(GemstoneOutline.ValidateCustom(outline));
            var bounding = dimensions.LengthMillimeters * dimensions.WidthMillimeters;
            var areaFraction = bounding > 0d ? area / bounding : 0d;
            // Scale the round-brilliant coefficient by how much of the bounding rectangle the outline fills.
            coefficient = 0.0061d * (areaFraction / (Math.PI / 4d));
        }

        var carats = dimensions.LengthMillimeters * dimensions.WidthMillimeters * depthMillimeters * coefficient;
        var (density, source, isEstimate) = ResolveDensity(definition.Category, userDensityGramsPerCubicCentimeter, userDensitySource);
        var warnings = new List<string>
        {
            "Estimated with the L×W×D coefficient formula — an approximation that assumes standard proportions.",
            "Not a gemological certification. Use the generated solid volume when available for the most reliable figure."
        };
        if (isEstimate)
            warnings.Add("Density is a published midpoint, not a measured value for this specific stone.");

        var grams = carats * GramsPerCarat;
        var impliedVolume = grams / density * MillimetersPerCubicCentimeter;
        return new GemstoneCaratEstimate(
            CaratEstimateMethod.DimensionFormula,
            impliedVolume,
            density,
            source,
            isEstimate,
            grams,
            carats,
            dimensions.LengthToWidthRatio,
            IsApproximation: true,
            $"Length × width × derived depth ({depthMillimeters:0.###} mm) × shape coefficient {coefficient:0.0000} (result in ct).",
            warnings);
    }

    /// <summary>Records a user-supplied certified/measured weight. Never re-derives it from geometry.</summary>
    public static GemstoneCaratEstimate FromRecordedWeight(double carats, GemstoneCategory category, GemstoneDimensions dimensions)
    {
        ValidateDimensions(dimensions);
        if (!Guard.IsFiniteValue(carats) || carats <= 0d || carats > 300d)
            throw new DomainValidationException("A recorded carat weight must be finite and within (0, 300] ct.", nameof(carats));
        var reference = GemstoneReferenceData.For(category);
        return new GemstoneCaratEstimate(
            CaratEstimateMethod.RecordedWeight,
            0d,
            reference.DensityGramsPerCubicCentimeter,
            reference.DensitySource + " (reference only — not used to compute the recorded weight)",
            IsDensityEstimate: true,
            CaratsToGrams(carats),
            carats,
            dimensions.LengthToWidthRatio,
            IsApproximation: false,
            "Recorded user-entered weight (e.g. from a laboratory certificate or scale). Stored as entered; not derived or certified by this application.",
            new List<string> { "The recorded weight is only as reliable as its source. This application does not certify stones." });
    }

    private static void ValidateDimensions(GemstoneDimensions dimensions)
    {
        if (dimensions is null) throw new DomainValidationException("Gemstone dimensions are required.");
        // Public record constructors/deserializers can bypass the validated factory.
        _ = GemstoneDimensions.FromMillimeters(dimensions.LengthMillimeters, dimensions.WidthMillimeters, dimensions.HeightMillimeters);
    }

    private static (double Density, string Source, bool IsEstimate) ResolveDensity(
        GemstoneCategory category, double? userDensity, string? userSource)
    {
        if (userDensity is { } d)
        {
            if (!Guard.IsFiniteValue(d) || d <= 0d || d > 25d)
                throw new DomainValidationException("A user-supplied density must be finite and within (0, 25] g/cm³.", nameof(userDensity));
            if ((userSource is null || string.IsNullOrWhiteSpace(userSource)))
                throw new DomainValidationException("A user-supplied density requires its source to be recorded.", nameof(userSource));
            return (d, userSource.Trim(), IsEstimate: false);
        }
        if (category == GemstoneCategory.Other)
            throw new DomainValidationException("Unknown gemstone species requires an explicit sourced density; placeholder reference density cannot be used for weight estimation.");
        var reference = GemstoneReferenceData.For(category);
        return (reference.DensityGramsPerCubicCentimeter, reference.DensitySource, IsEstimate: true);
    }
}
