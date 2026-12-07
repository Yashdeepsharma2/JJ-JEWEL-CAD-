using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Materials;

/// <summary>
/// The precious-metal appearance library: what gold, silver and platinum look like under each finish.
///
/// <para><b>What these presets are.</b> A set of shader numbers that a viewport can display, chosen to read as the named
/// metal. They are the visual half of the material system. Their physical half is <see cref="StandardMaterials"/>, and the
/// two are linked by identifier, never by assumption.</para>
///
/// <para><b>What they are not.</b> These are not spectrophotometric measurements. The colours are the display hints already
/// published on the physical records — reused deliberately, so the appearance and the physical record agree by construction
/// rather than by a maintainer remembering to update two constants. Reflectivity and roughness are authoring choices chosen
/// to look right under the standard studio rig, not measured BRDF values.</para>
///
/// <para>Every preset's <see cref="MaterialAppearance.ColourProvenance"/> is
/// <see cref="AppearanceProvenance.Stylistic"/>, because that is the truth: a designer picked them. Marking them
/// "reference" would attach a citation to numbers that have no published source, which is the fabricated-certificate problem
/// <see cref="JewelleryMaterial"/> was already careful to avoid.</para>
/// </summary>
public static class MetalAppearances
{
    public const string YellowGoldPolishedId = "jj.appearance.metal.gold.yellow.polished";
    public const string YellowGold14PolishedId = "jj.appearance.metal.gold.yellow14.polished";
    public const string YellowGoldBrushedId = "jj.appearance.metal.gold.yellow.brushed";
    public const string YellowGoldSatinId = "jj.appearance.metal.gold.yellow.satin";
    public const string YellowGoldMatteId = "jj.appearance.metal.gold.yellow.matte";
    public const string YellowGoldHammeredId = "jj.appearance.metal.gold.yellow.hammered";

    public const string WhiteGoldPolishedId = "jj.appearance.metal.gold.white.polished";
    public const string WhiteGoldBrushedId = "jj.appearance.metal.gold.white.brushed";
    public const string WhiteGoldSatinId = "jj.appearance.metal.gold.white.satin";
    public const string WhiteGoldRhodiumId = "jj.appearance.metal.gold.white.rhodium";

    public const string RoseGoldPolishedId = "jj.appearance.metal.gold.rose.polished";
    public const string RoseGoldBrushedId = "jj.appearance.metal.gold.rose.brushed";
    public const string RoseGoldSatinId = "jj.appearance.metal.gold.rose.satin";

    public const string SterlingSilverPolishedId = "jj.appearance.metal.silver.sterling.polished";
    public const string SterlingSilverBrushedId = "jj.appearance.metal.silver.sterling.brushed";
    public const string SterlingSilverSatinId = "jj.appearance.metal.silver.sterling.satin";
    public const string SterlingSilverOxidisedId = "jj.appearance.metal.silver.sterling.oxidised";
    public const string FineSilverPolishedId = "jj.appearance.metal.silver.fine.polished";

    public const string PlatinumPolishedId = "jj.appearance.metal.platinum.polished";
    public const string PlatinumBrushedId = "jj.appearance.metal.platinum.brushed";
    public const string PlatinumSatinId = "jj.appearance.metal.platinum.satin";

    public const string PalladiumPolishedId = "jj.appearance.metal.palladium.polished";
    public const string PalladiumBrushedId = "jj.appearance.metal.palladium.brushed";

    /// <summary>
    /// Metal appearance ids keyed by the physical material they are the natural appearance for.
    ///
    /// This is the default link used when a user applies a metal to a piece: pick the metal, and the appearance that belongs
    /// with it is offered first. It is a default, not a rule — a user may apply white gold's appearance to a yellow gold body
    /// deliberately.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> _defaultAppearanceForMaterial =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [StandardMaterials.YellowGold18Id] = YellowGoldPolishedId,
            [StandardMaterials.YellowGold14Id] = YellowGold14PolishedId,
            [StandardMaterials.YellowGold9Id] = YellowGold14PolishedId,
            [StandardMaterials.WhiteGold18Id] = WhiteGoldPolishedId,
            [StandardMaterials.WhiteGold14Id] = WhiteGoldPolishedId,
            [StandardMaterials.RoseGold18Id] = RoseGoldPolishedId,
            [StandardMaterials.RoseGold14Id] = RoseGoldPolishedId,
            [StandardMaterials.Silver925Id] = SterlingSilverPolishedId,
            [StandardMaterials.Silver999Id] = FineSilverPolishedId,
            [StandardMaterials.Platinum950Id] = PlatinumPolishedId,
            [StandardMaterials.Palladium950Id] = PalladiumPolishedId
        };

    private static readonly IReadOnlyList<MaterialAppearance> _all = Array.AsReadOnly(Build().ToArray());

    public static IReadOnlyList<MaterialAppearance> All => _all;

    /// <summary>The appearance this installation pairs with a physical material by default, or null when it has none.</summary>
    public static string? DefaultAppearanceIdFor(string physicalMaterialId) =>
        (physicalMaterialId is null || string.IsNullOrWhiteSpace(physicalMaterialId))
            ? null
            : (_defaultAppearanceForMaterial.TryGetValue(physicalMaterialId, out var id) ? id : null);

    public static MaterialAppearance For(string id)
    {
        var preset = _all.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
        return preset ?? throw new DomainValidationException("The metal appearance preset is unsupported.", nameof(id));
    }

    /// <summary>Every appearance in the library with the given finish, for a finish filter in the Material Editor.</summary>
    public static IReadOnlyList<MaterialAppearance> WithFinish(SurfaceFinish finish) =>
        Array.AsReadOnly(_all.Where(item => item.Finish == finish).ToArray());

    private static IEnumerable<MaterialAppearance> Build()
    {
        // ------------------------------------------------------------------ yellow gold

        yield return Metal(
            YellowGoldPolishedId, "18 kt yellow gold — polished", AppearanceColour.FromHex("#E8C15A"),
            StandardMaterials.YellowGold18Id, SurfaceFinish.Polished,
            reflectivity: 0.92d, roughness: 0.04d,
            "Mirror-polished yellow gold. The appearance a new band is usually shown in.",
            "Colour reuses the nominal display hint on the 18 kt yellow gold physical record. Reflectivity and roughness are " +
            "authoring choices for the standard studio rig, not measured BRDF values.");

        // 14 kt reads a shade paler and less saturated than 18 kt because there is less fine gold in it. That is a real
        // visual difference, and having both presets means a customer choosing between them sees it.
        yield return Metal(
            YellowGold14PolishedId, "14 kt yellow gold — polished", AppearanceColour.FromHex("#E2BE62"),
            StandardMaterials.YellowGold14Id, SurfaceFinish.Polished,
            reflectivity: 0.90d, roughness: 0.05d,
            "Mirror-polished 14 kt yellow gold, marginally paler than 18 kt.",
            "Colour reuses the nominal display hint on the 14 kt yellow gold physical record.");

        yield return Brushed(
            YellowGoldBrushedId, "18 kt yellow gold — brushed", AppearanceColour.FromHex("#E8C15A"),
            StandardMaterials.YellowGold18Id,
            "Brushed yellow gold: a directional satin grain along the band.",
            "Roughness is raised and reflectivity trimmed so the highlight spreads into a grain rather than a point. The grain " +
            "direction itself is a texture concern (Task 4), not a shader value.");

        yield return Satin(
            YellowGoldSatinId, "18 kt yellow gold — satin", AppearanceColour.FromHex("#E8C15A"),
            StandardMaterials.YellowGold18Id,
            "Satin yellow gold: a softer sheen than polished with no visible grain.",
            "Between polished and matte. Used where a mirror finish would show every fingerprint.");

        yield return Matte(
            YellowGoldMatteId, "18 kt yellow gold — matte", AppearanceColour.FromHex("#E8C15A"),
            StandardMaterials.YellowGold18Id,
            "Matte yellow gold: a flat, non-reflective surface.",
            "High roughness and low reflectivity. Deliberately not zero reflectivity: even a matte metal reflects some light, " +
            "and a material with none looks like painted plastic.");

        yield return Metal(
            YellowGoldHammeredId, "18 kt yellow gold — hammered", AppearanceColour.FromHex("#E8C15A"),
            StandardMaterials.YellowGold18Id, SurfaceFinish.Hammered,
            reflectivity: 0.88d, roughness: 0.18d,
            "Hand-hammered yellow gold: many small facets catching the light differently.",
            "The hammered look comes principally from geometry and a bump texture; this preset sets the shader so the facets " +
            "read as metal. Without the texture it looks like dull gold, which is stated rather than hidden.");

        // ------------------------------------------------------------------ white gold

        yield return Metal(
            WhiteGoldPolishedId, "18 kt white gold — polished", AppearanceColour.FromHex("#E6E4DC"),
            StandardMaterials.WhiteGold18Id, SurfaceFinish.Polished,
            reflectivity: 0.91d, roughness: 0.04d,
            "Mirror-polished white gold with its characteristic faint warm cast.",
            "White gold with a palladium alloy is not the same neutral as rhodium plate or platinum, and this preset keeps the " +
            "slight warmth rather than making it look like steel.");

        yield return Brushed(
            WhiteGoldBrushedId, "18 kt white gold — brushed", AppearanceColour.FromHex("#E6E4DC"),
            StandardMaterials.WhiteGold18Id,
            "Brushed white gold: a fine directional grain on a pale body.",
            "As yellow gold brushed, on the white body.");

        yield return Satin(
            WhiteGoldSatinId, "18 kt white gold — satin", AppearanceColour.FromHex("#E6E4DC"),
            StandardMaterials.WhiteGold18Id,
            "Satin white gold: a soft, even sheen.",
            "Between polished and matte on a white body.");

        yield return Metal(
            WhiteGoldRhodiumId, "Rhodium-plated white gold", AppearanceColour.FromHex("#EFEFF2"),
            StandardMaterials.WhiteGold18Id, SurfaceFinish.Polished,
            reflectivity: 0.95d, roughness: 0.03d,
            "Rhodium plating over white gold: cooler, harder and brighter than the alloy beneath.",
            "The plating is an appearance, not a different alloy. The physical link stays white gold because that is what the " +
            "piece is made of; plating thickness is a manufacturing property this appearance does not model.");

        // ------------------------------------------------------------------ rose gold

        yield return Metal(
            RoseGoldPolishedId, "18 kt rose gold — polished", AppearanceColour.FromHex("#E0A98C"),
            StandardMaterials.RoseGold18Id, SurfaceFinish.Polished,
            reflectivity: 0.91d, roughness: 0.04d,
            "Mirror-polished rose gold with a warm copper cast.",
            "Colour reuses the nominal display hint on the 18 kt rose gold physical record.");

        yield return Brushed(
            RoseGoldBrushedId, "18 kt rose gold — brushed", AppearanceColour.FromHex("#E0A98C"),
            StandardMaterials.RoseGold18Id,
            "Brushed rose gold: a directional grain over the warm body.",
            "As yellow gold brushed, on the rose body.");

        yield return Satin(
            RoseGoldSatinId, "18 kt rose gold — satin", AppearanceColour.FromHex("#E0A98C"),
            StandardMaterials.RoseGold18Id,
            "Satin rose gold: a soft sheen that keeps the copper warmth.",
            "Between polished and matte on a rose body.");

        // ------------------------------------------------------------------ silver

        yield return Metal(
            SterlingSilverPolishedId, "Sterling silver 925 — polished", AppearanceColour.FromHex("#D9D9D9"),
            StandardMaterials.Silver925Id, SurfaceFinish.Polished,
            reflectivity: 0.94d, roughness: 0.03d,
            "Highly reflective polished sterling silver.",
            "Silver is the most reflective of the common jewellery metals at visible wavelengths, which is why its reflectivity " +
            "sits above gold's here.");

        yield return Brushed(
            SterlingSilverBrushedId, "Sterling silver 925 — brushed", AppearanceColour.FromHex("#D9D9D9"),
            StandardMaterials.Silver925Id,
            "Brushed sterling silver: an even directional satin grain.",
            "As yellow gold brushed, on silver.");

        yield return Satin(
            SterlingSilverSatinId, "Sterling silver 925 — satin", AppearanceColour.FromHex("#D9D9D9"),
            StandardMaterials.Silver925Id,
            "Satin sterling silver: a soft sheen in place of a mirror.",
            "Between polished and matte on silver.");

        yield return Metal(
            SterlingSilverOxidisedId, "Sterling silver — oxidised", AppearanceColour.FromHex("#4A4640"),
            StandardMaterials.Silver925Id, SurfaceFinish.Polished,
            reflectivity: 0.55d, roughness: 0.22d,
            "Oxidised sterling silver: darkened recesses with polished highlights.",
            "Oxidisation is a surface treatment that darkens selectively; a single shader cannot darken only the recesses. This " +
            "preset darkens the whole surface and is intended for use with a mask, which this phase does not generate. Stated " +
            "rather than presented as a full oxidised finish.");

        yield return Metal(
            FineSilverPolishedId, "Fine silver 999 — polished", AppearanceColour.FromHex("#E0E0E0"),
            StandardMaterials.Silver999Id, SurfaceFinish.Polished,
            reflectivity: 0.95d, roughness: 0.03d,
            "Polished fine silver: brighter and softer than sterling.",
            "Colour reuses the nominal display hint on the fine silver physical record.");

        // ------------------------------------------------------------------ platinum group

        yield return Metal(
            PlatinumPolishedId, "Platinum 950 — polished", AppearanceColour.FromHex("#D6D8DA"),
            StandardMaterials.Platinum950Id, SurfaceFinish.Polished,
            reflectivity: 0.88d, roughness: 0.05d,
            "Polished platinum: a dense, slightly grey-white lustre.",
            "Platinum's reflectivity is lower than silver's and it holds a patina quickly, which is why it reads quieter than " +
            "white gold here.");

        yield return Brushed(
            PlatinumBrushedId, "Platinum 950 — brushed", AppearanceColour.FromHex("#D6D8DA"),
            StandardMaterials.Platinum950Id,
            "Brushed platinum: a fine grain that hides wear well.",
            "As yellow gold brushed, on the platinum body.");

        yield return Satin(
            PlatinumSatinId, "Platinum 950 — satin", AppearanceColour.FromHex("#D6D8DA"),
            StandardMaterials.Platinum950Id,
            "Satin platinum: an even sheen on a dense grey-white body.",
            "Between polished and matte on platinum.");

        yield return Metal(
            PalladiumPolishedId, "Palladium 950 — polished", AppearanceColour.FromHex("#CFD2D4"),
            StandardMaterials.Palladium950Id, SurfaceFinish.Polished,
            reflectivity: 0.90d, roughness: 0.04d,
            "Polished palladium: lighter and greyer than platinum.",
            "Colour reuses the nominal display hint on the palladium physical record.");

        yield return Brushed(
            PalladiumBrushedId, "Palladium 950 — brushed", AppearanceColour.FromHex("#CFD2D4"),
            StandardMaterials.Palladium950Id,
            "Brushed palladium: a pale, even grain.",
            "As yellow gold brushed, on palladium.");
    }

    private static MaterialAppearance Metal(
        string id,
        string name,
        AppearanceColour colour,
        string physicalMaterialId,
        SurfaceFinish finish,
        double reflectivity,
        double roughness,
        string description,
        string notes) =>
        MaterialAppearance.Create(
            id,
            name,
            MaterialCategory.Metal,
            // A metal has no meaningful refractive index, so it is given exactly 1 rather than a plausible-looking dielectric
            // value. Transparency is 0, metallic is 1 so a PBR viewport tints the highlight from the base colour, and Fresnel
            // is on because a metal's reflection strength genuinely varies with viewing angle.
            ShaderParameters.Create(
                colour,
                reflectivity: reflectivity,
                roughness: roughness,
                transparency: 0d,
                indexOfRefraction: 1d,
                transmissionRefraction: 0d,
                fresnelReflections: true,
                metallic: 1d,
                specular: colour.Lighten(0.25d)),
            finish,
            physicalMaterialId,
            PhysicalMaterialVersionFor(physicalMaterialId),
            description: description,
            notes: notes,
            isBuiltIn: true,
            colourProvenance: AppearanceProvenance.Stylistic,
            colourSource: null);

    private static MaterialAppearance Brushed(
        string id,
        string name,
        AppearanceColour colour,
        string physicalMaterialId,
        string description,
        string notes) =>
        Metal(id, name, colour, physicalMaterialId, SurfaceFinish.Brushed,
            reflectivity: 0.78d, roughness: 0.24d, description, notes);

    private static MaterialAppearance Satin(
        string id,
        string name,
        AppearanceColour colour,
        string physicalMaterialId,
        string description,
        string notes) =>
        Metal(id, name, colour, physicalMaterialId, SurfaceFinish.Satin,
            reflectivity: 0.70d, roughness: 0.42d, description, notes);

    private static MaterialAppearance Matte(
        string id,
        string name,
        AppearanceColour colour,
        string physicalMaterialId,
        string description,
        string notes) =>
        Metal(id, name, colour, physicalMaterialId, SurfaceFinish.Matte,
            reflectivity: 0.45d, roughness: 0.72d, description, notes);

    /// <summary>
    /// The version of the standard physical material an appearance links to.
    ///
    /// Every standard material ships at version 1. Resolved from the catalogue rather than hard-coded to 1, so that if a
    /// standard density is ever corrected at a new version this link follows it instead of pointing at a stale record.
    /// </summary>
    private static int PhysicalMaterialVersionFor(string physicalMaterialId)
    {
        var material = StandardMaterials.All.FirstOrDefault(
            candidate => string.Equals(candidate.Id, physicalMaterialId, StringComparison.OrdinalIgnoreCase));

        return material?.Version ?? 1;
    }
}
