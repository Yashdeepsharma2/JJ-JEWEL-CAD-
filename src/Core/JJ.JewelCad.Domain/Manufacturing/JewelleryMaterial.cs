namespace JJ.JewelCad.Domain.Manufacturing;

/// <summary>
/// Where a material's numbers came from, which decides how much precision a mass estimate may claim.
///
/// The distinction between a nominal handbook density and a supplier's certificate is not pedantry. Alloy density varies
/// with composition and with the actual melt a workshop receives; a mass estimate computed from a nominal figure is a
/// planning number, and presenting it to three decimal places as though it were weighed metal is a lie the software must not
/// tell.
/// </summary>
public enum MaterialValueConfidence
{
    /// <summary>A published nominal figure for the alloy family. Good enough to plan; not a measurement of your metal.</summary>
    NominalReference = 0,

    /// <summary>Supplied by the metal supplier for a specific batch or alloy, with the supplier named.</summary>
    SupplierCertified = 1,

    /// <summary>Established by measurement — a laboratory assay or a precise weighing of a known volume.</summary>
    LaboratoryConfirmed = 2,

    /// <summary>User-entered density with a source note, not independently verified or certified.</summary>
    UserProvidedUnverified = 3
}

/// <summary>The precious-metal families this installation knows how to reason about.</summary>
public enum PreciousMetalFamily
{
    Gold = 0,
    Silver = 1,
    Platinum = 2,
    Palladium = 3,
    /// <summary>Brass, bronze, copper, titanium, steel and anything else a workshop chooses to define itself.</summary>
    Other = 4
}

/// <summary>
/// A configurable jewellery material: what it weighs, roughly what it is, and how much the numbers can be trusted.
///
/// Density is stored as grams per cubic centimetre because that is the unit suppliers and handbooks print, and converting on
/// display is safer than converting on entry. The millimetre-based calculation divides by 1000 to get from mm³ to cm³ —
/// see <see cref="MassGramsForVolumeCubicMillimeters"/>.
/// </summary>
public sealed record JewelleryMaterial
{
    /// <summary>Pure gold, silver and platinum group densities in g/cm³, as nominal reference values.</summary>
    public const double GoldDensity = 19.32d;
    public const double SilverDensity = 10.49d;
    public const double PlatinumDensity = 21.45d;
    public const double PalladiumDensity = 12.02d;

    public const double MinimumDensity = 1.5d;
    public const double MaximumDensity = 25d;
    public const int MaximumNameLength = 120;

    public JewelleryMaterial(
        string id,
        string name,
        PreciousMetalFamily family,
        double densityGramsPerCubicCentimeter,
        MaterialValueConfidence confidence,
        string? source = null,
        int karat = 0,
        string? colourVariant = null,
        string? compositionNote = null,
        string? displayColourHex = null,
        int version = 1,
        DateTimeOffset? effectiveFrom = null)
    {
        Id = ValidationFinding.Require(id, nameof(id), 120);
        Name = ValidationFinding.Require(name, nameof(name), MaximumNameLength);

        if (!Enum.IsDefined(typeof(PreciousMetalFamily), family))
            throw new DomainValidationException("The material family is unsupported.", nameof(family));
        if (double.IsNaN(densityGramsPerCubicCentimeter) || double.IsInfinity(densityGramsPerCubicCentimeter) ||
            densityGramsPerCubicCentimeter < MinimumDensity || densityGramsPerCubicCentimeter > MaximumDensity)
            throw new DomainValidationException(
                $"A material density must be within [{MinimumDensity}, {MaximumDensity}] g/cm³. A value outside that range " +
                "indicates a units error: 19.32 is gold, 0.01932 is not.", nameof(densityGramsPerCubicCentimeter));
        if (!Enum.IsDefined(typeof(MaterialValueConfidence), confidence))
            throw new DomainValidationException("The material confidence is unsupported.", nameof(confidence));
        if (karat is < 0 or > 24)
            throw new DomainValidationException("A karat value must be within [0, 24].", nameof(karat));
        if (family == PreciousMetalFamily.Gold && karat == 0)
            throw new DomainValidationException(
                "A gold alloy must state its karat; a density with no karat cannot be checked against the composition." +
                string.Empty, nameof(karat));
        if (family != PreciousMetalFamily.Gold && karat != 0)
            throw new DomainValidationException("Only gold alloys carry a karat value.", nameof(karat));

        // A supplier or laboratory figure with nobody named is not a certificate; it is an anonymous number presented as one.
        if (confidence != MaterialValueConfidence.NominalReference && (source is null || string.IsNullOrWhiteSpace(source)))
            throw new DomainValidationException(
                "A supplier-certified or laboratory-confirmed value must name its source; an unsourced certificate is not evidence.",
                nameof(source));

        var colour = colourVariant is null ? null : ValidationFinding.Optional(colourVariant, 40, nameof(colourVariant));
        if (family == PreciousMetalFamily.Gold && (colour is null || string.IsNullOrWhiteSpace(colour)))
            throw new DomainValidationException(
                "A gold alloy must state its colour variant, because white, yellow and rose golds of the same karat differ in density.",
                nameof(colourVariant));

        Family = family;
        DensityGramsPerCubicCentimeter = densityGramsPerCubicCentimeter;
        Confidence = confidence;
        Source = ValidationFinding.Optional(source, 300, nameof(source));
        Karat = karat;
        ColourVariant = colour;
        CompositionNote = ValidationFinding.Optional(compositionNote, 400, nameof(compositionNote));
        DisplayColourHex = displayColourHex is null ? null : NormaliseHex(displayColourHex);
        if (version < 1)
            throw new DomainValidationException("A material version must be at least 1.", nameof(version));
        Version = version;
        EffectiveFrom = effectiveFrom;
    }

    public string Id { get; }
    public string Name { get; }
    public PreciousMetalFamily Family { get; }
    public double DensityGramsPerCubicCentimeter { get; }
    public MaterialValueConfidence Confidence { get; }
    public string? Source { get; }

    /// <summary>The gold karat, or 0 for materials that are not karated gold.</summary>
    public int Karat { get; }

    /// <summary>Yellow, white, rose and so on, for gold alloys.</summary>
    public string? ColourVariant { get; }

    /// <summary>Nominal composition in the author's words. Explicitly nominal: no assay is implied.</summary>
    public string? CompositionNote { get; }

    /// <summary>A render hint only, never a claim about the actual metal.</summary>
    public string? DisplayColourHex { get; }

    public int Version { get; }
    public DateTimeOffset? EffectiveFrom { get; }

    /// <summary>Fine-metal fraction implied by the karat, used only to describe the alloy, never to derive density.</summary>
    public double FineMetalFraction => Family == PreciousMetalFamily.Gold && Karat > 0 ? Karat / 24d : 0d;

    /// <summary>Density in grams per cubic millimetre, for working in model units.</summary>
    public double DensityGramsPerCubicMillimeter => DensityGramsPerCubicCentimeter / 1000d;

    /// <summary>
    /// Mass of a volume of this material, in grams.
    ///
    /// The 1000 divisor is the only place a unit conversion happens in the whole weight path, and it is here rather than at
    /// each call site so it can be tested once.
    /// </summary>
    public double MassGramsForVolumeCubicMillimeters(double volumeCubicMillimeters) =>
        volumeCubicMillimeters * DensityGramsPerCubicMillimeter;

    /// <summary>
    /// How much precision a mass computed from this material may claim.
    ///
    /// Returned as a sentence rather than a flag so callers cannot silently round a nominal figure to three decimals and
    /// present it next to a measured weight.
    /// </summary>
    public string PrecisionStatement => Confidence switch
    {
        MaterialValueConfidence.UserProvidedUnverified =>
            $"Density {DensityGramsPerCubicCentimeter:0.####} g/cm³ is user supplied and UNVERIFIED ({Source}). " +
            "It is not a supplier certificate, laboratory measurement or verified handbook value; derived mass is only an estimate.",
        MaterialValueConfidence.LaboratoryConfirmed =>
            $"Density {DensityGramsPerCubicCentimeter:0.####} g/cm³ was established by measurement" +
            (Source is null ? "." : $" ({Source})."),
        MaterialValueConfidence.SupplierCertified =>
            $"Density {DensityGramsPerCubicCentimeter:0.####} g/cm³ is the supplier's figure" +
            (Source is null ? "." : $" ({Source}). Batch variation still applies."),
        _ =>
            $"Density {DensityGramsPerCubicCentimeter:0.####} g/cm³ is a nominal handbook value for this alloy family. " +
            "The density of your actual metal will differ; treat any mass derived from it as a planning estimate."
    };

    /// <summary>
    /// Whether this material's density is close enough to what the family expects that it is plausibly correct.
    ///
    /// This is a plausibility guard against unit and typo errors, not an assay. It returns null when the material is fine and
    /// a sentence when the number looks wrong for the family.
    /// </summary>
    public string? PlausibilityNote()
    {
        (double Low, double High) range = Family switch
        {
            // Gold alloys span 9 kt rose through 24 kt white; the window is widened deliberately so a genuine alloy is not
            // flagged, and narrow enough that a decimal slip is.
            PreciousMetalFamily.Gold => (9d, 22.5d),
            PreciousMetalFamily.Silver => (9.5d, 11.0d),
            PreciousMetalFamily.Platinum => (19.0d, 22.0d),
            PreciousMetalFamily.Palladium => (11.0d, 13.0d),
            _ => (0d, double.MaxValue)
        };

        if (DensityGramsPerCubicCentimeter < range.Low || DensityGramsPerCubicCentimeter > range.High)
            return $"A {Family} density of {DensityGramsPerCubicCentimeter:0.####} g/cm³ is outside the plausible range " +
                   $"[{range.Low:0.##}, {range.High:0.##}] for that family. Check the value and its unit.";
        return null;
    }

    public override string ToString() =>
        $"{Name} ({DensityGramsPerCubicCentimeter:0.####} g/cm³, {Confidence})";

    private static string NormaliseHex(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length > 0 && trimmed[0] == '#') trimmed = trimmed.Substring(1);
        if (trimmed.Length != 6 || !trimmed.All(Uri.IsHexDigit))
            throw new DomainValidationException("A display colour must be '#RRGGBB'.", nameof(value));
        return "#" + trimmed.ToUpperInvariant();
    }
}

/// <summary>
/// The material catalogue: what this installation offers, in versions, with the provenance intact.
///
/// Resolution is by id and version so that a stored design keeps pointing at the material it was planned with even after the
/// catalogue gains a newer entry, which is the same rule the rule profiles follow.
/// </summary>
public sealed class JewelleryMaterialCatalogue
{
    public const int MaximumMaterials = 1000;

    private readonly Dictionary<string, JewelleryMaterial> _byId = new(StringComparer.OrdinalIgnoreCase);

    public JewelleryMaterialCatalogue(IEnumerable<JewelleryMaterial> materials)
    {
        if (materials is null) throw new ArgumentNullException(nameof(materials));
        var list = materials.Where(material => material is not null).ToArray();
        if (list.Length > MaximumMaterials)
            throw new DomainValidationException($"A material catalogue holds at most {MaximumMaterials} entries.", nameof(materials));

        foreach (var material in list)
        {
            if (_byId.TryGetValue(material.Id, out var existing) && existing.Version >= material.Version)
                continue;
            _byId[material.Id] = material;
        }

        All = Array.AsReadOnly(_byId.Values
            .OrderBy(material => material.Family)
            .ThenBy(material => material.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray());
    }

    public IReadOnlyList<JewelleryMaterial> All { get; }

    /// <summary>The identity key of this catalogue state, recorded in reports and weight calculations.</summary>
    public string ProvenanceKey
    {
        get
        {
            var builder = new System.Text.StringBuilder();
            foreach (var material in All)
                builder.Append(material.Id).Append('@').Append(material.Version).Append(';');
            return builder.ToString();
        }
    }

    public JewelleryMaterial? Find(string id) =>
        (id is null || string.IsNullOrWhiteSpace(id)) ? null : (_byId.TryGetValue(id, out var found) ? found : null);

    /// <summary>
    /// The material for an id, or a refusal that names what is missing.
    ///
    /// Never substitutes. A weight computed in the wrong metal is worse than no weight, because it looks like an answer.
    /// </summary>
    public bool TryResolve(string id, out JewelleryMaterial? material, out string? error)
    {
        material = Find(id);
        if (material is null)
        {
            error = $"The material '{id}' is not in this catalogue. Mass cannot be estimated without a density.";
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>Materials in a family, in name order.</summary>
    public IReadOnlyList<JewelleryMaterial> InFamily(PreciousMetalFamily family) =>
        Array.AsReadOnly(All.Where(material => material.Family == family).ToArray());

    /// <summary>Every material whose density is implausible for its family, for a catalogue-health check.</summary>
    public IReadOnlyList<(JewelleryMaterial Material, string Note)> SuspiciousEntries()
    {
        var suspicious = new List<(JewelleryMaterial, string)>();
        foreach (var material in All)
        {
            var note = material.PlausibilityNote();
            if (note is not null) suspicious.Add((material, note));
        }
        return suspicious.AsReadOnly();
    }
}

/// <summary>
/// The standard materials shipped with the application.
///
/// Every density here is a nominal handbook value and is labelled as such. No entry carries a supplier or laboratory
/// provenance, because this installation has not been supplied with any, and claiming otherwise on a supplier's behalf
/// would be a fabricated certificate.
///
/// White gold is the entry most often got wrong: it is alloyed with palladium, nickel or silver plus zinc, and its density
/// is typically lower than yellow gold of the same karat. The values below reflect that.
/// </summary>
public static class StandardMaterials
{
    public const string YellowGold18Id = "jj.metal.gold.yellow.18";
    public const string YellowGold14Id = "jj.metal.gold.yellow.14";
    public const string YellowGold9Id = "jj.metal.gold.yellow.9";
    public const string WhiteGold18Id = "jj.metal.gold.white.18";
    public const string WhiteGold14Id = "jj.metal.gold.white.14";
    public const string RoseGold18Id = "jj.metal.gold.rose.18";
    public const string RoseGold14Id = "jj.metal.gold.rose.14";
    public const string Silver925Id = "jj.metal.silver.925";
    public const string Silver999Id = "jj.metal.silver.999";
    public const string Platinum950Id = "jj.metal.platinum.950";
    public const string Palladium950Id = "jj.metal.palladium.950";

    private const string NominalSource =
        "Nominal handbook density for the alloy family. Not a measurement of any specific batch.";

    private static readonly JewelleryMaterial[] _all =
    {
        new(YellowGold18Id, "18 kt yellow gold", PreciousMetalFamily.Gold, 15.58d,
            MaterialValueConfidence.NominalReference, NominalSource, karat: 18, colourVariant: "yellow",
            compositionNote: "Nominal Au 750 alloyed with silver and copper.", displayColourHex: "#E8C15A"),
        new(YellowGold14Id, "14 kt yellow gold", PreciousMetalFamily.Gold, 13.07d,
            MaterialValueConfidence.NominalReference, NominalSource, karat: 14, colourVariant: "yellow",
            compositionNote: "Nominal Au 585 alloyed with silver and copper.", displayColourHex: "#E2BE62"),
        new(YellowGold9Id, "9 kt yellow gold", PreciousMetalFamily.Gold, 11.2d,
            MaterialValueConfidence.NominalReference, NominalSource, karat: 9, colourVariant: "yellow",
            compositionNote: "Nominal Au 375 alloyed with silver and copper.", displayColourHex: "#DDBF70"),
        new(WhiteGold18Id, "18 kt white gold", PreciousMetalFamily.Gold, 14.7d,
            MaterialValueConfidence.NominalReference, NominalSource, karat: 18, colourVariant: "white",
            compositionNote: "Nominal Au 750 alloyed with palladium and silver; nickel-bearing variants differ.",
            displayColourHex: "#E6E4DC"),
        new(WhiteGold14Id, "14 kt white gold", PreciousMetalFamily.Gold, 12.6d,
            MaterialValueConfidence.NominalReference, NominalSource, karat: 14, colourVariant: "white",
            compositionNote: "Nominal Au 585 alloyed with palladium and silver.", displayColourHex: "#E4E2DA"),
        new(RoseGold18Id, "18 kt rose gold", PreciousMetalFamily.Gold, 15.0d,
            MaterialValueConfidence.NominalReference, NominalSource, karat: 18, colourVariant: "rose",
            compositionNote: "Nominal Au 750 with a high copper fraction.", displayColourHex: "#E0A98C"),
        new(RoseGold14Id, "14 kt rose gold", PreciousMetalFamily.Gold, 13.24d,
            MaterialValueConfidence.NominalReference, NominalSource, karat: 14, colourVariant: "rose",
            compositionNote: "Nominal Au 585 with a high copper fraction.", displayColourHex: "#DFA98E"),
        new(Silver925Id, "Sterling silver 925", PreciousMetalFamily.Silver, 10.36d,
            MaterialValueConfidence.NominalReference, NominalSource,
            compositionNote: "Nominal Ag 925 with copper.", displayColourHex: "#D9D9D9"),
        new(Silver999Id, "Fine silver 999", PreciousMetalFamily.Silver, 10.49d,
            MaterialValueConfidence.NominalReference, NominalSource,
            compositionNote: "Nominal Ag 999.", displayColourHex: "#E0E0E0"),
        new(Platinum950Id, "Platinum 950", PreciousMetalFamily.Platinum, 20.64d,
            MaterialValueConfidence.NominalReference, NominalSource,
            compositionNote: "Nominal Pt 950 with iridium or ruthenium.", displayColourHex: "#D6D8DA"),
        new(Palladium950Id, "Palladium 950", PreciousMetalFamily.Palladium, 11.9d,
            MaterialValueConfidence.NominalReference, NominalSource,
            compositionNote: "Nominal Pd 950 with ruthenium.", displayColourHex: "#CFD2D4")
    };

    public static IReadOnlyList<JewelleryMaterial> All => Array.AsReadOnly((JewelleryMaterial[])_all.Clone());

    /// <summary>A catalogue of the standard materials plus any custom entries the caller supplies.</summary>
    public static JewelleryMaterialCatalogue CreateCatalogue(IEnumerable<JewelleryMaterial>? additional = null) =>
        new(additional is null ? All : All.Concat(additional));
}
