namespace JJ.JewelCad.Domain;

/// <summary>
/// Planar helpers for closed setting outlines. Everything is 2-D and deterministic so prong angles, offsets and
/// collision checks are computed from the stone's actual outline rather than from an assumed circle.
/// </summary>
public static class OutlineGeometry
{
    private const double TwoPi = Math.PI * 2d;

    /// <summary>Verifies a closed outline (no repeated closing point, no zero-length edges) and returns a defensive copy.</summary>
    public static IReadOnlyList<OutlinePoint> ValidateClosed(IReadOnlyList<OutlinePoint> outline, string parameterName)
    {
        if (outline is null || outline.Count < 3)
            throw new DomainValidationException("An outline requires at least three points.", parameterName);
        if (outline.Count > SettingStoneReference.MaximumOutlinePoints)
            throw new DomainValidationException($"An outline may not exceed {SettingStoneReference.MaximumOutlinePoints} points.", parameterName);

        var copy = new OutlinePoint[outline.Count];
        for (var index = 0; index < outline.Count; index++)
        {
            var point = outline[index];
            if (!Guard.IsFiniteValue(point.X) || !Guard.IsFiniteValue(point.Y) || Math.Abs(point.X) > 100d || Math.Abs(point.Y) > 100d)
                throw new DomainValidationException("Every outline point must be finite and within ±100 mm.", parameterName);
            if (index > 0)
            {
                var deltaX = point.X - copy[index - 1].X;
                var deltaY = point.Y - copy[index - 1].Y;
                if (Math.Sqrt(deltaX * deltaX + deltaY * deltaY) < 1e-6d)
                    throw new DomainValidationException("An outline may not contain duplicate consecutive points.", parameterName);
            }
            copy[index] = point;
        }

        var closingX = copy[0].X - copy[copy.Length - 1].X;
        var closingY = copy[0].Y - copy[copy.Length - 1].Y;
        if (Math.Sqrt(closingX * closingX + closingY * closingY) < 1e-6d)
            throw new DomainValidationException("An outline must not repeat its first point at the end.", parameterName);
        return Array.AsReadOnly(copy);
    }

    /// <summary>Signed area; positive means counter-clockwise.</summary>
    public static double SignedArea(IReadOnlyList<OutlinePoint> outline)
    {
        double sum = 0d;
        for (var index = 0; index < outline.Count; index++)
        {
            var current = outline[index];
            var next = outline[(index + 1) % outline.Count];
            sum += current.X * next.Y - next.X * current.Y;
        }
        return sum / 2d;
    }

    /// <summary>Re-winds an outline to counter-clockwise when needed.</summary>
    public static IReadOnlyList<OutlinePoint> ToCounterClockwise(IReadOnlyList<OutlinePoint> outline)
    {
        if (SignedArea(outline) >= 0d) return outline;
        var reversed = new OutlinePoint[outline.Count];
        for (var index = 0; index < outline.Count; index++) reversed[index] = outline[outline.Count - 1 - index];
        return Array.AsReadOnly(reversed);
    }

    /// <summary>
    /// Ray-cast radius from the centroid in a given direction. The centroid is used (not the origin) so off-centre
    /// pear/heart outlines still produce sane prong placements.
    /// </summary>
    public static double RadiusAt(IReadOnlyList<OutlinePoint> outline, double angleRadians)
    {
        if (outline is null || outline.Count < 3) return 0d;
        var (centreX, centreY) = Centroid(outline);
        var dirX = Math.Cos(angleRadians);
        var dirY = Math.Sin(angleRadians);
        var nearest = double.MaxValue;

        for (var index = 0; index < outline.Count; index++)
        {
            var start = outline[index];
            var end = outline[(index + 1) % outline.Count];
            var edgeX = end.X - start.X;
            var edgeY = end.Y - start.Y;
            var denominator = dirX * edgeY - dirY * edgeX;
            if (Math.Abs(denominator) < 1e-12d) continue;

            var originToStartX = start.X - centreX;
            var originToStartY = start.Y - centreY;
            var t = (originToStartX * edgeY - originToStartY * edgeX) / denominator;
            var u = (originToStartX * dirY - originToStartY * dirX) / denominator;
            if (t > 1e-9d && u >= -1e-9d && u <= 1d + 1e-9d && t < nearest) nearest = t;
        }

        return nearest == double.MaxValue ? 0d : nearest;
    }

    /// <summary>Area centroid of a closed outline.</summary>
    public static (double X, double Y) Centroid(IReadOnlyList<OutlinePoint> outline)
    {
        var area = SignedArea(outline);
        if (Math.Abs(area) < 1e-12d)
        {
            double sumX = 0d, sumY = 0d;
            foreach (var point in outline) { sumX += point.X; sumY += point.Y; }
            return (sumX / outline.Count, sumY / outline.Count);
        }

        double cx = 0d, cy = 0d;
        for (var index = 0; index < outline.Count; index++)
        {
            var current = outline[index];
            var next = outline[(index + 1) % outline.Count];
            var cross = current.X * next.Y - next.X * current.Y;
            cx += (current.X + next.X) * cross;
            cy += (current.Y + next.Y) * cross;
        }
        return (cx / (6d * area), cy / (6d * area));
    }

    /// <summary>True when the point lies inside (or on) the polygon.</summary>
    public static bool Contains(IReadOnlyList<OutlinePoint> outline, double x, double y)
    {
        var inside = false;
        for (var index = 0; index < outline.Count; index++)
        {
            var start = outline[index];
            var end = outline[(index + 1) % outline.Count];
            if ((start.Y > y) != (end.Y > y))
            {
                var intersectX = start.X + (y - start.Y) / (end.Y - start.Y) * (end.X - start.X);
                if (x < intersectX) inside = !inside;
            }
        }
        return inside;
    }

    /// <summary>Closest distance from a point to the outline (0 when inside is irrelevant; always non-negative).</summary>
    public static double DistanceToEdge(IReadOnlyList<OutlinePoint> outline, double x, double y)
    {
        var best = double.MaxValue;
        for (var index = 0; index < outline.Count; index++)
        {
            var start = outline[index];
            var end = outline[(index + 1) % outline.Count];
            var edgeX = end.X - start.X;
            var edgeY = end.Y - start.Y;
            var lengthSquared = edgeX * edgeX + edgeY * edgeY;
            var t = lengthSquared < 1e-12d ? 0d : ((x - start.X) * edgeX + (y - start.Y) * edgeY) / lengthSquared;
            t = t < 0d ? 0d : (t > 1d ? 1d : t);
            var projX = start.X + t * edgeX;
            var projY = start.Y + t * edgeY;
            var dx = x - projX;
            var dy = y - projY;
            var distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance < best) best = distance;
        }
        return best;
    }

    /// <summary>Offsets every point outward (or inward for a negative distance) along its averaged normal.</summary>
    public static IReadOnlyList<OutlinePoint> Offset(IReadOnlyList<OutlinePoint> outline, double distance)
    {
        if (Math.Abs(distance) < 1e-9d) return outline;
        var result = new OutlinePoint[outline.Count];
        for (var index = 0; index < outline.Count; index++)
        {
            var previous = outline[(index - 1 + outline.Count) % outline.Count];
            var current = outline[index];
            var next = outline[(index + 1) % outline.Count];

            var normalA = Normal(previous, current);
            var normalB = Normal(current, next);
            var normalX = normalA.X + normalB.X;
            var normalY = normalA.Y + normalB.Y;
            var length = Math.Sqrt(normalX * normalX + normalY * normalY);
            if (length < 1e-12d) { normalX = normalA.X; normalY = normalA.Y; length = 1d; }

            result[index] = new OutlinePoint(
                current.X + normalX / length * distance,
                current.Y + normalY / length * distance);
        }
        return Array.AsReadOnly(result);
    }

    /// <summary>Outward unit normal of the edge ending at <paramref name="to"/> (CCW outlines have exterior on the right).</summary>
    private static (double X, double Y) Normal(OutlinePoint from, OutlinePoint to)
    {
        var edgeX = to.X - from.X;
        var edgeY = to.Y - from.Y;
        var length = Math.Sqrt(edgeX * edgeX + edgeY * edgeY);
        if (length < 1e-12d) return (0d, 1d);
        return (edgeY / length, -edgeX / length);
    }

    /// <summary>Evenly spaced angles (radians) around the outline, starting at +Y (the "top" of the stone).</summary>
    public static IReadOnlyList<double> EvenAngles(int count, double startRadians = Math.PI / 2d)
    {
        if (count <= 0) return Array.Empty<double>();
        var angles = new double[count];
        for (var index = 0; index < count; index++) angles[index] = startRadians + TwoPi * index / count;
        return Array.AsReadOnly(angles);
    }

    /// <summary>Minimum and maximum radial extent from the centroid, used for envelope checks.</summary>
    public static (double Minimum, double Maximum) Radii(IReadOnlyList<OutlinePoint> outline)
    {
        var (centreX, centreY) = Centroid(outline);
        var minimum = double.MaxValue;
        var maximum = 0d;
        foreach (var point in outline)
        {
            var dx = point.X - centreX;
            var dy = point.Y - centreY;
            var radius = Math.Sqrt(dx * dx + dy * dy);
            if (radius < minimum) minimum = radius;
            if (radius > maximum) maximum = radius;
        }
        return (minimum == double.MaxValue ? 0d : minimum, maximum);
    }

    /// <summary>True when two circles (in plan) overlap: used for bead and prong collision checks.</summary>
    public static bool CirclesOverlap(double ax, double ay, double ar, double bx, double by, double br) =>
        Distance(ax, ay, bx, by) < ar + br;

    public static double Distance(double ax, double ay, double bx, double by)
    {
        var dx = ax - bx;
        var dy = ay - by;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}

/// <summary>Factory helpers for exact analytic outlines used by setting geometry.</summary>
public static class OutlineShapes
{
    /// <summary>A counter-clockwise circle outline sampled at <paramref name="samples"/> points.</summary>
    public static IReadOnlyList<OutlinePoint> Circle(double radius, int samples)
    {
        if (!Guard.IsFiniteValue(radius) || radius <= 0d) throw new DomainValidationException("A circle outline requires a positive radius.", nameof(radius));
        if (samples < 8 || samples > 256) throw new DomainValidationException("A circle outline requires 8 to 256 samples.", nameof(samples));
        var points = new OutlinePoint[samples];
        for (var index = 0; index < samples; index++)
        {
            var angle = Math.PI * 2d * index / samples;
            points[index] = new OutlinePoint(radius * Math.Cos(angle), radius * Math.Sin(angle));
        }
        return Array.AsReadOnly(points);
    }

    /// <summary>A counter-clockwise circle outline centred at the origin.</summary>
    public static IReadOnlyList<OutlinePoint> Round(double radius, int samples) => Circle(radius, samples);

    /// <summary>A regular hexagon, counter-clockwise. Used as a default custom band profile.</summary>
    public static IReadOnlyList<OutlinePoint> Hexagonal(double radius, double halfWidth)
    {
        if (!Guard.IsFiniteValue(radius) || radius <= 0d)
            throw new DomainValidationException("A hexagon requires a positive radius.", nameof(radius));
        if (!Guard.IsFiniteValue(halfWidth) || halfWidth <= 0d)
            throw new DomainValidationException("A hexagon requires a positive half width.", nameof(halfWidth));
        var points = new List<OutlinePoint>(6);
        for (var index = 0; index < 6; index++)
        {
            var angle = Math.PI * 2d * index / 6d + Math.PI / 6d;
            points.Add(new OutlinePoint(radius * Math.Cos(angle), halfWidth * Math.Sin(angle)));
        }
        return points.AsReadOnly();
    }

    /// <summary>A regular octagon, counter-clockwise. Used as a default custom band profile.</summary>
    public static IReadOnlyList<OutlinePoint> Octagonal(double radius, double halfWidth)
    {
        if (!Guard.IsFiniteValue(radius) || radius <= 0d)
            throw new DomainValidationException("An octagon requires a positive radius.", nameof(radius));
        if (!Guard.IsFiniteValue(halfWidth) || halfWidth <= 0d)
            throw new DomainValidationException("An octagon requires a positive half width.", nameof(halfWidth));
        var points = new List<OutlinePoint>(8);
        for (var index = 0; index < 8; index++)
        {
            var angle = Math.PI * 2d * index / 8d + Math.PI / 8d;
            points.Add(new OutlinePoint(radius * Math.Cos(angle), halfWidth * Math.Sin(angle)));
        }
        return points.AsReadOnly();
    }
}
