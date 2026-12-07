namespace JJ.JewelCad.Domain.Text;

/// <summary>
/// One typeface the engine can use.
///
/// Deliberately holds no glyph geometry. A font is a *reference* — a family name, a style and where it came from — and the
/// geometry is produced when a string is set. Keeping the descriptor free of outlines is what lets a saved design record
/// "Times New Roman Bold" rather than tens of thousands of coordinates, and therefore reopen as editable text.
/// </summary>
public sealed class FontDescriptor
{
    public const int MaximumNameLength = 120;
    public const int MaximumPathLength = 260;

    public FontDescriptor(
        string familyName,
        string styleName,
        FontFamilyCategory category,
        FontOrigin origin,
        bool isBold = false,
        bool isItalic = false,
        double weight = 400d,
        string? filePath = null,
        bool isAvailable = true,
        string? licenceNote = null)
    {
        if ((familyName is null || string.IsNullOrWhiteSpace(familyName)) || familyName.Length > MaximumNameLength)
            throw new DomainValidationException(
                $"A font family name is required and cannot exceed {MaximumNameLength} characters.", nameof(familyName));
        if ((styleName is null || string.IsNullOrWhiteSpace(styleName)) || styleName.Length > MaximumNameLength)
            throw new DomainValidationException(
                $"A font style name is required and cannot exceed {MaximumNameLength} characters.", nameof(styleName));
        if (!Enum.IsDefined(typeof(FontFamilyCategory), category))
            throw new DomainValidationException("The font category is unsupported.", nameof(category));
        if (!Enum.IsDefined(typeof(FontOrigin), origin))
            throw new DomainValidationException("The font origin is unsupported.", nameof(origin));
        if (!Guard.IsFiniteValue(weight) || weight is < 1d or > 1000d)
            throw new DomainValidationException("A font weight must be between 1 and 1000.", nameof(weight));
        if (filePath is not null && (filePath.Length > MaximumPathLength || filePath.Any(char.IsControl)))
            throw new DomainValidationException(
                $"A font file path cannot exceed {MaximumPathLength} characters or contain control characters.",
                nameof(filePath));

        FamilyName = familyName.Trim();
        StyleName = styleName.Trim();
        Category = category;
        Origin = origin;
        IsBold = isBold;
        IsItalic = isItalic;
        Weight = weight;
        FilePath = (filePath is null || string.IsNullOrWhiteSpace(filePath)) ? null : filePath.Trim();
        IsAvailable = isAvailable;
        LicenceNote = (licenceNote is null || string.IsNullOrWhiteSpace(licenceNote)) ? null : licenceNote.Trim();
    }

    public string FamilyName { get; }

    public string StyleName { get; }

    public FontFamilyCategory Category { get; }

    public FontOrigin Origin { get; }

    public bool IsBold { get; }

    public bool IsItalic { get; }

    /// <summary>OpenType weight, 100 to 1000 in steps that correspond to the usual thin-to-black range.</summary>
    public double Weight { get; }

    /// <summary>Absolute path when the font is a single file rather than an installed family.</summary>
    public string? FilePath { get; }

    /// <summary>
    /// False when the font was recorded in a design but is not present on this machine. A design referencing a missing
    /// font must still open, so this is data rather than an error.
    /// </summary>
    public bool IsAvailable { get; }

    /// <summary>What the licence permits, in the words the browser shows the user.</summary>
    public string? LicenceNote { get; }

    /// <summary>Stable identifier used in saved designs and in template references.</summary>
    public string FontId => $"{FamilyName}|{StyleName}";

    /// <summary>
    /// Whether this font may be embedded in a template or a design that leaves this machine.
    ///
    /// A system font may be *referenced* but never redistributed: shipping a copy of a licensed typeface with a template
    /// is a licence breach regardless of the user's intent, and the engine must refuse it rather than leave the decision to
    /// the user's judgement.
    /// </summary>
    public bool IsRedistributable => Origin is FontOrigin.Bundled;

    /// <summary>
    /// Whether the geometry produced from this font may be saved into a design file. Glyph *outlines* are derivative
    /// works in most licences, but a design the user made for themselves is not redistribution, so this is true for every
    /// origin; the distinction that matters is <see cref="IsRedistributable"/>.
    /// </summary>
    public bool AllowsDesignUse => IsAvailable;

    /// <summary>A substitute is only acceptable if it exists; checked by the resolver rather than asserted here.</summary>
    public FontDescriptor AsUnavailable() => new(
        FamilyName, StyleName, Category, Origin, IsBold, IsItalic, Weight, FilePath, isAvailable: false, LicenceNote);

    /// <summary>Returns a copy marked available or unavailable, keeping every other attribute.</summary>
    public FontDescriptor WithAvailability(bool available) => new(
        FamilyName, StyleName, Category, Origin, IsBold, IsItalic, Weight, FilePath, available, LicenceNote);

    /// <summary>Shows the family and style, noting when the font is missing so a log line is unambiguous.</summary>
    public override string ToString() => IsAvailable ? FontId : $"{FontId} (missing)";
}

/// <summary>
/// The outcome of asking for a font: either the font, or a substitute plus the reason it was substituted.
///
/// Substitution is never silent. A design set in a substituted face is a different design, and the user has to know before
/// they approve a preview — which is why <see cref="WasSubstituted"/> is a first-class field rather than a log line.
/// </summary>
public sealed record FontResolution(
    FontDescriptor Font,
    FontDescriptor? Requested,
    bool WasSubstituted,
    string? Reason)
{
    public bool IsExact => !WasSubstituted;
}

/// <summary>
/// The catalogue of fonts this installation can offer.
///
/// Discovery is separated from the interface so the WPF layer never touches the filesystem and the domain never depends on
/// WPF. The provider is supplied by the host — on Windows it enumerates installed families; in a test it supplies a fixed
/// list — which is what makes font handling testable without a desktop session.
/// </summary>
public interface IFontCatalogue
{
    /// <summary>Every font this installation knows about, available or not.</summary>
    public IReadOnlyList<FontDescriptor> All { get; }

    /// <summary>Only the fonts that can actually be used for geometry right now.</summary>
    public IReadOnlyList<FontDescriptor> Available { get; }

    /// <summary>
    /// Resolves a requested family and style. Never returns null: when nothing matches, a documented fallback is returned
    /// with the reason, because refusing to set text at all would be a worse outcome than setting it in a substitute.
    /// </summary>
    public FontResolution Resolve(string familyName, string? styleName = null);

    /// <summary>Searches by family, style and category. An empty query returns the available fonts in name order.</summary>
    public IReadOnlyList<FontDescriptor> Search(string? query, FontFamilyCategory? category = null);
}

/// <summary>
/// A font catalogue over a fixed list, with the fallback rules the engine guarantees.
///
/// This is the implementation the tests exercise, and the base the Windows provider is built on: the Windows layer only has
/// to produce the list. Keeping the resolution rules here means the fallback a customer sees does not depend on which
/// platform enumerated the fonts.
/// </summary>
public sealed class FontCatalogue : IFontCatalogue
{
    public const int MaximumFonts = 20000;

    private readonly FontDescriptor[] _all;
    private readonly Dictionary<string, FontDescriptor> _byId = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The font used when nothing else can be resolved: a bundled sans-serif, which every installation has.</summary>
    public static FontDescriptor FallbackFont { get; } = new(
        "Inter", "Regular", FontFamilyCategory.SansSerif, FontOrigin.Bundled,
        licenceNote: "SIL Open Font License 1.1: may be bundled and redistributed with the application.");

    public FontCatalogue(IEnumerable<FontDescriptor> fonts)
    {
        if (fonts is null) throw new ArgumentNullException(nameof(fonts));
        var list = fonts.Where(font => font is not null).ToArray();
        if (list.Length > MaximumFonts)
            throw new DomainValidationException($"A font catalogue holds at most {MaximumFonts} fonts.", nameof(fonts));

        // First registration of an id wins, so a bundled font cannot be shadowed by a system font of the same name.
        foreach (var font in list)
            _byId.TryAdd(font.FontId, font);

        _all = _byId.Values.OrderBy(font => font.FamilyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(font => font.StyleName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IReadOnlyList<FontDescriptor> All => Array.AsReadOnly(_all);

    public IReadOnlyList<FontDescriptor> Available =>
        Array.AsReadOnly(_all.Where(font => font.IsAvailable).ToArray());

    /// <summary>Resolves a family and optional style, substituting with a stated reason rather than failing.</summary>
    public FontResolution Resolve(string familyName, string? styleName = null)
    {
        if ((familyName is null || string.IsNullOrWhiteSpace(familyName))) return Substitute(null, "No font family was requested.");

        var family = familyName.Trim();
        if (styleName is not null)
        {
            var exactId = $"{family}|{styleName.Trim()}";
            if (_byId.TryGetValue(exactId, out var exact))
                return exact.IsAvailable
                    ? new FontResolution(exact, exact, false, null)
                    : Substitute(exact, $"'{exact.FontId}' is installed for this design but is not available on this " +
                                        "machine.");
        }

        // Same family, any style: prefer a regular upright, then anything available from the family.
        var familyMatches = _all.Where(font => string.Equals(font.FamilyName, family, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (familyMatches.Length > 0)
        {
            var preferred = familyMatches.FirstOrDefault(font => font.IsAvailable && !font.IsItalic && !font.IsBold)
                            ?? familyMatches.FirstOrDefault(font => font.IsAvailable)
                            ?? familyMatches[0];
            return preferred.IsAvailable
                ? new FontResolution(preferred, preferred, false, null)
                : Substitute(preferred, $"The '{family}' family is not available on this machine.");
        }

        return Substitute(null, $"The font '{family}' is not installed and is not bundled with the application.");
    }

    /// <summary>Searches by family, style and category; available fonts sort first.</summary>
    public IReadOnlyList<FontDescriptor> Search(string? query, FontFamilyCategory? category = null)
    {
        var text = (query is null || string.IsNullOrWhiteSpace(query)) ? null : query.Trim();
        IEnumerable<FontDescriptor> results = _all;

        if (category is { } wanted) results = results.Where(font => font.Category == wanted);

        if (text is not null)
        {
            var folded = FoldForSearch(text);
            results = results.Where(font =>
                FoldForSearch(font.FamilyName).Contains(folded) ||
                FoldForSearch(font.StyleName).Contains(folded) ||
                FoldForSearch(font.Category.ToString()).Contains(folded));
        }

        return Array.AsReadOnly(results
            .OrderByDescending(font => font.IsAvailable)
            .ThenBy(font => font.FamilyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(font => font.StyleName, StringComparer.OrdinalIgnoreCase)
            .ToArray());
    }

    /// <summary>
    /// Builds the substitute. Preference order is deliberate: the requested family's nearest available style first (already
    /// handled by the callers), then the fallback font, then any available font at all. Only when nothing in the catalogue is
    /// available does it report the fallback descriptor as itself unavailable — which is the honest answer, and the reason a
    /// caller must check <c>Font.IsAvailable</c> before generating geometry.
    /// </summary>
    private FontResolution Substitute(FontDescriptor? requested, string reason)
    {
        var fallback = _byId.TryGetValue(FallbackFont.FontId, out var bundled) && bundled.IsAvailable
            ? bundled
            : _all.FirstOrDefault(font => font.IsAvailable) ?? FallbackFont.AsUnavailable();
        return new FontResolution(fallback, requested, true, reason);
    }

    private static string FoldForSearch(string text) =>
        text.Replace(" ", string.Empty).ToLowerInvariant();
}

/// <summary>
/// The typography presets a jeweller actually asks for.
///
/// A preset is not a font: it is a coherent combination of a family preference, size, spacing and case, chosen so the words
/// a customer types come out looking like the style they named. That is why the presets carry spacing and case rather than
/// only a family — "Elegant" set at default tracking in a default size does not read as elegant.
/// </summary>
public static class LetteringPresets
{
    /// <summary>One named typographic combination: family preference, size, tracking and case.</summary>
    public sealed record LetteringPreset(
        string Id,
        string Name,
        string Description,
        string PreferredFamily,
        FontFamilyCategory PreferredCategory,
        double SizeMillimeters,
        double TrackingMillimeters,
        bool Uppercase,
        bool Italic);

    public static IReadOnlyList<LetteringPreset> All { get; } = new[]
    {
        new LetteringPreset("elegant", "Elegant", "A light italic serif with open tracking, for a name across a ring.",
            "Cormorant Garamond", FontFamilyCategory.Serif, 5.4d, 0.18d, Uppercase: false, Italic: true),
        new LetteringPreset("classic", "Classic", "A regular serif at a comfortable size, suited to engraving.",
            "Times New Roman", FontFamilyCategory.Serif, 5.0d, 0.05d, Uppercase: false, Italic: false),
        new LetteringPreset("modern", "Modern", "A clean sans-serif with generous spacing.",
            "Segoe UI", FontFamilyCategory.SansSerif, 5.2d, 0.20d, Uppercase: true, Italic: false),
        new LetteringPreset("minimal", "Minimal", "A small sans-serif, tight to the metal, for a discreet mark.",
            "Segoe UI", FontFamilyCategory.SansSerif, 3.6d, 0.02d, Uppercase: true, Italic: false),
        new LetteringPreset("vintage", "Vintage", "A heavy serif with tight tracking, for a signet face.",
            "Georgia", FontFamilyCategory.Serif, 5.0d, -0.05d, Uppercase: true, Italic: false),
        new LetteringPreset("decorative", "Decorative", "An ornate display face for a statement nameplate.",
            "Brush Script MT", FontFamilyCategory.Script, 7.0d, 0.10d, Uppercase: false, Italic: false)
    };

    /// <summary>Looks a preset up by identifier, case-insensitively.</summary>
    public static LetteringPreset? Find(string id) =>
        (id is null || string.IsNullOrWhiteSpace(id))
            ? null
            : All.FirstOrDefault(preset => string.Equals(preset.Id, id, StringComparison.OrdinalIgnoreCase));
}
