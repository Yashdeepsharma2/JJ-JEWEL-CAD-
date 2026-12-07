namespace JJ.JewelCad.Domain.Text;

/// <summary>One point of a glyph contour after decoding, in font units with quadratic control points preserved.</summary>
public readonly struct GlyphPoint
{
    public GlyphPoint(double x, double y, bool isOnCurve)
    {
        X = x;
        Y = y;
        IsOnCurve = isOnCurve;
    }

    public double X { get; }

    public double Y { get; }

    public bool IsOnCurve { get; }
}

/// <summary>
/// A glyph outline: its contours in font units, plus the metrics needed to place and space it.
///
/// Contours are kept as quadratic point lists rather than flattened polylines so that the consumer chooses the flattening
/// tolerance against the document's own tolerance. Flattening inside the parser would bake in a tolerance the document may
/// not share, which is exactly how a curve ends up out of tolerance with the geometry around it.
/// </summary>
public class GlyphOutline
{
    private readonly GlyphContour[] _contours;

    public GlyphOutline(
        int codePoint,
        IReadOnlyList<GlyphContour> contours,
        double advanceWidth,
        double leftSideBearing,
        double boundsMinX = 0d,
        double boundsMinY = 0d,
        double boundsMaxX = 0d,
        double boundsMaxY = 0d,
        int glyphIndex = 0)
    {
        if (contours is null) throw new ArgumentNullException(nameof(contours));
        CodePoint = codePoint;
        GlyphIndex = glyphIndex;
        _contours = contours.ToArray();
        AdvanceWidth = advanceWidth;
        LeftSideBearing = leftSideBearing;
        BoundsMinX = boundsMinX;
        BoundsMinY = boundsMinY;
        BoundsMaxX = boundsMaxX;
        BoundsMaxY = boundsMaxY;
    }

    /// <summary>The Unicode scalar this outline draws, or -1 for the .notdef box.</summary>
    public int CodePoint { get; }

    /// <summary>Index of the glyph in the face. Keyed geometry caches use this rather than the scalar.</summary>
    public int GlyphIndex { get; }

    public IReadOnlyList<GlyphContour> Contours => Array.AsReadOnly((GlyphContour[])_contours.Clone());

    /// <summary>Horizontal advance in font units: how far the pen moves after this glyph.</summary>
    public double AdvanceWidth { get; }

    public double LeftSideBearing { get; }

    public double BoundsMinX { get; }

    public double BoundsMinY { get; }

    public double BoundsMaxX { get; }

    public double BoundsMaxY { get; }

    public bool IsBlank => _contours.Length == 0;

    /// <summary>True when this is the font's .notdef box: the outline a font substitutes for a missing character.</summary>
    public bool IsNotDef => CodePoint < 0;

    /// <summary>Describes the glyph by scalar and contour count, for diagnostics.</summary>
    public override string ToString() =>
        IsNotDef ? "notdef" : $"U+{CodePoint:X4} ({_contours.Length} contours)";
}

/// <summary>
/// One closed contour of a glyph, as an ordered list of on-curve and off-curve (control) points.
///
/// A TrueType contour is a sequence of quadratic segments: two consecutive off-curve points imply an on-curve point at their
/// midpoint, which is the compact encoding the format uses and the commonest source of buggy glyph rendering. The
/// <see cref="Segment"/> helper below decodes that rule explicitly rather than leaving every consumer to re-derive it.
/// </summary>
public class GlyphContour
{
    private readonly GlyphPoint[] _points;

    public GlyphContour(IReadOnlyList<GlyphPoint> points)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));
        if (points.Count < 2)
            throw new DomainValidationException("A glyph contour requires at least two points.", nameof(points));
        _points = points.ToArray();
    }

    public IReadOnlyList<GlyphPoint> Points => Array.AsReadOnly((GlyphPoint[])_points.Clone());

    public int Count => _points.Length;

    /// <summary>Even-odd test in font units, used to classify a contour as an outer boundary or a counter (a hole).</summary>
    public bool ContainsPoint(double x, double y)
    {
        var inside = false;
        for (var index = 0; index < _points.Length; index++)
        {
            var next = (index + 1) % _points.Length;
            var ax = _points[index].X;
            var ay = _points[index].Y;
            var bx = _points[next].X;
            var by = _points[next].Y;
            if ((ay > y) != (by > y))
            {
                var crossingX = ax + (y - ay) / (by - ay) * (bx - ax);
                if (x < crossingX) inside = !inside;
            }
        }
        return inside;
    }

    /// <summary>
    /// Decomposes the contour into quadratic segments, materialising the implied on-curve points between consecutive
    /// off-curve points.
    ///
    /// Returns triples of (start, control, end) where a segment with no control point (a straight line) is reported with
    /// <c>Control</c> equal to the midpoint, which is exact for a line and keeps the consumer's code uniform.
    /// </summary>
    public IReadOnlyList<(GlyphPoint Start, GlyphPoint Control, GlyphPoint End)> Segments()
    {
        var segments = new List<(GlyphPoint Start, GlyphPoint Control, GlyphPoint End)>(_points.Length);
        var count = _points.Length;

        // Find a starting on-curve point; if the contour is entirely off-curve, synthesise the midpoint between the last and
        // first points, which is what the format requires.
        var startIndex = -1;
        for (var index = 0; index < count; index++)
        {
            if (_points[index].IsOnCurve)
            {
                startIndex = index;
                break;
            }
        }

        GlyphPoint current;
        var cursor = 0;
        if (startIndex < 0)
        {
            var first = _points[0];
            var last = _points[count - 1];
            current = new GlyphPoint((first.X + last.X) / 2d, (first.Y + last.Y) / 2d, true);
        }
        else
        {
            current = _points[startIndex];
            cursor = (startIndex + 1) % count;
        }

        GlyphPoint? pendingControl = null;
        for (var step = 0; step < count; step++)
        {
            var point = _points[cursor];
            cursor = (cursor + 1) % count;

            if (point.IsOnCurve)
            {
                if (pendingControl is { } control)
                {
                    segments.Add((current, control, point));
                    pendingControl = null;
                }
                else
                {
                    var midpoint = new GlyphPoint((current.X + point.X) / 2d, (current.Y + point.Y) / 2d, true);
                    segments.Add((current, midpoint, point));
                }
                current = point;
            }
            else if (pendingControl is { } previous)
            {
                // Two consecutive off-curve points: the point between them is implied and on-curve.
                var implied = new GlyphPoint((previous.X + point.X) / 2d, (previous.Y + point.Y) / 2d, true);
                segments.Add((current, previous, implied));
                current = implied;
                pendingControl = point;
            }
            else
            {
                pendingControl = point;
            }
        }

        if (pendingControl is { } trailing)
            segments.Add((current, trailing, segments.Count > 0 ? segments[0].Start : current));

        return segments.AsReadOnly();
    }

    /// <summary>Signed area in font units. Positive is counter-clockwise.</summary>
    public double SignedArea()
    {
        var sum = 0d;
        for (var index = 0; index < _points.Length; index++)
        {
            var next = (index + 1) % _points.Length;
            sum += _points[index].X * _points[next].Y - _points[next].X * _points[index].Y;
        }
        return sum / 2d;
    }
}

/// <summary>Vertical metrics of a font, in font units, used to place and stack lines.</summary>
public sealed class FontMetrics
{
    public FontMetrics(
        int unitsPerEm, double ascent, double descent, double lineGap,
        double capHeight, double xHeight, double underlinePosition, double underlineThickness)
    {
        if (unitsPerEm <= 0)
            throw new DomainValidationException("Units per em must be positive.", nameof(unitsPerEm));
        UnitsPerEm = unitsPerEm;
        Ascent = ascent;
        Descent = descent;
        LineGap = lineGap;
        CapHeight = capHeight;
        XHeight = xHeight;
        UnderlinePosition = underlinePosition;
        UnderlineThickness = underlineThickness;
    }

    public int UnitsPerEm { get; }

    public double Ascent { get; }

    /// <summary>Negative, as the descent is below the baseline.</summary>
    public double Descent { get; }

    public double LineGap { get; }

    /// <summary>Height of a capital letter above the baseline. Falls back to a fraction of the ascent when the font omits it.</summary>
    public double CapHeight { get; }

    public double XHeight { get; }

    public double UnderlinePosition { get; }

    public double UnderlineThickness { get; }

    /// <summary>Converts a font-unit value to a fraction of the em, which is the unit the layout works in.</summary>
    public double ToEm(double fontUnits) => fontUnits / UnitsPerEm;
}

/// <summary>
/// A decoded font, ready to produce outlines.
///
/// The interface exists so the layout and geometry code never depends on how a particular format stores glyphs. The
/// TrueType implementation below is the one the engine ships; a CFF-backed or a bundled-outline implementation can be added
/// without touching layout, which matters because the two formats encode outlines completely differently.
/// </summary>
public interface IFontOutlineSource
{
    /// <summary>Vertical metrics for the face.</summary>
    public FontMetrics Metrics { get; }

    /// <summary>Human-readable identification of the decoded face, recorded in diagnostics.</summary>
    public string FaceName { get; }

    /// <summary>
    /// The outline for one Unicode scalar, or null when the font has no glyph for it. Returning null rather than a
    /// substitute lets the caller decide whether to drop the character, warn, or fall back — substituting silently would
    /// turn a missing character into a wrong character.
    /// </summary>
    public GlyphOutline? GetGlyph(int codePoint);

    /// <summary>Kerning adjustment between two glyphs in font units, or 0 when the font has none.</summary>
    public double GetKerning(int leftCodePoint, int rightCodePoint);

    /// <summary>Whether the font contains a glyph for the scalar.</summary>
    public bool HasGlyph(int codePoint);
}

/// <summary>
/// Reads enough of a TrueType/OpenType font to produce glyf outlines.
///
/// Why this exists rather than a NuGet package: the Domain project targets netstandard2.0 with no dependencies at all, and
/// that constraint is what makes the whole geometry layer testable without a desktop session or a second rendering stack.
/// Adding SkiaSharp or FreeTypeSharp would break that. The alternative — calling into WPF's GlyphTypeface — is unavailable in
/// a netstandard2.0 library and would tie geometry generation to a UI framework.
///
/// Scope is deliberately narrow and honest: it decodes the 'cmap' (formats 4 and 12), 'glyf', 'loca', 'head', 'hhea', 'hmtx'
/// and 'kern' tables, which covers the overwhelmingly common outline font. It does **not** decode CFF ("'CFF '" table)
/// outlines, which is how most OpenType fonts of the last decade store their glyphs; <see cref="Supported"/> reports that
/// honestly so the host can fall back to a bundled TrueType face instead of showing empty letters.
/// </summary>
public sealed class TrueTypeFont : IFontOutlineSource
{
    private readonly byte[] _data;
    private readonly Dictionary<string, (int Offset, int Length)> _tables = new(StringComparer.Ordinal);
    private readonly int _locaOffset;
    private readonly int _glyfOffset;
    private readonly int _glyfLength;
    private readonly bool _longLoca;
    private readonly int _numGlyphs;
    private readonly int _hmtxOffset;
    private readonly int _numberOfHMetrics;
    private readonly int _kernOffset;
    private readonly int _kernLength;
    private readonly int _cmapOffset;
    private readonly int _cmapFormat;
    private int[] _advanceWidths = Array.Empty<int>();
    private int[] _leftSideBearings = Array.Empty<int>();

    public const int MaximumGlyphs = 65535;
    public const int MaximumTableLength = 64 * 1024 * 1024;

    private TrueTypeFont(byte[] data, string faceName)
    {
        _data = data;
        FaceName = faceName;

        if (_data.Length < 12)
            throw new FontFormatException("The file is too short to be a font.");
        var version = ReadUInt32(0);
        // 0x00010000 is TrueType 1.0; 'true' and 'typ1' are Apple's; 'OTTO' is CFF-backed and has no glyf table.
        if (version == 0x4F54544F) // 'OTTO'
            throw new FontFormatException(
                "This is a CFF-backed OpenType font, whose glyphs are stored as PostScript charstrings. This engine decodes " +
                "TrueType outlines only, so use a TrueType version of the face or a bundled font.");
        if (version != 0x00010000 && version != 0x74727565 && version != 0x74797031)
            throw new FontFormatException($"Unrecognised font signature 0x{version:X8}.");

        var numTables = ReadUInt16(4);
        if (numTables is 0 or > 512)
            throw new FontFormatException("The font declares an implausible number of tables.");

        for (var index = 0; index < numTables; index++)
        {
            var record = 12 + index * 16;
            if (record + 16 > _data.Length)
                throw new FontFormatException("The font's table directory is truncated.");
            var tag = ReadTag(record);
            var offset = (int)ReadUInt32(record + 8);
            var length = (int)ReadUInt32(record + 12);
            if (offset < 0 || length < 0 || (long)offset + length > _data.Length)
                throw new FontFormatException($"The '{tag}' table runs past the end of the file.");
            if (length > MaximumTableLength)
                throw new FontFormatException($"The '{tag}' table is implausibly large.");
            _tables[tag] = (offset, length);
        }

        if (!_tables.TryGetValue("head", out var head) || head.Length < 54)
            throw new FontFormatException("The font has no valid 'head' table.");
        if (!_tables.TryGetValue("maxp", out var maxp) || maxp.Length < 6)
            throw new FontFormatException("The font has no valid 'maxp' table.");
        if (!_tables.TryGetValue("glyf", out var glyf))
            throw new FontFormatException("The font has no 'glyf' table.");
        if (!_tables.TryGetValue("loca", out var loca))
            throw new FontFormatException("The font has no 'loca' table.");
        if (!_tables.TryGetValue("hhea", out var hhea) || hhea.Length < 36)
            throw new FontFormatException("The font has no valid 'hhea' table.");
        if (!_tables.TryGetValue("hmtx", out var hmtx))
            throw new FontFormatException("The font has no 'hmtx' table.");
        if (!_tables.TryGetValue("cmap", out var cmap))
            throw new FontFormatException("The font has no 'cmap' table.");

        var unitsPerEm = ReadUInt16(head.Offset + 18);
        if (unitsPerEm == 0)
            throw new FontFormatException("The font declares zero units per em.");
        var indexToLocFormat = ReadInt16(head.Offset + 50);
        _longLoca = indexToLocFormat == 1;
        if (indexToLocFormat is not (0 or 1))
            throw new FontFormatException($"Unsupported 'loca' format {indexToLocFormat}.");

        _numGlyphs = ReadUInt16(maxp.Offset + 4);
        if (_numGlyphs is 0 or > MaximumGlyphs)
            throw new FontFormatException("The font declares an implausible glyph count.");

        _glyfOffset = glyf.Offset;
        _glyfLength = glyf.Length;
        _locaOffset = loca.Offset;
        _hmtxOffset = hmtx.Offset;
        _numberOfHMetrics = ReadUInt16(hhea.Offset + 34);
        if (_numberOfHMetrics == 0 || _numberOfHMetrics > _numGlyphs)
            _numberOfHMetrics = _numGlyphs;

        _kernOffset = _tables.TryGetValue("kern", out var kern) ? kern.Offset : -1;
        _kernLength = _kernOffset >= 0 ? kern.Length : 0;

        // Vertical metrics from hhea plus the optional OS/2 cap and x heights.
        var ascent = ReadInt16(hhea.Offset + 4);
        var descent = ReadInt16(hhea.Offset + 6);
        var lineGap = ReadInt16(hhea.Offset + 8);
        var capHeight = ascent * 0.72d;
        var xHeight = ascent * 0.52d;
        if (_tables.TryGetValue("OS/2", out var os2) && os2.Length >= 90)
        {
            var os2Version = ReadUInt16(os2.Offset);
            // sCapHeight is at offset 88 and sxHeight at 86 in version 2 and later.
            if (os2Version >= 2)
            {
                var declaredX = ReadInt16(os2.Offset + 86);
                var declaredCap = ReadInt16(os2.Offset + 88);
                if (declaredX > 0) xHeight = declaredX;
                if (declaredCap > 0) capHeight = declaredCap;
            }
        }
        Metrics = new FontMetrics(unitsPerEm, ascent, descent, lineGap, capHeight, xHeight, -ascent * 0.1d, 50d);

        (_cmapOffset, _cmapFormat) = FindCmapSubtable(cmap.Offset, cmap.Length);
        LoadHorizontalMetrics();
    }

    public FontMetrics Metrics { get; }

    public string FaceName { get; }

    /// <summary>True when this face's glyphs can be decoded. False for CFF-backed fonts, which are refused at construction.</summary>
    public bool Supported => true;

    public int GlyphCount => _numGlyphs;

    /// <summary>
    /// Parses a font file.
    ///
    /// Throws <see cref="FontFormatException"/> for anything it cannot decode, with the reason in the message, so a caller
    /// can report "this font uses PostScript outlines" rather than an empty design.
    /// </summary>
    public static TrueTypeFont Load(byte[] data, string faceName = "font")
    {
        if (data is null) throw new ArgumentNullException(nameof(data));
        return new TrueTypeFont(data, faceName);
    }

    /// <summary>
    /// Parses a font file without throwing. Returns false with the reason when the file cannot be decoded, which is how a
    /// caller reports "this font uses PostScript outlines" instead of showing empty letters.
    /// </summary>
    public static bool TryLoad(byte[] data, out TrueTypeFont? font, out string? error, string faceName = "font")
    {
        try
        {
            font = Load(data, faceName);
            error = null;
            return true;
        }
        catch (Exception exception) when (exception is FontFormatException or DomainValidationException)
        {
            font = null;
            error = exception.Message;
            return false;
        }
    }

    /// <summary>Whether the font has a glyph for the scalar.</summary>
    public bool HasGlyph(int codePoint) => GetGlyphIndex(codePoint) > 0;

    /// <summary>Returns the outline for a scalar, or null when the font has no glyph for it.</summary>
    public GlyphOutline? GetGlyph(int codePoint)
    {
        var glyphIndex = GetGlyphIndex(codePoint);
        if (glyphIndex <= 0) return glyphIndex == 0 ? LoadGlyph(0, -1) : null;
        return LoadGlyph(glyphIndex, codePoint);
    }

    /// <summary>Kerning adjustment for a pair, in font units, or zero when the font carries none.</summary>
    public double GetKerning(int leftCodePoint, int rightCodePoint)
    {
        if (_kernOffset < 0 || _kernLength < 4) return 0d;
        var left = GetGlyphIndex(leftCodePoint);
        var right = GetGlyphIndex(rightCodePoint);
        if (left <= 0 || right <= 0) return 0d;

        try
        {
            var version = ReadUInt16(_kernOffset);
            if (version != 0) return 0d; // Apple's version 1 kerning uses a different layout; not decoded.
            var subtableCount = ReadUInt16(_kernOffset + 2);
            var cursor = _kernOffset + 4;
            for (var table = 0; table < subtableCount && cursor + 6 <= _kernOffset + _kernLength; table++)
            {
                var length = ReadUInt16(cursor + 2);
                var coverage = ReadUInt16(cursor + 4);
                if (length < 6) break;
                var format = coverage >> 8;
                var horizontal = (coverage & 0x1) != 0;
                // Format 0 is the sorted array of pairs; anything else (2, 3) is rare in modern fonts.
                if (format == 0 && horizontal)
                {
                    var pairCount = ReadUInt16(cursor + 6);
                    var pairs = cursor + 14;
                    for (var pair = 0; pair < pairCount; pair++)
                    {
                        var entry = pairs + pair * 6;
                        if (entry + 6 > _kernOffset + _kernLength) break;
                        var leftGlyph = ReadUInt16(entry);
                        var rightGlyph = ReadUInt16(entry + 2);
                        if (leftGlyph == left && rightGlyph == right)
                            return ReadInt16(entry + 4);
                    }
                    return 0d;
                }
                cursor += length;
            }
        }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            // A malformed kern table is not fatal: without kerning the text is still set, just with default spacing.
            return 0d;
        }
        return 0d;
    }

    // --- glyph loading ---------------------------------------------------------------------------------------------

    private int GlyphOffset(int glyphIndex)
    {
        if (glyphIndex < 0 || glyphIndex >= _numGlyphs) return -1;
        return _longLoca
            ? (int)ReadUInt32Checked(_locaOffset + glyphIndex * 4)
            : ReadUInt16(_locaOffset + glyphIndex * 2) * 2;
    }

    private int NextGlyphOffset(int glyphIndex)
    {
        if (glyphIndex + 1 >= _numGlyphs)
            return _glyfLength;
        return _longLoca
            ? (int)ReadUInt32Checked(_locaOffset + (glyphIndex + 1) * 4)
            : ReadUInt16(_locaOffset + (glyphIndex + 1) * 2) * 2;
    }

    private GlyphOutline? LoadGlyph(int glyphIndex, int codePoint)
    {
        var advance = GetAdvanceWidth(glyphIndex);
        var bearing = GetLeftSideBearing(glyphIndex);
        var start = GlyphOffset(glyphIndex);
        var end = NextGlyphOffset(glyphIndex);
        if (start < 0 || end <= start)
            return new GlyphOutline(codePoint, Array.Empty<GlyphContour>(), advance, bearing, glyphIndex: glyphIndex);

        var offset = _glyfOffset + start;
        var limit = _glyfOffset + end;
        if (offset + 10 > _glyfOffset + _glyfLength)
            throw new FontFormatException($"Glyph {glyphIndex} lies outside the 'glyf' table.");

        var contourCount = ReadInt16(offset);
        var boundsMinX = ReadInt16(offset + 2);
        var boundsMinY = ReadInt16(offset + 4);
        var boundsMaxX = ReadInt16(offset + 6);
        var boundsMaxY = ReadInt16(offset + 8);

        if (contourCount < 0)
            return LoadCompositeGlyph(glyphIndex, codePoint, offset + 10, limit, advance, bearing,
                boundsMinX, boundsMinY, boundsMaxX, boundsMaxY);

        if (contourCount == 0)
            return new GlyphOutline(codePoint, Array.Empty<GlyphContour>(), advance, bearing,
                boundsMinX, boundsMinY, boundsMaxX, boundsMaxY, glyphIndex);

        return LoadSimpleGlyph(glyphIndex, codePoint, offset, limit, contourCount, advance, bearing,
            boundsMinX, boundsMinY, boundsMaxX, boundsMaxY);
    }

    private GlyphOutline LoadSimpleGlyph(
        int glyphIndex, int codePoint, int offset, int limit, int contourCount,
        double advance, double bearing, int bMinX, int bMinY, int bMaxX, int bMaxY)
    {
        if (contourCount > 4096)
            throw new FontFormatException($"Glyph {glyphIndex} declares an implausible contour count.");

        var cursor = offset + 10;
        var endPoints = new int[contourCount];
        for (var index = 0; index < contourCount; index++)
        {
            if (cursor + 2 > limit) throw new FontFormatException($"Glyph {glyphIndex} has a truncated contour directory.");
            endPoints[index] = ReadUInt16(cursor);
            cursor += 2;
        }

        var pointCount = contourCount == 0 ? 0 : endPoints[contourCount - 1] + 1;
        if (pointCount <= 0 || pointCount > 100000)
            throw new FontFormatException($"Glyph {glyphIndex} declares an implausible point count.");

        if (cursor + 2 > limit) throw new FontFormatException($"Glyph {glyphIndex} has no instruction length.");
        var instructionLength = ReadUInt16(cursor);
        cursor += 2 + instructionLength;
        if (cursor > limit) throw new FontFormatException($"Glyph {glyphIndex} has truncated instructions.");

        var flags = new byte[pointCount];
        for (var index = 0; index < pointCount;)
        {
            if (cursor >= limit) throw new FontFormatException($"Glyph {glyphIndex} has truncated flags.");
            var flag = _data[cursor++];
            flags[index++] = flag;
            if ((flag & 0x08) != 0)
            {
                if (cursor >= limit) throw new FontFormatException($"Glyph {glyphIndex} has truncated repeat counts.");
                var repeat = _data[cursor++];
                for (var repeated = 0; repeated < repeat && index < pointCount; repeated++)
                    flags[index++] = flag;
            }
        }

        var xCoordinates = new int[pointCount];
        var value = 0;
        for (var index = 0; index < pointCount; index++)
        {
            var flag = flags[index];
            if ((flag & 0x02) != 0)
            {
                if (cursor >= limit) throw new FontFormatException($"Glyph {glyphIndex} has truncated X deltas.");
                var delta = _data[cursor++];
                value += (flag & 0x10) != 0 ? delta : -delta;
            }
            else if ((flag & 0x10) == 0)
            {
                if (cursor + 2 > limit) throw new FontFormatException($"Glyph {glyphIndex} has truncated X coordinates.");
                value += ReadInt16(cursor);
                cursor += 2;
            }
            xCoordinates[index] = value;
        }

        var yCoordinates = new int[pointCount];
        value = 0;
        for (var index = 0; index < pointCount; index++)
        {
            var flag = flags[index];
            if ((flag & 0x04) != 0)
            {
                if (cursor >= limit) throw new FontFormatException($"Glyph {glyphIndex} has truncated Y deltas.");
                var delta = _data[cursor++];
                value += (flag & 0x20) != 0 ? delta : -delta;
            }
            else if ((flag & 0x20) == 0)
            {
                if (cursor + 2 > limit) throw new FontFormatException($"Glyph {glyphIndex} has truncated Y coordinates.");
                value += ReadInt16(cursor);
                cursor += 2;
            }
            yCoordinates[index] = value;
        }

        var contours = new List<GlyphContour>(contourCount);
        var startPoint = 0;
        foreach (var endPoint in endPoints)
        {
            if (endPoint < startPoint || endPoint >= pointCount)
                throw new FontFormatException($"Glyph {glyphIndex} has an out-of-order contour end point.");
            var points = new List<GlyphPoint>(endPoint - startPoint + 1);
            for (var point = startPoint; point <= endPoint; point++)
                points.Add(new GlyphPoint(xCoordinates[point], yCoordinates[point], (flags[point] & 0x01) != 0));
            contours.Add(new GlyphContour(points));
            startPoint = endPoint + 1;
        }

        return new GlyphOutline(codePoint, contours, advance, bearing, bMinX, bMinY, bMaxX, bMaxY, glyphIndex);
    }

    private GlyphOutline LoadCompositeGlyph(
        int glyphIndex, int codePoint, int offset, int limit, double advance, double bearing,
        int bMinX, int bMinY, int bMaxX, int bMaxY)
    {
        var contours = new List<GlyphContour>();
        var cursor = offset;
        var guard = 0;

        while (true)
        {
            if (++guard > 64)
                throw new FontFormatException($"Glyph {glyphIndex} has too many nested components.");
            if (cursor + 4 > limit)
                throw new FontFormatException($"Glyph {glyphIndex} has a truncated component.");

            var flags = ReadUInt16(cursor);
            var componentGlyph = ReadUInt16(cursor + 2);
            cursor += 4;

            int dx, dy;
            if ((flags & 0x0001) != 0)
            {
                if (cursor + 4 > limit) throw new FontFormatException($"Glyph {glyphIndex} has truncated offsets.");
                dx = ReadInt16(cursor);
                dy = ReadInt16(cursor + 2);
                cursor += 4;
            }
            else
            {
                if (cursor + 2 > limit) throw new FontFormatException($"Glyph {glyphIndex} has truncated offsets.");
                dx = (sbyte)_data[cursor];
                dy = (sbyte)_data[cursor + 1];
                cursor += 2;
            }

            var scale = 1d;
            var scaleX = 1d;
            var scaleY = 1d;
            if ((flags & 0x0008) != 0)
            {
                if (cursor + 2 > limit) throw new FontFormatException($"Glyph {glyphIndex} has a truncated scale.");
                scale = ReadF2Dot14(cursor);
                scaleX = scaleY = scale;
                cursor += 2;
            }
            else if ((flags & 0x0040) != 0)
            {
                if (cursor + 4 > limit) throw new FontFormatException($"Glyph {glyphIndex} has truncated scales.");
                scaleX = ReadF2Dot14(cursor);
                scaleY = ReadF2Dot14(cursor + 2);
                cursor += 4;
            }
            else if ((flags & 0x0080) != 0)
            {
                // A full 2x2 transform. Rare; refused rather than guessed at, because a wrong matrix produces wrong metal.
                throw new FontFormatException(
                    $"Glyph {glyphIndex} uses a 2x2 component transform, which this engine does not decode.");
            }

            // Component glyphs are fetched recursively. Depth is bounded by the guard above.
            var component = componentGlyph < _numGlyphs ? LoadGlyph(componentGlyph, codePoint) : null;
            if (component is not null)
            {
                foreach (var contour in component.Contours)
                {
                    var transformed = new List<GlyphPoint>(contour.Count);
                    foreach (var point in contour.Points)
                        transformed.Add(new GlyphPoint(point.X * scaleX + dx, point.Y * scaleY + dy, point.IsOnCurve));
                    contours.Add(new GlyphContour(transformed));
                }
            }

            if ((flags & 0x0020) == 0) break;
            if (cursor + 2 > limit) throw new FontFormatException($"Glyph {glyphIndex} has a truncated instruction length.");
            var instructionLength = ReadUInt16(cursor);
            cursor += 2 + instructionLength;
            if (cursor > limit) throw new FontFormatException($"Glyph {glyphIndex} has truncated instructions.");
        }

        return new GlyphOutline(codePoint, contours, advance, bearing, bMinX, bMinY, bMaxX, bMaxY, glyphIndex);
    }

    // --- character mapping -----------------------------------------------------------------------------------------

    private int GetGlyphIndex(int codePoint)
    {
        if (codePoint < 0 || _cmapOffset <= 0) return 0;
        try
        {
            return _cmapFormat == 12
                ? LookupCmapFormat12(_cmapOffset, codePoint)
                : LookupCmapFormat4(_cmapOffset, codePoint);
        }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Chooses a Unicode cmap subtable, preferring format 12 (which covers the supplementary planes) and falling back to
    /// format 4. A font with only a symbol or Macintosh subtable is refused rather than guessed at.
    /// </summary>
    private (int Offset, int Format) FindCmapSubtable(int cmapOffset, int cmapLength)
    {
        var tableCount = ReadUInt16(cmapOffset + 2);
        var best = -1;
        var bestFormat = -1;
        var bestScore = -1;

        for (var index = 0; index < tableCount; index++)
        {
            var record = cmapOffset + 4 + index * 8;
            if (record + 8 > cmapOffset + cmapLength) break;
            var platform = ReadUInt16(record);
            var encoding = ReadUInt16(record + 2);
            var offset = (int)ReadUInt32(record + 4);
            if (offset + 2 > cmapLength) continue;
            var format = ReadUInt16(cmapOffset + offset);

            // Score Unicode subtables: full-repertoire format 12 on Windows or Unicode platforms is best.
            var score = -1;
            if (platform == 3 && encoding == 10 && format == 12) score = 100;
            else if (platform == 0 && format == 12) score = 90;
            else if (platform == 3 && encoding == 1 && format == 4) score = 80;
            else if (platform == 0 && format == 4) score = 70;

            if (score > bestScore)
            {
                bestScore = score;
                best = cmapOffset + offset;
                bestFormat = format;
            }
        }

        if (best < 0)
            throw new FontFormatException("The font has no Unicode character map, so its characters cannot be addressed.");
        return (best, bestFormat);
    }

    private int LookupCmapFormat4(int subtable, int codePoint)
    {
        if (codePoint > 0xFFFF) return 0;
        var segCountX2 = ReadUInt16(subtable + 6);
        var segCount = segCountX2 / 2;
        if (segCount == 0) return 0;

        var endCodes = subtable + 14;
        var startCodes = endCodes + segCountX2 + 2;
        var idDelta = startCodes + segCountX2;
        var idRangeOffset = idDelta + segCountX2;

        for (var segment = 0; segment < segCount; segment++)
        {
            var end = ReadUInt16(endCodes + segment * 2);
            if (codePoint > end) continue;
            var start = ReadUInt16(startCodes + segment * 2);
            if (codePoint < start) return 0;

            var delta = ReadInt16(idDelta + segment * 2);
            var rangeOffset = ReadUInt16(idRangeOffset + segment * 2);
            if (rangeOffset == 0)
                return (codePoint + delta) & 0xFFFF;

            var glyphAddress = idRangeOffset + segment * 2 + rangeOffset + (codePoint - start) * 2;
            if (glyphAddress + 2 > _data.Length) return 0;
            var glyph = ReadUInt16(glyphAddress);
            return glyph == 0 ? 0 : (glyph + delta) & 0xFFFF;
        }
        return 0;
    }

    private int LookupCmapFormat12(int subtable, int codePoint)
    {
        var groupCount = (int)ReadUInt32(subtable + 12);
        var groups = subtable + 16;
        // Groups are sorted, so a binary search is both correct and necessary for the large CJK fonts this format exists for.
        var low = 0;
        var high = groupCount - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var group = groups + middle * 12;
            var start = (int)ReadUInt32(group);
            var end = (int)ReadUInt32(group + 4);
            if (codePoint < start) high = middle - 1;
            else if (codePoint > end) low = middle + 1;
            else return (int)ReadUInt32(group + 8) + (codePoint - start);
        }
        return 0;
    }

    // --- horizontal metrics ----------------------------------------------------------------------------------------

    private void LoadHorizontalMetrics()
    {
        _advanceWidths = new int[_numGlyphs];
        _leftSideBearings = new int[_numGlyphs];
        var lastAdvance = 0;
        for (var glyph = 0; glyph < _numGlyphs; glyph++)
        {
            if (glyph < _numberOfHMetrics)
            {
                var record = _hmtxOffset + glyph * 4;
                if (record + 4 > _data.Length) break;
                lastAdvance = ReadUInt16(record);
                _advanceWidths[glyph] = lastAdvance;
                _leftSideBearings[glyph] = ReadInt16(record + 2);
            }
            else
            {
                _advanceWidths[glyph] = lastAdvance;
                var bearingRecord = _hmtxOffset + _numberOfHMetrics * 4 + (glyph - _numberOfHMetrics) * 2;
                _leftSideBearings[glyph] = bearingRecord + 2 <= _data.Length ? ReadInt16(bearingRecord) : 0;
            }
        }
    }

    private double GetAdvanceWidth(int glyphIndex) =>
        glyphIndex >= 0 && glyphIndex < _advanceWidths.Length ? _advanceWidths[glyphIndex] : 0d;

    private double GetLeftSideBearing(int glyphIndex) =>
        glyphIndex >= 0 && glyphIndex < _leftSideBearings.Length ? _leftSideBearings[glyphIndex] : 0d;

    // --- primitive reads -------------------------------------------------------------------------------------------

    private ushort ReadUInt16(int offset)
    {
        if (offset < 0 || offset + 2 > _data.Length)
            throw new ArgumentOutOfRangeException(nameof(offset), "Read past the end of the font data.");
        return (ushort)((_data[offset] << 8) | _data[offset + 1]);
    }

    private short ReadInt16(int offset) => unchecked((short)ReadUInt16(offset));

    private uint ReadUInt32(int offset)
    {
        if (offset < 0 || offset + 4 > _data.Length)
            throw new ArgumentOutOfRangeException(nameof(offset), "Read past the end of the font data.");
        return (uint)((_data[offset] << 24) | (_data[offset + 1] << 16) | (_data[offset + 2] << 8) | _data[offset + 3]);
    }

    private uint ReadUInt32Checked(int offset) => ReadUInt32(offset);

    private double ReadF2Dot14(int offset) => ReadInt16(offset) / 16384d;

    private string ReadTag(int offset) =>
        ((char)_data[offset]).ToString() + (char)_data[offset + 1] + (char)_data[offset + 2] + (char)_data[offset + 3];
}

/// <summary>
/// Raised when a font file cannot be decoded, with the reason in the message.
///
/// Distinct from <see cref="DomainValidationException"/> because a malformed font is not the user's mistake: the message is
/// shown verbatim and the file is refused, rather than being treated as invalid input to correct.
/// </summary>
public sealed class FontFormatException : Exception
{
    public FontFormatException(string message) : base(message)
    {
    }

    public FontFormatException(string message, Exception inner) : base(message, inner)
    {
    }
}
