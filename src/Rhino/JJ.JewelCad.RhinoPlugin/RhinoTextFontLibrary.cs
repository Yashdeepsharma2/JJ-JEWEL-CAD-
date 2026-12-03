using JJ.JewelCad.Domain.Text;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Supplies decoded font outlines to the text engine, and states plainly when the requested face is not the one that will
/// be set.
///
/// Why this is a separate type rather than a call inside the engine: decoding a TTF is the single most expensive thing a text
/// operation does, and rebuilding lettering happens on every edit of a nameplate. Caching a decoded face here means dragging
/// a size slider costs one decode rather than one per redraw.
///
/// It also owns the substitution decision. The domain's <see cref="FontCatalogue"/> is careful to never substitute silently,
/// and this type preserves that: a substitution is returned as a <see cref="FontResolution"/> carrying the reason, so the
/// caller can put it in front of the user before they approve a preview. Lettering set in the wrong typeface is a different
/// design, and it must not slip through as a log line.
/// </summary>
internal sealed class RhinoTextFontLibrary
{
    /// <summary>How many decoded faces stay resident. Each face holds its own outline data, so this is bounded deliberately.</summary>
    public const int MaximumCachedFonts = 24;

    private readonly IFontCatalogue _catalogue;
    private readonly Func<string, byte[]?> _readFile;
    private readonly Dictionary<string, TrueTypeFont> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _cacheOrder = new();
    private readonly object _gate = new();

    /// <summary>
    /// Creates a library over a catalogue and a file reader.
    ///
    /// The reader is injected so this type never touches the filesystem itself: the plugin supplies a real reader, a test
    /// supplies bytes from memory, and neither has to fabricate a font file on disk to exercise the substitution rules.
    /// </summary>
    public RhinoTextFontLibrary(IFontCatalogue catalogue, Func<string, byte[]?> readFile)
    {
        _catalogue = catalogue ?? throw new ArgumentNullException(nameof(catalogue));
        _readFile = readFile ?? throw new ArgumentNullException(nameof(readFile));
    }

    public IFontCatalogue Catalogue => _catalogue;

    /// <summary>
    /// Resolves a family and style to usable outlines.
    ///
    /// Returns false only when no face can be set at all — that is, when even the substituted font cannot be decoded. Every
    /// other outcome returns true and reports the substitution through <paramref name="resolution"/>, because refusing to
    /// set text when a usable fallback exists is the worse behaviour: the customer would get an empty design instead of a
    /// design in a face they can be told about and change.
    /// </summary>
    public bool TryResolve(
        string familyName,
        string? styleName,
        out IFontOutlineSource? font,
        out FontResolution resolution,
        out string? error)
    {
        font = null;
        error = null;
        resolution = _catalogue.Resolve(familyName, styleName);

        var requested = resolution.Font;

        // A bundled face resolves to a descriptor with no path: it is embedded in the application and the host reader
        // understands the pseudo-path convention "bundled:<FontId>". Anything else needs a real file.
        var path = requested.FilePath;
        if (string.IsNullOrWhiteSpace(path))
        {
            path = BundlePathFor(requested);
        }

        var bytes = _readFile(path!);
        if (bytes is null || bytes.Length == 0)
        {
            error = resolution.WasSubstituted
                ? $"The font '{familyName}' is not available and the substitute '{requested.FontId}' could not be read " +
                  $"from '{path}'. Install the font, or choose one from the font list."
                : $"The font '{requested.FontId}' could not be read from '{path}'. It is registered but its file is missing.";
            return false;
        }

        var decoded = GetOrLoad(requested.FontId, path!, bytes, out var decodeError);
        if (decoded is null)
        {
            error = $"The font file '{path}' could not be decoded: {decodeError} " +
                    "Text cannot be set in a face the engine cannot read.";
            return false;
        }

        font = decoded;
        return true;
    }

    /// <summary>
    /// Decodes a face once and reuses it.
    ///
    /// The cache is keyed by font id rather than path because the same family reaches this type from the catalogue with a
    /// path and from the bundled convention without one; both must share one decoded face.
    /// </summary>
    private TrueTypeFont? GetOrLoad(string fontId, string path, byte[] bytes, out string? error)
    {
        lock (_gate)
        {
            if (_cache.TryGetValue(fontId, out var cached))
            {
                error = null;
                return cached;
            }
        }

        if (!TrueTypeFont.TryLoad(bytes, out var loaded, out var failure, faceName: fontId) || loaded is null)
        {
            error = failure;
            return null;
        }

        error = null;
        lock (_gate)
        {
            if (_cache.ContainsKey(fontId)) return _cache[fontId];
            if (_cache.Count >= MaximumCachedFonts)
            {
                var evicted = _cacheOrder.Count > 0 ? _cacheOrder.Dequeue() : null;
                if (evicted is not null) _cache.Remove(evicted);
            }
            _cache[fontId] = loaded;
            _cacheOrder.Enqueue(fontId);
        }
        return loaded;
    }

    /// <summary>
    /// The loader convention for a bundled face: the host's reader recognises it and returns the embedded bytes. Spelling it
    /// out here keeps a bundled font working on a machine that has never installed it, which is the whole point of bundling.
    /// </summary>
    public static string BundlePathFor(FontDescriptor font) => "bundled:" + font.FontId;

    /// <summary>Drops every decoded face, for when the host's font set changes.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _cache.Clear();
            _cacheOrder.Clear();
        }
    }
}
