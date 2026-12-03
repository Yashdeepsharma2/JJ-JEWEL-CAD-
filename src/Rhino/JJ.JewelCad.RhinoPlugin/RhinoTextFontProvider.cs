using JJ.JewelCad.Domain.Text;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Enumerates the fonts this Windows installation can actually set text in.
///
/// Discovery reads the font directory rather than querying a graphics API, because the domain needs a *file* it can decode:
/// a family that Windows lists but whose outlines sit in a PostScript container cannot produce glyph geometry here, and
/// advertising it would move the failure from "this font is not available" to "the letters came out wrong".
///
/// The enumeration is deliberately shallow — no recursion into subdirectories — and every file is opened read-only and
/// briefly. Font files are large and numerous; a catalogue is built once at startup and cached, so the cost is paid once.
/// </summary>
internal static class RhinoTextFontProvider
{
    /// <summary>Extensions the decoder can read. An OpenType file with TrueType outlines shares the .ttf extension.</summary>
    private static readonly string[] Extensions = { ".ttf", ".ttc" };

    /// <summary>
    /// Builds a catalogue from the system font directory.
    ///
    /// A directory that cannot be read yields an empty catalogue rather than an exception. The consequence is a text
    /// operation that reports "the font is not available", which is true and actionable, instead of a Rhino that fails to
    /// start because a font folder had a permissions problem.
    /// </summary>
    public static IFontCatalogue CreateSystemCatalogue()
    {
        var descriptors = new List<FontDescriptor>();
        foreach (var directory in CandidateDirectories())
        {
            try
            {
                if (!Directory.Exists(directory)) continue;
                foreach (var file in Directory.EnumerateFiles(directory))
                {
                    var extension = Path.GetExtension(file);
                    if (!IsSupportedExtension(extension)) continue;
                    var family = Path.GetFileNameWithoutExtension(file);
                    if (string.IsNullOrWhiteSpace(family)) continue;

                    descriptors.Add(new FontDescriptor(
                        Sanitize(family),
                        "Regular",
                        FontFamilyCategory.Unknown,
                        FontOrigin.SystemInstalled,
                        filePath: file,
                        isAvailable: true));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                                   System.Security.SecurityException or ArgumentException)
            {
                // A font directory that cannot be listed contributes nothing; the other directories still do.
            }
        }

        // The engine guarantees a usable fallback, so the catalogue is never empty in effect: FontCatalogue.Substitute falls
        // back to the bundled face and reports that it did. Registering it explicitly makes the list show it.
        if (descriptors.All(font => !string.Equals(font.FontId, FontCatalogue.FallbackFont.FontId,
                StringComparison.OrdinalIgnoreCase)))
        {
            descriptors.Add(FontCatalogue.FallbackFont);
        }

        return new FontCatalogue(descriptors);
    }

    /// <summary>Whether the decoder can read a file with this extension.</summary>
    public static bool IsSupportedExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension)) return false;
        foreach (var supported in Extensions)
            if (string.Equals(extension, supported, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>
    /// Where fonts may live. The user-specific directory comes second so a per-user install is still found when the
    /// machine-wide directory cannot be read.
    /// </summary>
    private static IEnumerable<string> CandidateDirectories()
    {
        var system = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        if (!string.IsNullOrWhiteSpace(system)) yield return system;

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrWhiteSpace(windows))
        {
            var fonts = Path.Combine(windows, "Fonts");
            if (!string.Equals(fonts, system, StringComparison.OrdinalIgnoreCase)) yield return fonts;
        }

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(local)) yield return Path.Combine(local, "Microsoft", "Windows", "Fonts");
    }

    /// <summary>
    /// Makes a file name usable as a family name.
    ///
    /// Real family names come from the font's own name table, which this decoder does not read. The file stem is a close
    /// enough label for a list the user picks from, and being honest about that is better than inventing a prettier name
    /// that does not match what the font calls itself.
    /// </summary>
    private static string Sanitize(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0) trimmed = "Font";
        if (trimmed.Length > FontDescriptor.MaximumNameLength)
            trimmed = trimmed.Substring(0, FontDescriptor.MaximumNameLength);
        return trimmed;
    }

    /// <summary>
    /// Reads a font file for the decoder, understanding the bundled convention the font library uses.
    ///
    /// Returns null rather than throwing for a missing or unreadable file, because every caller's next step is to report
    /// "this font cannot be used" — which is exactly what a null means here.
    /// </summary>
    public static byte[]? ReadFontFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;

        // "bundled:<FontId>" names a face that ships with the application. The plugin resolves it against its own resource
        // folder; a machine that has never installed the face still gets the same lettering every other machine does.
        if (path.StartsWith("bundled:", StringComparison.OrdinalIgnoreCase))
            return ReadBundled(path.Substring("bundled:".Length));

        try
        {
            if (!File.Exists(path)) return null;
            var info = new FileInfo(path);
            if (info.Length <= 0 || info.Length > MaximumFontBytes) return null;
            return File.ReadAllBytes(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                               System.Security.SecurityException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The largest font file this will read. A corrupt or mislabelled file must not exhaust memory.</summary>
    public const long MaximumFontBytes = 64L * 1024L * 1024L;

    /// <summary>
    /// Reads a bundled face from the plugin's font folder.
    ///
    /// The folder sits beside the plugin assembly, which is how Rhino loads plugins, so the font travels with the .rhp. A
    /// missing folder means the installation is incomplete, which is reported as "this font cannot be used" rather than
    /// crashing a text operation.
    /// </summary>
    private static byte[]? ReadBundled(string fontId)
    {
        try
        {
            var directory = Path.Combine(
                Path.GetDirectoryName(typeof(RhinoTextFontProvider).Assembly.Location) ?? string.Empty, "Fonts");
            if (!Directory.Exists(directory)) return null;

            // A font id is "Family|Style"; the file on disk is named after the family only, which keeps one font file from
            // being duplicated for each style it contains.
            var family = fontId.Split('|')[0];
            foreach (var extension in Extensions)
            {
                var candidate = Path.Combine(directory, family + extension);
                if (!File.Exists(candidate)) continue;
                var info = new FileInfo(candidate);
                if (info.Length <= 0 || info.Length > MaximumFontBytes) return null;
                return File.ReadAllBytes(candidate);
            }
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                               System.Security.SecurityException or ArgumentException)
        {
            return null;
        }
    }
}
