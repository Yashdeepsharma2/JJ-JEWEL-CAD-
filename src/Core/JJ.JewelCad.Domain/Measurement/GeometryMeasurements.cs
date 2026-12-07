namespace JJ.JewelCad.Domain.Measurement;

/// <summary>A point in document space, in document units. Kept host-independent so the domain needs no Rhino reference.</summary>
public readonly struct MeasurementPoint3 : IEquatable<MeasurementPoint3>
{
    public MeasurementPoint3(double x, double y, double z)
    {
        if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(z) ||
            double.IsInfinity(x) || double.IsInfinity(y) || double.IsInfinity(z))
            throw new DomainValidationException("A point cannot have NaN or infinite coordinates.");

        X = x;
        Y = y;
        Z = z;
    }

    public double X { get; }
    public double Y { get; }
    public double Z { get; }

    /// <summary>The straight-line distance to another point. Exact: three subtractions, three squares, one root.</summary>
    public double DistanceTo(MeasurementPoint3 other)
    {
        var dx = other.X - X;
        var dy = other.Y - Y;
        var dz = other.Z - Z;
        return Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
    }

    /// <summary>
    /// The raw displacement to another point, <em>not normalised</em>.
    ///
    /// This exists because <see cref="MeasurementVector3"/> is always unit length, which is right for angles and wrong for
    /// everything that depends on how far apart two points are. Using the normalised type in the shoelace formula silently
    /// divides the area by the square of each edge length — a 2 mm square reported 1 mm², and it took the mirror to find it.
    /// </summary>
    public (double X, double Y, double Z) DisplacementTo(MeasurementPoint3 other) =>
        (other.X - X, other.Y - Y, other.Z - Z);

    public bool Equals(MeasurementPoint3 other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);

    public override bool Equals(object? obj) => obj is MeasurementPoint3 other && Equals(other);

    public override int GetHashCode() => (X.GetHashCode() * 397) ^ (Y.GetHashCode() * 31) ^ Z.GetHashCode();

    public override string ToString() =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.###}, {1:0.###}, {2:0.###}", X, Y, Z);
}

/// <summary>A direction vector. Always normalised on construction, so an angle calculation cannot depend on its length.</summary>
public readonly struct MeasurementVector3
{
    public MeasurementVector3(double x, double y, double z)
    {
        var length = Math.Sqrt((x * x) + (y * y) + (z * z));

        // A zero-length vector has no direction, so every angle involving it is undefined rather than zero. Refusing it here
        // is why AngleBetween never has to special-case it.
        if (!(length > 0d) || double.IsNaN(length) || double.IsInfinity(length))
            throw new DomainValidationException("A direction vector must have a finite, non-zero length.");

        X = x / length;
        Y = y / length;
        Z = z / length;
    }

    public double X { get; }
    public double Y { get; }
    public double Z { get; }

    public static MeasurementVector3 Between(MeasurementPoint3 from, MeasurementPoint3 to) =>
        new(to.X - from.X, to.Y - from.Y, to.Z - from.Z);

    public double Dot(MeasurementVector3 other) => (X * other.X) + (Y * other.Y) + (Z * other.Z);

    /// <summary>
    /// Dot product with a raw, unnormalised displacement. Used where the distance along the normal is wanted for a point that
    /// may be far from the origin, so the displacement must not be collapsed to unit length first.
    /// </summary>
    public double Dot((double X, double Y, double Z) other) => (X * other.X) + (Y * other.Y) + (Z * other.Z);
}

/// <summary>
/// The geometry primitives the measurement engine is built from.
///
/// These are pure functions over host-independent types, which is the whole reason they can be tested without Rhino: every
/// number a drawing prints is ultimately one of these, so if these are right and the host adapters map correctly, the drawing
/// is right. Keeping them here also means the mirror harness can re-implement exactly these and compare.
/// </summary>
public static class GeometryMeasurements
{
    /// <summary>
    /// The angle between two directions, in degrees, in the range 0–180.
    ///
    /// Computed with <c>atan2(|a × b|, a · b)</c> rather than <c>acos(a · b)</c>. The cross-product form is accurate for small
    /// angles, where <c>acos</c> loses most of its significant digits: two nearly parallel shank edges a fraction of a degree
    /// apart would report noise. This matters because a jewellery drawing quotes angles on taper and shoulder joints, which
    /// are exactly the nearly-parallel cases.
    /// </summary>
    public static double AngleBetweenDegrees(MeasurementVector3 first, MeasurementVector3 second)
    {
        var crossX = (first.Y * second.Z) - (first.Z * second.Y);
        var crossY = (first.Z * second.X) - (first.X * second.Z);
        var crossZ = (first.X * second.Y) - (first.Y * second.X);
        var crossLength = Math.Sqrt((crossX * crossX) + (crossY * crossY) + (crossZ * crossZ));
        var dot = first.Dot(second);

        var degrees = Math.Atan2(crossLength, dot) * (180d / Math.PI);

        // Clamp only the representable rounding at the ends: atan2 of exactly antiparallel vectors gives exactly 180, but a
        // floating-point dot of -1.0000000000000002 could otherwise surface as 180.00000000000003 on a drawing.
        if (degrees < 0d) return 0d;
        if (degrees > 180d) return 180d;
        return degrees;
    }

    /// <summary>
    /// The volume of a closed triangle mesh by the divergence theorem.
    ///
    /// <paramref name="isClosed"/> is required, not inferred. The formula gives a number for an open mesh too — a wrong one —
    /// and the only defence against printing that number is refusing to run it on a mesh whose closure has not been
    /// established elsewhere.
    /// </summary>
    public static MeasurementResult MeshVolume(
        IReadOnlyList<MeasurementPoint3> vertices,
        IReadOnlyList<int> triangles,
        bool isClosed,
        MeasurementSource source)
    {
        if (vertices is null) throw new ArgumentNullException(nameof(vertices));
        if (triangles is null) throw new ArgumentNullException(nameof(triangles));

        if (!isClosed)
        {
            return MeasurementResult.Fail(
                MeasurementFailure.GeometryInvalid,
                "The mesh is not closed, so it does not bound a volume.",
                "Weld the mesh and close any open edges, then measure again. A volume from an open mesh would be a number " +
                "that corresponds to no solid.");
        }

        if (triangles.Count == 0 || triangles.Count % 3 != 0)
            return MeasurementResult.Fail(MeasurementFailure.GeometryInvalid, "The triangle index list is empty or not a multiple of three.");

        var accumulated = 0d;
        for (var i = 0; i < triangles.Count; i += 3)
        {
            var a = triangles[i];
            var b = triangles[i + 1];
            var c = triangles[i + 2];
            if (a < 0 || b < 0 || c < 0 || a >= vertices.Count || b >= vertices.Count || c >= vertices.Count)
                return MeasurementResult.Fail(MeasurementFailure.GeometryInvalid, "A triangle refers to a vertex that does not exist.");

            var p = vertices[a];
            var q = vertices[b];
            var r = vertices[c];

            // Signed volume of the tetrahedron from the origin. The sign is the winding; a consistently wound closed mesh sums
            // to the enclosed volume. The absolute value at the end handles a globally inverted mesh, which bounds the same
            // space.
            accumulated += (p.X * ((q.Y * r.Z) - (q.Z * r.Y)))
                           - (p.Y * ((q.X * r.Z) - (q.Z * r.X)))
                           + (p.Z * ((q.X * r.Y) - (q.Y * r.X)));
        }

        var volume = Math.Abs(accumulated) / 6d;

        return MeasurementResult.Ok(Measurement.Create(
            MeasurementKind.Volume,
            volume,
            MeasurementUnit.CubicMillimeter,
            "divergence theorem over a closed triangle mesh",
            source,
            MeasurementCertainty.Tessellated,
            "Computed from the triangle mesh, so the value depends on its density. A finer mesh converges to the true volume."));
    }

    /// <summary>
    /// The area of a closed planar polygon projected onto its own plane.
    ///
    /// Refuses a polygon that is not planar rather than projecting it: a jewellery shank's outer profile is planar by
    /// construction, and a non-planar "profile" would be a modelling mistake whose projected area is not the area the user
    /// thinks they are measuring.
    /// </summary>
    public static MeasurementResult PolygonArea(
        IReadOnlyList<MeasurementPoint3> points,
        double planarToleranceMillimeters,
        MeasurementSource source)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));
        if (points.Count < 3)
            return MeasurementResult.Fail(MeasurementFailure.InvalidRequest, "A polygon needs at least three points.");

        if (!(planarToleranceMillimeters > 0d) || double.IsNaN(planarToleranceMillimeters))
            return MeasurementResult.Fail(MeasurementFailure.InvalidRequest, "The planar tolerance must be positive.");

        var origin = points[0];
        var normal = default(MeasurementVector3);
        var foundNormal = false;

        // Find the first non-degenerate pair of edges to define the plane; collinear starting points are common on a
        // polyline imported from a DXF.
        for (var i = 1; i < points.Count - 1 && !foundNormal; i++)
        {
            for (var j = i + 1; j < points.Count && !foundNormal; j++)
            {
                var a = origin.DisplacementTo(points[i]);
                var b = origin.DisplacementTo(points[j]);
                var nx = (a.Y * b.Z) - (a.Z * b.Y);
                var ny = (a.Z * b.X) - (a.X * b.Z);
                var nz = (a.X * b.Y) - (a.Y * b.X);
                if (Math.Sqrt((nx * nx) + (ny * ny) + (nz * nz)) > 1e-12)
                {
                    // Only the plane normal is normalised; the edge vectors keep their length, because the area depends on it.
                    normal = new MeasurementVector3(nx, ny, nz);
                    foundNormal = true;
                }
            }
        }

        if (!foundNormal)
            return MeasurementResult.Fail(MeasurementFailure.GeometryInvalid, "Every point is collinear, so the region has no plane and no area.");

        // Every point must lie in the plane, or the "area" is of a shape that does not exist.
        foreach (var point in points)
        {
            var offset = origin.DisplacementTo(point);
            var distance = Math.Abs((offset.X * normal.X + offset.Y * normal.Y + offset.Z * normal.Z));
            if (distance > planarToleranceMillimeters)
            {
                return MeasurementResult.Fail(
                    MeasurementFailure.GeometryInvalid,
                    $"The boundary is not planar: a point lies {distance:0.####} mm from the plane, beyond the {planarToleranceMillimeters:0.####} mm tolerance.",
                    "Measure the area of a projection separately, or model the region as a planar curve.");
            }
        }

        // The shoelace formula generalised to 3D via the normal: cross products of consecutive edges, summed, projected on
        // the plane normal. This is the same as the 2D shoelace and does not require constructing a coordinate frame.
        var twiceArea = 0d;
        for (var i = 0; i < points.Count; i++)
        {
            var current = origin.DisplacementTo(points[i]);
            var next = origin.DisplacementTo(points[(i + 1) % points.Count]);
            var cx = (current.Y * next.Z) - (current.Z * next.Y);
            var cy = (current.Z * next.X) - (current.X * next.Z);
            var cz = (current.X * next.Y) - (current.Y * next.X);
            twiceArea += ((cx * normal.X) + (cy * normal.Y) + (cz * normal.Z));
        }

        var area = Math.Abs(twiceArea) / 2d;

        // The shoelace value for a self-intersecting polygon cancels and under-reports. There is no cheap exact test, so the
        // certainty is stated honestly rather than claiming exactness.
        return MeasurementResult.Ok(Measurement.Create(
            MeasurementKind.Area,
            area,
            MeasurementUnit.SquareMillimeter,
            "planar shoelace over the boundary polygon",
            source,
            MeasurementCertainty.ToleranceBounded,
            $"The boundary was required to be planar within {planarToleranceMillimeters:0.####} mm. A self-intersecting boundary is not detected here."));
    }

    /// <summary>
    /// The overall extents of a point cloud: the axis-aligned width, depth and height.
    ///
    /// Returns the bounding box sizes, which are <em>not</em> any object's diameter. Their certainty says so, and every caller
    /// that prints them must print that it is bounding-box size rather than a measured diameter.
    /// </summary>
    public static (double Width, double Depth, double Height) Extents(IReadOnlyList<MeasurementPoint3> points)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));
        if (points.Count == 0) throw new DomainValidationException("An extent needs at least one point.", nameof(points));

        var minX = double.MaxValue; var maxX = double.MinValue;
        var minY = double.MaxValue; var maxY = double.MinValue;
        var minZ = double.MaxValue; var maxZ = double.MinValue;

        foreach (var point in points)
        {
            if (point.X < minX) minX = point.X;
            if (point.X > maxX) maxX = point.X;
            if (point.Y < minY) minY = point.Y;
            if (point.Y > maxY) maxY = point.Y;
            if (point.Z < minZ) minZ = point.Z;
            if (point.Z > maxZ) maxZ = point.Z;
        }

        return (maxX - minX, maxY - minY, maxZ - minZ);
    }

    /// <summary>
    /// The diameter of a circle from its measured radius.
    ///
    /// A separate function rather than "multiply by two" at each call site, because a diameter derived from a radius must carry
    /// a method string that says so — otherwise a drawing cannot distinguish a diameter measured on a circle from one inferred
    /// from a radius that might have been taken on an arc.
    /// </summary>
    public static MeasurementResult DiameterFromRadius(Measurement radius)
    {
        if (radius is null) throw new ArgumentNullException(nameof(radius));
        if (radius.Kind != MeasurementKind.Radius)
            return MeasurementResult.Fail(
                MeasurementFailure.InvalidRequest,
                $"A diameter can only be derived from a radius, and this measurement is a {radius.Kind}.");

        return MeasurementResult.Ok(Measurement.Create(
            MeasurementKind.Diameter,
            radius.Value * 2d,
            radius.Unit,
            $"{radius.Method}, doubled to a diameter",
            radius.Source,
            radius.Certainty,
            radius.Note));
    }

    /// <summary>
    /// The arc length of a circular arc: radius times the angle in radians.
    ///
    /// Used only where both are known exactly. Where the host can return a curve length directly that is preferred, because
    /// this formula assumes a perfect circle.
    /// </summary>
    public static double ArcLength(double radius, double angleDegrees)
    {
        if (!(radius > 0d) || double.IsNaN(radius))
            throw new DomainValidationException("An arc radius must be positive.", nameof(radius));
        if (double.IsNaN(angleDegrees) || angleDegrees < 0d || angleDegrees > 360d)
            throw new DomainValidationException("An arc angle must be between 0 and 360 degrees.", nameof(angleDegrees));

        return radius * angleDegrees * (Math.PI / 180d);
    }
}
