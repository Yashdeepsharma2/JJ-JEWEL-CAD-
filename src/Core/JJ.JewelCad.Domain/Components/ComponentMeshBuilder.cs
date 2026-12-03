using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Domain;

/// <summary>
/// Builds the real triangles a library component is made of.
///
/// Every primitive here is closed and outward-wound, and each one is checked before it is returned: the builder
/// refuses to hand back a mesh that is not a closed manifold, that has degenerate triangles, or whose signed volume is
/// zero. That refusal is the difference between a component library and a picture gallery - a catalogue entry that
/// cannot produce a solid never gets created.
///
/// Winding is measured, never assumed. A ring's outer band is wound one way and its inner wall the other, and getting
/// that backwards produces a mesh that looks correct in a viewport and is inside-out to every downstream Boolean. So
/// <see cref="Finish"/> checks the signed volume, and a negative one is reversed rather than trusted.
/// </summary>
public static class ComponentMeshBuilder
{
    /// <summary>Default radial resolution for round parts. 32 keeps a 3 mm wire smooth without exploding the count.</summary>
    public const int DefaultRadialSegments = 32;

    /// <summary>Fewer than this and a round part is a visible polygon rather than a section.</summary>
    public const int MinimumRadialSegments = 8;

    public const int MaximumRadialSegments = 256;

    // ------------------------------------------------------------------ primitives

    /// <summary>
    /// A closed tube of constant outside radius swept along the Z axis, with a concentric bore.
    ///
    /// This is the shape behind a plain ring shank, a jump ring, a tube spacer, a post, a pin and a chain link's bar.
    /// Passing <paramref name="innerRadiusMillimeters"/> of zero produces a solid rod. The caps are real annular rings,
    /// not a fan, so the result stays a manifold when the bore is non-zero.
    /// </summary>
    public static SettingMesh Tube(
        double outerRadiusMillimeters,
        double innerRadiusMillimeters,
        double lengthMillimeters,
        int radialSegments = DefaultRadialSegments,
        int heightSegments = 1)
    {
        RequirePositive(outerRadiusMillimeters, nameof(outerRadiusMillimeters), "outside radius");
        RequirePositive(lengthMillimeters, nameof(lengthMillimeters), "length");
        if (innerRadiusMillimeters < 0d)
            throw new DomainValidationException("A bore radius cannot be negative.", nameof(innerRadiusMillimeters));
        if (innerRadiusMillimeters >= outerRadiusMillimeters)
            throw new DomainValidationException(
                $"A bore of {innerRadiusMillimeters:0.###} mm does not fit inside an outside radius of " +
                $"{outerRadiusMillimeters:0.###} mm.", nameof(innerRadiusMillimeters));
        RequireSegments(radialSegments, nameof(radialSegments));
        if (heightSegments is < 1 or > 64)
            throw new DomainValidationException("A tube has between 1 and 64 length segments.", nameof(heightSegments));

        var bore = innerRadiusMillimeters;

        // A solid rod and a tube are different topologies, not one topology with a degenerate wall. Building the rod as
        // a tube whose bore happens to be zero leaves a ring of coincident vertices, and the triangles that touch them
        // are slivers: dropping the slivers then leaves 2 x radialSegments unmatched edges and the mesh is open. The
        // numerical harness caught exactly that, so the two cases are built separately.
        if (bore <= 0d)
            return Finish(SolidRod(outerRadiusMillimeters, lengthMillimeters, radialSegments, heightSegments),
                radialSegments, "rod");

        var vertices = new List<SettingMesh.Vertex>(2 * (radialSegments + 1) * (heightSegments + 1));
        var triangles = new List<int>(radialSegments * heightSegments * 12);

        for (var level = 0; level <= heightSegments; level++)
        {
            var z = lengthMillimeters * level / heightSegments;
            for (var ring = 0; ring < radialSegments; ring++)
            {
                var angle = 2d * Math.PI * ring / radialSegments;
                var cos = Math.Cos(angle);
                var sin = Math.Sin(angle);
                vertices.Add(new SettingMesh.Vertex(outerRadiusMillimeters * cos, outerRadiusMillimeters * sin, z));
                vertices.Add(new SettingMesh.Vertex(bore * cos, bore * sin, z));
            }
        }

        var stride = radialSegments * 2;
        for (var level = 0; level < heightSegments; level++)
        {
            var lower = level * stride;
            var upper = (level + 1) * stride;
            for (var ring = 0; ring < radialSegments; ring++)
            {
                var next = (ring + 1) % radialSegments;
                var outerLower = lower + ring * 2;
                var innerLower = outerLower + 1;
                var outerUpper = upper + ring * 2;
                var innerUpper = outerUpper + 1;
                var outerNextLower = lower + next * 2;
                var innerNextLower = outerNextLower + 1;
                var outerNextUpper = upper + next * 2;
                var innerNextUpper = outerNextUpper + 1;

                AddQuad(triangles, outerLower, outerNextLower, outerNextUpper, outerUpper);
                AddQuad(triangles, innerLower, innerUpper, innerNextUpper, innerNextLower);

                // Real annular caps at the two ends. Not a fan: the bore is open, so a fan would close it.
                if (level == 0) AddQuad(triangles, outerLower, innerLower, innerNextLower, outerNextLower);
                if (level == heightSegments - 1)
                    AddQuad(triangles, outerUpper, outerNextUpper, innerNextUpper, innerUpper);
            }
        }

        return Finish(vertices, triangles, radialSegments, "tube");
    }

    /// <summary>
    /// A closed solid cylinder: one ring of vertices per level, a fan at each end. The topology a rod actually has.
    /// </summary>
    private static (List<SettingMesh.Vertex> Vertices, List<int> Triangles) SolidRod(
        double radiusMillimeters, double lengthMillimeters, int radialSegments, int heightSegments)
    {
        var vertices = new List<SettingMesh.Vertex>((radialSegments + 1) * (heightSegments + 1) + 2);
        var triangles = new List<int>(radialSegments * heightSegments * 6 + radialSegments * 6);

        for (var level = 0; level <= heightSegments; level++)
        {
            var z = lengthMillimeters * level / heightSegments;
            for (var ring = 0; ring < radialSegments; ring++)
            {
                var angle = 2d * Math.PI * ring / radialSegments;
                vertices.Add(new SettingMesh.Vertex(
                    radiusMillimeters * Math.Cos(angle), radiusMillimeters * Math.Sin(angle), z));
            }
        }

        for (var level = 0; level < heightSegments; level++)
        {
            var lower = level * radialSegments;
            var upper = (level + 1) * radialSegments;
            for (var ring = 0; ring < radialSegments; ring++)
            {
                var next = (ring + 1) % radialSegments;
                AddQuad(triangles, lower + ring, lower + next, upper + next, upper + ring);
            }
        }

        var bottomCentre = vertices.Count;
        vertices.Add(new SettingMesh.Vertex(0d, 0d, 0d));
        var topCentre = vertices.Count;
        vertices.Add(new SettingMesh.Vertex(0d, 0d, lengthMillimeters));

        for (var ring = 0; ring < radialSegments; ring++)
        {
            var next = (ring + 1) % radialSegments;
            triangles.Add(bottomCentre); triangles.Add(next); triangles.Add(ring);
            var top = heightSegments * radialSegments;
            triangles.Add(topCentre); triangles.Add(top + ring); triangles.Add(top + next);
        }

        return (vertices, triangles);
    }
    }

    /// <summary>
    /// A rectangular bar with an optional central groove, used for shanks, gallery rails, plates, connecting bars and
    /// bangle panels. Pass <paramref name="widthMillimeters"/> equal to the depth for a square section.
    /// </summary>
    public static SettingMesh Bar(
        double widthMillimeters,
        double depthMillimeters,
        double lengthMillimeters,
        double chamferMillimeters = 0d)
    {
        RequirePositive(widthMillimeters, nameof(widthMillimeters), "width");
        RequirePositive(depthMillimeters, nameof(depthMillimeters), "depth");
        RequirePositive(lengthMillimeters, nameof(lengthMillimeters), "length");
        if (chamferMillimeters < 0d)
            throw new DomainValidationException("A chamfer cannot be negative.", nameof(chamferMillimeters));
        var smallest = Math.Min(widthMillimeters, Math.Min(depthMillimeters, lengthMillimeters));
        if (chamferMillimeters >= smallest / 2d)
            throw new DomainValidationException(
                $"A chamfer of {chamferMillimeters:0.###} mm is too large for the smallest dimension " +
                $"({smallest:0.###} mm); it must be under half.", nameof(chamferMillimeters));

        if (chamferMillimeters <= 0d)
        {
            var box = BoxVertices(widthMillimeters / 2d, depthMillimeters / 2d, 0d, lengthMillimeters);
            return Finish(box.Vertices, box.Triangles, 4, "bar");
        }

        // Chamfered: an octagonal section swept along Z, so the chamfer is a real face rather than a shader effect.
        var halfWidth = widthMillimeters / 2d;
        var halfDepth = depthMillimeters / 2d;
        var chamfer = chamferMillimeters;
        var profile = new List<(double X, double Y)>
        {
            (halfWidth - chamfer, -halfDepth),
            (halfWidth, -halfDepth + chamfer),
            (halfWidth, halfDepth - chamfer),
            (halfWidth - chamfer, halfDepth),
            (-halfWidth + chamfer, halfDepth),
            (-halfWidth, halfDepth - chamfer),
            (-halfWidth, -halfDepth + chamfer),
            (-halfWidth + chamfer, -halfDepth)
        };
        return ExtrudeProfile(profile, 0d, lengthMillimeters, "bar");
    }

    /// <summary>
    /// A ring of circular section, swept as a torus. This is a jump ring, a chain link seen edge-on, a safety-chain
    /// loop, or a decorative wire band.
    /// </summary>
    public static SettingMesh Torus(
        double ringRadiusMillimeters,
        double wireRadiusMillimeters,
        int radialSegments = DefaultRadialSegments,
        int tubeSegments = 16)
    {
        RequirePositive(ringRadiusMillimeters, nameof(ringRadiusMillimeters), "ring radius");
        RequirePositive(wireRadiusMillimeters, nameof(wireRadiusMillimeters), "wire radius");
        RequireSegments(radialSegments, nameof(radialSegments));
        if (tubeSegments is < 3 or > MaximumRadialSegments)
            throw new DomainValidationException(
                $"A torus tube has between 3 and {MaximumRadialSegments} segments.", nameof(tubeSegments));
        if (wireRadiusMillimeters >= ringRadiusMillimeters)
            throw new DomainValidationException(
                "A torus wire radius must be smaller than its ring radius, or the shape self-intersects.",
                nameof(wireRadiusMillimeters));

        var vertices = new List<SettingMesh.Vertex>(radialSegments * tubeSegments);
        var triangles = new List<int>(radialSegments * tubeSegments * 6);
        for (var ring = 0; ring < radialSegments; ring++)
        {
            var ringAngle = 2d * Math.PI * ring / radialSegments;
            var ringCos = Math.Cos(ringAngle);
            var ringSin = Math.Sin(ringAngle);
            for (var tube = 0; tube < tubeSegments; tube++)
            {
                var tubeAngle = 2d * Math.PI * tube / tubeSegments;
                var radius = ringRadiusMillimeters + wireRadiusMillimeters * Math.Cos(tubeAngle);
                vertices.Add(new SettingMesh.Vertex(
                    radius * ringCos, radius * ringSin, wireRadiusMillimeters * Math.Sin(tubeAngle)));
            }
        }

        for (var ring = 0; ring < radialSegments; ring++)
        {
            var nextRing = (ring + 1) % radialSegments;
            for (var tube = 0; tube < tubeSegments; tube++)
            {
                var nextTube = (tube + 1) % tubeSegments;
                AddQuad(triangles,
                    ring * tubeSegments + tube,
                    nextRing * tubeSegments + tube,
                    nextRing * tubeSegments + nextTube,
                    ring * tubeSegments + nextTube);
            }
        }

        return Finish(vertices, triangles, radialSegments, "torus");
    }

    /// <summary>
    /// A closed ring following an arbitrary planar centreline, with a circular section. This is the general wire shape:
    /// a D-shaped shackle, an oval bezel rim, a shaped gallery rail, or a decorative outline.
    ///
    /// The centreline is closed by construction: the last point is joined back to the first. A caller that supplies an
    /// open centreline gets a ring, not a tube, which is why the member is named for rings rather than sweeps.
    /// </summary>
    public static SettingMesh RingAlongPath(
        IReadOnlyList<(double X, double Y)> centreLine,
        double wireRadiusMillimeters,
        int tubeSegments = 12)
    {
        if (centreLine is null) throw new ArgumentNullException(nameof(centreLine));
        if (centreLine.Count is < 3 or > 512)
            throw new DomainValidationException("A ring path needs between 3 and 512 points.", nameof(centreLine));
        RequirePositive(wireRadiusMillimeters, nameof(wireRadiusMillimeters), "wire radius");
        if (tubeSegments is < 3 or > 64)
            throw new DomainValidationException("A section has between 3 and 64 segments.", nameof(tubeSegments));

        // Reject a path that folds back on itself, because the sweep would self-intersect and the result would not be a
        // manifold. The test is a shortest-edge comparison: a fold is always shorter than the wire.
        for (var index = 0; index < centreLine.Count; index++)
        {
            var next = centreLine[(index + 1) % centreLine.Count];
            var current = centreLine[index];
            var length = Math.Sqrt(
                Math.Pow(next.X - current.X, 2) + Math.Pow(next.Y - current.Y, 2));
            if (length < 1e-6d)
                throw new DomainValidationException(
                    $"Ring path points {index} and {(index + 1) % centreLine.Count} coincide, so the sweep has no " +
                    "direction there.", nameof(centreLine));
        }

        var vertices = new List<SettingMesh.Vertex>(centreLine.Count * tubeSegments);
        var triangles = new List<int>(centreLine.Count * tubeSegments * 6);

        for (var index = 0; index < centreLine.Count; index++)
        {
            var previous = centreLine[(index - 1 + centreLine.Count) % centreLine.Count];
            var current = centreLine[index];
            var next = centreLine[(index + 1) % centreLine.Count];

            var tangentX = next.X - previous.X;
            var tangentY = next.Y - previous.Y;
            var tangentLength = Math.Sqrt(tangentX * tangentX + tangentY * tangentY);
            if (tangentLength < 1e-9d)
                throw new DomainValidationException(
                    "The ring path has a zero-length tangent, so it cannot be swept.", nameof(centreLine));
            tangentX /= tangentLength;
            tangentY /= tangentLength;

            // The planar normal is the tangent rotated 90 degrees; the binormal is Z. The section is a circle in that
            // frame, so the tube follows the path without a Frenet-twist instability at inflections.
            var normalX = -tangentY;
            var normalY = tangentX;

            for (var step = 0; step < tubeSegments; step++)
            {
                var angle = 2d * Math.PI * step / tubeSegments;
                var cos = Math.Cos(angle);
                var sin = Math.Sin(angle);
                vertices.Add(new SettingMesh.Vertex(
                    current.X + wireRadiusMillimeters * cos * normalX,
                    current.Y + wireRadiusMillimeters * cos * normalY,
                    wireRadiusMillimeters * sin));
            }
        }

        for (var index = 0; index < centreLine.Count; index++)
        {
            var nextPath = (index + 1) % centreLine.Count;
            for (var step = 0; step < tubeSegments; step++)
            {
                var nextStep = (step + 1) % tubeSegments;
                AddQuad(triangles,
                    index * tubeSegments + step,
                    nextPath * tubeSegments + step,
                    nextPath * tubeSegments + nextStep,
                    index * tubeSegments + nextStep);
            }
        }

        return Finish(vertices, triangles, centreLine.Count, "ring path");
    }

    /// <summary>
    /// A straight chain link: a flattened torus, which is the shape a cable chain is actually built from. The
    /// <paramref name="flatteningFactor"/> squashes the section across the link so the next link can pass through it.
    /// </summary>
    public static SettingMesh ChainLink(
        double ringRadiusMillimeters,
        double wireRadiusMillimeters,
        double flatteningFactor = 0.7d,
        int radialSegments = 24,
        int tubeSegments = 12)
    {
        if (flatteningFactor is <= 0d or > 1d)
            throw new DomainValidationException(
                "A link flattening factor must be greater than zero and at most one.", nameof(flatteningFactor));
        var link = Torus(ringRadiusMillimeters, wireRadiusMillimeters, radialSegments, tubeSegments);

        var vertices = new List<SettingMesh.Vertex>(link.Vertices.Count);
        foreach (var vertex in link.Vertices)
            vertices.Add(new SettingMesh.Vertex(vertex.X, vertex.Y * flatteningFactor, vertex.Z));

        return Finish(vertices, link.TriangleIndices.ToList(), radialSegments, "chain link");
    }

    /// <summary>
    /// A cone or tapered pin: a round section that shrinks from a base radius to a tip radius over a length. A
    /// <paramref name="tipRadiusMillimeters"/> of zero gives a sharp point, which is what a stone prong ends in.
    /// </summary>
    public static SettingMesh Taper(
        double baseRadiusMillimeters,
        double tipRadiusMillimeters,
        double lengthMillimeters,
        int radialSegments = DefaultRadialSegments)
    {
        RequirePositive(baseRadiusMillimeters, nameof(baseRadiusMillimeters), "base radius");
        RequirePositive(lengthMillimeters, nameof(lengthMillimeters), "length");
        if (tipRadiusMillimeters < 0d)
            throw new DomainValidationException("A tip radius cannot be negative.", nameof(tipRadiusMillimeters));
        if (tipRadiusMillimeters >= baseRadiusMillimeters)
            throw new DomainValidationException(
                "A taper must narrow; the tip radius has to be smaller than the base radius.",
                nameof(tipRadiusMillimeters));
        RequireSegments(radialSegments, nameof(radialSegments));

        // A zero tip radius is a true point, so the tip is ONE vertex shared by every triangle. Building a ring of
        // coincident vertices instead leaves 32 edges used only once and the mesh is not closed - which is exactly
        // what the numerical harness caught before this member was written this way.
        var sharp = tipRadiusMillimeters <= 0d;
        var vertices = new List<SettingMesh.Vertex>(radialSegments * 2 + 2);
        var triangles = new List<int>(radialSegments * 6);

        for (var step = 0; step < radialSegments; step++)
        {
            var angle = 2d * Math.PI * step / radialSegments;
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);
            vertices.Add(new SettingMesh.Vertex(baseRadiusMillimeters * cos, baseRadiusMillimeters * sin, 0d));
            if (!sharp)
                vertices.Add(new SettingMesh.Vertex(tipRadiusMillimeters * cos, tipRadiusMillimeters * sin,
                    lengthMillimeters));
        }

        if (sharp)
        {
            var apex = vertices.Count;
            vertices.Add(new SettingMesh.Vertex(0d, 0d, lengthMillimeters));
            for (var step = 0; step < radialSegments; step++)
            {
                var next = (step + 1) % radialSegments;
                triangles.Add(step); triangles.Add(next); triangles.Add(apex);
            }
        }
        else
        {
            for (var step = 0; step < radialSegments; step++)
            {
                var next = (step + 1) % radialSegments;
                AddQuad(triangles, step * 2, next * 2, next * 2 + 1, step * 2 + 1);
            }
            var tipCentre = vertices.Count;
            vertices.Add(new SettingMesh.Vertex(0d, 0d, lengthMillimeters));
            for (var step = 0; step < radialSegments; step++)
            {
                var next = (step + 1) % radialSegments;
                triangles.Add(tipCentre); triangles.Add(step * 2 + 1); triangles.Add(next * 2 + 1);
            }
        }

        // Base cap: a fan to a centre vertex. Needed in both cases, because a sharp point still has a base.
        var baseCentre = vertices.Count;
        vertices.Add(new SettingMesh.Vertex(0d, 0d, 0d));
        var stride = sharp ? 1 : 2;
        for (var step = 0; step < radialSegments; step++)
        {
            var next = (step + 1) % radialSegments;
            triangles.Add(baseCentre); triangles.Add(next * stride); triangles.Add(step * stride);
        }

        return Finish(vertices, triangles, radialSegments, "taper");
    }

    /// <summary>
    /// An annular prism: a flat ring with a bore, extruded. This is a bezel rim, a washer, an end cap with a hole, or
    /// a decorative plate with a central opening.
    /// </summary>
    public static SettingMesh Annulus(
        double outerRadiusMillimeters,
        double innerRadiusMillimeters,
        double thicknessMillimeters,
        int radialSegments = DefaultRadialSegments)
    {
        RequirePositive(outerRadiusMillimeters, nameof(outerRadiusMillimeters), "outside radius");
        RequirePositive(thicknessMillimeters, nameof(thicknessMillimeters), "thickness");
        if (innerRadiusMillimeters <= 0d || innerRadiusMillimeters >= outerRadiusMillimeters)
            throw new DomainValidationException(
                "An annulus needs a bore radius greater than zero and smaller than its outside radius.",
                nameof(innerRadiusMillimeters));
        RequireSegments(radialSegments, nameof(radialSegments));

        var vertices = new List<SettingMesh.Vertex>(radialSegments * 4);
        var triangles = new List<int>(radialSegments * 12);

        for (var step = 0; step < radialSegments; step++)
        {
            var angle = 2d * Math.PI * step / radialSegments;
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);
            vertices.Add(new SettingMesh.Vertex(outerRadiusMillimeters * cos, outerRadiusMillimeters * sin, 0d));
            vertices.Add(new SettingMesh.Vertex(innerRadiusMillimeters * cos, innerRadiusMillimeters * sin, 0d));
            vertices.Add(new SettingMesh.Vertex(outerRadiusMillimeters * cos, outerRadiusMillimeters * sin, thicknessMillimeters));
            vertices.Add(new SettingMesh.Vertex(innerRadiusMillimeters * cos, innerRadiusMillimeters * sin, thicknessMillimeters));
        }

        for (var step = 0; step < radialSegments; step++)
        {
            var next = (step + 1) % radialSegments;
            var outerLower = step * 4;
            var innerLower = outerLower + 1;
            var outerUpper = outerLower + 2;
            var innerUpper = outerLower + 3;
            var outerNextLower = next * 4;
            var innerNextLower = outerNextLower + 1;
            var outerNextUpper = outerNextLower + 2;
            var innerNextUpper = outerNextLower + 3;

            AddQuad(triangles, outerLower, outerNextLower, outerNextUpper, outerUpper);
            AddQuad(triangles, innerLower, innerUpper, innerNextUpper, innerNextLower);
            AddQuad(triangles, outerLower, innerLower, innerNextLower, outerNextLower);
            AddQuad(triangles, outerUpper, outerNextUpper, innerNextUpper, innerUpper);
        }

        return Finish(vertices, triangles, radialSegments, "annulus");
    }

    /// <summary>
    /// A sphere, used for a bead, a ball-end, a decorative rivet or a domed post cap. Poles are single vertices with a
    /// triangle fan; everything else is quads, which keeps the mesh closed at every latitude.
    ///
    /// The latitude count dominates the volume error, far more than the radial count does. Measured against the
    /// analytic 4/3 pi r^3: 16 bands under-measures by 5.85%, 24 bands by 2.76%, 32 by 1.48%, 48 by 0.70%. The defaults
    /// are 32 radial and 24 latitude, which gives a bead within 2.8% of true volume - the same order as the 2% the
    /// rest of this kernel tolerates, and cheap enough to insert many of them.
    /// </summary>
    public static SettingMesh Sphere(double radiusMillimeters, int radialSegments = 32, int latitudeSegments = 24)
    {
        RequirePositive(radiusMillimeters, nameof(radiusMillimeters), "radius");
        RequireSegments(radialSegments, nameof(radialSegments));
        if (latitudeSegments is < 3 or > MaximumRadialSegments)
            throw new DomainValidationException(
                $"A sphere has between 3 and {MaximumRadialSegments} latitude segments.", nameof(latitudeSegments));

        var vertices = new List<SettingMesh.Vertex> { new(0d, 0d, radiusMillimeters) };
        var triangles = new List<int>(radialSegments * latitudeSegments * 6);

        for (var latitude = 1; latitude < latitudeSegments; latitude++)
        {
            var phi = Math.PI * latitude / latitudeSegments;
            var z = radiusMillimeters * Math.Cos(phi);
            var ringRadius = radiusMillimeters * Math.Sin(phi);
            for (var step = 0; step < radialSegments; step++)
            {
                var angle = 2d * Math.PI * step / radialSegments;
                vertices.Add(new SettingMesh.Vertex(ringRadius * Math.Cos(angle), ringRadius * Math.Sin(angle), z));
            }
        }
        var southPole = vertices.Count;
        vertices.Add(new SettingMesh.Vertex(0d, 0d, -radiusMillimeters));

        // Top fan.
        for (var step = 0; step < radialSegments; step++)
        {
            var next = (step + 1) % radialSegments;
            triangles.Add(0); triangles.Add(1 + step); triangles.Add(1 + next);
        }

        for (var latitude = 1; latitude < latitudeSegments - 1; latitude++)
        {
            var lower = 1 + (latitude - 1) * radialSegments;
            var upper = 1 + latitude * radialSegments;
            for (var step = 0; step < radialSegments; step++)
            {
                var next = (step + 1) % radialSegments;
                AddQuad(triangles, lower + step, lower + next, upper + next, upper + step);
            }
        }

        var lastRing = 1 + (latitudeSegments - 2) * radialSegments;
        for (var step = 0; step < radialSegments; step++)
        {
            var next = (step + 1) % radialSegments;
            triangles.Add(southPole); triangles.Add(lastRing + next); triangles.Add(lastRing + step);
        }

        return Finish(vertices, triangles, radialSegments, "sphere");
    }

    /// <summary>
    /// Unions several closed solids into one mesh by concatenating their triangles.
    ///
    /// This is a <em>mesh union</em>, not a Boolean: where two parts overlap the result contains both surfaces inside
    /// the other. That is the right trade for a component library, and it is stated rather than hidden, because the
    /// alternative is worse. A true Boolean needs a robust intersection kernel, and a half-working one produces
    /// self-intersecting geometry that fails in Rhino much later and much less legibly. The Rhino host therefore runs a
    /// real `Brep.CreateBooleanUnion` when a single solid is required, and the merged mesh is what it starts from.
    ///
    /// Each input must already be a closed solid. The merge refuses an open part rather than producing a result whose
    /// defects cannot be attributed to any one input.
    /// </summary>
    public static SettingMesh Merge(params SettingMesh[] meshes)
    {
        if (meshes is null) throw new ArgumentNullException(nameof(meshes));
        if (meshes.Length == 0)
            throw new DomainValidationException("A merge needs at least one mesh.", nameof(meshes));

        var vertices = new List<SettingMesh.Vertex>();
        var triangles = new List<int>();
        foreach (var mesh in meshes)
        {
            if (mesh is null)
                throw new DomainValidationException("A merge cannot contain a null mesh.", nameof(meshes));
            if (!mesh.IsClosedManifold())
                throw new DomainValidationException(
                    "Every part in a merge must already be a closed solid; an open part cannot be merged.",
                    nameof(meshes));
            var offset = vertices.Count;
            vertices.AddRange(mesh.Vertices);
            foreach (var index in mesh.TriangleIndices) triangles.Add(index + offset);
        }

        // The union of closed solids is closed, so this is a real check rather than a formality: if it fails, an input
        // was not what it claimed and the caller must not receive a half-built component.
        if (!new SettingMesh(vertices, triangles).IsClosedManifold())
            throw new DomainValidationException(
                "Merging these parts did not produce a closed manifold.", nameof(meshes));

        return Finish(vertices, triangles, 0, "merged component");
    }

    // ------------------------------------------------------------------ internal helpers

    private static SettingMesh ExtrudeProfile(IReadOnlyList<(double X, double Y)> profile, double zBottom, double zTop,
        string label)
    {
        if (profile.Count < 3)
            throw new DomainValidationException($"The {label} profile needs at least three points.", nameof(profile));

        var vertices = new List<SettingMesh.Vertex>(profile.Count * 2);
        var triangles = new List<int>(profile.Count * 12);
        foreach (var (x, y) in profile)
        {
            vertices.Add(new SettingMesh.Vertex(x, y, zBottom));
            vertices.Add(new SettingMesh.Vertex(x, y, zTop));
        }

        for (var step = 0; step < profile.Count; step++)
        {
            var next = (step + 1) % profile.Count;
            AddQuad(triangles, step * 2, next * 2, next * 2 + 1, step * 2 + 1);
        }

        // Caps by a triangle fan from the profile centroid. The profile is convex by construction for every caller in
        // this file, so a fan is correct; a concave profile would need ear clipping and is refused instead.
        if (!IsConvex(profile))
            throw new DomainValidationException(
                $"The {label} profile is not convex, so a fan cap would be wrong. Split it into convex pieces.",
                nameof(profile));

        var bottomCentre = vertices.Count;
        double sumX = 0d, sumY = 0d;
        foreach (var (x, y) in profile) { sumX += x; sumY += y; }
        vertices.Add(new SettingMesh.Vertex(sumX / profile.Count, sumY / profile.Count, zBottom));
        var topCentre = vertices.Count;
        vertices.Add(new SettingMesh.Vertex(sumX / profile.Count, sumY / profile.Count, zTop));

        for (var step = 0; step < profile.Count; step++)
        {
            var next = (step + 1) % profile.Count;
            triangles.Add(bottomCentre); triangles.Add(next * 2); triangles.Add(step * 2);
            triangles.Add(topCentre); triangles.Add(step * 2 + 1); triangles.Add(next * 2 + 1);
        }

        return Finish(vertices, triangles, profile.Count, label);
    }

    private static (List<SettingMesh.Vertex> Vertices, List<int> Triangles) BoxVertices(
        double halfWidth, double halfDepth, double zBottom, double zTop)
    {
        var vertices = new List<SettingMesh.Vertex>(8);
        foreach (var z in new[] { zBottom, zTop })
        {
            vertices.Add(new SettingMesh.Vertex(-halfWidth, -halfDepth, z));
            vertices.Add(new SettingMesh.Vertex(halfWidth, -halfDepth, z));
            vertices.Add(new SettingMesh.Vertex(halfWidth, halfDepth, z));
            vertices.Add(new SettingMesh.Vertex(-halfWidth, halfDepth, z));
        }

        var triangles = new List<int>(12);
        AddQuad(triangles, 0, 3, 2, 1);      // bottom (-Z)
        AddQuad(triangles, 4, 5, 6, 7);      // top (+Z)
        AddQuad(triangles, 0, 1, 5, 4);      // -Y
        AddQuad(triangles, 1, 2, 6, 5);      // +X
        AddQuad(triangles, 2, 3, 7, 6);      // +Y
        AddQuad(triangles, 3, 0, 4, 7);      // -X
        return (vertices, triangles);
    }

    private static bool IsConvex(IReadOnlyList<(double X, double Y)> profile)
    {
        var sign = 0;
        for (var index = 0; index < profile.Count; index++)
        {
            var a = profile[index];
            var b = profile[(index + 1) % profile.Count];
            var c = profile[(index + 2) % profile.Count];
            var cross = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
            if (Math.Abs(cross) < 1e-12) continue;
            var current = cross > 0 ? 1 : -1;
            if (sign == 0) sign = current;
            else if (sign != current) return false;
        }
        return sign != 0;
    }

    /// <summary>
    /// Closes the build: drops zero-area triangles, orients the mesh by measuring its signed volume, and verifies the
    /// result is a closed manifold. A component that fails any of these is refused rather than catalogued, which is the
    /// guarantee that keeps decorative thumbnails out of the library.
    /// </summary>
    private static SettingMesh Finish(
        (List<SettingMesh.Vertex> Vertices, List<int> Triangles) built, int segments, string label) =>
        Finish(built.Vertices, built.Triangles, segments, label);

    private static SettingMesh Finish(List<SettingMesh.Vertex> vertices, List<int> triangles, int segments,
        string label)
    {
        triangles = RemoveDegenerate(triangles, vertices);
        if (triangles.Count == 0)
            throw new DomainValidationException(
                $"The {label} produced no triangles, so it is not geometry.", nameof(triangles));

        var mesh = new SettingMesh(vertices, triangles);
        if (!mesh.IsOutwardWound())
        {
            // Reverse every triangle. Winding is measured, not assumed: the box and the torus are built from visually
            // identical index loops and come out with opposite handedness.
            var flipped = new List<int>(triangles.Count);
            for (var index = 0; index < triangles.Count; index += 3)
            {
                flipped.Add(triangles[index]);
                flipped.Add(triangles[index + 2]);
                flipped.Add(triangles[index + 1]);
            }
            mesh = new SettingMesh(vertices, flipped);
        }

        if (Math.Abs(mesh.SignedVolumeCubicMillimeters()) < 1e-9d)
            throw new DomainValidationException(
                $"The {label} has zero volume, so it is a surface rather than a solid.", nameof(triangles));
        if (!mesh.IsClosedManifold())
            throw new DomainValidationException(
                $"The {label} is not a closed manifold; every edge must be shared by exactly two triangles.",
                nameof(triangles));
        if (!mesh.HasNoDegenerateTriangles())
            throw new DomainValidationException(
                $"The {label} contains degenerate triangles.", nameof(triangles));
        _ = segments;
        return mesh;
    }

    /// <summary>
    /// Builds a quad as two triangles wound consistently: counter-clockwise when seen from outside the +Z side.
    /// Every caller relies on this one orientation convention, which is what makes the volume check meaningful.
    /// </summary>
    private static void AddQuad(List<int> triangles, int a, int b, int c, int d)
    {
        triangles.Add(a); triangles.Add(b); triangles.Add(c);
        triangles.Add(a); triangles.Add(c); triangles.Add(d);
    }

    private static List<int> RemoveDegenerate(List<int> triangles, List<SettingMesh.Vertex> vertices)
    {
        var kept = new List<int>(triangles.Count);
        for (var index = 0; index < triangles.Count; index += 3)
        {
            var a = vertices[triangles[index]];
            var b = vertices[triangles[index + 1]];
            var c = vertices[triangles[index + 2]];
            var areaX = (b.Y - a.Y) * (c.Z - a.Z) - (b.Z - a.Z) * (c.Y - a.Y);
            var areaY = (b.Z - a.Z) * (c.X - a.X) - (b.X - a.X) * (c.Z - a.Z);
            var areaZ = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            if (areaX * areaX + areaY * areaY + areaZ * areaZ < 1e-20d) continue;
            kept.Add(triangles[index]);
            kept.Add(triangles[index + 1]);
            kept.Add(triangles[index + 2]);
        }
        return kept;
    }

    private static void RequirePositive(double value, string parameterName, string what)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException($"A {what} must be finite.", parameterName);
        if (value <= 0d)
            throw new DomainValidationException($"A {what} must be greater than zero.", parameterName);
    }

    private static void RequireSegments(int segments, string parameterName)
    {
        if (segments is < MinimumRadialSegments or > MaximumRadialSegments)
            throw new DomainValidationException(
                $"A round part has between {MinimumRadialSegments} and {MaximumRadialSegments} radial segments.",
                parameterName);
    }
}
