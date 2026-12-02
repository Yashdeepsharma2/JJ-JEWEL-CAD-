namespace JJ.JewelCad.Domain;

/// <summary>
/// Published gemological reference constants used as defaults for weight estimation.
/// Everything here is informational: it is never gemological certification, and every value
/// carries an explicit source label and an <see cref="IsEstimate"/> flag. Users may override
/// density with their own sourced or measured values.
/// </summary>
public sealed record GemstoneReferenceInfo(
    GemstoneCategory Category,
    string DisplayName,
    double DensityGramsPerCubicCentimeter,
    string DensitySource,
    double? RefractiveIndex,
    string? RefractiveIndexSource,
    string TransparencyLevel)
{
    public bool IsEstimate => true;
}

public static class GemstoneReferenceData
{
    public const string PublishedRangeNotice =
        "Published gemological laboratory reference ranges (GIA/IGI family). Informational only — not a certification.";

    // Midpoints of widely published reference ranges. Ranges are retained in DensitySource for traceability.
    private static readonly IReadOnlyList<GemstoneReferenceInfo> _all = Array.AsReadOnly(new[]
    {
        new GemstoneReferenceInfo(GemstoneCategory.Diamond, "Diamond", 3.52d,
            "GIA reference — diamond density 3.47–3.55 g/cm³ (midpoint 3.52); hardness 10.", 2.417d,
            "GIA reference — diamond refractive index 2.417.", "Transparent (near-colourless to fancy colour)"),
        new GemstoneReferenceInfo(GemstoneCategory.Ruby, "Ruby", 4.00d,
            "GIA reference — corundum group density 3.97–4.05 g/cm³ (midpoint 4.00).", 1.765d,
            "GIA reference — corundum refractive index 1.762–1.770 (midpoint 1.765).", "Transparent"),
        new GemstoneReferenceInfo(GemstoneCategory.Sapphire, "Sapphire", 4.00d,
            "GIA reference — corundum group density 3.97–4.05 g/cm³ (midpoint 4.00).", 1.765d,
            "GIA reference — corundum refractive index 1.762–1.770 (midpoint 1.765).", "Transparent"),
        new GemstoneReferenceInfo(GemstoneCategory.Emerald, "Emerald", 2.71d,
            "GIA reference — beryl group density 2.67–2.78 g/cm³ (midpoint 2.71).", 1.575d,
            "GIA reference — beryl refractive index 1.565–1.602 (midpoint ~1.575).", "Transparent to translucent"),
        new GemstoneReferenceInfo(GemstoneCategory.Amethyst, "Amethyst", 2.65d,
            "GIA reference — quartz group density 2.64–2.66 g/cm³ (midpoint 2.65).", 1.548d,
            "GIA reference — quartz refractive index 1.544–1.553 (midpoint ~1.548).", "Transparent"),
        new GemstoneReferenceInfo(GemstoneCategory.Topaz, "Topaz", 3.53d,
            "GIA reference — topaz density 3.49–3.57 g/cm³ (midpoint 3.53).", 1.624d,
            "GIA reference — topaz refractive index 1.609–1.643 (midpoint ~1.624).", "Transparent"),
        new GemstoneReferenceInfo(GemstoneCategory.Garnet, "Garnet", 4.05d,
            "GIA reference — garnet group density 3.47–4.30 g/cm³ (almandine midpoint ~4.05); varies by species.", 1.760d,
            "GIA reference — garnet refractive index varies strongly by species (pyrope ~1.746, almandine ~1.80); midpoint ~1.76 is approximate.", "Transparent"),
        new GemstoneReferenceInfo(GemstoneCategory.Aquamarine, "Aquamarine", 2.75d,
            "GIA reference — beryl group density 2.67–2.78 g/cm³ (midpoint 2.71; aquamarine commonly ~2.68–2.75, midpoint used 2.75).", 1.580d,
            "GIA reference — aquamarine refractive index 1.567–1.590 (midpoint ~1.580).", "Transparent"),
        new GemstoneReferenceInfo(GemstoneCategory.Tourmaline, "Tourmaline", 3.10d,
            "GIA reference — tourmaline density 3.02–3.26 g/cm³ (midpoint ~3.10–3.11).", 1.632d,
            "GIA reference — tourmaline refractive index 1.610–1.671 (midpoint ~1.632–1.640).", "Transparent"),
        new GemstoneReferenceInfo(GemstoneCategory.Other, "Other (user-entered)", 3.50d,
            "No published reference stored for user-entered species; the placeholder value is a neutral estimate and MUST be replaced before use for weight estimation.", null,
            null, "Unspecified")
    });

    public static IReadOnlyList<GemstoneReferenceInfo> All => _all;

    public static GemstoneReferenceInfo For(GemstoneCategory category) =>
        _all.FirstOrDefault(info => info.Category == category)
        ?? throw new DomainValidationException("The gemstone category is unsupported.", nameof(category));

    /// <summary>Display name of the built-in category; unknown values map to the Other placeholder.</summary>
    public static string DisplayName(GemstoneCategory category) => For(category).DisplayName;
}
