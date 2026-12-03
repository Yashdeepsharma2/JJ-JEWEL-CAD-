namespace JJ.JewelCad.Domain.Text;

/// <summary>One glyph assembled into solid geometry, kept separate so letters stay individually editable.</summary>
public sealed class LetterSolid
{
    public LetterSolid(string text, int codePoint, SettingMesh mesh)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));
        Text = text ?? throw new ArgumentNullException(nameof(text));
        CodePoint = codePoint;
        Mesh = mesh;
    }

    /// <summary>The character this solid draws, so a user can select one letter and edit it.</summary>
    public string Text { get; }

    public int CodePoint { get; }

    public SettingMesh Mesh { get; }

    public double VolumeCubicMillimeters => Mesh.VolumeCubicMillimeters();
}

/// <summary>The result of turning laid-out text into metal: per-letter solids, the union, and what could not be built.</summary>
public sealed class LetteringResult
{
    private readonly LetterSolid[] _letters;

    public LetteringResult(
        IReadOnlyList<LetterSolid> letters,
        IReadOnlyList<GeometryValidationIssue> issues,
        TextLayout layout)
    {
        if (letters is null) throw new ArgumentNullException(nameof(letters));
        _letters = letters.ToArray();
        Issues = (issues ?? Array.Empty<GeometryValidationIssue>()).ToArray();
        Layout = layout ?? throw new ArgumentNullException(nameof(layout));
    }

    public IReadOnlyList<LetterSolid> Letters => Array.AsReadOnly((LetterSolid[])_letters.Clone());

    /// <summary>
    /// Every letter as one mesh, for when the piece is treated as a single object.
    ///
    /// The letters are *not* welded: two letters that touch remain two shells. That is deliberate — welding is what turns a
    /// valid multi-shell solid into a non-manifold one — so a caller that needs one body runs Rhino's own Boolean union, which
    /// reports whether it succeeded instead of pretending it did.
    /// </summary>
    public SettingMesh Combined
    {
        get
        {
            var vertices = new List<SettingMesh.Vertex>();
            var triangles = new List<int>();
            foreach (var letter in _letters)
            {
                var offset = vertices.Count;
                vertices.AddRange(letter.Mesh.Vertices);
                foreach (var index in letter.Mesh.TriangleIndices) triangles.Add(index + offset);
            }
            return new SettingMesh(vertices, triangles);
        }
    }

    public IReadOnlyList<GeometryValidationIssue> Issues { get; }

    public TextLayout Layout { get; }

    public bool Succeeded => _letters.Length > 0 &&
                             Issues.All(issue => issue.Severity != GeometryValidationSeverity.Error);

    public double TotalVolumeCubicMillimeters =>
        _letters.Sum(letter => letter.Mesh.VolumeCubicMillimeters());

    /// <summary>True when every letter solid is a closed, valid surface. A letter that is not is a letter that cannot be cut.</summary>
    public bool AllLettersAreValid =>
        _letters.All(letter => letter.Mesh.IsClosedManifold() && letter.Mesh.HasNoDegenerateTriangles());
}

/// <summary>
/// Builds solid jewellery text from a laid-out text block.
///
/// Everything here is planar-plus-extrusion: a front face, a back face and side walls, with holes handled by bridging each
/// hole into its parent boundary before triangulating. That is what makes the counter of an O a real hole through the metal
/// rather than a filled face, and it is the requirement that separates real lettering from the placeholder bars this
/// replaces.
/// </summary>
public static class TextSolidBuilder
{
    public const double MinimumReliefMillimeters = 0.02d;
    public const double MaximumReliefMillimeters = 20d;
    public const int MaximumLetters = 240;

    /// <summary>
    /// Builds raised or flush-mounted lettering: the letter stands proud of its host surface, its base at z = 0.
    ///
    /// A negative depth is refused rather than silently inverted: for recessed lettering the caller uses
    /// <see cref="BuildRecessed"/>, which produces the cutter body a jeweller actually removes, not an upside-down solid.
    /// </summary>
    public static LetteringResult BuildRaised(
        TextLayout layout, IFontOutlineSource font, double depthMillimeters, double tolerance = 0.01d)
    {
        return Build(layout, font, depthMillimeters, tolerance, zBottom: 0d, zTop: depthMillimeters);
    }

    /// <summary>
    /// Builds the cavity of recessed lettering: the body a cutter removes, spanning z = -depth to z = 0.
    ///
    /// This returns the *tool*, not the host with a hole in it. Cutting a hole means a boolean difference against the piece,
    /// and performing that subtraction on a triangle soup — rather than handing Rhino a closed tool body and asking its own
    /// boolean engine — is how engraving operations end up silently producing an invalid solid. The Rhino engine subtracts this
    /// body and reports whether the difference succeeded; if it did not, the original piece is left untouched.
    /// </summary>
    public static LetteringResult BuildRecessed(
        TextLayout layout, IFontOutlineSource font, double depthMillimeters, double tolerance = 0.01d)
    {
        return Build(layout, font, depthMillimeters, tolerance, zBottom: -depthMillimeters, zTop: 0d);
    }

    private static LetteringResult Build(
        TextLayout layout, IFontOutlineSource font, double depthMillimeters, double tolerance,
        double zBottom, double zTop)
    {
        if (layout is null) throw new ArgumentNullException(nameof(layout));
        if (font is null) throw new ArgumentNullException(nameof(font));
        if (!Guard.IsFiniteValue(depthMillimeters) ||
            depthMillimeters < MinimumReliefMillimeters || depthMillimeters > MaximumReliefMillimeters)
            throw new DomainValidationException(
                $"A relief depth must be within [{MinimumReliefMillimeters}, {MaximumReliefMillimeters}] mm.",
                nameof(depthMillimeters));

        var issues = new List<GeometryValidationIssue>(layout.Issues);
        var letters = new List<LetterSolid>();

        var unitsPerEm = font.Metrics.UnitsPerEm;
        var inkGlyphs = layout.Glyphs.Where(glyph => !glyph.IsWhitespace).ToArray();

        if (inkGlyphs.Length > MaximumLetters)
        {
            issues.Add(new GeometryValidationIssue("text.letters.excessive",
                $"This text has {inkGlyphs.Length} letters; at most {MaximumLetters} can be built in one operation.",
                GeometryValidationSeverity.Error));
            return new LetteringResult(letters, issues, layout);
        }

        foreach (var placed in inkGlyphs)
        {
            var glyph = font.GetGlyph(placed.CodePoint);
            if (glyph is null || glyph.IsBlank)
            {
                // Already reported by the layout as a missing glyph; building an empty solid would be a silent hole in the piece.
                continue;
            }

            IReadOnlyList<OutlinePoint> outlines;
            try
            {
                var nested = GlyphGeometry.FlattenGlyph(
                    glyph, placed.EmMillimeters, unitsPerEm, placed.X, placed.Y, tolerance);

                var outerContours = nested.Where(contour => contour.IsOuter).ToList();
                if (outerContours.Count == 0)
                {
                    issues.Add(new GeometryValidationIssue("text.glyph.no_material",
                        $"The glyph for '{char.ConvertFromUtf32(placed.CodePoint)}' flattens to no enclosed area.",
                        GeometryValidationSeverity.Warning));
                    continue;
                }

                var mesh = BuildExtrudedMesh(nested, zBottom, zTop);
                if (mesh is null)
                {
                    issues.Add(new GeometryValidationIssue("text.glyph.build_failed",
                        $"The glyph for '{char.ConvertFromUtf32(placed.CodePoint)}' could not be triangulated, so its " +
                        "counter may be too narrow to cut. The letter is left out rather than built wrongly.",
                        GeometryValidationSeverity.Error));
                    continue;
                }

                var letter = new LetterSolid(char.ConvertFromUtf32(placed.CodePoint), placed.CodePoint, mesh);
                if (!mesh.IsClosedManifold())
                    issues.Add(new GeometryValidationIssue("text.glyph.non_manifold",
                        $"The solid for '{letter.Text}' is not a closed manifold, so it is not a valid printable body.",
                        GeometryValidationSeverity.Error));
                letters.Add(letter);
            }
            catch (DomainValidationException exception)
            {
                issues.Add(new GeometryValidationIssue("text.glyph.invalid",
                    exception.Message, GeometryValidationSeverity.Error));
            }
        }

        if (letters.Count == 0)
            issues.Add(new GeometryValidationIssue("text.no_solids",
                "No letter could be built from this text.", GeometryValidationSeverity.Error));

        return new LetteringResult(letters, issues, layout);
    }

    /// <summary>
    /// Extrudes every contour to one closed solid, with counters as real holes.
    ///
    /// The construction is a horizontal-slab decomposition rather than an ear-clip over a bridged polygon, and the reason is
    /// worth recording. Bridging a hole into its boundary needs a vertex mutually visible from the hole, and when that choice
    /// is even slightly wrong the cap folds across a counter edge: the result still *looks* like the right letter in a
    /// wireframe, has roughly the right volume, and is not a valid body. Slab decomposition has no such failure mode — inside
    /// each horizontal band the material is a union of disjoint intervals whose endpoints are found by even-odd crossing — so
    /// it is orientation-independent and cannot fold. It also emits identical vertices for caps and walls because both are
    /// keyed on the same coordinates, which is what makes the result closed.
    /// </summary>
    private static SettingMesh? BuildExtrudedMesh(
        IReadOnlyList<GlyphGeometry.NestedContour> nested, double zBottom, double zTop)
    {
        if (zTop <= zBottom) return null;

        var contours = nested.Select(contour => (IReadOnlyList<OutlinePoint>)contour.Points).ToArray();
        if (contours.Length == 0) return null;

        var levels = SlabLevels(contours);
        if (levels.Count < 2) return null;

        var builder = new SettingMeshBuilder();
        var index = new Dictionary<(long X, long Y, int Level), int>();

        int Vertex(double x, double y, int level)
        {
            var key = (Quantise(x), Quantise(y), level);
            if (index.TryGetValue(key, out var existing)) return existing;
            var z = level == 0 ? zBottom : zTop;
            var added = builder.Add(new SettingMesh.Vertex(x, y, z));
            index[key] = added;
            return added;
        }

        var triangleCount = 0;

        // --- caps: one trapezoid per material interval per slab ----------------------------------------------------
        // The x at which a contour crosses a given slab level, per level. A horizontal cap edge must be split at every one
        // of these, otherwise the slab above and the slab below disagree about where their shared edge is subdivided: a
        // trapezoid spanning x = 0..10 meets two trapezoids spanning 0..3 and 7..10, the edge is used once by one and twice
        // by the others, and the surface is not watertight. Splitting both at the same stations makes the slab boundaries
        // conform, which is the meshing requirement this construction has to meet.
        var stationsByLevel = new Dictionary<int, List<double>>();
        for (var level = 0; level < levels.Count; level++)
        {
            var stations = new List<double>();
            foreach (var contour in contours)
            {
                for (var point = 0; point < contour.Count; point++)
                {
                    var a = contour[point];
                    var b = contour[(point + 1) % contour.Count];
                    if (Math.Abs(a.Y - b.Y) <= 1e-9d) continue;
                    var low = Math.Min(a.Y, b.Y);
                    var high = Math.Max(a.Y, b.Y);
                    if (levels[level] <= low + 1e-9d || levels[level] >= high - 1e-9d) continue;
                    stations.Add(a.X + (levels[level] - a.Y) * (b.X - a.X) / (b.Y - a.Y));
                }
            }
            // Contour vertices lying exactly on this level also split the edge. Without them a slab whose material is one
            // interval (0..10) meets two intervals below it (0..3, 7..10) on a top edge that is not subdivided, and the
            // boundary edge (0,3)-(3,3) is used once instead of twice.
            foreach (var contour in contours)
            {
                foreach (var point in contour)
                {
                    if (Math.Abs(point.Y - levels[level]) <= 1e-9d) stations.Add(point.X);
                }
            }

            stations.Sort();
            var distinctStations = new List<double>(stations.Count);
            foreach (var station in stations)
            {
                if (distinctStations.Count == 0 || Math.Abs(distinctStations[distinctStations.Count - 1] - station) > 1e-9d)
                    distinctStations.Add(station);
            }
            stationsByLevel[level] = distinctStations;
        }

        for (var slab = 0; slab < levels.Count - 1; slab++)
        {
            var y0 = levels[slab];
            var y1 = levels[slab + 1];
            if (y1 - y0 <= 1e-9d) continue;

            var crossings = new List<(double Left, double At0, double At1)>();
            foreach (var contour in contours)
            {
                for (var point = 0; point < contour.Count; point++)
                {
                    var a = contour[point];
                    var b = contour[(point + 1) % contour.Count];
                    if (Math.Abs(a.Y - b.Y) <= 1e-9d) continue;
                    var low = Math.Min(a.Y, b.Y);
                    var high = Math.Max(a.Y, b.Y);
                    if (high <= y0 + 1e-9d || low >= y1 - 1e-9d) continue;

                    var x0 = a.X + (y0 - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                    var x1 = a.X + (y1 - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                    crossings.Add((Math.Min(x0, x1), x0, x1));
                }
            }

            crossings.Sort((left, right) => left.Left.CompareTo(right.Left));
            // Even-odd pairing: between an entry and the following exit the slab is material.
            for (var pair = 0; pair + 1 < crossings.Count; pair += 2)
            {
                var (_, left0, left1) = crossings[pair];
                var (_, right0, right1) = crossings[pair + 1];
                if (Math.Abs(right0 - left0) <= 1e-12d && Math.Abs(right1 - left1) <= 1e-12d) continue;

                // Split the bottom and top edges of this interval at every station that another interval introduces on the
                // same level, so neighbouring trapezoids share identical edge vertices.
                var bottomStations = new List<double> { left0 };
                foreach (var station in stationsByLevel[slab])
                    if (station > left0 + 1e-9d && station < right0 - 1e-9d) bottomStations.Add(station);
                bottomStations.Add(right0);

                var topStations = new List<double> { left1 };
                foreach (var station in stationsByLevel[slab + 1])
                    if (station > left1 + 1e-9d && station < right1 - 1e-9d) topStations.Add(station);
                topStations.Add(right1);

                // Emit the interval as a strip of quads between consecutive station pairs, matched by parameter along the
                // interval so a slanted boundary still lines up.
                var count = Math.Max(bottomStations.Count, topStations.Count);
                for (var piece = 0; piece + 1 < count; piece++)
                {
                    double Parameter(List<double> stations, int index, double from, double to)
                    {
                        if (index >= stations.Count) return 1d;
                        if (to - from <= 1e-12d) return 0d;
                        return (stations[index] - from) / (to - from);
                    }

                    var bLeftT = Parameter(bottomStations, piece, left0, right0);
                    var bRightT = Parameter(bottomStations, piece + 1, left0, right0);
                    var tLeftT = Parameter(topStations, piece, left1, right1);
                    var tRightT = Parameter(topStations, piece + 1, left1, right1);

                    var bx0 = left0 + (right0 - left0) * bLeftT;
                    var bx1 = left0 + (right0 - left0) * bRightT;
                    var tx0 = left1 + (right1 - left1) * tLeftT;
                    var tx1 = left1 + (right1 - left1) * tRightT;

                    var bottomLeft = Vertex(bx0, y0, 0);
                    var bottomRight = Vertex(bx1, y0, 0);
                    var topRight = Vertex(tx1, y1, 0);
                    var topLeft = Vertex(tx0, y1, 0);
                    var upperBottomLeft = Vertex(bx0, y0, 1);
                    var upperBottomRight = Vertex(bx1, y0, 1);
                    var upperTopRight = Vertex(tx1, y1, 1);
                    var upperTopLeft = Vertex(tx0, y1, 1);

                    // The top cap is counter-clockwise seen from +Z (facing up); the bottom cap is its reverse (facing down).
                    // This is not cosmetic. With identical ordering the signed volume happens to come out right when the piece
                    // spans z = 0..d, because the error cancels against the origin, and it comes out wrong for every other
                    // placement: a prism from -1.5 to 0 measured 42 instead of 126. Rhino validates a Brep's orientation, so
                    // identical ordering would be rejected as an inconsistently oriented body even at z = 0..d.
                    triangleCount += EmitCapTriangle(builder, bottomRight, bottomLeft, topLeft);
                    triangleCount += EmitCapTriangle(builder, bottomRight, topLeft, topRight);
                    triangleCount += EmitCapTriangle(builder, upperBottomLeft, upperBottomRight, upperTopRight);
                    triangleCount += EmitCapTriangle(builder, upperBottomLeft, upperTopRight, upperTopLeft);
                }
            }
        }

        // --- walls: one quad per contour edge, split at every slab level it crosses --------------------------------
        // Winding follows SettingMeshPrimitives.Extrude, the repository's verified law: with material on the left of the
        // edge, Triangle(bottom[i], bottom[next], top[next]) faces outward.
        foreach (var contour in contours)
        {
            for (var point = 0; point < contour.Count; point++)
            {
                var a = contour[point];
                var b = contour[(point + 1) % contour.Count];
                if (Math.Abs(a.X - b.X) <= 1e-12d && Math.Abs(a.Y - b.Y) <= 1e-12d) continue;

                // The wall spans the whole edge. Intermediate slab levels are inserted so the wall shares a vertex with every
                // cap trapezoid it borders; without that, cap and wall meet along edges of different lengths and the surface is
                // open (a T-junction), which is exactly what a watertight check catches.
                var points = new List<(double X, double Y)>(4) { (a.X, a.Y) };
                if (Math.Abs(a.Y - b.Y) > 1e-9d)
                {
                    var low = Math.Min(a.Y, b.Y);
                    var high = Math.Max(a.Y, b.Y);
                    var inserted = new List<(double X, double Y)>(4);
                    foreach (var level in levels)
                    {
                        if (level <= low + 1e-9d || level >= high - 1e-9d) continue;
                        var t = (level - a.Y) / (b.Y - a.Y);
                        inserted.Add((a.X + t * (b.X - a.X), level));
                    }
                    // The slab levels are sorted ascending, but this edge may run downwards, so the inserted points must be
                    // reversed to stay in order along a -> b. Appending them unsorted zig-zags the wall (10, 3, 7, 0) and
                    // every segment between it and its cap is then mismatched - a T-junction at every slab boundary.
                    if (a.Y > b.Y) inserted.Reverse();
                    points.AddRange(inserted);
                }
                points.Add((b.X, b.Y));

                // Probe just off the midpoint to decide which side holds material. Doing it by geometry rather than by the
                // contour's winding is what makes counters wind either way and still come out right.
                var dx = b.X - a.X;
                var dy = b.Y - a.Y;
                var length = Math.Sqrt(dx * dx + dy * dy);
                if (length <= 1e-12d) continue;
                var probeX = (a.X + b.X) / 2d - dy / length * 1e-4d;
                var probeY = (a.Y + b.Y) / 2d + dx / length * 1e-4d;
                var materialOnLeft = ContainsEvenOdd(contours, probeX, probeY);
                if (!materialOnLeft) points.Reverse();

                for (var step = 0; step + 1 < points.Count; step++)
                {
                    var (x0, y0) = points[step];
                    var (x1, y1) = points[step + 1];
                    if (Math.Abs(x1 - x0) <= 1e-12d && Math.Abs(y1 - y0) <= 1e-12d) continue;
                    var bottom0 = Vertex(x0, y0, 0);
                    var bottom1 = Vertex(x1, y1, 0);
                    var top1 = Vertex(x1, y1, 1);
                    var top0 = Vertex(x0, y0, 1);
                    builder.Triangle(bottom0, bottom1, top1);
                    builder.Triangle(bottom0, top1, top0);
                    triangleCount += 2;
                }
            }
        }

        if (triangleCount == 0) return null;
        var mesh = builder.Build();
        return mesh.IsClosedManifold() ? mesh : null;
    }


    /// <summary>Emits a cap triangle unless two of its corners are the same vertex. Returns 1 when emitted, else 0.</summary>
    private static int EmitCapTriangle(SettingMeshBuilder builder, int a, int b, int c)
    {
        if (a == b || b == c || c == a) return 0;
        builder.Triangle(a, b, c);
        return 1;
    }

    /// <summary>Every distinct Y at which a contour vertex sits, sorted; the slab boundaries of the decomposition.</summary>
    private static List<double> SlabLevels(IReadOnlyList<IReadOnlyList<OutlinePoint>> contours)
    {
        var levels = new List<double>();
        foreach (var contour in contours)
            levels.AddRange(contour.Select(point => point.Y));
        levels.Sort();
        var distinct = new List<double>(levels.Count);
        foreach (var level in levels)
        {
            if (distinct.Count == 0 || Math.Abs(distinct[distinct.Count - 1] - level) > 1e-9d) distinct.Add(level);
        }
        return distinct;
    }

    /// <summary>Even-odd point containment across all contours: what the font format means by a filled region.</summary>
    private static bool ContainsEvenOdd(IReadOnlyList<IReadOnlyList<OutlinePoint>> contours, double x, double y)
    {
        var inside = false;
        foreach (var contour in contours)
        {
            for (var point = 0; point < contour.Count; point++)
            {
                var a = contour[point];
                var b = contour[(point + 1) % contour.Count];
                if ((a.Y > y) == (b.Y > y)) continue;
                var crossingX = a.X + (y - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                if (x < crossingX) inside = !inside;
            }
        }
        return inside;
    }

    /// <summary>Rounds a coordinate to a micrometre grid, so points equal to within a micron share one vertex.</summary>
    private static long Quantise(double value) =>
        (long)Math.Round(value * 1e6d, MidpointRounding.AwayFromZero);

}
