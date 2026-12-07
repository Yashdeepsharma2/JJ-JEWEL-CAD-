namespace JJ.JewelCad.Domain;

/// <summary>
/// Appearance preset for one gemstone species. COLOUR AND GLOSS VALUES ARE RENDER HINTS ONLY —
/// they are illustrative, not measured spectral data, and carry no optical simulation promise.
/// Geometry and appearance are fully separable: changing a preset never rebuilds the gem.
/// </summary>
public sealed record GemstoneMaterialPreset(
    string Id,
    string Name,
    GemstoneCategory Category,
    string BaseColourHex,
    double Transparency,
    double? RefractiveIndex,
    string? RefractiveIndexSource,
    double Gloss,
    double Metallic,
    string Notes)
{
    public static string NormaliseColourHex(string colourHex)
    {
        if ((colourHex is null || string.IsNullOrWhiteSpace(colourHex)))
            throw new DomainValidationException("A colour hex value is required.", nameof(colourHex));
        var trimmed = colourHex.Trim();
        if (trimmed.Length > 0 && trimmed[0] == '#') trimmed = trimmed.Substring(1);
        if (trimmed.Length != 6 || !trimmed.All(Uri.IsHexDigit))
            throw new DomainValidationException("A colour hex value must be '#RRGGBB'.", nameof(colourHex));
        return "#" + trimmed.ToUpperInvariant();
    }

    public GemstoneMaterialPreset Validated()
    {
        if (!Enum.IsDefined(typeof(GemstoneCategory), Category))
            throw new DomainValidationException("The material preset category is unsupported.", nameof(Category));
        _ = NormaliseColourHex(BaseColourHex);
        if (!Guard.IsFiniteValue(Transparency) || Transparency is < 0d or > 1d)
            throw new DomainValidationException("Transparency must be within [0, 1].", nameof(Transparency));
        if (!Guard.IsFiniteValue(Gloss) || Gloss is < 0d or > 1d)
            throw new DomainValidationException("Gloss must be within [0, 1].", nameof(Gloss));
        if (!Guard.IsFiniteValue(Metallic) || Metallic is < 0d or > 1d)
            throw new DomainValidationException("Metallic must be within [0, 1].", nameof(Metallic));
        if (RefractiveIndex is { } ri && (!Guard.IsFiniteValue(ri) || ri <= 1d || ri > 4d))
            throw new DomainValidationException("Refractive index must be finite and within (1, 4].", nameof(RefractiveIndex));
        if ((Id is null || string.IsNullOrWhiteSpace(Id)) || Id.Length > 80)
            throw new DomainValidationException("A material preset requires a bounded identifier.", nameof(Id));
        if ((Name is null || string.IsNullOrWhiteSpace(Name)) || Name.Length > 80)
            throw new DomainValidationException("A material preset requires a bounded name.", nameof(Name));
        return this with { BaseColourHex = NormaliseColourHex(BaseColourHex) };
    }
}

/// <summary>Built-in material presets. Colours are illustrative render hints; RI values carry GIA-family reference sources.</summary>
public static class GemstoneMaterialPresets
{
    public const string DiamondId = "jj.material.diamond";
    public const string RubyId = "jj.material.ruby";
    public const string SapphireId = "jj.material.sapphire";
    public const string EmeraldId = "jj.material.emerald";
    public const string AmethystId = "jj.material.amethyst";
    public const string TopazId = "jj.material.topaz";
    public const string GarnetId = "jj.material.garnet";
    public const string AquamarineId = "jj.material.aquamarine";
    public const string TourmalineId = "jj.material.tourmaline";
    public const string OtherId = "jj.material.other";

    private static readonly IReadOnlyList<GemstoneMaterialPreset> _all = Array.AsReadOnly(new[]
    {
        new GemstoneMaterialPreset(DiamondId, "Diamond (illustrative)", GemstoneCategory.Diamond, "#F4F7FB", 0.85d, 2.417d, "GIA reference — diamond RI 2.417.", 0.90d, 0.0d, "Near-colourless illustrative tint; not a lighting or dispersion simulation."),
        new GemstoneMaterialPreset(RubyId, "Ruby (illustrative)", GemstoneCategory.Ruby, "#E0115F", 0.70d, 1.765d, "GIA reference — corundum RI 1.762–1.770 (midpoint 1.765).", 0.85d, 0.0d, "Pigeon-blood illustrative tint; actual hue varies strongly by origin and treatment."),
        new GemstoneMaterialPreset(SapphireId, "Sapphire (illustrative)", GemstoneCategory.Sapphire, "#0F52BA", 0.70d, 1.765d, "GIA reference — corundum RI 1.762–1.770 (midpoint 1.765).", 0.85d, 0.0d, "Cornflower blue illustrative tint; sapphires occur in every hue."),
        new GemstoneMaterialPreset(EmeraldId, "Emerald (illustrative)", GemstoneCategory.Emerald, "#50C878", 0.62d, 1.575d, "GIA reference — beryl RI 1.565–1.602 (midpoint ~1.575).", 0.78d, 0.0d, "Classic green illustrative tint; emeralds are typically included (jardin) in reality."),
        new GemstoneMaterialPreset(AmethystId, "Amethyst (illustrative)", GemstoneCategory.Amethyst, "#9966CC", 0.68d, 1.548d, "GIA reference — quartz RI 1.544–1.553 (midpoint ~1.548).", 0.82d, 0.0d, "Medium violet illustrative tint."),
        new GemstoneMaterialPreset(TopazId, "Topaz (illustrative)", GemstoneCategory.Topaz, "#AFEEEE", 0.66d, 1.624d, "GIA reference — topaz RI 1.609–1.643 (midpoint ~1.624).", 0.84d, 0.0d, "Light sky-blue illustrative tint (blue topaz); imperial topaz differs."),
        new GemstoneMaterialPreset(GarnetId, "Garnet (illustrative)", GemstoneCategory.Garnet, "#733635", 0.35d, 1.760d, "GIA reference — garnet RI varies strongly by species (almandine ~1.80, pyrope ~1.746); midpoint ~1.76 is approximate.", 0.72d, 0.0d, "Deep red illustrative tint; species range from red to green to orange."),
        new GemstoneMaterialPreset(AquamarineId, "Aquamarine (illustrative)", GemstoneCategory.Aquamarine, "#7FFFD4", 0.72d, 1.580d, "GIA reference — aquamarine RI 1.567–1.590 (midpoint ~1.580).", 0.84d, 0.0d, "Sea-green illustrative tint."),
        new GemstoneMaterialPreset(TourmalineId, "Tourmaline (illustrative)", GemstoneCategory.Tourmaline, "#39FF14", 0.55d, 1.632d, "GIA reference — tourmaline RI 1.610–1.671 (midpoint ~1.632–1.640).", 0.78d, 0.0d, "Verdelite illustrative tint; tourmaline occurs in near-every hue."),
        new GemstoneMaterialPreset(OtherId, "Other / user-entered", GemstoneCategory.Other, "#C8C8C8", 0.50d, null, null, 0.75d, 0.0d, "Neutral placeholder. Replace colour with the supplier's or gemologist's data for your species.")
    }.Select(preset => preset.Validated()).ToArray());

    public static IReadOnlyList<GemstoneMaterialPreset> All => _all;

    public static GemstoneMaterialPreset For(string id)
    {
        var preset = _all.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
        return preset ?? throw new DomainValidationException("The gemstone material preset is unsupported.", nameof(id));
    }

    public static GemstoneMaterialPreset ForCategory(GemstoneCategory category) =>
        _all.FirstOrDefault(item => item.Category == category) ?? For(OtherId);
}
