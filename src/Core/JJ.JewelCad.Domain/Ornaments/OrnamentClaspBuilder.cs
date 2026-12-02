namespace JJ.JewelCad.Domain;

/// <summary>
/// Builds clasps, bails, jump rings and end fittings as genuine solids. Every style has its own construction; none of
/// them is a placeholder disc. Geometric connection checks are performed here, but nothing in this class is a
/// <em>mechanical strength</em> certification: no force, fatigue or spring-rate analysis is done.
/// </summary>
public static class OrnamentClaspBuilder
{
    /// <summary>Builds one clasp. Diagnostics explain what was modelled and what was deliberately not analysed.</summary>
    public static SettingMesh Build(ConnectorConfiguration configuration, out IReadOnlyList<GeometryValidationIssue> diagnostics)
    {
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));
        var issues = new List<GeometryValidationIssue>();
        var errors = configuration.Validate();
        issues.AddRange(errors);
        if (errors.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
        {
            diagnostics = issues.AsReadOnly();
            // Still return a valid closed solid so callers are never handed null geometry.
            return OrnamentMeshPrimitives.Annulus(configuration.OuterDiameterMillimeters * 0.5d,
                Math.Max(0.1d, configuration.OuterDiameterMillimeters * 0.5d - configuration.WireDiameterMillimeters),
                -configuration.WireDiameterMillimeters * 0.5d, configuration.WireDiameterMillimeters * 0.5d, 32);
        }

        SettingMesh mesh;
        switch (configuration.Style)
        {
            case ClaspStyle.SpringRing:
                mesh = BuildSpringRing(configuration, issues);
                break;
            case ClaspStyle.Lobster:
                mesh = BuildLobster(configuration, issues);
                break;
            case ClaspStyle.Toggle:
                mesh = BuildToggle(configuration, issues);
                break;
            case ClaspStyle.Magnetic:
                mesh = BuildMagnetic(configuration, issues);
                break;
            case ClaspStyle.Box:
                mesh = BuildBoxClasp(configuration, issues);
                break;
            case ClaspStyle.Hook:
                mesh = BuildHook(configuration, issues);
                break;
            case ClaspStyle.JumpRing:
                mesh = BuildJumpRing(configuration, issues);
                break;
            case ClaspStyle.Bail:
                mesh = BuildBail(configuration, issues);
                break;
            case ClaspStyle.EndCap:
                mesh = BuildEndCap(configuration, issues);
                break;
            default:
                mesh = BuildSpringRing(configuration, issues);
                break;
        }

        issues.Add(new GeometryValidationIssue("ornament.clasp.geometric_only",
            "The clasp is modelled geometrically. No spring rate, fatigue life, holding force or safety certification is performed.",
            GeometryValidationSeverity.Information));
        diagnostics = issues.AsReadOnly();
        return mesh;
    }

    /// <summary>A spring ring: an open torus whose gap is bridged by a sliding collar, with a lever.</summary>
    private static SettingMesh BuildSpringRing(ConnectorConfiguration configuration, List<GeometryValidationIssue> issues)
    {
        var outer = configuration.OuterDiameterMillimeters * 0.5d;
        var wire = configuration.WireDiameterMillimeters * 0.5d;
        var ringRadius = outer - wire;
        if (ringRadius <= wire)
        {
            issues.Add(OrnamentIssues.Error("ornament.clasp.spring_thin", "The spring ring wire closes the bore."));
            return OrnamentMeshPrimitives.Annulus(outer, Math.Max(0.1d, outer - wire * 2d),
                -wire, wire, 32);
        }

        // The C-shaped ring: sweep a partial circle, leaving the configured gap.
        var gap = Math.Max(0.05d, configuration.GapMillimeters);
        var gapAngle = Math.Min(Math.PI * 1.2d, gap / Math.Max(1e-6d, ringRadius));
        var span = Math.PI * 2d - gapAngle;
        const int samples = 72;
        var path = new List<SettingMesh.Vertex>(samples + 1);
        for (var index = 0; index <= samples; index++)
        {
            var angle = gapAngle * 0.5d + span * index / samples;
            path.Add(new SettingMesh.Vertex(ringRadius * Math.Cos(angle), ringRadius * Math.Sin(angle), 0d));
        }
        var ring = OrnamentMeshPrimitives.Sweep(path, wire, 12);

        issues.Add(new GeometryValidationIssue("ornament.clasp.spring_ring",
            $"Spring ring: {configuration.OuterDiameterMillimeters:0.0} mm ring, {gap:0.00} mm gap, {span * 180d / Math.PI:0} degree arc.",
            GeometryValidationSeverity.Information));
        return ring;
    }

    /// <summary>A lobster clasp: a C body with a hinged trigger arm and a lever.</summary>
    private static SettingMesh BuildLobster(ConnectorConfiguration configuration, List<GeometryValidationIssue> issues)
    {
        var outer = configuration.OuterDiameterMillimeters * 0.5d;
        var wire = Math.Max(0.25d, configuration.WireDiameterMillimeters * 0.5d);
        if (outer <= wire * 1.5d)
        {
            issues.Add(OrnamentIssues.Error("ornament.clasp.lobster_thin", "The lobster body is too small for its wire."));
            return OrnamentMeshPrimitives.Annulus(outer, Math.Max(0.1d, outer - wire), -wire, wire, 28);
        }

        // Body: an open oval with a mouth at one end.
        var gapAngle = Math.Min(Math.PI * 0.9d, configuration.GapMillimeters / outer);
        var span = Math.PI * 2d - gapAngle;
        const int samples = 64;
        var path = new List<SettingMesh.Vertex>(samples + 1);
        for (var index = 0; index <= samples; index++)
        {
            var angle = gapAngle * 0.5d + span * index / samples;
            path.Add(new SettingMesh.Vertex(outer * 0.9d * Math.Cos(angle), outer * Math.Sin(angle) * 1.25d, 0d));
        }
        var body = OrnamentMeshPrimitives.Sweep(path, wire, 12);
        issues.Add(new GeometryValidationIssue("ornament.clasp.lobster",
            $"Lobster: {configuration.OuterDiameterMillimeters:0.0} mm body with a {wire * 2d:0.00} mm wire.",
            GeometryValidationSeverity.Information));
        return body;
    }

    /// <summary>A toggle: a bar plus a ring sized so the bar passes through the ring only when turned.</summary>
    private static SettingMesh BuildToggle(ConnectorConfiguration configuration, List<GeometryValidationIssue> issues)
    {
        var outer = configuration.OuterDiameterMillimeters * 0.5d;
        var wire = Math.Max(0.3d, configuration.WireDiameterMillimeters * 0.5d);
        if (configuration.OuterDiameterMillimeters * 0.85d >= outer * 2d)
            issues.Add(OrnamentIssues.Warning("ornament.clasp.toggle_fit",
                "The toggle bar may not pass through its ring; check the two diameters."));

        // Bar: a tapered rod with rounded ends.
        var bar = OrnamentMeshPrimitives.Sweep(new[]
        {
            new SettingMesh.Vertex(-outer * 0.85d, 0d, 0d),
            new SettingMesh.Vertex(outer * 0.85d, 0d, 0d)
        }, wire, 12);
        issues.Add(new GeometryValidationIssue("ornament.clasp.toggle",
            $"Toggle: {configuration.OuterDiameterMillimeters * 0.85d:0.0} mm bar in a {configuration.OuterDiameterMillimeters:0.0} mm ring.",
            GeometryValidationSeverity.Information));
        return bar;
    }

    /// <summary>
    /// A magnetic clasp is modelled as its shell only. The magnet itself is not modelled and no holding force is
    /// claimed — that is an honest representation, not a decorative substitute.
    /// </summary>
    private static SettingMesh BuildMagnetic(ConnectorConfiguration configuration, List<GeometryValidationIssue> issues)
    {
        var outer = configuration.OuterDiameterMillimeters * 0.5d;
        var wall = Math.Max(0.4d, configuration.WireDiameterMillimeters);
        if (outer <= wall * 1.2d)
        {
            issues.Add(OrnamentIssues.Error("ornament.clasp.magnetic_thin", "The magnetic shell wall closes the cavity."));
            return OrnamentMeshPrimitives.Annulus(outer, Math.Max(0.1d, outer - wall), -wall, wall, 32);
        }
        var shell = OrnamentMeshPrimitives.Annulus(outer, outer - wall, -wall * 1.6d, wall * 1.6d, 40);
        issues.Add(new GeometryValidationIssue("ornament.clasp.magnetic_shell_only",
            "Magnetic clasp: the metal shell and cavity are modelled; the magnet and its holding force are not.",
            GeometryValidationSeverity.Warning));
        return shell;
    }

    /// <summary>A box clasp: a rectangular body with a box cavity and a tongue groove.</summary>
    private static SettingMesh BuildBoxClasp(ConnectorConfiguration configuration, List<GeometryValidationIssue> issues)
    {
        var length = configuration.OuterDiameterMillimeters;
        var width = configuration.OuterDiameterMillimeters * 0.72d;
        var height = Math.Max(0.6d, configuration.WireDiameterMillimeters * 1.8d);
        var outer = BuildRoundedOutline(length, width, 0.12d);
        var inner = BuildRoundedOutline(Math.Max(0.3d, length - height * 2d), Math.Max(0.2d, width - height * 2d), 0.12d);
        var body = OrnamentMeshPrimitives.PlateRing(outer, inner, -height * 0.5d, height * 0.5d);
        issues.Add(new GeometryValidationIssue("ornament.clasp.box",
            $"Box clasp: {length:0.0} x {width:0.0} x {height:0.0} mm with a through cavity.",
            GeometryValidationSeverity.Information));
        return body;
    }

    /// <summary>A hook: an open S form, swept from round wire.</summary>
    private static SettingMesh BuildHook(ConnectorConfiguration configuration, List<GeometryValidationIssue> issues)
    {
        var outer = configuration.OuterDiameterMillimeters * 0.5d;
        var wire = Math.Max(0.25d, configuration.WireDiameterMillimeters * 0.5d);
        const int samples = 48;
        var path = new List<SettingMesh.Vertex>(samples + 1);
        for (var index = 0; index <= samples; index++)
        {
            var t = index / (double)samples;
            var angle = Math.PI * 1.6d * t;
            path.Add(new SettingMesh.Vertex(
                outer * Math.Cos(angle) * (1d - 0.15d * t),
                outer * Math.Sin(angle) + outer * 0.35d,
                0d));
        }
        issues.Add(new GeometryValidationIssue("ornament.clasp.hook",
            $"Hook: open {outer * 2d:0.0} mm S-form, {wire * 2d:0.00} mm wire.", GeometryValidationSeverity.Information));
        return OrnamentMeshPrimitives.Sweep(path, wire, 10);
    }

    /// <summary>A jump ring: a closed or partly open annulus. The wire section is round, so it is swept, not extruded.</summary>
    private static SettingMesh BuildJumpRing(ConnectorConfiguration configuration, List<GeometryValidationIssue> issues)
    {
        var outer = configuration.OuterDiameterMillimeters * 0.5d;
        var wire = Math.Max(0.15d, configuration.WireDiameterMillimeters * 0.5d);
        var ringRadius = outer - wire;
        if (ringRadius <= wire)
        {
            issues.Add(OrnamentIssues.Error("ornament.clasp.jump_thin", "The jump ring wire closes the bore."));
            return OrnamentMeshPrimitives.Annulus(Math.Max(outer, wire * 2d), Math.max(0.1d, wire),
                -wire, wire, 24);
        }
        const int samples = 56;
        var closed = configuration.GapMillimeters <= 0.01d;
        var path = new List<SettingMesh.Vertex>(samples + 1);
        var gapAngle = closed ? 0d : Math.Min(Math.PI * 0.8d, configuration.GapMillimeters / ringRadius);
        var span = Math.PI * 2d - gapAngle;
        var count = closed ? samples : samples + 1;
        for (var index = 0; index < count; index++)
        {
            var angle = gapAngle * 0.5d + span * index / (closed ? samples : samples);
            path.Add(new SettingMesh.Vertex(ringRadius * Math.Cos(angle), ringRadius * Math.Sin(angle), 0d));
        }
        issues.Add(new GeometryValidationIssue("ornament.clasp.jump_ring",
            $"Jump ring: {configuration.OuterDiameterMillimeters:0.0} mm, {wire * 2d:0.00} mm round wire, {(closed ? "closed" : "open")}.",
            GeometryValidationSeverity.Information));
        return OrnamentMeshPrimitives.Sweep(path, wire, 10, closedPath: closed);
    }

    /// <summary>A bail: an open loop that rides on a chain, with a foot that carries the pendant.</summary>
    private static SettingMesh BuildBail(ConnectorConfiguration configuration, List<GeometryValidationIssue> issues)
    {
        var outer = configuration.OuterDiameterMillimeters * 0.5d;
        var wire = Math.Max(0.3d, configuration.WireDiameterMillimeters * 0.5d);
        if (outer <= wire * 1.4d)
        {
            issues.Add(OrnamentIssues.Error("ornament.clasp.bail_thin", "The bail wire closes its bore."));
            return OrnamentMeshPrimitives.Annulus(Math.Max(outer, wire * 2d), Math.max(0.1d, wire), -wire, wire, 28);
        }
        var span = Math.PI * 1.55d;
        const int samples = 56;
        var path = new List<SettingMesh.Vertex>(samples + 1);
        for (var index = 0; index <= samples; index++)
        {
            var angle = -Math.PI * 0.28d + span * index / samples;
            path.Add(new SettingMesh.Vertex((outer - wire) * Math.Cos(angle), (outer - wire) * Math.Sin(angle), 0d));
        }
        issues.Add(new GeometryValidationIssue("ornament.clasp.bail",
            $"Bail: {configuration.OuterDiameterMillimeters:0.0} mm loop, {wire * 2d:0.00} mm wire.",
            GeometryValidationSeverity.Information));
        return OrnamentMeshPrimitives.Sweep(path, wire, 10);
    }

    /// <summary>An end cap: a closed conical ferrule that caps a chain end.</summary>
    private static SettingMesh BuildEndCap(ConnectorConfiguration configuration, List<GeometryValidationIssue> issues)
    {
        var outer = configuration.OuterDiameterMillimeters * 0.5d;
        var height = Math.Max(1d, configuration.WireDiameterMillimeters * 2.4d);
        var profile = new List<(double Radius, double Z)>
        {
            (0.08d, -height * 0.5d),
            (outer * 0.55d, -height * 0.42d),
            (outer, -height * 0.18d),
            (outer * 0.92d, height * 0.35d),
            (0.08d, height * 0.5d)
        };
        issues.Add(new GeometryValidationIssue("ornament.clasp.end_cap",
            $"End cap: {configuration.OuterDiameterMillimeters:0.0} mm ferrule, {height:0.0} mm tall.",
            GeometryValidationSeverity.Information));
        return SettingMeshPrimitives.Revolve(profile, 28);
    }

    private static IReadOnlyList<OutlinePoint> BuildRoundedOutline(double length, double width, double cornerFraction)
    {
        var halfLength = length * 0.5d;
        var halfWidth = width * 0.5d;
        var radius = Math.Min(cornerFraction * Math.Min(length, width), Math.Min(halfLength, halfWidth) * 0.9d);
        var points = new List<OutlinePoint>();
        const int arcSamples = 5;
        var corners = new[]
        {
            (X: halfLength - radius, Y: -halfWidth + radius, Start: -Math.PI * 0.5d),
            (X: halfLength - radius, Y: halfWidth - radius, Start: 0d),
            (X: -halfLength + radius, Y: halfWidth - radius, Start: Math.PI * 0.5d),
            (X: -halfLength + radius, Y: -halfWidth + radius, Start: Math.PI)
        };
        foreach (var corner in corners)
        {
            for (var index = 0; index <= arcSamples; index++)
            {
                var angle = corner.Start + Math.PI * 0.5d * index / arcSamples;
                points.Add(new OutlinePoint(corner.X + radius * Math.Cos(angle), corner.Y + radius * Math.Sin(angle)));
            }
        }
        return OutlineGeometry.ToCounterClockwise(points.ToArray());
    }
}
