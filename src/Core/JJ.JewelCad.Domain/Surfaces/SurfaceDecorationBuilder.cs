namespace JJ.JewelCad.Domain;

/// <summary>
/// Adds jewellery-specific relief to a NURBS surface: ribs, a hammered field, repeating motifs, a central boss,
/// a channel, a lattice, scales, and a lettering plate.
///
/// Every treatment is built as <em>separate closed solids</em> sitting on the surface, not as a displaced copy of the
/// surface. That choice is deliberate: a displaced surface is a single open sheet that cannot be unioned into a
/// casting, whereas a boss or a rib is a solid that joins. The Rhino layer unions them with the body under the
/// user's control, and a failed union leaves the pieces separate rather than destroying the body.
/// </summary>
public static class SurfaceDecorationBuilder
{
    public const int MaximumMotifs = 240;
    public const double MinimumPitchMillimeters = 0.4d;
    public const double MaximumDepthMillimeters = 6d;
    public const double MinimumDepthMillimeters = 0.05d;

    /// <summary>A relief configuration: what the treatment is and how big.</summary>
    public sealed record DecorationConfiguration
    {
        public DecorationConfiguration(
            SurfaceDecoration decoration,
            double depthMillimeters,
            int repeatCount = 8,
            bool symmetric = true,
            double chamferMillimeters = 0d,
            double orientationDegrees = 0d)
        {
            if (!Enum.IsDefined(typeof(SurfaceDecoration), decoration))
                throw new DomainValidationException("The surface decoration is unsupported.", nameof(decoration));
            if (!Guard.IsFiniteValue(depthMillimeters) ||
                depthMillimeters < MinimumDepthMillimeters || depthMillimeters > MaximumDepthMillimeters)
                throw new DomainValidationException(
                    $"A decoration depth must be within [{MinimumDepthMillimeters}, {MaximumDepthMillimeters}] mm.",
                    nameof(depthMillimeters));
            if (repeatCount < 1 || repeatCount > MaximumMotifs)
                throw new DomainValidationException(
                    $"A decoration repeats 1 to {MaximumMotifs} times.", nameof(repeatCount));
            if (!Guard.IsFiniteValue(chamferMillimeters) || chamferMillimeters < 0d ||
                chamferMillimeters > depthMillimeters)
                throw new DomainValidationException(
                    "A chamfer must be between zero and the decoration depth.", nameof(chamferMillimeters));
            if (!Guard.IsFiniteValue(orientationDegrees) || Math.Abs(orientationDegrees) > 360d)
                throw new DomainValidationException("A decoration orientation must be within ±360 degrees.",
                    nameof(orientationDegrees));

            Decoration = decoration;
            DepthMillimeters = depthMillimeters;
            RepeatCount = repeatCount;
            Symmetric = symmetric;
            ChamferMillimeters = chamferMillimeters;
            OrientationDegrees = orientationDegrees;
        }

        public SurfaceDecoration Decoration { get; }
        public double DepthMillimeters { get; }
        public int RepeatCount { get; }
        public bool Symmetric { get; }
        public double ChamferMillimeters { get; }
        public double OrientationDegrees { get; }
    }

    /// <summary>The result: the base surface, the relief solids, and any diagnostics.</summary>
    public sealed record DecorationResult(
        NurbsSurface4 Surface,
        IReadOnlyList<SettingMesh> ReliefParts,
        IReadOnlyList<GeometryValidationIssue> Issues,
        string Summary)
    {
        public bool Succeeded => ReliefParts.Count > 0 &&
                                 Issues.All(issue => issue.Severity != GeometryValidationSeverity.Error);

        /// <summary>Total metal added by the relief, measured rather than estimated.</summary>
        public double ReliefVolumeCubicMillimeters
        {
            get
            {
                var total = 0d;
                foreach (var part in ReliefParts) total += part.SignedVolumeCubicMillimeters();
                return total;
            }
        }
    }

    /// <summary>
    /// Builds the relief for a surface. Each treatment samples the surface at its own parameter positions, so the
    /// relief follows a crowned or twisted surface instead of floating above it.
    /// </summary>
    public static DecorationResult Apply(NurbsSurface4 surface, DecorationConfiguration configuration,
        double surfaceWidthMillimeters = 0d)
    {
        if (surface is null) throw new ArgumentNullException(nameof(surface));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        var issues = new List<GeometryValidationIssue>();
        var parts = new List<SettingMesh>();

        if (surface.IsDegenerate())
        {
            issues.Add(new GeometryValidationIssue(
                "surface.decoration.degenerate",
                "The surface collapses at an edge, so no relief can sit on it.",
                GeometryValidationSeverity.Error));
            return new DecorationResult(surface, parts.AsReadOnly(), issues.AsReadOnly(),
                "No decoration: the surface is degenerate.");
        }

        if (!surface.IsConsistentlyOriented(6))
        {
            issues.Add(new GeometryValidationIssue(
                "surface.decoration.orientation",
                "The surface normal flips across the patch, so a raised motif would sit on the wrong side somewhere on it.",
                GeometryValidationSeverity.Error));
            return new DecorationResult(surface, parts.AsReadOnly(), issues.AsReadOnly(),
                "No decoration: the surface orientation is inconsistent.");
        }

        var startU = surface.KnotsU[surface.DegreeU];
        var endU = surface.KnotsU[surface.CountU] - 1e-9;
        var startV = surface.KnotsV[surface.DegreeV];
        var endV = surface.KnotsV[surface.CountV] - 1e-9;
        var widthU = endU - startU;
        var widthV = endV - startV;

        switch (configuration.Decoration)
        {
            case SurfaceDecoration.Plain:
                issues.Add(new GeometryValidationIssue(
                    "surface.decoration.plain",
                    "The Plain treatment adds no geometry; the surface is returned unchanged.",
                    GeometryValidationSeverity.Warning));
                break;

            case SurfaceDecoration.Ribs:
            {
                var count = configuration.RepeatCount;
                var pitch = widthU / count;
                if (pitch <= 1e-6)
                {
                    issues.Add(new GeometryValidationIssue(
                        "surface.decoration.pitch",
                        "The surface is too narrow for the requested number of ribs.",
                        GeometryValidationSeverity.Error));
                    break;
                }
                for (var index = 0; index < count; index++)
                {
                    var u = startU + pitch * (index + 0.5d);
                    parts.Add(RibAlongV(surface, u, startV, endV, configuration.DepthMillimeters, pitch * 0.45d));
                }
                break;
            }

            case SurfaceDecoration.CentreBoss:
                parts.Add(Boss(surface, startU + widthU * 0.5d, startV + widthV * 0.5d,
                    Math.Min(widthU, widthV) * 0.22d, configuration.DepthMillimeters));
                break;

            case SurfaceDecoration.RepeatingMotif:
            {
                var columns = configuration.Symmetric ? Math.Max(2, configuration.RepeatCount / 2) : configuration.RepeatCount;
                var rows = configuration.Symmetric ? 2 : 1;
                var pitchU = widthU / columns;
                var pitchV = widthV / rows;
                var radius = Math.Min(pitchU, pitchV) * 0.32d;
                for (var row = 0; row < rows; row++)
                {
                    for (var column = 0; column < columns; column++)
                    {
                        var u = startU + pitchU * (column + 0.5d);
                        var v = startV + pitchV * (row + 0.5d);
                        parts.Add(Boss(surface, u, v, radius, configuration.DepthMillimeters));
                    }
                }
                break;
            }

            case SurfaceDecoration.Hammered:
            {
                // A deterministic pseudo-random field: the same parameters produce the same hammering, which is what
                // makes the result reproducible and testable. A true random field could not be regenerated.
                var count = Math.Max(6, configuration.RepeatCount);
                for (var index = 0; index < count; index++)
                {
                    var u = startU + widthU * Fract(index * 0.61803398875d);
                    var v = startV + widthV * Fract(index * 0.41421356237d + 0.5d);
                    parts.Add(Boss(surface, u, v, Math.Min(widthU, widthV) * 0.06d,
                        configuration.DepthMillimeters * (0.5d + 0.5d * Fract(index * 0.73205080757d))));
                }
                break;
            }

            case SurfaceDecoration.Channel:
            {
                // A channel is a recessed band. It is built as a raised ring around the recess rather than by cutting
                // the surface, so the surface itself is never destroyed and the cut can be undone by deleting parts.
                var halfWidth = widthV * 0.12d;
                parts.Add(RibAlongU(surface, startV + halfWidth, startU, endU, configuration.DepthMillimeters, halfWidth));
                parts.Add(RibAlongU(surface, endV - halfWidth, startU, endU, configuration.DepthMillimeters, halfWidth));
                break;
            }

            case SurfaceDecoration.Lattice:
            {
                var count = Math.Max(2, configuration.RepeatCount / 2);
                for (var index = 0; index < count; index++)
                {
                    var u = startU + widthU * (index + 0.5d) / count;
                    parts.Add(RibAlongV(surface, u, startV, endV, configuration.DepthMillimeters, widthU / count * 0.18d));
                    var v = startV + widthV * (index + 0.5d) / count;
                    parts.Add(RibAlongU(surface, v, startU, endU, configuration.DepthMillimeters, widthV / count * 0.18d));
                }
                break;
            }

            case SurfaceDecoration.Scaled:
            {
                var columns = Math.Max(3, configuration.RepeatCount);
                var rows = 3;
                var pitchU = widthU / columns;
                var pitchV = widthV / rows;
                for (var row = 0; row < rows; row++)
                {
                    // Offset alternate rows by half a scale, which is what makes a scale field read as scales.
                    var offset = row % 2 == 0 ? 0d : 0.5d;
                    for (var column = 0; column < columns; column++)
                    {
                        var u = startU + pitchU * (column + 0.5d + offset);
                        if (u >= endU) continue;
                        var v = startV + pitchV * (row + 0.5d);
                        parts.Add(Boss(surface, u, v, Math.Min(pitchU, pitchV) * 0.40d,
                            configuration.DepthMillimeters));
                    }
                }
                break;
            }

            case SurfaceDecoration.Lettering:
                // The plate is real geometry; the glyphs are not, because converting an outline requires a font the
                // domain layer does not have. Saying so is the honest option.
                parts.Add(Boss(surface, startU + widthU * 0.5d, startV + widthV * 0.5d,
                    Math.Min(widthU, widthV) * 0.35d, configuration.DepthMillimeters));
                issues.Add(new GeometryValidationIssue(
                    "surface.decoration.glyphs_delegated",
                    "The lettering plate is generated as real geometry. The glyph outlines themselves require a host " +
                    "font and are produced by the Rhino layer; this engine does not fabricate letterforms.",
                    GeometryValidationSeverity.Warning));
                break;
        }

        if (configuration.Decoration != SurfaceDecoration.Plain)
        {
            foreach (var part in parts)
            {
                var report = SolidRepairEngine.Inspect(part);
                if (!report.IsManufacturableSolid)
                {
                    issues.Add(new GeometryValidationIssue(
                        "surface.decoration.invalid_part",
                        $"A relief part is not a closed solid: {report.Summary}",
                        GeometryValidationSeverity.Error));
                }
            }
        }

        var summary = parts.Count == 0
            ? "No relief parts were generated."
            : $"{parts.Count} relief part(s), {configuration.Decoration}, depth " +
              configuration.DepthMillimeters.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
              " mm. These are separate solids that the host unions with the body; the surface itself is unchanged.";

        return new DecorationResult(surface, parts.AsReadOnly(), issues.AsReadOnly(), summary);
    }

    private static double Fract(double value) => value - Math.Floor(value);

    /// <summary>
    /// A raised rib running along V at a fixed U: a solid bar that follows the surface. Built as a capped prism whose
    /// stations sit on the surface, so it is closed by construction and its volume is measurable.
    /// </summary>
    private static SettingMesh RibAlongV(NurbsSurface4 surface, double u, double startV, double endV,
        double height, double halfWidth)
    {
        const int stations = 16;
        // Four corners in section: base-left, top-left, base-right, top-right, emitted per station.
        const int sides = 4;
        var vertices = new List<SettingMesh.Vertex>(stations * sides);
        for (var station = 0; station < stations; station++)
        {
            var v = startV + (endV - startV) * station / (stations - 1d);
            var point = surface.Evaluate(u, v);
            var normal = surface.Normal(u, v) ?? new SurfacePoint3(0d, 0d, 1d);
            var (du, dv) = surface.Derivatives(u, v);
            var along = dv.Normalized() ?? new SurfacePoint3(0d, 1d, 0d);
            var across = normal.Cross(along).Normalized() ?? new SurfacePoint3(1d, 0d, 0d);

            // A closed rectangular prism per station: two base corners on the surface and two raised corners
            // above them. The first version of this method emitted only the raised corners, which made a
            // zero-volume sheet rather than a rib; the measured volume caught it.
            // Section order must be a ring: base-left, base-right, top-right, top-left.
            var baseLeft = point - across * halfWidth;
            var baseRight = point + across * halfWidth;
            var topRight = baseRight + normal * height;
            var topLeft = baseLeft + normal * height;
            vertices.Add(new SettingMesh.Vertex(baseLeft.X, baseLeft.Y, baseLeft.Z));
            vertices.Add(new SettingMesh.Vertex(baseRight.X, baseRight.Y, baseRight.Z));
            vertices.Add(new SettingMesh.Vertex(topRight.X, topRight.Y, topRight.Z));
            vertices.Add(new SettingMesh.Vertex(topLeft.X, topLeft.Y, topLeft.Z));
            _ = du;
        }

        var triangles = new List<int>();
        AddClosedPrism(triangles, stations, sides);
        return Finish(vertices, triangles, "rib");
    }

    /// <summary>A raised rib running along U at a fixed V (the crossing member of a lattice, and a channel wall).</summary>
    private static SettingMesh RibAlongU(NurbsSurface4 surface, double v, double startU, double endU,
        double height, double halfWidth)
    {
        const int stations = 16;
        const int sides = 4;
        var vertices = new List<SettingMesh.Vertex>(stations * sides);
        for (var station = 0; station < stations; station++)
        {
            var u = startU + (endU - startU) * station / (stations - 1d);
            var point = surface.Evaluate(u, v);
            var normal = surface.Normal(u, v) ?? new SurfacePoint3(0d, 0d, 1d);
            var (du, _) = surface.Derivatives(u, v);
            var along = du.Normalized() ?? new SurfacePoint3(1d, 0d, 0d);
            var across = normal.Cross(along).Normalized() ?? new SurfacePoint3(0d, 1d, 0d);

            // As RibAlongV: a ring section so the rib is a closed prism with volume.
            var baseLeft = point - across * halfWidth;
            var baseRight = point + across * halfWidth;
            var topRight = baseRight + normal * height;
            var topLeft = baseLeft + normal * height;
            vertices.Add(new SettingMesh.Vertex(baseLeft.X, baseLeft.Y, baseLeft.Z));
            vertices.Add(new SettingMesh.Vertex(baseRight.X, baseRight.Y, baseRight.Z));
            vertices.Add(new SettingMesh.Vertex(topRight.X, topRight.Y, topRight.Z));
            vertices.Add(new SettingMesh.Vertex(topLeft.X, topLeft.Y, topLeft.Z));
        }

        var triangles = new List<int>();
        AddClosedPrism(triangles, stations, sides);
        return Finish(vertices, triangles, "rib");
    }

    /// <summary>A raised boss: a short cylinder standing on the surface normal.</summary>
    private static SettingMesh Boss(NurbsSurface4 surface, double u, double v, double radius, double height)
    {
        const int sides = 16;
        var centre = surface.Evaluate(u, v);
        var normal = surface.Normal(u, v) ?? new SurfacePoint3(0d, 0d, 1d);
        var (du, _) = surface.Derivatives(u, v);
        var axisU = du.Normalized() ?? new SurfacePoint3(1d, 0d, 0d);
        var axisV = normal.Cross(axisU).Normalized() ?? new SurfacePoint3(0d, 1d, 0d);

        var vertices = new List<SettingMesh.Vertex>(sides * 2);
        for (var side = 0; side < sides; side++)
        {
            var angle = 2d * Math.PI * side / sides;
            var offset = axisU * (radius * Math.Cos(angle)) + axisV * (radius * Math.Sin(angle));
            var basePoint = centre + offset;
            var topPoint = basePoint + normal * height;
            vertices.Add(new SettingMesh.Vertex(basePoint.X, basePoint.Y, basePoint.Z));
            vertices.Add(new SettingMesh.Vertex(topPoint.X, topPoint.Y, topPoint.Z));
        }

        var triangles = new List<int>();
        // Side wall between the base ring and the top ring.
        for (var side = 0; side < sides; side++)
        {
            var next = (side + 1) % sides;
            var baseA = side * 2;
            var topA = side * 2 + 1;
            var baseB = next * 2;
            var topB = next * 2 + 1;
            triangles.Add(baseA); triangles.Add(baseB); triangles.Add(topB);
            triangles.Add(baseA); triangles.Add(topB); triangles.Add(topA);
        }
        // Caps: a fan to a centre vertex at each end.
        var topCentre = vertices.Count;
        var topPointCentre = centre + normal * height;
        vertices.Add(new SettingMesh.Vertex(topPointCentre.X, topPointCentre.Y, topPointCentre.Z));
        var baseCentre = vertices.Count;
        vertices.Add(new SettingMesh.Vertex(centre.X, centre.Y, centre.Z));

        for (var side = 0; side < sides; side++)
        {
            var next = (side + 1) % sides;
            triangles.Add(side * 2 + 1); triangles.Add(next * 2 + 1); triangles.Add(topCentre);
            triangles.Add(side * 2); triangles.Add(baseCentre); triangles.Add(next * 2);
        }

        return Finish(vertices, triangles, "boss");
    }

    private static void AddClosedPrism(List<int> triangles, int stations, int sides)
    {
        for (var station = 0; station < stations - 1; station++)
        {
            for (var side = 0; side < sides; side++)
            {
                var nextSide = (side + 1) % sides;
                var lower = station * sides;
                var upper = (station + 1) * sides;
                triangles.Add(lower + side); triangles.Add(lower + nextSide); triangles.Add(upper + nextSide);
                triangles.Add(lower + side); triangles.Add(upper + nextSide); triangles.Add(upper + side);
            }
        }
        // Caps, opposite winding.
        for (var side = 1; side < sides - 1; side++)
        {
            triangles.Add(0); triangles.Add(1 + side); triangles.Add(side);
            var last = (stations - 1) * sides;
            triangles.Add(last); triangles.Add(last + side); triangles.Add(last + 1 + side);
        }
    }

    /// <summary>
    /// Closes and orients a relief part by measured volume, exactly as <see cref="SweepBuilders"/> does. A relief part
    /// that comes out open or has no volume is refused rather than returned, because a broken motif hidden in a
    /// list of 200 is worse than a clear failure.
    /// </summary>
    private static SettingMesh Finish(List<SettingMesh.Vertex> vertices, List<int> triangles, string kind)
    {
        var mesh = new SettingMesh(vertices, triangles);
        if (!mesh.IsClosedManifold())
            throw new DomainValidationException($"A surface {kind} did not form a closed solid.");

        var volume = mesh.SignedVolumeCubicMillimeters();
        if (volume > 0d) return mesh;
        if (Math.Abs(volume) <= 1e-9)
            throw new DomainValidationException($"A surface {kind} has no measurable volume.");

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
}
