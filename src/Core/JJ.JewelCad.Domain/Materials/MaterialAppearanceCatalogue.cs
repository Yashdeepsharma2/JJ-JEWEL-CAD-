using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Materials;

/// <summary>
/// The appearance library: every material appearance this installation knows, at every version it knows them at.
///
/// <para><b>Version resolution is exact, not nearest.</b> A design that asks for <c>jj.appearance.metal.gold.yellow.polished</c>
/// at version 1 gets version 1 if it exists. If it does not, the catalogue says so rather than quietly serving version 2,
/// because version 2 is a different set of numbers and a customer may have approved the render made with version 1.</para>
///
/// <para>This mirrors <see cref="JewelleryMaterialCatalogue"/>: resolve by id and version, never substitute, and make the
/// refusal name what is missing.</para>
/// </summary>
public sealed class MaterialAppearanceCatalogue
{
    public const int MaximumAppearances = 5000;

    private readonly Dictionary<string, SortedDictionary<int, MaterialAppearance>> _byId =
        new(StringComparer.OrdinalIgnoreCase);

    public MaterialAppearanceCatalogue(IEnumerable<MaterialAppearance> appearances)
    {
        if (appearances is null) throw new ArgumentNullException(nameof(appearances));

        var count = 0;
        foreach (var appearance in appearances)
        {
            if (appearance is null) continue;
            if (++count > MaximumAppearances)
                throw new DomainValidationException(
                    $"An appearance catalogue holds at most {MaximumAppearances} entries.", nameof(appearances));

            if (!_byId.TryGetValue(appearance.Id, out var versions))
            {
                versions = new SortedDictionary<int, MaterialAppearance>();
                _byId[appearance.Id] = versions;
            }

            // Two records at the same id and version is a contradiction: one of them is wrong and there is no way to tell
            // which. Refused rather than last-one-wins, which would make the library's content depend on load order.
            if (versions.ContainsKey(appearance.Version))
                throw new DomainValidationException(
                    $"The appearance '{appearance.Id}' has two records at version {appearance.Version}. Two records at one " +
                    "version is a contradiction and loading order would decide which one a design saw.",
                    nameof(appearances));

            versions[appearance.Version] = appearance;
        }

        var latest = new List<MaterialAppearance>();
        foreach (var versions in _byId.Values)
            latest.Add(versions[versions.Keys.Max()]);

        Latest = Array.AsReadOnly(latest
            .OrderBy(appearance => appearance.Category)
            .ThenBy(appearance => appearance.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray());
    }

    /// <summary>The newest version of each distinct appearance, which is what a picker shows.</summary>
    public IReadOnlyList<MaterialAppearance> Latest { get; }

    /// <summary>Every version of every appearance, for the version history view.</summary>
    public IEnumerable<MaterialAppearance> EveryVersion() =>
        _byId.Values.SelectMany(versions => versions.Values);

    /// <summary>
    /// Resolves an appearance at an exact version, or returns null and a refusal naming what is missing.
    ///
    /// The refusal distinguishes "no such appearance" from "that appearance exists but not at that version", because the fixes
    /// are different: one needs importing a library, the other needs upgrading a design.
    /// </summary>
    public (MaterialAppearance? Appearance, string? Error) Resolve(string appearanceId, int version)
    {
        if ((appearanceId is null || string.IsNullOrWhiteSpace(appearanceId)))
            return (null, "No appearance id was supplied.");

        if (!_byId.TryGetValue(appearanceId, out var versions))
            return (null, $"The appearance '{appearanceId}' is not in this library.");

        if (versions.TryGetValue(version, out var exact))
            return (exact, null);

        var available = string.Join(", ", versions.Keys);
        return (null,
            $"The appearance '{appearanceId}' exists but not at version {version} (available: {available}). It is not " +
            "substituted with another version: a later version is a different set of numbers.");
    }

    /// <summary>The newest version of an appearance, for "apply the current gold".</summary>
    public MaterialAppearance? LatestVersionOf(string appearanceId) =>
        (appearanceId is null || string.IsNullOrWhiteSpace(appearanceId)) || !_byId.TryGetValue(appearanceId, out var versions)
            ? null
            : versions[versions.Keys.Max()];

    /// <summary>Every appearance in a category, newest version of each.</summary>
    public IReadOnlyList<MaterialAppearance> InCategory(MaterialCategory category) =>
        Array.AsReadOnly(Latest.Where(appearance => appearance.Category == category).ToArray());

    /// <summary>
    /// Appearances whose name or notes contain the search text, for the Material Editor's search box.
    ///
    /// Case-insensitive and matches the description too, because a user searching "rose" should find "18 kt rose gold" whether
    /// or not the word is in the name.
    /// </summary>
    public IReadOnlyList<MaterialAppearance> Search(string? text)
    {
        if ((text is null || string.IsNullOrWhiteSpace(text))) return Latest;

        var needle = text.Trim();
        return Array.AsReadOnly(Latest
            .Where(appearance =>
                appearance.Name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0 ||
                appearance.Id.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (appearance.Description?.IndexOf(needle, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 ||
                appearance.Finish.ToString().IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)
            .ToArray());
    }

    /// <summary>
    /// A catalogue of the built-in library plus any user-supplied appearances.
    ///
    /// A user appearance that shares an id with a built-in at a free version is added as a new version rather than rejected —
    /// that is how a corrected preset is published without breaking designs that used the old numbers.
    /// </summary>
    public static MaterialAppearanceCatalogue CreateDefault(IEnumerable<MaterialAppearance>? userAppearances = null) =>
        new(userAppearances is null
            ? BuiltInAppearances()
            : BuiltInAppearances().Concat(userAppearances));

    /// <summary>Every appearance shipped with the application.</summary>
    public static IReadOnlyList<MaterialAppearance> BuiltInAppearances() =>
        Array.AsReadOnly(MetalAppearances.All
            .Concat(GemstoneAppearances.All)
            .Concat(EnamelAppearances.All)
            .Concat(DecorativeMaterialAppearances.All)
            .ToArray());

    /// <summary>
    /// A health check over the library: entries that are internally suspicious in a way a user should be told about.
    ///
    /// Deliberately small. It reports what can be known without a renderer — a metal with refraction, a stone with metallic
    /// response — rather than pretending to judge whether a colour "looks right".
    /// </summary>
    public IReadOnlyList<(MaterialAppearance Appearance, string Note)> SuspiciousEntries()
    {
        var suspicious = new List<(MaterialAppearance, string)>();

        foreach (var appearance in EveryVersion())
        {
            if (appearance.Category == MaterialCategory.Metal && appearance.Shader.IndexOfRefraction != 1d)
                suspicious.Add((appearance,
                    "A metal appearance has a refractive index other than 1. A metal does not transmit light; the value will " +
                    "be ignored by some renderers and produce odd refraction in others."));

            if (appearance.Category == MaterialCategory.Gemstone && appearance.Shader.Metallic > 0d)
                suspicious.Add((appearance,
                    "A gemstone appearance has a metallic response. It will reflect like metal and read as foil rather than as a " +
                    "stone."));

            if (appearance.Category == MaterialCategory.Gemstone && appearance.HasPhysicalLink)
                suspicious.Add((appearance,
                    "A gemstone appearance is linked to a precious-metal physical material. A stone and a metal are different " +
                    "things; the link would let a mass estimate treat the stone as metal."));
        }

        return suspicious.AsReadOnly();
    }

    /// <summary>
    /// Duplicates a built-in appearance as a user-owned one under a new id.
    ///
    /// Kept on the catalogue so the "cannot edit built-ins in place" rule lives in one place rather than in every caller.
    /// </summary>
    public static MaterialAppearance DuplicateAsUserPreset(MaterialAppearance source, string newId, string newName)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (!source.IsBuiltIn)
            throw new DomainValidationException(
                $"'{source.Name}' is already a user appearance; duplicate it with a new id directly.", nameof(source));

        return source.DuplicatedAs(newId, newName);
    }
}

/// <summary>
/// Enamel and coloured-surface appearances, which Task 4.6 asks for.
///
/// Enamel is glass fused onto metal, and its appearance is dominated by two things a shader cannot do: the colour is a thin
/// layer over a reflective body, and the surface is often slightly domed. These presets approximate the look with a glossy
/// coloured dielectric and say so, rather than pretending to model a vitreous layer.
/// </summary>
public static class EnamelAppearances
{
    public const string RedId = "jj.appearance.enamel.red";
    public const string BlueId = "jj.appearance.enamel.blue";
    public const string GreenId = "jj.appearance.enamel.green";
    public const string BlackId = "jj.appearance.enamel.black";
    public const string WhiteId = "jj.appearance.enamel.white";
    public const string OpalescentId = "jj.appearance.enamel.opalescent";

    private static readonly IReadOnlyList<MaterialAppearance> _all = Array.AsReadOnly(Build().ToArray());

    public static IReadOnlyList<MaterialAppearance> All => _all;

    public static MaterialAppearance For(string id)
    {
        var preset = _all.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
        return preset ?? throw new DomainValidationException("The enamel appearance preset is unsupported.", nameof(id));
    }

    private static IEnumerable<MaterialAppearance> Build()
    {
        yield return Enamel(RedId, "Red enamel", "#B3122B", "Deep glossy red enamel over metal.",
            "Approximated as a glossy coloured dielectric. The vitreous layer and its domed surface are not modelled.");
        yield return Enamel(BlueId, "Blue enamel", "#1B3F8B", "Deep glossy cobalt blue enamel.",
            "Approximated as a glossy coloured dielectric; not a simulation of a fired glass layer.");
        yield return Enamel(GreenId, "Green enamel", "#1F6B3A", "Deep glossy green enamel.",
            "Approximated as a glossy coloured dielectric; not a simulation of a fired glass layer.");
        yield return Enamel(BlackId, "Black enamel", "#131313", "Glossy black enamel.",
            "Approximated as a glossy coloured dielectric; not a simulation of a fired glass layer.");
        yield return Enamel(WhiteId, "White enamel", "#F0EDE6", "Glossy white enamel.",
            "Approximated as a glossy coloured dielectric; not a simulation of a fired glass layer.");
        yield return Enamel(OpalescentId, "Opalescent enamel", "#E8E4F5", "Pale opalescent enamel with a soft sheen.",
            "The opalescent effect comes from light scattering within the glass, which a surface shader approximates rather " +
            "than reproduces. Stated so the preset is not mistaken for a physically accurate model.");
    }

    private static MaterialAppearance Enamel(string id, string name, string hex, string description, string notes)
    {
        var colour = AppearanceColour.FromHex(hex);

        return MaterialAppearance.Create(
            id,
            name,
            MaterialCategory.Enamel,
            // Enamel is a dielectric: a high refractive index above 1 is correct here (fired glass is around 1.5), unlike a
            // metal. It is glossy, so roughness is low and transmission is zero — it is not transparent, only glossy.
            ShaderParameters.Create(
                colour,
                reflectivity: 0.62d,
                roughness: 0.06d,
                transparency: 0d,
                indexOfRefraction: 1.50d,
                transmissionRefraction: 0d,
                fresnelReflections: true,
                metallic: 0d,
                specular: colour.Lighten(0.40d)),
            SurfaceFinish.Polished,
            physicalMaterialId: null,
            physicalMaterialVersion: null,
            description: description,
            notes: notes,
            isBuiltIn: true,
            colourProvenance: AppearanceProvenance.Stylistic);
    }
}
