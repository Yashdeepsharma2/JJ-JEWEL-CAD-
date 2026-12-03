using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Domain.Materials;

/// <summary>
/// Gemstone appearance presets: what a stone looks like in the viewport.
///
/// <para><b>This library does not identify gemstones.</b> It contains appearance presets named after species because that is
/// how a jeweller asks for one — "show me the sapphire option" — but nothing here determines, certifies or estimates what
/// any physical stone is. A diamond preset on an object means that object has a diamond-looking shader. Whether the stone in
/// the customer's hand is a diamond is a gemologist's question, answered with an instrument, and no number in this file is
/// evidence either way.</para>
///
/// <para><b>Refractive indices are real reference values with their sources recorded</b>, because the existing
/// <see cref="GemstoneMaterialPreset"/> library already carries GIA-family references and there is no reason to discard them.
/// Everything else — colour, roughness, transmission — is an authoring choice. That split is marked per preset through
/// <see cref="MaterialAppearance.ColourProvenance"/> and stated in each preset's notes.</para>
///
/// <para><b>No dispersion.</b> A real diamond's fire comes from dispersion — different wavelengths bending by different
/// amounts. A single refractive index cannot reproduce it, and a viewport that fakes it with a rainbow ramp produces a picture
/// that is wrong in a way a jeweller would notice. These presets therefore show a clean refracted image and no fire, and the
/// notes say so.</para>
/// </summary>
public static class GemstoneAppearances
{
    public const string DiamondId = "jj.appearance.gem.diamond";
    public const string DiamondWarmId = "jj.appearance.gem.diamond.warm";
    public const string RubyId = "jj.appearance.gem.ruby";
    public const string RubyDeepId = "jj.appearance.gem.ruby.deep";
    public const string SapphireId = "jj.appearance.gem.sapphire";
    public const string SapphireFancyYellowId = "jj.appearance.gem.sapphire.fancy.yellow";
    public const string EmeraldId = "jj.appearance.gem.emerald";
    public const string AmethystId = "jj.appearance.gem.amethyst";
    public const string TopazBlueId = "jj.appearance.gem.topaz.blue";
    public const string AquamarineId = "jj.appearance.gem.aquamarine";
    public const string GarnetId = "jj.appearance.gem.garnet";
    public const string TourmalineGreenId = "jj.appearance.gem.tourmaline.green";
    public const string OpalWhiteId = "jj.appearance.gem.opal.white";
    public const string OnyxBlackId = "jj.appearance.gem.onyx.black";
    public const string PearlWhiteId = "jj.appearance.gem.pearl.white";
    public const string TurquoiseId = "jj.appearance.gem.turquoise";

    private static readonly IReadOnlyList<MaterialAppearance> _all = Array.AsReadOnly(Build().ToArray());

    public static IReadOnlyList<MaterialAppearance> All => _all;

    /// <summary>The appearance that matches an existing <see cref="GemstoneMaterialPreset"/>, keeping its GIA-sourced RI.</summary>
    public static MaterialAppearance FromGemstonePreset(GemstoneMaterialPreset preset)
    {
        if (preset is null) throw new ArgumentNullException(nameof(preset));

        var validated = preset.Validated();
        var colour = AppearanceColour.FromHex(validated.BaseColourHex);

        // A preset with no refractive index (the "Other" placeholder) is presented as an opaque-looking clear body at IOR 1:
        // claiming a refraction constant for an unknown species would be inventing the one number that matters most.
        var indexOfRefraction = validated.RefractiveIndex ?? 1d;

        return MaterialAppearance.Create(
            "jj.appearance.gem.from." + validated.Id.Replace("jj.material.", string.Empty),
            validated.Name,
            MaterialCategory.Gemstone,
            ShaderParameters.Create(
                colour,
                reflectivity: 0.55d + validated.Gloss * 0.35d,
                // Gloss is high for a faceted stone, so roughness is its complement rather than a hand-picked constant.
                roughness: Clamp01(1d - validated.Gloss),
                transparency: validated.Transparency,
                indexOfRefraction: indexOfRefraction,
                transmissionRefraction: validated.Transparency,
                fresnelReflections: true,
                metallic: validated.Metallic,
                specular: colour.Lighten(0.45d)),
            SurfaceFinish.Polished,
            physicalMaterialId: null,
            physicalMaterialVersion: null,
            transmission: TransmissionFor(validated.Transparency),
            description: "Derived from the gemstone material preset '" + validated.Name + "'.",
            notes: validated.Notes + (validated.RefractiveIndexSource is null
                ? string.Empty
                : " Refractive index source: " + validated.RefractiveIndexSource),
            isBuiltIn: false,
            version: 1,
            colourProvenance: validated.RefractiveIndex is null
                ? AppearanceProvenance.Stylistic
                : AppearanceProvenance.Reference,
            colourSource: validated.RefractiveIndexSource);
    }

    /// <summary>
    /// Which transmission mode a body transparency implies.
    ///
    /// This is the inverse of the guard in <see cref="MaterialAppearance"/>, kept here so a derived preset cannot contradict
    /// itself: a transparency above zero is never reported as opaque.
    /// </summary>
    public static GemstoneTransmission TransmissionFor(double transparency)
    {
        if (transparency <= 0d) return GemstoneTransmission.Opaque;
        return transparency >= 0.6d ? GemstoneTransmission.Transparent : GemstoneTransmission.Translucent;
    }

    public static MaterialAppearance For(string id)
    {
        var preset = _all.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
        return preset ?? throw new DomainValidationException("The gemstone appearance preset is unsupported.", nameof(id));
    }

    /// <summary>
    /// A colour variation of an existing gemstone appearance, keeping its optics.
    ///
    /// A ruby in a deeper red is still a ruby optically; only the body colour is being changed. Rebuilding the whole preset for
    /// a colour tweak would be how the refractive index drifts between two presets that are supposed to differ only in hue.
    /// </summary>
    public static MaterialAppearance WithBodyColour(string appearanceId, AppearanceColour colour, string newName)
    {
        if (colour is null) throw new ArgumentNullException(nameof(colour));

        var source = For(appearanceId);
        var shader = source.Shader
            .WithDiffuse(colour)
            .WithSpecular(colour.Lighten(0.45d));

        return source
            .WithShader(shader)
            .Renamed(newName);
    }

    private static IEnumerable<MaterialAppearance> Build()
    {
        // ------------------------------------------------------------------ diamond

        // 2.417 is the standard diamond refractive index and is the one genuinely reference-sourced number in the library.
        yield return Gem(
            DiamondId, "Diamond (illustrative)", "#F4F7FB", indexOfRefraction: 2.417d,
            transparency: 0.85d, roughness: 0.02d, reflectivity: 0.78d,
            "Near-colourless brilliant with a high refractive index and a crisp internal image.",
            "Refractive index 2.417 is the reference value for diamond. Colour is an illustrative near-colourless tint. " +
            "Dispersion (fire) is not simulated: a single-index shader cannot reproduce it, and faking it with a colour ramp " +
            "would misrepresent the stone. Not an identification or a grading.",
            AppearanceProvenance.Reference, "Reference refractive index for diamond (2.417).");

        // A faint warm tint, because a run of stones in a piece is rarely perfectly colourless and an all-cold row reads as
        // synthetic on screen.
        yield return Gem(
            DiamondWarmId, "Diamond, warm tint (illustrative)", "#F2EEE2", indexOfRefraction: 2.417d,
            transparency: 0.85d, roughness: 0.02d, reflectivity: 0.78d,
            "Diamond appearance with a faint warm body tint, for a warmer overall look.",
            "Same optics as the near-colourless diamond; only the body tint differs. A warm tint is not a grading statement " +
            "and this preset does not imply any colour grade.",
            AppearanceProvenance.Reference, "Reference refractive index for diamond (2.417).");

        // ------------------------------------------------------------------ corundum

        // Ruby and sapphire are the same mineral, so they share the 1.765 corundum index. That is worth encoding: a reviewer
        // seeing two different indices for them would be right to complain.
        yield return Gem(
            RubyId, "Ruby (illustrative)", "#E0115F", indexOfRefraction: 1.765d,
            transparency: 0.70d, roughness: 0.04d, reflectivity: 0.62d,
            "Red corundum with the saturated red that reads as a fine ruby.",
            "Refractive index is the corundum reference (1.762–1.770, midpoint 1.765, as carried by the existing gemstone " +
            "preset library). Colour is an illustrative pigeon-blood red. Treatments and origins change a real stone's " +
            "appearance entirely and are not modelled. Not an identification.",
            AppearanceProvenance.Reference, "Reference refractive index for corundum (1.765).");

        yield return Gem(
            RubyDeepId, "Ruby, deep (illustrative)", "#8E0E33", indexOfRefraction: 1.765d,
            transparency: 0.72d, roughness: 0.04d, reflectivity: 0.62d,
            "A darker, more burgundy ruby body for a more formal look.",
            "A colour variation of the ruby appearance. Same corundum optics.",
            AppearanceProvenance.Reference, "Reference refractive index for corundum (1.765).");

        yield return Gem(
            SapphireId, "Sapphire (illustrative)", "#0F52BA", indexOfRefraction: 1.765d,
            transparency: 0.70d, roughness: 0.04d, reflectivity: 0.62d,
            "Blue corundum with a cornflower-blue body.",
            "Refractive index is the corundum reference (1.765). Sapphires occur in nearly every hue; this preset is the " +
            "familiar blue one and is not a claim that sapphires are blue. Not an identification.",
            AppearanceProvenance.Reference, "Reference refractive index for corundum (1.765).");

        yield return Gem(
            SapphireFancyYellowId, "Sapphire, fancy yellow (illustrative)", "#E8C547", indexOfRefraction: 1.765d,
            transparency: 0.70d, roughness: 0.04d, reflectivity: 0.62d,
            "Yellow corundum, the fancy-colour alternative to blue.",
            "A colour variation demonstrating that the sapphire appearance is not inherently blue. Same corundum optics.",
            AppearanceProvenance.Reference, "Reference refractive index for corundum (1.765).");

        // ------------------------------------------------------------------ beryl

        yield return Gem(
            EmeraldId, "Emerald (illustrative)", "#50C878", indexOfRefraction: 1.575d,
            transparency: 0.62d, roughness: 0.06d, reflectivity: 0.58d,
            "Green beryl with the classic saturated green.",
            "Refractive index is the beryl reference (1.565–1.602, midpoint ~1.575). Emeralds are nearly always included in " +
            "reality; this preset is clean and therefore flatters the stone — stated so it is not mistaken for a neutral " +
            "view. Not an identification.",
            AppearanceProvenance.Reference, "Reference refractive index for beryl (~1.575).");

        yield return Gem(
            AquamarineId, "Aquamarine (illustrative)", "#7FFFD4", indexOfRefraction: 1.580d,
            transparency: 0.72d, roughness: 0.03d, reflectivity: 0.60d,
            "Pale blue-green beryl, cleaner and cooler than emerald.",
            "Refractive index is the aquamarine reference (1.567–1.590, midpoint ~1.580). Not an identification.",
            AppearanceProvenance.Reference, "Reference refractive index for aquamarine (~1.580).");

        // ------------------------------------------------------------------ quartz and others

        yield return Gem(
            AmethystId, "Amethyst (illustrative)", "#9966CC", indexOfRefraction: 1.548d,
            transparency: 0.68d, roughness: 0.03d, reflectivity: 0.60d,
            "Violet quartz with a medium body colour.",
            "Refractive index is the quartz reference (1.544–1.553, midpoint ~1.548). Not an identification.",
            AppearanceProvenance.Reference, "Reference refractive index for quartz (~1.548).");

        yield return Gem(
            TopazBlueId, "Blue topaz (illustrative)", "#AFEEEE", indexOfRefraction: 1.624d,
            transparency: 0.66d, roughness: 0.04d, reflectivity: 0.60d,
            "Light sky-blue topaz.",
            "Refractive index is the topaz reference (1.609–1.643, midpoint ~1.624). Topaz also occurs in imperial orange; " +
            "this is the blue one. Not an identification.",
            AppearanceProvenance.Reference, "Reference refractive index for topaz (~1.624).");

        yield return Gem(
            GarnetId, "Garnet (illustrative)", "#733635", indexOfRefraction: 1.760d,
            transparency: 0.35d, roughness: 0.05d, reflectivity: 0.58d,
            "Deep red garnet with a noticeably darker body than ruby.",
            "Refractive index varies strongly by garnet species (almandine ~1.80, pyrope ~1.746); 1.76 is an approximate " +
            "midpoint and is the weakest reference value in this library. Stated rather than presented as precise. Not an " +
            "identification.",
            AppearanceProvenance.Reference, "Approximate garnet refractive index midpoint (~1.760); varies by species.");

        yield return Gem(
            TourmalineGreenId, "Green tourmaline (illustrative)", "#39FF14", indexOfRefraction: 1.632d,
            transparency: 0.55d, roughness: 0.04d, reflectivity: 0.60d,
            "Verdelite tourmaline, a vivid green.",
            "Refractive index is the tourmaline reference (1.610–1.671, midpoint ~1.632). Tourmaline is strongly pleochroic — " +
            "its colour changes with viewing direction — which a single shader cannot show. Stated rather than hidden. Not an " +
            "identification.",
            AppearanceProvenance.Reference, "Reference refractive index for tourmaline (~1.632).");

        // ------------------------------------------------------------------ opaque stones

        // Opal and turquoise have no meaningful single refractive index and are genuinely near-opaque; giving them a
        // transparent shader with an invented index would be the worst kind of plausible-looking fabrication.
        yield return Gem(
            OpalWhiteId, "White opal (illustrative)", "#EFEAE0", indexOfRefraction: 1d,
            transparency: 0.0d, roughness: 0.10d, reflectivity: 0.70d,
            "White opal body with a soft milkiness.",
            "Play-of-colour is not simulated and cannot be: it is a diffraction effect from a silica microstructure, not a " +
            "surface shader. This preset shows the body only. No refractive index is claimed, so it is 1 (no refraction). " +
            "Not an identification.",
            AppearanceProvenance.Stylistic, null);

        yield return Gem(
            OnyxBlackId, "Black onyx (illustrative)", "#1A1A1A", indexOfRefraction: 1d,
            transparency: 0.0d, roughness: 0.04d, reflectivity: 0.72d,
            "Black onyx with a high polish.",
            "An opaque stone; no refraction is modelled. Colour is illustrative. Not an identification.",
            AppearanceProvenance.Stylistic, null);

        yield return Gem(
            PearlWhiteId, "White pearl (illustrative)", "#F5F1E8", indexOfRefraction: 1d,
            transparency: 0.0d, roughness: 0.16d, reflectivity: 0.62d,
            "White cultured pearl with a soft lustre.",
            "A pearl's lustre comes from overlapping nacre layers, not a surface shader; this preset approximates the sheen " +
            "and does not model the orient. Opaque, no refraction claimed. Not an identification or a grading.",
            AppearanceProvenance.Stylistic, null);

        yield return Gem(
            TurquoiseId, "Turquoise (illustrative)", "#40E0D0", indexOfRefraction: 1d,
            transparency: 0.0d, roughness: 0.30d, reflectivity: 0.42d,
            "Turquoise with a matte, waxy body.",
            "Opaque and waxy; roughness is raised to give that finish. Natural turquoise is usually veined and often " +
            "stabilised, neither of which is modelled. Not an identification.",
            AppearanceProvenance.Stylistic, null);
    }

    private static MaterialAppearance Gem(
        string id,
        string name,
        string colourHex,
        double indexOfRefraction,
        double transparency,
        double roughness,
        double reflectivity,
        string description,
        string notes,
        AppearanceProvenance provenance,
        string? colourSource)
    {
        var colour = AppearanceColour.FromHex(colourHex);
        var transmission = TransmissionFor(transparency);

        return MaterialAppearance.Create(
            id,
            name,
            MaterialCategory.Gemstone,
            ShaderParameters.Create(
                colour,
                reflectivity: reflectivity,
                roughness: roughness,
                transparency: transparency,
                indexOfRefraction: indexOfRefraction,
                // A transparent stone transmits a sharp image; an opaque one transmits nothing at all, so the transmission
                // sharpness is left at 0 for it rather than being given a meaningless value.
                transmissionRefraction: transparency > 0d ? Clamp01(1d - roughness) : 0d,
                fresnelReflections: true,

                // A gemstone is a dielectric. Setting metallic above 0 would make it reflect like metal and read as foil.
                metallic: 0d,
                specular: colour.Lighten(0.45d)),
            SurfaceFinish.Polished,
            physicalMaterialId: null,
            physicalMaterialVersion: null,
            transmission: transmission,
            description: description,
            notes: notes,
            isBuiltIn: true,
            version: 1,
            colourProvenance: provenance,
            colourSource: colourSource);
    }

    private static double Clamp01(double value)
    {
        if (double.IsNaN(value)) return 0d;
        if (value < 0d) return 0d;
        return value > 1d ? 1d : value;
    }
}
