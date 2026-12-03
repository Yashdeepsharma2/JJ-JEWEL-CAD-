namespace JJ.JewelCad.Domain;

/// <summary>
/// The band kernel. Every bangle, kada and cuff is built here, so the winding rules live in one place.
///
/// The construction was proved numerically before it was written in C#: a closed band is an open loft whose
/// last ring is stitched back to the first, giving one closed solid with no caps and no seam. Two independent
/// checks were used - every directed edge must appear exactly once, and the signed volume must be positive and
/// match the analytic tube volume. The harness caught two winding errors that would each have produced a solid
/// Rhino rejects: an inside-out section and a cap that traversed its rim the same way as the strip beside it.
/// </summary>
internal static class BandMeshBuilder
{
    /// <summary>
    /// Sweeps a cross-section along a closed or open path. The section is given in (radial, axial) millimetres
    /// and is swept around the path's own tangent.
    /// </summary>
    public static SettingMesh Sweep(
        IReadOnlyList<(double X, double Y, double Z)> path,
        IReadOnlyList<(double Radial, double Axial)> section,
        bool closed,
        double taperRatio = 1d,
        double twistTurns = 0d)
    {
        if (path is null || path.Count < 3)
            throw new DomainValidationException("A band path needs at least three points.", nameof(path));
        if (section is null || section.Count < 3)
            throw new DomainValidationException("A band section needs at least three points.", nameof(section));
        if (!Guard.IsFiniteValue(taperRatio) || taperRatio <= 0d || taperRatio > 1d)
            throw new DomainValidationException("A taper ratio must be within (0, 1].", nameof(taperRatio));
        if (!Guard.IsFiniteValue(twistTurns) || Math.Abs(twistTurns) > 2d)
            throw new DomainValidationException("A twist must be within 2 turns.", nameof(twistTurns));

        var count = path.Count;
        var rings = new List<(double X, double Y, double Z)[]>(count);
        for (var index = 0; index < count; index++)
        {
            var centre = path[index];
            var previous = path[closed ? (index - 1 + count) % count : Math.Max(0, index - 1)];
            var next = path[closed ? (index + 1) % count : Math.Min(count - 1, index + 1)];
            var dx = next.X - previous.X;
            var dy = next.Y - previous.Y;
            var length = Math.Sqrt(dx * dx + dy * dy);
            if (length <= 1e-9d)
                throw new DomainValidationException(
                    "The band path has a repeated point, so it has no tangent there.", nameof(path));
            var tx = dx / length;
            var ty = dy / length;

            // Outward radial: perpendicular to the tangent, with its direction decided by its dot product with
            // the centre's own position. Choosing the handedness by convention instead produced a twisted band
            // in the harness, so the sign is taken from the geometry.
            var rx = -ty;
            var ry = tx;
            if (centre.X * rx + centre.Y * ry < 0d)
            {
                rx = -rx;
                ry = -ry;
            }

            // A closed band is uniform; an open band tapers toward both ends.
            var scale = closed || count == 1
                ? 1d
                : 1d - (1d - taperRatio) * Math.Abs(2d * index / (count - 1d) - 1d);
            var twist = twistTurns == 0d ? 0d : Math.PI * 2d * twistTurns * index / count;

            // The section is emitted in reverse: a counter-clockwise (radial, axial) list becomes clockwise once
            // radial maps to the outward normal and axial to +Z, and a clockwise ring winds the band inside out.
            // This reversal is what the harness proved necessary.
            var ring = new (double X, double Y, double Z)[section.Count];
            for (var point = 0; point < section.Count; point++)
            {
                var source = section[section.Count - 1 - point];
                var u = source.Radial * scale;
                var v = source.Axial * scale;
                if (twist != 0d)
                {
                    var cos = Math.Cos(twist);
                    var sin = Math.Sin(twist);
                    var rotatedU = u * cos - v * sin;
                    var rotatedV = u * sin + v * cos;
                    u = rotatedU;
                    v = rotatedV;
                }
                ring[point] = (centre.X + rx * u, centre.Y + ry * u, centre.Z + v);
            }
            rings.Add(ring);
        }

        var builder = new SettingMeshBuilder();
        var indices = new List<int[]>(rings.Count);
        foreach (var ring in rings)
        {
            var ringIndices = new int[ring.Length];
            for (var point = 0; point < ring.Length; point++)
                ringIndices[point] = builder.Add(new SettingMesh.Vertex(ring[point].X, ring[point].Y, ring[point].Z));
            indices.Add(ringIndices);
        }

        var sectionCount = section.Count;
        var spans = closed ? rings.Count : rings.Count - 1;
        for (var ringIndex = 0; ringIndex < spans; ringIndex++)
        {
            var lower = indices[ringIndex];
            var upper = indices[(ringIndex + 1) % rings.Count];
            for (var point = 0; point < sectionCount; point++)
            {
                var following = (point + 1) % sectionCount;
                builder.Triangle(lower[point], lower[following], upper[following]);
                builder.Triangle(lower[point], upper[following], upper[point]);
            }
        }

        if (!closed)
        {
            // Caps traverse their rim opposite to the strip triangle that shares that edge. Building a cap the
            // same way as the strip duplicates directed edges and the solid is rejected as non-manifold.
            // The start ring is capped reverse and the end ring forward. This is not symmetric, and getting it
            // backwards produces a solid whose two ends are both wrong-handed; the harness verified this
            // arrangement gives every directed edge exactly once and a positive volume.
            Cap(builder, indices[0], reverse: true);
            Cap(builder, indices[indices.Count - 1], reverse: false);
        }
        return builder.Build();
    }

    /// <summary>
    /// A hollow band: an outer shell and an inner cavity as two separate closed solids. A single loop that tries
    /// to represent outer-and-inner walls at once is a figure-eight and cannot be triangulated without
    /// self-intersection; the harness measured a 42% volume error before this was split in two.
    /// </summary>
    public static (SettingMesh Shell, SettingMesh Cavity) HollowSweep(
        IReadOnlyList<(double X, double Y, double Z)> centreline,
        double shellThickness,
        double shellWidth,
        double wallThickness,
        bool closed)
    {
        if (!Guard.IsFiniteValue(wallThickness) || wallThickness <= 0d)
            throw new DomainValidationException("A wall thickness must be positive.", nameof(wallThickness));
        if (wallThickness * 2d >= shellThickness)
            throw new DomainValidationException(
                "The wall closes the cavity; there is no hollow left to cut.", nameof(wallThickness));

        var shell = Sweep(centreline, Rectangular(shellWidth, shellThickness), closed);
        // The cavity is the same band inset by the wall on all four faces. Shrinking from the inner boundary
        // instead would overstate the metal, so both cross-section dimensions are reduced by two walls.
        var cavityWidth = shellWidth - wallThickness * 2d;
        var cavityThickness = shellThickness - wallThickness * 2d;
        if (cavityWidth <= 0d || cavityThickness <= 0d)
            throw new DomainValidationException(
                "The wall closes the cavity; there is no hollow left to cut.", nameof(wallThickness));
        var cavity = Sweep(centreline, Rectangular(cavityWidth, cavityThickness), closed);
        return (shell, cavity);
    }

    private static void Cap(SettingMeshBuilder builder, int[] ring, bool reverse)
    {
        var centreX = 0d;
        var centreY = 0d;
        var centreZ = 0d;
        for (var index = 0; index < ring.Length; index++)
        {
            centreX += builder.X(ring[index]);
            centreY += builder.Y(ring[index]);
            centreZ += builder.Z(ring[index]);
        }
        centreX /= ring.Length;
        centreY /= ring.Length;
        centreZ /= ring.Length;
        var centre = builder.Add(new SettingMesh.Vertex(centreX, centreY, centreZ));
        for (var index = 0; index < ring.Length; index++)
        {
            var following = (index + 1) % ring.Length;
            if (reverse)
                builder.Triangle(centre, ring[index], ring[following]);
            else
                builder.Triangle(centre, ring[following], ring[index]);
        }
    }

    // ------------------------------------------------------------------ sections

    /// <summary>A circular section of the given diameter.</summary>
    public static IReadOnlyList<(double Radial, double Axial)> Circular(double diameter, int segments = 20)
    {
        if (!Guard.IsFiniteValue(diameter) || diameter <= 0d)
            throw new DomainValidationException("A circular section requires a positive diameter.",
                nameof(diameter));
        segments = Math.Max(8, Math.Min(segments, 64));
        var radius = diameter * 0.5d;
        var points = new (double Radial, double Axial)[segments];
        for (var index = 0; index < segments; index++)
        {
            var angle = Math.PI * 2d * index / segments;
            points[index] = (radius * Math.Cos(angle), radius * Math.Sin(angle));
        }
        return points;
    }

    /// <summary>A rectangular section: <paramref name="width"/> along the wrist, <paramref name="thickness"/> radially.</summary>
    public static IReadOnlyList<(double Radial, double Axial)> Rectangular(double width, double thickness)
    {
        if (!Guard.IsFiniteValue(width) || width <= 0d)
            throw new DomainValidationException("A rectangular section requires a positive width.", nameof(width));
        if (!Guard.IsFiniteValue(thickness) || thickness <= 0d)
            throw new DomainValidationException("A rectangular section requires a positive thickness.",
                nameof(thickness));
        var halfThickness = thickness * 0.5d;
        var halfWidth = width * 0.5d;
        return new[]
        {
            (-halfThickness, -halfWidth),
            (halfThickness, -halfWidth),
            (halfThickness, halfWidth),
            (-halfThickness, halfWidth)
        };
    }

    /// <summary>
    /// A D-section: flat against the wrist, domed on the outside.
    ///
    /// The flat face is the implicit closing edge from the last point back to the first, so only the dome is
    /// listed. The dome runs from -width/2 up through the outer face and back to +width/2 in the
    /// counter-clockwise direction the sweep expects; listing it the other way round produced a section that
    /// wound the band inside out and a negative volume of -1267 mm3 on a 10 x 4 band.
    /// </summary>
    public static IReadOnlyList<(double Radial, double Axial)> DShaped(double width, double thickness,
        int segments = 24)
    {
        if (!Guard.IsFiniteValue(width) || width <= 0d)
            throw new DomainValidationException("A D-section requires a positive width.", nameof(width));
        if (!Guard.IsFiniteValue(thickness) || thickness <= 0d)
            throw new DomainValidationException("A D-section requires a positive thickness.", nameof(thickness));
        segments = Math.Max(8, Math.Min(segments, 64));
        var halfWidth = width * 0.5d;
        var inner = -thickness * 0.5d;
        // An elliptical dome: full thickness radially, full width axially, flat back.
        var points = new (double Radial, double Axial)[segments + 1];
        for (var index = 0; index <= segments; index++)
        {
            var angle = -Math.PI * 0.5d + Math.PI * index / segments;
            points[index] = (inner + thickness * Math.Cos(angle), halfWidth * Math.Sin(angle));
        }
        return points;
    }

    /// <summary>A regular polygon section.</summary>
    public static IReadOnlyList<(double Radial, double Axial)> Polygon(double width, double thickness, int sides)
    {
        if (sides is < 3 or > 12)
            throw new DomainValidationException("A band polygon has 3 to 12 sides.", nameof(sides));
        if (!Guard.IsFiniteValue(width) || width <= 0d)
            throw new DomainValidationException("A polygon section requires a positive width.", nameof(width));
        if (!Guard.IsFiniteValue(thickness) || thickness <= 0d)
            throw new DomainValidationException("A polygon section requires a positive thickness.",
                nameof(thickness));
        var points = new (double Radial, double Axial)[sides];
        for (var index = 0; index < sides; index++)
        {
            var angle = Math.PI * 2d * index / sides + Math.PI / sides;
            points[index] = (thickness * 0.5d * Math.Cos(angle), width * 0.5d * Math.Sin(angle));
        }
        return points;
    }

    /// <summary>A custom outline scaled onto the band's own width and thickness.</summary>
    public static IReadOnlyList<(double Radial, double Axial)> FromOutline(
        IReadOnlyList<OutlinePoint> outline, double width, double thickness)
    {
        if (outline is null || outline.Count < 3)
            throw new DomainValidationException("A custom section needs at least three points.", nameof(outline));
        var minX = outline.Min(p => p.X);
        var maxX = outline.Max(p => p.X);
        var minY = outline.Min(p => p.Y);
        var maxY = outline.Max(p => p.Y);
        var spanX = maxX - minX;
        var spanY = maxY - minY;
        if (spanX <= 1e-9d || spanY <= 1e-9d)
            throw new DomainValidationException("A custom section has no area.", nameof(outline));
        var points = new (double Radial, double Axial)[outline.Count];
        for (var index = 0; index < outline.Count; index++)
        {
            // The outline's X axis becomes radial and Y the wrist axis, both normalised onto the band.
            var radial = thickness * ((outline[index].X - minX) / spanX - 0.5d);
            var axial = width * ((outline[index].Y - minY) / spanY - 0.5d);
            points[index] = (radial, axial);
        }
        return points;
    }

    /// <summary>Picks the section for a profile, so a style names a profile rather than rebuilding it.</summary>
    public static IReadOnlyList<(double Radial, double Axial)> SectionFor(
        BandProfile profile, double width, double thickness, IReadOnlyList<OutlinePoint>? custom)
    {
        return profile switch
        {
            BandProfile.Round => Circular(Math.Min(width, thickness), 20),
            BandProfile.Oval => Circular(thickness, 24)
                .Select(p => (p.Radial, p.Axial * (width / thickness))).ToArray(),
            BandProfile.Square => Polygon(width, thickness, 4),
            BandProfile.Rectangular => Rectangular(width, thickness),
            BandProfile.Flat => Rectangular(width, thickness * 0.6d),
            BandProfile.DShape => DShaped(width, thickness),
            BandProfile.Hexagonal => Polygon(width, thickness, 6),
            BandProfile.Octagonal => Polygon(width, thickness, 8),
            BandProfile.Custom => custom is null
                ? throw new DomainValidationException(
                    "A custom band profile requires an outline.", nameof(custom))
                : FromOutline(custom, width, thickness),
            _ => throw new DomainValidationException("The band profile is unsupported.", nameof(profile))
        };
    }

    // ------------------------------------------------------------------ paths

    /// <summary>
    /// The centreline of a band. The path lies in the X/Y plane with Z along the wrist, and is derived from the
    /// INNER diameter, so the finished inner face is exactly the diameter the customer was measured for.
    /// </summary>
    public static IReadOnlyList<(double X, double Y, double Z)> CircularPath(
        double centrelineRadius, int segments, bool closed, double sweepRadians = -1d, double startRadians = 0d)
    {
        if (!Guard.IsFiniteValue(centrelineRadius) || centrelineRadius <= 0d)
            throw new DomainValidationException("A band path requires a positive radius.",
                nameof(centrelineRadius));
        segments = Math.Max(8, Math.Min(segments, 512));
        var sweep = sweepRadians > 0d ? sweepRadians : Math.PI * 2d;
        if (sweep > Math.PI * 2d + 1e-9d)
            throw new DomainValidationException("A band sweep cannot exceed a full circle.", nameof(sweepRadians));
        // A sweep that stops short is an open band even when the caller asked for a closed one, because the two
        // ends do not meet; reporting it as closed would hide a visible gap.
        var isClosed = closed && Math.Abs(sweep - Math.PI * 2d) < 1e-9d;
        var count = isClosed ? segments : segments + 1;
        var points = new (double X, double Y, double Z)[count];
        for (var index = 0; index < count; index++)
        {
            var angle = startRadians + sweep * index / segments;
            points[index] = (centrelineRadius * Math.Cos(angle), centrelineRadius * Math.Sin(angle), 0d);
        }
        return points;
    }

    /// <summary>An elliptical centreline, for an oval bangle or kada.</summary>
    public static IReadOnlyList<(double X, double Y, double Z)> EllipticalPath(
        double majorRadius, double minorRadius, int segments, bool closed)
    {
        if (!Guard.IsFiniteValue(majorRadius) || majorRadius <= 0d)
            throw new DomainValidationException("An oval band requires a positive major radius.",
                nameof(majorRadius));
        if (!Guard.IsFiniteValue(minorRadius) || minorRadius <= 0d)
            throw new DomainValidationException("An oval band requires a positive minor radius.",
                nameof(minorRadius));
        segments = Math.Max(8, Math.Min(segments, 512));
        var count = closed ? segments : segments + 1;
        var points = new (double X, double Y, double Z)[count];
        for (var index = 0; index < count; index++)
        {
            var angle = Math.PI * 2d * index / segments;
            points[index] = (majorRadius * Math.Cos(angle), minorRadius * Math.Sin(angle), 0d);
        }
        return points;
    }

    /// <summary>
    /// Measures the path, which is how a band's finished length is reported. A polygon inscribed in a circle is
    /// legitimately shorter than the circle, so the generator reports the real path length, not the ideal one.
    /// </summary>
    public static double PathLength(IReadOnlyList<(double X, double Y, double Z)> path, bool closed)
    {
        if (path is null || path.Count < 2) return 0d;
        var length = 0d;
        for (var index = 0; index < path.Count - 1; index++)
        {
            var dx = path[index + 1].X - path[index].X;
            var dy = path[index + 1].Y - path[index].Y;
            var dz = path[index + 1].Z - path[index].Z;
            length += Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
        if (closed)
        {
            var dx = path[0].X - path[path.Count - 1].X;
            var dy = path[0].Y - path[path.Count - 1].Y;
            var dz = path[0].Z - path[path.Count - 1].Z;
            length += Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
        return length;
    }
}
