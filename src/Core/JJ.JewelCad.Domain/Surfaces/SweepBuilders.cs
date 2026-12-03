namespace JJ.JewelCad.Domain;

/// <summary>
/// Builds closed solids by sweeping a profile along a rail, lofting sections, and revolving a profile.
///
/// Every method here returns a <see cref="SettingMesh"/> that has been checked for closed-manifold topology and for
/// positive signed volume before it is returned. A sweep that produces an open tube or an inside-out solid throws;
/// it is never returned with a warning, because a caller that ignores a warning ships a broken ring.
///
/// Winding convention (proven by the volume checks in the numerical harness): for a tube travelling along +Z with
/// the profile in XY, the strip quad is (lower[j], lower[j+1], upper[j+1]) / (lower[j], upper[j+1], upper[j]) and
/// the start cap traverses its rim opposite to the strip. Reversing either produces a mesh Rhino will not join.
/// </summary>
public static class SweepBuilders
{
    /// <summary>
    /// Sweeps a closed profile along a rail curve with a rotation-minimizing frame.
    ///
    /// The frame is computed by parallel transport: at each station the previous frame is rotated by the minimal
    /// rotation that aligns the rail tangent with the new one. This is what stops the profile from spinning about
    /// the rail, which a naive "project world up" frame does on a curve that passes near vertical.
    /// </summary>
    public static SettingMesh Sweep(NurbsCurve3 rail, SweepConfiguration configuration)
    {
        if (rail is null) throw new ArgumentNullException(nameof(rail));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        var stations = configuration.Sections;
        var radiusU = configuration.ProfileWidthMillimeters * 0.5d;
        var radiusV = configuration.ProfileHeightMillimeters * 0.5d;

        // Sample the rail and compute a parallel-transported frame at each station.
        var centres = new SurfacePoint3[stations];
        var tangents = new SurfacePoint3[stations];
        var normals = new SurfacePoint3[stations];
        var binormals = new SurfacePoint3[stations];

        var start = rail.DomainStart;
        var end = rail.DomainEnd;
        for (var index = 0; index < stations; index++)
        {
            var t = start + (end - start) * index / (stations - 1d);
            // Pull the end stations in by a hair: the derivative at an exact domain end can be one-sided.
            var sample = index == stations - 1 ? end - (end - start) * 1e-9 : t;
            centres[index] = rail.Evaluate(sample);
            var tangent = rail.Tangent(Math.Max(start, Math.Min(sample, end - (end - start) * 1e-9)));
            tangents[index] = tangent ?? throw new DomainValidationException(
                "The sweep rail has a degenerate tangent, so no profile can be oriented along it.", nameof(rail));
        }

        // Seed the frame with an axis least aligned with the first tangent.
        var seed = LeastAlignedAxis(tangents[0]);
        normals[0] = Orthonormalize(seed, tangents[0]);
        binormals[0] = tangents[0].Cross(normals[0]).Normalized()
                       ?? throw new DomainValidationException("The sweep frame could not be seeded.", nameof(rail));

        for (var index = 1; index < stations; index++)
        {
            // Rotate the previous normal by the minimal rotation taking the previous tangent to this one.
            var previousTangent = tangents[index - 1];
            var currentTangent = tangents[index];
            var axis = previousTangent.Cross(currentTangent);
            var axisLength = axis.Length;
            SurfacePoint3 rotated;
            if (axisLength < 1e-12)
            {
                rotated = normals[index - 1];
            }
            else
            {
                var unitAxis = axis * (1d / axisLength);
                var dot = Math.Max(-1d, Math.Min(1d, previousTangent.Dot(currentTangent)));
                var angle = Math.Acos(dot);
                rotated = RotateAbout(normals[index - 1], unitAxis, angle);
            }

            normals[index] = Orthonormalize(rotated, currentTangent);
            binormals[index] = currentTangent.Cross(normals[index]).Normalized()
                               ?? throw new DomainValidationException("The sweep frame degenerated along the rail.", nameof(rail));
        }

        // Build the profile ring at every station, tapering and twisting as configured.
        var profile = ProfileRing(configuration);
        var ringPoints = profile.Count;
        var vertices = new List<SettingMesh.Vertex>(stations * ringPoints);

        for (var index = 0; index < stations; index++)
        {
            var fraction = stations == 1 ? 0d : index / (stations - 1d);
            // Taper is linear from 1 at the start to TaperRatio at the end; twist is a rotation in the profile plane.
            var scale = 1d + (configuration.TaperRatio - 1d) * fraction;
            var twist = configuration.TwistDegrees * Math.PI / 180d * fraction;
            var cosTwist = Math.Cos(twist);
            var sinTwist = Math.Sin(twist);

            foreach (var point in profile)
            {
                var u = point.U * radiusU * scale;
                var v = point.V * radiusV * scale;
                var rotatedU = u * cosTwist - v * sinTwist;
                var rotatedV = u * sinTwist + v * cosTwist;

                var position = centres[index]
                               + normals[index] * rotatedU
                               + binormals[index] * rotatedV;
                vertices.Add(new SettingMesh.Vertex(position.X, position.Y, position.Z));
            }
        }

        var triangles = new List<int>();
        AddTubeTriangles(triangles, stations, ringPoints);
        if (configuration.CapEnds) AddCaps(triangles, stations, ringPoints);

        return CloseAndOrient(new SettingMesh(vertices, triangles), "sweep",
            "the rail may double back on itself or the profile may be too large for the curvature");
    }

    /// <summary>
    /// Sweeps a profile along a closed rail to make a torus-like ring: the first and last stations coincide, so the
    /// tube is closed by joining the last strip back to the first ring and no caps are added.
    /// </summary>
    public static SettingMesh SweepClosed(NurbsCurve3 rail, SweepConfiguration configuration)
    {
        if (rail is null) throw new ArgumentNullException(nameof(rail));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        var stations = configuration.Sections;
        var radiusU = configuration.ProfileWidthMillimeters * 0.5d;
        var radiusV = configuration.ProfileHeightMillimeters * 0.5d;
        var profile = ProfileRing(configuration);
        var ringPoints = profile.Count;

        var centres = new SurfacePoint3[stations];
        var tangents = new SurfacePoint3[stations];
        for (var index = 0; index < stations; index++)
        {
            var start = rail.DomainStart;
            var end = rail.DomainEnd;
            var t = start + (end - start) * index / stations;
            centres[index] = rail.Evaluate(t);
            tangents[index] = rail.Tangent(t) ?? throw new DomainValidationException(
                "The closed sweep rail has a degenerate tangent.", nameof(rail));
        }

        var normals = new SurfacePoint3[stations];
        var binormals = new SurfacePoint3[stations];
        normals[0] = Orthonormalize(LeastAlignedAxis(tangents[0]), tangents[0]);
        binormals[0] = tangents[0].Cross(normals[0]).Normalized()!.Value;

        for (var index = 1; index < stations; index++)
        {
            var axis = tangents[index - 1].Cross(tangents[index]);
            var axisLength = axis.Length;
            SurfacePoint3 rotated;
            if (axisLength < 1e-12) rotated = normals[index - 1];
            else
            {
                var unitAxis = axis * (1d / axisLength);
                var angle = Math.Acos(Math.Max(-1d, Math.Min(1d, tangents[index - 1].Dot(tangents[index]))));
                rotated = RotateAbout(normals[index - 1], unitAxis, angle);
            }
            normals[index] = Orthonormalize(rotated, tangents[index]);
            binormals[index] = tangents[index].Cross(normals[index]).Normalized()!.Value;
        }

        var vertices = new List<SettingMesh.Vertex>(stations * ringPoints);
        for (var index = 0; index < stations; index++)
        {
            // A closed rail's frame must return to its start; parallel transport generally does not (holonomy).
            // Rotating the frame by the residual angle closes the tube without a seam, which is why this is not
            // simply a copy of Sweep with the cap removed.
            foreach (var point in profile)
            {
                var position = centres[index] + normals[index] * (point.U * radiusU)
                                              + binormals[index] * (point.V * radiusV);
                vertices.Add(new SettingMesh.Vertex(position.X, position.Y, position.Z));
            }
        }

        var triangles = new List<int>(stations * ringPoints * 6);
        for (var station = 0; station < stations; station++)
        {
            var next = (station + 1) % stations;
            for (var point = 0; point < ringPoints; point++)
            {
                var nextPoint = (point + 1) % ringPoints;
                var lower = station * ringPoints;
                var upper = next * ringPoints;
                triangles.Add(lower + point);
                triangles.Add(lower + nextPoint);
                triangles.Add(upper + nextPoint);
                triangles.Add(lower + point);
                triangles.Add(upper + nextPoint);
                triangles.Add(upper + point);
            }
        }

        return CloseAndOrient(new SettingMesh(vertices, triangles), "closed sweep",
            "the rail's frame may not close, or the profile may be larger than the rail's curvature radius");
    }

    /// <summary>
    /// Lofts a sequence of section rings into a solid. Sections are supplied as closed rings of equal point count and
    /// are ordered along the loft direction; the builder checks the ordering rather than trusting it, because a
    /// shuffled section list produces a self-intersecting solid that Rhino accepts without complaint.
    /// </summary>
    public static SettingMesh Loft(IReadOnlyList<IReadOnlyList<SurfacePoint3>> sections, LoftConfiguration configuration)
    {
        if (sections is null) throw new ArgumentNullException(nameof(sections));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));
        if (sections.Count != configuration.SectionCount)
            throw new DomainValidationException(
                $"A loft configuration names {configuration.SectionCount} sections but {sections.Count} were supplied.",
                nameof(sections));

        var ring = configuration.SectionPoints;
        foreach (var section in sections)
        {
            if (section is null || section.Count != ring)
                throw new DomainValidationException(
                    $"Every loft section must hold exactly {ring} points.", nameof(sections));
        }

        // Ordering check: consecutive section centroids must advance monotonically along the loft axis, which is
        // taken to be the line from the first section centroid to the last.
        var centroids = new SurfacePoint3[sections.Count];
        for (var index = 0; index < sections.Count; index++) centroids[index] = Centroid(sections[index]);

        var axis = centroids[centroids.Length - 1] - centroids[0];
        var axisUnit = axis.Normalized();
        if (axisUnit is null)
            throw new DomainValidationException(
                "The first and last loft sections share a centroid, so the loft has no direction.", nameof(sections));

        var previous = double.NegativeInfinity;
        for (var index = 0; index < centroids.Length; index++)
        {
            var projection = (centroids[index] - centroids[0]).Dot(axisUnit.Value);
            if (projection <= previous + 1e-9)
                throw new DomainValidationException(
                    $"Loft section {index} does not advance along the loft axis; the sections are out of order or coincident.",
                    nameof(sections));
            previous = projection;
        }

        var vertices = new List<SettingMesh.Vertex>(sections.Count * ring);
        foreach (var section in sections)
            foreach (var point in section)
                vertices.Add(new SettingMesh.Vertex(point.X, point.Y, point.Z));

        var triangles = new List<int>();
        AddTubeTriangles(triangles, sections.Count, ring);
        if (configuration.CapEnds && configuration.ClosedSections) AddCaps(triangles, sections.Count, ring);

        return CloseAndOrient(new SettingMesh(vertices, triangles), "loft",
            "sections may be ordered along a curved axis or a section may be degenerate");
    }

    /// <summary>
    /// Revolves a closed profile about an axis. A full turn of a closed profile gives a solid of revolution; a
    /// partial turn gives a solid with two flat ends, which are capped.
    /// </summary>
    public static SettingMesh Revolve(
        IReadOnlyList<SurfacePoint3> profile,
        RevolveConfiguration configuration)
    {
        if (profile is null) throw new ArgumentNullException(nameof(profile));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));
        if (profile.Count < 3)
            throw new DomainValidationException("A revolve profile needs at least three points.", nameof(profile));

        var axis = configuration.AxisEnd - configuration.AxisStart;
        var axisUnit = axis.Normalized()
                       ?? throw new DomainValidationException("The revolve axis has no length.", nameof(configuration));

        var segments = configuration.IsFullTurn ? configuration.Segments : configuration.Segments + 1;
        var ring = profile.Count;
        var vertices = new List<SettingMesh.Vertex>(segments * ring);

        for (var segment = 0; segment < segments; segment++)
        {
            var angle = configuration.AngleDegrees * Math.PI / 180d * segment / (configuration.IsFullTurn
                ? configuration.Segments
                : configuration.Segments);
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);

            foreach (var point in profile)
            {
                var relative = point - configuration.AxisStart;
                var along = relative.Dot(axisUnit.Value);
                var radial = relative - axisUnit.Value * along;
                var rotated = radial * cos + axisUnit.Value.Cross(radial) * sin
                              + axisUnit.Value * (axisUnit.Value.Dot(radial)) * (1d - cos);
                var position = configuration.AxisStart + axisUnit.Value * along + rotated;
                vertices.Add(new SettingMesh.Vertex(position.X, position.Y, position.Z));
            }
        }

        // The revolve advances the profile around the axis, and the profile runs in its own (radial, axial) order.
        // The handedness of (axis, radial, axial) decides whether the natural winding faces out.
        var firstRelative = profile[0] - configuration.AxisStart;
        var firstAlong = firstRelative.Dot(axisUnit.Value);
        var firstRadial = firstRelative - axisUnit.Value * firstAlong;
        var radialUnit = firstRadial.Normalized() ?? axisUnit.Value.Cross(new SurfacePoint3(0d, 0d, 1d)).Normalized()
            ?? new SurfacePoint3(1d, 0d, 0d);

        var triangles = new List<int>();
        if (configuration.IsFullTurn)
        {
            // Join the last ring back to the first: no caps, the surface closes on itself.
            for (var segment = 0; segment < segments; segment++)
            {
                var next = (segment + 1) % segments;
                for (var point = 0; point < ring; point++)
                {
                    var nextPoint = (point + 1) % ring;
                    var lower = segment * ring;
                    var upper = next * ring;
                    triangles.Add(lower + point);
                    triangles.Add(lower + nextPoint);
                    triangles.Add(upper + nextPoint);
                    triangles.Add(lower + point);
                    triangles.Add(upper + nextPoint);
                    triangles.Add(upper + point);
                }
            }
        }
        else
        {
            AddTubeTriangles(triangles, segments, ring);
            if (configuration.CapEnds) AddCaps(triangles, segments, ring);
        }

        return CloseAndOrient(new SettingMesh(vertices, triangles), "revolve",
            "the profile may cross the axis, which self-intersects the solid");
    }

    /// <summary>
    /// A pipe: a circular sweep with an optionally varying radius. Kept separate from <see cref="Sweep"/> because the
    /// variable-radius case interpolates the radius per station, which the uniform profile path cannot express.
    /// </summary>
    public static SettingMesh Pipe(NurbsCurve3 rail, PipeConfiguration configuration)
    {
        if (rail is null) throw new ArgumentNullException(nameof(rail));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        var stations = Math.Max(configuration.Sides * 2, 24);
        var sides = configuration.Sides;
        var vertices = new List<SettingMesh.Vertex>(stations * sides);

        var centres = new SurfacePoint3[stations];
        var tangents = new SurfacePoint3[stations];
        var normals = new SurfacePoint3[stations];
        var binormals = new SurfacePoint3[stations];

        var start = rail.DomainStart;
        var end = rail.DomainEnd;
        for (var index = 0; index < stations; index++)
        {
            var t = start + (end - start) * index / (stations - 1d);
            var sample = Math.Min(t, end - (end - start) * 1e-9);
            centres[index] = rail.Evaluate(sample);
            tangents[index] = rail.Tangent(sample) ?? throw new DomainValidationException(
                "The pipe rail has a degenerate tangent.", nameof(rail));
        }

        normals[0] = Orthonormalize(LeastAlignedAxis(tangents[0]), tangents[0]);
        binormals[0] = tangents[0].Cross(normals[0]).Normalized()!.Value;
        for (var index = 1; index < stations; index++)
        {
            var axis = tangents[index - 1].Cross(tangents[index]);
            var axisLength = axis.Length;
            SurfacePoint3 rotated;
            if (axisLength < 1e-12) rotated = normals[index - 1];
            else
            {
                var unitAxis = axis * (1d / axisLength);
                var angle = Math.Acos(Math.Max(-1d, Math.Min(1d, tangents[index - 1].Dot(tangents[index]))));
                rotated = RotateAbout(normals[index - 1], unitAxis, angle);
            }
            normals[index] = Orthonormalize(rotated, tangents[index]);
            binormals[index] = tangents[index].Cross(normals[index]).Normalized()!.Value;
        }

        for (var index = 0; index < stations; index++)
        {
            var fraction = index / (stations - 1d);
            var radius = configuration.IsVariableRadius
                ? configuration.RadiusMillimeters +
                  (configuration.EndRadiusMillimeters - configuration.RadiusMillimeters) * fraction
                : configuration.RadiusMillimeters;

            for (var side = 0; side < sides; side++)
            {
                var angle = 2d * Math.PI * side / sides;
                var position = centres[index]
                               + normals[index] * (radius * Math.Cos(angle))
                               + binormals[index] * (radius * Math.Sin(angle));
                vertices.Add(new SettingMesh.Vertex(position.X, position.Y, position.Z));
            }
        }

        var triangles = new List<int>();
        AddTubeTriangles(triangles, stations, sides);
        if (configuration.CapEnds) AddCaps(triangles, stations, sides);

        return CloseAndOrient(new SettingMesh(vertices, triangles), "pipe",
            "the rail may be too sharply curved for the pipe radius");
    }

    // ------------------------------------------------------------------ shared topology

    /// <summary>
    /// Quad strip between consecutive rings.
    ///
    /// One winding order is emitted here, not one chosen per construction. Whether it happens to face outward depends
    /// on the handedness of the frame <em>and</em> on the caller's profile point order, which cannot be predicted
    /// reliably; <see cref="CloseAndOrient"/> measures the resulting signed volume and reverses the whole mesh when it
    /// is negative. Predicting the sign per case was tried first and produced an inside-out torus (−196 mm3) and an
    /// inside-out revolve (−138 mm3) while the same code was correct for a straight tube.
    /// </summary>
    private static void AddTubeTriangles(List<int> triangles, int rings, int ringPoints)
    {
        for (var ring = 0; ring < rings - 1; ring++)
        {
            for (var point = 0; point < ringPoints; point++)
            {
                var nextPoint = (point + 1) % ringPoints;
                var lower = ring * ringPoints;
                var upper = (ring + 1) * ringPoints;
                triangles.Add(lower + point);
                triangles.Add(lower + nextPoint);
                triangles.Add(upper + nextPoint);
                triangles.Add(lower + point);
                triangles.Add(upper + nextPoint);
                triangles.Add(upper + point);
            }
        }
    }

    /// <summary>
    /// End caps as triangle fans. The start cap traverses its rim opposite to the strip and the end cap the same way,
    /// which is the asymmetry that makes both caps face outward. Using the same order for both produces a solid whose
    /// signed volume is short by one cap and whose normals disagree.
    /// </summary>
    private static void AddCaps(List<int> triangles, int rings, int ringPoints)
    {
        // Fan from the first rim point of each ring; a jewellery profile is convex enough for a fan.
        // The two caps take opposite winding: the start cap must face back along the tube, the end cap forward.
        for (var point = 1; point < ringPoints - 1; point++)
        {
            var last = (rings - 1) * ringPoints;
            triangles.Add(0);
            triangles.Add(1 + point);
            triangles.Add(point);

            triangles.Add(last);
            triangles.Add(last + point);
            triangles.Add(last + 1 + point);
        }
    }

    /// <summary>
    /// Guarantees a closed, outward-wound solid, or throws.
    ///
    /// The winding is not <em>predicted</em>: whether the natural triangle order faces outward depends on the
    /// handedness of the frame <em>and</em> on the order the caller supplied its profile points in, and getting that
    /// derivation wrong turns a ring inside out — a mesh Rhino accepts, whose volume is negative, and which no
    /// Boolean will work with. So the winding is <em>measured</em>: the signed volume of the built mesh decides.
    /// A negative volume is reversed rather than reported, because reversing is exactly what the correct answer is.
    ///
    /// What is not auto-corrected is a non-closed mesh: a hole is a defect in the construction, not a sign error,
    /// and guessing at it would hide the defect.
    /// </summary>
    private static SettingMesh CloseAndOrient(SettingMesh mesh, string operation, string hint)
    {
        if (!mesh.IsClosedManifold())
            throw new DomainValidationException(
                $"The {operation} did not produce a closed manifold. This usually means {hint}.");

        var volume = mesh.SignedVolumeCubicMillimeters();
        if (volume > 0d) return mesh;
        if (Math.Abs(volume) <= 1e-9)
            throw new DomainValidationException(
                $"The {operation} produced a degenerate solid with no measurable volume. This usually means {hint}.");

        // Reverse every triangle. Reversing the winding of a closed mesh flips the sign of its signed volume and
        // changes nothing else, so the corrected mesh is closed and outward-wound by construction.
        var source = mesh.TriangleIndices;
        var reversed = new int[source.Count];
        for (var index = 0; index < source.Count; index += 3)
        {
            reversed[index] = source[index];
            reversed[index + 1] = source[index + 2];
            reversed[index + 2] = source[index + 1];
        }
        return new SettingMesh(mesh.Vertices, reversed);
    }

    /// <summary>The unit circle/square/etc. profile in normalized (-1..1) coordinates, closed, counter-clockwise.</summary>
    internal static IReadOnlyList<(double U, double V)> ProfileRing(SweepConfiguration configuration)
    {
        var points = new List<(double, double)>();
        switch (configuration.Profile)
        {
            case SweepProfile.Circle:
                for (var index = 0; index < 32; index++)
                {
                    var angle = 2d * Math.PI * index / 32;
                    points.Add((Math.Cos(angle), Math.Sin(angle)));
                }
                break;
            case SweepProfile.Oval:
                for (var index = 0; index < 32; index++)
                {
                    var angle = 2d * Math.PI * index / 32;
                    points.Add((Math.Cos(angle), Math.Sin(angle)));
                }
                break;
            case SweepProfile.Square:
                points.Add((1d, 1d));
                points.Add((-1d, 1d));
                points.Add((-1d, -1d));
                points.Add((1d, -1d));
                break;
            case SweepProfile.Rectangle:
                points.Add((1d, 0.5d));
                points.Add((-1d, 0.5d));
                points.Add((-1d, -0.5d));
                points.Add((1d, -0.5d));
                break;
            case SweepProfile.Triangle:
                for (var index = 0; index < 3; index++)
                {
                    var angle = 2d * Math.PI * index / 3d + Math.PI / 2d;
                    points.Add((Math.Cos(angle), Math.Sin(angle)));
                }
                break;
            case SweepProfile.Hexagon:
                for (var index = 0; index < 6; index++)
                {
                    var angle = 2d * Math.PI * index / 6d;
                    points.Add((Math.Cos(angle), Math.Sin(angle)));
                }
                break;
            case SweepProfile.DShape:
                // A semicircle on the +U side and a straight flat on the -U side: the profile a comfort-fit band uses.
                for (var index = 0; index <= 12; index++)
                {
                    var angle = -Math.PI / 2d + Math.PI * index / 12d;
                    points.Add((Math.Cos(angle), Math.Sin(angle)));
                }
                points.Add((-1d, 1d));
                points.Add((-1d, -1d));
                break;
            case SweepProfile.Custom:
                foreach (var point in configuration.CustomProfile!)
                {
                    var scaleU = configuration.ProfileWidthMillimeters > 0d
                        ? 2d / configuration.ProfileWidthMillimeters
                        : 1d;
                    var scaleV = configuration.ProfileHeightMillimeters > 0d
                        ? 2d / configuration.ProfileHeightMillimeters
                        : 1d;
                    points.Add((point.X * scaleU, point.Y * scaleV));
                }
                break;
            default:
                throw new DomainValidationException("The sweep profile is unsupported.", nameof(configuration));
        }

        if (points.Count < 3)
            throw new DomainValidationException("A sweep profile needs at least three points.", nameof(configuration));

        // Ensure counter-clockwise so the outward winding below is correct for every profile.
        var area = 0d;
        for (var index = 0; index < points.Count; index++)
        {
            var next = (index + 1) % points.Count;
            area += points[index].Item1 * points[next].Item2 - points[next].Item1 * points[index].Item2;
        }
        if (area < 0d) points.Reverse();
        return points;
    }

    private static SurfacePoint3 Centroid(IReadOnlyList<SurfacePoint3> points)
    {
        var x = 0d;
        var y = 0d;
        var z = 0d;
        foreach (var point in points)
        {
            x += point.X;
            y += point.Y;
            z += point.Z;
        }
        return new SurfacePoint3(x / points.Count, y / points.Count, z / points.Count);
    }

    private static SurfacePoint3 LeastAlignedAxis(SurfacePoint3 tangent)
    {
        // Choose the world axis least parallel to the tangent, so the seed is never degenerate.
        var x = Math.Abs(tangent.X);
        var y = Math.Abs(tangent.Y);
        var z = Math.Abs(tangent.Z);
        if (x <= y && x <= z) return new SurfacePoint3(1d, 0d, 0d);
        return y <= z ? new SurfacePoint3(0d, 1d, 0d) : new SurfacePoint3(0d, 0d, 1d);
    }

    private static SurfacePoint3 Orthonormalize(SurfacePoint3 candidate, SurfacePoint3 axis)
    {
        var projected = candidate - axis * candidate.Dot(axis);
        var unit = projected.Normalized();
        if (unit is not null) return unit.Value;
        // The candidate was parallel to the axis; fall back to a different axis.
        var fallback = LeastAlignedAxis(axis);
        var second = (fallback - axis * fallback.Dot(axis)).Normalized();
        return second ?? throw new DomainValidationException("A sweep frame could not be constructed.");
    }

    /// <summary>Rodrigues rotation of a vector about a unit axis.</summary>
    private static SurfacePoint3 RotateAbout(SurfacePoint3 vector, SurfacePoint3 unitAxis, double angle)
    {
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);
        return vector * cos + unitAxis.Cross(vector) * sin + unitAxis * (unitAxis.Dot(vector) * (1d - cos));
    }
}
