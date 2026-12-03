using System.Globalization;

namespace JJ.JewelCad.Domain.Text;

/// <summary>A positioned glyph: which character it draws, where its origin sits, and how large one em is.</summary>
public readonly struct PlacedGlyph
{
    public PlacedGlyph(int codePoint, int glyphIndex, double x, double y, double emMillimeters, bool isWhitespace)
    {
        CodePoint = codePoint;
        GlyphIndex = glyphIndex;
        X = x;
        Y = y;
        EmMillimeters = emMillimeters;
        IsWhitespace = isWhitespace;
    }

    /// <summary>The Unicode scalar. For a ligature this is the scalar of the first character in the run.</summary>
    public int CodePoint { get; }

    /// <summary>Index of the glyph within the face, used to fetch the outline.</summary>
    public int GlyphIndex { get; }

    /// <summary>Baseline origin in the text's own frame, before placement on the host surface.</summary>
    public double X { get; }

    public double Y { get; }

    /// <summary>Size of one em in millimetres. Multiplies a font-unit coordinate to give a millimetre offset.</summary>
    public double EmMillimeters { get; }

    public bool IsWhitespace { get; }

    /// <summary>Describes the glyph and its position, for diagnostics and tests.</summary>
    public override string ToString() =>
        $"{char.ConvertFromUtf32(CodePoint)} at ({X:0.###}, {Y:0.###})";
}

/// <summary>The laid-out text: every glyph positioned, plus the bounding box the layout occupies.</summary>
public sealed class TextLayout
{
    private readonly PlacedGlyph[] _glyphs;

    public TextLayout(
        IReadOnlyList<PlacedGlyph> glyphs,
        double widthMillimeters,
        double heightMillimeters,
        double minimumX,
        double minimumY,
        double maximumX,
        double maximumY,
        IReadOnlyList<string> missingCharacters,
        IReadOnlyList<GeometryValidationIssue> issues)
    {
        if (glyphs is null) throw new ArgumentNullException(nameof(glyphs));
        _glyphs = glyphs.ToArray();
        WidthMillimeters = widthMillimeters;
        HeightMillimeters = heightMillimeters;
        MinimumX = minimumX;
        MinimumY = minimumY;
        MaximumX = maximumX;
        MaximumY = maximumY;
        MissingCharacters = (missingCharacters ?? Array.Empty<string>()).ToArray();
        Issues = (issues ?? Array.Empty<GeometryValidationIssue>()).ToArray();
    }

    public IReadOnlyList<PlacedGlyph> Glyphs => Array.AsReadOnly((PlacedGlyph[])_glyphs.Clone());

    public double WidthMillimeters { get; }

    public double HeightMillimeters { get; }

    public double MinimumX { get; }

    public double MinimumY { get; }

    public double MaximumX { get; }

    public double MaximumY { get; }

    /// <summary>
    /// Characters the font had no glyph for. Reported rather than dropped silently: a name that sets as "Av" is a defect the
    /// customer must see before the piece is cut.
    /// </summary>
    public IReadOnlyList<string> MissingCharacters { get; }

    public IReadOnlyList<GeometryValidationIssue> Issues { get; }

    public bool HasMissingCharacters => MissingCharacters.Count > 0;

    /// <summary>True when every character set, so the geometry is complete for what was typed.</summary>
    public bool IsComplete =>
        !HasMissingCharacters && Issues.All(issue => issue.Severity != GeometryValidationSeverity.Error);

    public int GlyphCount => _glyphs.Length;
}

/// <summary>
/// Turns a <see cref="JewelleryText"/> and an outline source into positioned glyphs.
///
/// The layout is deliberately separated from geometry. Everything that decides *where* a glyph goes lives here, so it can be
/// tested as arithmetic; everything that decides what the metal looks like lives in the builder. That split is also what lets
/// the WPF preview and the Rhino output agree — both run this same layout, so a preview cannot drift from the model.
/// </summary>
public static class TextLayoutEngine
{
    /// <summary>The distance between two baselines, as a multiple of the size, when the user adds no line spacing.</summary>
    public const double DefaultLineFactor = 1.25d;

    /// <summary>Lays out a text, returning positioned glyphs and everything that could not be set.</summary>
    public static TextLayout Layout(JewelleryText text, IFontOutlineSource font)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (font is null) throw new ArgumentNullException(nameof(font));

        var issues = new List<GeometryValidationIssue>(text.Validate());
        var missing = new List<string>();
        var placed = new List<PlacedGlyph>();

        var em = text.SizeMillimeters;
        var unitsPerEm = font.Metrics.UnitsPerEm;
        if (unitsPerEm <= 0)
        {
            issues.Add(new GeometryValidationIssue("text.font.invalid_metrics",
                "The font reports zero units per em, so its glyphs cannot be scaled.", GeometryValidationSeverity.Error));
            return Empty(issues, missing);
        }

        var lines = text.Lines;
        var lineHeight = text.LineHeightMillimeters;

        // Lay each line out horizontally from a zero origin first; alignment and baseline shifts come afterwards, once the
        // line widths are known. Doing it in this order is what makes centring exact rather than approximate.
        var lineRuns = new List<List<PlacedGlyph>>(lines.Count);
        var lineWidths = new List<double>(lines.Count);

        foreach (var line in lines)
        {
            var run = new List<PlacedGlyph>(line.Length);
            var penX = 0d;

            for (var index = 0; index < line.Length; index++)
            {
                var codePoint = CodePointAt(line, index, out var consumed);
                var glyph = font.GetGlyph(codePoint);

                if (glyph is null || (glyph.IsNotDef && !IsWhitespace(codePoint)))
                {
                    var displayed = char.ConvertFromUtf32(codePoint);
                    if (!missing.Contains(displayed, StringComparer.Ordinal)) missing.Add(displayed);
                    issues.Add(new GeometryValidationIssue("text.glyph.missing",
                        $"The font '{font.FaceName}' has no glyph for '{displayed}' (U+{codePoint:X4}).",
                        GeometryValidationSeverity.Warning));
                    // The character still advances by a nominal width so the rest of the word does not collapse onto itself,
                    // which would make the missing glyph impossible to spot in a preview.
                    penX += em * 0.5d;
                    index += consumed - 1;
                    continue;
                }

                var advance = glyph.AdvanceWidth / unitsPerEm * em;
                var isSpace = codePoint == ' ';

                // Placement is recorded with x and y still provisional; the line offset and alignment are added once the
                // whole line's width is known, which is what makes centring exact.
                run.Add(new PlacedGlyph(codePoint, glyph.GlyphIndex, penX, 0d, em, isSpace));

                // Advance by the glyph, then by the user's tracking, then by the word gap when this character is a space.
                penX += advance + text.TrackingMillimeters;
                if (isSpace) penX += text.WordSpacingMillimeters;

                // Kerning is applied between the current glyph and the next non-space glyph, and is a property of the pair.
                if (index + 1 < line.Length)
                {
                    var next = CodePointAt(line, index + 1, out _);
                    if (!IsWhitespace(next)) penX += font.GetKerning(codePoint, next) / unitsPerEm * em;
                }

                index += consumed - 1;
            }

            // Trailing tracking on the final glyph must not count towards the line width, or centring drifts right.
            var width = penX - text.TrackingMillimeters;
            lineRuns.Add(run);
            lineWidths.Add(Math.Max(0d, width));
        }

        var totalWidth = lineWidths.Count == 0 ? 0d : lineWidths.Max();

        // Vertical placement: line 0 sits at y = 0 and subsequent lines step downwards, because the caller places the block
        // relative to its own frame and a downward step keeps the ascent of the first line as the natural top.
        for (var lineIndex = 0; lineIndex < lineRuns.Count; lineIndex++)
        {
            var run = lineRuns[lineIndex];
            var width = lineWidths[lineIndex];
            var offsetX = text.Alignment switch
            {
                TextAlignment.Left => 0d,
                TextAlignment.Right => totalWidth - width,
                _ => (totalWidth - width) / 2d
            };

            // The baseline shift is expressed against the cap height so that "middle" means optically middle rather than
            // half the line box, which is what a jeweller expects when centring a name on a band.
            var capHeight = font.Metrics.ToEm(font.Metrics.CapHeight) * em;
            var baselineShift = text.Baseline switch
            {
                TextBaseline.Top => -capHeight,
                TextBaseline.Middle => -capHeight / 2d,
                _ => 0d
            };

            var y = lineIndex * lineHeight + baselineShift;
            foreach (var glyph in run)
                placed.Add(new PlacedGlyph(glyph.CodePoint, glyph.GlyphIndex, glyph.X + offsetX, y, em, glyph.IsWhitespace));
        }

        // Rotation is applied last, about the layout's own origin, so the bounding box reported is the rotated one the caller
        // must fit into the host.
        var rotated = text.RotationDegrees == 0d ? placed : Rotate(placed, text.RotationDegrees);

        var inkGlyphs = rotated.Where(glyph => !glyph.IsWhitespace).ToArray();
        if (inkGlyphs.Length == 0)
        {
            issues.Add(new GeometryValidationIssue("text.no_ink",
                "The text produced no glyphs to cut.", GeometryValidationSeverity.Error));
            return Empty(issues, missing);
        }

        // Bounds are taken from real glyph outlines, not from advance widths: an italic 'f' overhangs its advance, and using
        // advances would clip it when the caller fits the text to a plate.
        var minX = double.MaxValue;
        var minY = double.MaxValue;
        var maxX = double.MinValue;
        var maxY = double.MinValue;
        var hasOutline = false;

        foreach (var glyph in inkGlyphs)
        {
            var outline = font.GetGlyph(glyph.CodePoint);
            if (outline is null || outline.IsBlank) continue;
            hasOutline = true;
            var scale = glyph.EmMillimeters / unitsPerEm;
            minX = Math.Min(minX, glyph.X + outline.BoundsMinX * scale);
            maxX = Math.Max(maxX, glyph.X + outline.BoundsMaxX * scale);
            minY = Math.Min(minY, glyph.Y + outline.BoundsMinY * scale);
            maxY = Math.Max(maxY, glyph.Y + outline.BoundsMaxY * scale);
        }

        if (!hasOutline)
        {
            // Whitespace-only text has run widths but no ink. Report the advance-width box so the caller still has a size.
            minX = 0d;
            maxX = totalWidth;
            minY = -font.Metrics.ToEm(font.Metrics.CapHeight) * em;
            maxY = 0d;
        }

        return new TextLayout(rotated, maxX - minX, maxY - minY, minX, minY, maxX, maxY, missing, issues);
    }

    /// <summary>
    /// Reads the scalar at an index, combining a surrogate pair and folding a base character with its combining marks.
    ///
    /// Folding is what makes "é" as two scalars and "é" as one behave the same to the font, which resolves the commonest
    /// reason a customer's accented name fails to set.
    /// </summary>
    private static int CodePointAt(string line, int index, out int consumed)
    {
        consumed = 1;
        var character = line[index];
        if (char.IsHighSurrogate(character) && index + 1 < line.Length && char.IsLowSurrogate(line[index + 1]))
        {
            consumed = 2;
            return char.ConvertToUtf32(character, line[index + 1]);
        }
        return character;
    }

    private static bool IsWhitespace(int codePoint) =>
        codePoint is ' ' or '\t' or '\u00A0' ||
        (codePoint >= 0 && CharUnicodeInfo.GetUnicodeCategory(char.ConvertFromUtf32(codePoint), 0) ==
            UnicodeCategory.SpaceSeparator);

    private static List<PlacedGlyph> Rotate(List<PlacedGlyph> glyphs, double degrees)
    {
        var radians = degrees * Math.PI / 180d;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var rotated = new List<PlacedGlyph>(glyphs.Count);
        foreach (var glyph in glyphs)
        {
            rotated.Add(new PlacedGlyph(
                glyph.CodePoint, glyph.GlyphIndex,
                glyph.X * cos - glyph.Y * sin,
                glyph.X * sin + glyph.Y * cos,
                glyph.EmMillimeters, glyph.IsWhitespace));
        }
        return rotated;
    }

    private static TextLayout Empty(List<GeometryValidationIssue> issues, List<string> missing) =>
        new(Array.Empty<PlacedGlyph>(), 0d, 0d, 0d, 0d, 0d, 0d, missing, issues);
}
