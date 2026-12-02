namespace JJ.JewelCad.Domain;

/// <summary>
/// Bezel generator. The wall is traced around the stone's own outline (so ovals, cushions, pears and marquises get a
/// true bezel rather than a circle), swept from below the girdle up past the crown, with an optional inward rim lip,
/// a real bearing shelf, and a validated non-penetration check against the stone.
/// </summary>
public sealed class BezelSettingGenerator : ISettingGenerator
{
    public const string Version = "1.0.0";
    public const int OutlineSamples = 48;

    public SettingCategory Category => SettingCategory.Bezel;
    public string EngineVersion => Version;

    public SettingGenerationResult Generate(SettingDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (definition.Configuration is not BezelSettingConfiguration configuration)
            return SettingResultFactory.Error(definition, "setting.bezel.configuration", "The bezel generator received a non-bezel configuration.", Version);

        var issues = new List<GeometryValidationIssue>(configuration.Validate());
        foreach (var issue in definition.Seat.ValidatedSafe()) issues.Add(issue);
        if (SettingResultFactory.HasErrors(issues))
            return SettingResultFactory.Error(definition, issues, Version);

        var diagnostics = new List<GeometryValidationIssue>();
        var envelope = new StoneEnvelope(definition.Stone);
        var (centreX, centreY) = envelope.Centre;
        var parts = new List<SettingPart>();

        // Resample the stone outline so walls on every shape use the same vertex count.
        var stoneRing = SettingOutlineSampler.Resample(definition.Stone.Outline, OutlineSamples);
        var isPartial = configuration.IsPartial;
        var sweepRadians = isPartial ? configuration.ArcDegrees * Math.PI / 180d : Math.PI * 2d;
        var startAngle = isPartial ? Math.PI / 2d - sweepRadians / 2d : 0d;

        if (isPartial)
        {
            diagnostics.Add(new GeometryValidationIssue("setting.bezel.partial",
                $"A {configuration.Style} bezel wraps {configuration.ArcDegrees:0}° of the girdle; the remaining arc is left open "
                + "so the stone can be drawn and set.", GeometryValidationSeverity.Information));
        }

        var bottomZ = -definition.Seat.SeatDepthMillimeters;
        var topZ = Math.Max(configuration.HeightMillimeters - configuration.SeatDepthMillimeters, configuration.RimThicknessMillimeters + 0.2d);
        var gap = Math.Max(configuration.ClearanceMillimeters, SettingPlacement.DefaultMetalClearance);

        // Outer wall: the stone outline pushed out by (gap + wall thickness), with a pavilion-aware floor.
        var outerRing = new OutlinePoint[OutlineSamples];
        var innerRing = new OutlinePoint[OutlineSamples];
        for (var index = 0; index < OutlineSamples; index++)
        {
            var angle = sweepRadians >= Math.PI * 2d
                ? Math.PI * 2d * index / OutlineSamples
                : startAngle + sweepRadians * index / (OutlineSamples - 1);
            var girdle = envelope.RadiusAt(angle);
            var pavilionWidth = envelope.RadiusAtHeight(bottomZ, angle);
            var widest = Math.Max(girdle, pavilionWidth);
            var outerRadius = widest + gap + configuration.WallThicknessMillimeters;
            var innerRadius = widest + gap;
            outerRing[index] = new OutlinePoint(centreX + Math.Cos(angle) * outerRadius, centreY + Math.Sin(angle) * outerRadius);
            innerRing[index] = new OutlinePoint(centreX + Math.Cos(angle) * innerRadius, centreY + Math.Sin(angle) * innerRadius);
        }

        if (isPartial)
        {
            AddOpenWall(parts, outerRing, innerRing, bottomZ, topZ, sweepRadians, diagnostics);
        }
        else
        {
            var wallMesh = SettingMeshPrimitives.AnnulusPrism(outerRing, innerRing, bottomZ, topZ);
            parts.Add(new SettingPart(SettingPartKind.BezelWall, "Bezel wall", wallMesh));

            if (configuration.Style == BezelStyle.Open)
            {
                diagnostics.Add(new GeometryValidationIssue("setting.bezel.open",
                    "The open bezel leaves a full-width aperture above the bearing shelf.", GeometryValidationSeverity.Information));
            }
        }

        // Rim: a ring that rolls inward over the girdle to retain the stone.
        if (configuration.RolledRim || configuration.Style == BezelStyle.Raised || configuration.Style == BezelStyle.Decorative)
        {
            var rimInnerRadius = new List<OutlinePoint>();
            var rimOuterRadius = new List<OutlinePoint>();
            for (var index = 0; index < OutlineSamples; index++)
            {
                var angle = sweepRadians >= Math.PI * 2d ? Math.PI * 2d * index / OutlineSamples
                    : startAngle + sweepRadians * index / (OutlineSamples - 1);
                var girdle = envelope.RadiusAt(angle);
                var lip = Math.Max(configuration.RimThicknessMillimeters * 0.35d, 0.08d);
                rimInnerRadius.Add(new OutlinePoint(centreX + Math.Cos(angle) * (girdle + gap), centreY + Math.Sin(angle) * (girdle + gap)));
                rimOuterRadius.Add(new OutlinePoint(centreX + Math.Cos(angle) * (girdle + lip + gap), centreY + Math.Sin(angle) * (girdle + lip + gap)));
            }

            var rimBottom = topZ - configuration.RimThicknessMillimeters;
            var rimTop = topZ;
            SettingMesh rimMesh;
            if (isPartial)
            {
                // A partial rim is a swept ribbon: its two radial end faces are closed (capable), not left open.
                var rimOutline = new List<OutlinePoint>(rimOuterRadius.Count * 2);
                for (var index = 0; index < rimOuterRadius.Count; index++) rimOutline.Add(rimOuterRadius[index]);
                for (var index = rimInnerRadius.Count - 1; index >= 0; index--) rimOutline.Add(rimInnerRadius[index]);
                rimMesh = SettingMeshPrimitives.Extrude(rimOutline, rimBottom, rimTop);
            }
            else
            {
                rimMesh = SettingMeshPrimitives.AnnulusPrism(rimOuterRadius, rimInnerRadius, rimBottom, rimTop);
            }
            parts.Add(new SettingPart(SettingPartKind.BezelRim, "Bezel rim", rimMesh));
        }

        // Bearing shelf: real metal under the girdle edge, validated against the pavilion.
        var seatOffset = Math.Max(configuration.SeatDepthMillimeters, definition.Seat.SeatDepthMillimeters);
        var analysis = StoneSeatEngine.Analyse(definition.Stone, definition.Seat, null, isPartial ? (int)Math.Max(2, Math.Round(4d * sweepRadians / (Math.PI * 2d))) : 4,
            definition.Seat.BearingWidthMillimeters);
        issues.AddRange(analysis.Issues);
        var bearingParts = StoneSeatEngine.BuildSeatGeometry(definition.Stone, definition.Seat, analysis,
            configuration.SeatDepthMillimeters * 0.6d);
        parts.AddRange(bearingParts);
        _ = seatOffset;

        // Milgrain: a beaded decorative rim, modelled as real beads (never a decorative texture).
        if (configuration.DecorativeMilgrain || configuration.Style == BezelStyle.Decorative)
        {
            var beadCount = Math.Max(12, OutlineSamples);
            var beadRadius = Math.Min(0.18d, configuration.RimThicknessMillimeters * 0.22d);
            for (var index = 0; index < beadCount; index++)
            {
                var angle = Math.PI * 2d * index / beadCount;
                var girdle = envelope.RadiusAt(angle);
                var x = centreX + Math.Cos(angle) * (girdle + gap + configuration.WallThicknessMillimeters * 0.5d);
                var y = centreY + Math.Sin(angle) * (girdle + gap + configuration.WallThicknessMillimeters * 0.5d);
                var mesh = SettingMeshPrimitives.Bead(beadRadius, x, y, topZ - beadRadius * 0.4d, 10);
                parts.Add(new SettingPart(SettingPartKind.Decorative, $"Milgrain bead {index + 1}", mesh));
            }
            diagnostics.Add(new GeometryValidationIssue("setting.bezel.milgrain",
                $"{Math.Max(12, OutlineSamples)} milgrain beads were generated as solids around the rim.",
                GeometryValidationSeverity.Information));
        }

        if (!configuration.IsPartial && configuration.Style == BezelStyle.LowProfile)
        {
            diagnostics.Add(new GeometryValidationIssue("setting.bezel.lowprofile",
                "The low-profile bezel sits close to the girdle; verify that the crown is not obscured in the Rhino viewport.",
                GeometryValidationSeverity.Warning));
        }

        var metalVolume = 0d;
        foreach (var part in parts) metalVolume += part.VolumeCubicMillimeters;
        var minimum = MeasureClearance(envelope, parts, issues);
        if (SettingResultFactory.HasErrors(issues))
            return new SettingGenerationResult(definition.Id, definition.Revision, Array.Empty<SettingPart>(), issues.AsReadOnly(),
                diagnostics.AsReadOnly(), minimum, 0d, false, Version);

        return new SettingGenerationResult(definition.Id, definition.Revision, parts.AsReadOnly(), issues.AsReadOnly(),
            diagnostics.AsReadOnly(), minimum, metalVolume, false, Version);
    }

    /// <summary>True for the half and partial bezel families, which wrap only part of the girdle.</summary>
    public static bool IsOpenStyle(BezelStyle style) => style is BezelStyle.Half or BezelStyle.Partial;

    /// <summary>The default arc for a style when the caller has not chosen one.</summary>
    public static double DefaultArcDegrees(BezelStyle style) => style switch
    {
        BezelStyle.Half => 180d,
        BezelStyle.Partial => 240d,
        _ => 360d
    };

    private static void AddOpenWall(
        List<SettingPart> parts, IReadOnlyList<OutlinePoint> outer, IReadOnlyList<OutlinePoint> inner,
        double bottomZ, double topZ, double sweepRadians, List<GeometryValidationIssue> diagnostics)
    {
        // An open (half/partial) bezel is swept as a ring-sector ribbon: the full outer arc, then the inner arc
        // traversed backwards, extruded in Z. End faces are capped by the extrusion so the part stays a closed solid.
        var outline = new List<OutlinePoint>(outer.Count * 2);
        for (var index = 0; index < outer.Count; index++) outline.Add(outer[index]);
        for (var index = inner.Count - 1; index >= 0; index--) outline.Add(inner[index]);
        var mesh = SettingMeshPrimitives.Extrude(outline, bottomZ, topZ);
        parts.Add(new SettingPart(SettingPartKind.BezelWall, "Open bezel wall", mesh));
        diagnostics.Add(new GeometryValidationIssue("setting.bezel.open_wall",
            $"The open bezel spans {sweepRadians * 180d / Math.PI:0}°; its end faces are capped so the part stays a closed solid.",
            GeometryValidationSeverity.Information));
    }

    private static double MeasureClearance(StoneEnvelope envelope, IReadOnlyList<SettingPart> parts, List<GeometryValidationIssue> issues)
    {
        var minimum = double.MaxValue;
        foreach (var part in parts)
        {
            var report = SettingPlacement.MeasureBelowGirdleClearance(envelope, part.Mesh, 0d);
            if (report.MinimumMillimeters < minimum) minimum = report.MinimumMillimeters;
            if (!report.IsSatisfied)
            {
                issues.Add(new GeometryValidationIssue("setting.bezel.interference",
                    $"Part '{part.Label}' penetrates the stone by {Math.Abs(report.MinimumMillimeters):0.000} mm below the girdle.",
                    GeometryValidationSeverity.Error));
            }
            if (!part.Mesh.IsClosedManifold())
                issues.Add(new GeometryValidationIssue("setting.geometry.open", $"Part '{part.Label}' is not a closed manifold.", GeometryValidationSeverity.Error));
        }
        return minimum == double.MaxValue ? 0d : minimum;
    }
}

/// <summary>Resamples a closed outline to a fixed vertex count by arc-length, preserving shape.</summary>
public static class SettingOutlineSampler
{
    public static IReadOnlyList<OutlinePoint> Resample(IReadOnlyList<OutlinePoint> outline, int samples)
    {
        if (outline is null || outline.Count < 3) throw new DomainValidationException("An outline requires at least three points.", nameof(outline));
        if (samples < 8 || samples > 512) throw new DomainValidationException("Resampling requires 8 to 512 samples.", nameof(samples));
        if (outline.Count == samples) return outline;

        var cumulative = new double[outline.Count + 1];
        for (var index = 0; index < outline.Count; index++)
        {
            var next = outline[(index + 1) % outline.Count];
            cumulative[index + 1] = cumulative[index] + OutlineGeometry.Distance(outline[index].X, outline[index].Y, next.X, next.Y);
        }
        var perimeter = cumulative[outline.Count];
        if (perimeter <= 1e-9d) throw new DomainValidationException("The outline has zero perimeter.", nameof(outline));

        var result = new OutlinePoint[samples];
        var segment = 0;
        for (var sample = 0; sample < samples; sample++)
        {
            var target = perimeter * sample / samples;
            while (segment < outline.Count - 1 && cumulative[segment + 1] < target) segment++;
            var segmentLength = cumulative[segment + 1] - cumulative[segment];
            var t = segmentLength <= 1e-12d ? 0d : (target - cumulative[segment]) / segmentLength;
            if (t < 0d) t = 0d; else if (t > 1d) t = 1d;
            var start = outline[segment];
            var end = outline[(segment + 1) % outline.Count];
            result[sample] = new OutlinePoint(start.X + (end.X - start.X) * t, start.Y + (end.Y - start.Y) * t);
        }
        return Array.AsReadOnly(result);
    }
}

/// <summary>Small helpers so every generator reports failures identically.</summary>
internal static class SettingResultFactory
{
    public static bool HasErrors(IReadOnlyList<GeometryValidationIssue> issues)
    {
        foreach (var issue in issues) if (issue.Severity == GeometryValidationSeverity.Error) return true;
        return false;
    }

    public static SettingGenerationResult Error(SettingDefinition definition, string code, string message, string version) =>
        Error(definition, new[] { new GeometryValidationIssue(code, message, GeometryValidationSeverity.Error) }, version);

    public static SettingGenerationResult Error(SettingDefinition definition, IReadOnlyList<GeometryValidationIssue> issues, string version) =>
        new(definition.Id, definition.Revision, Array.Empty<SettingPart>(), issues, Array.Empty<GeometryValidationIssue>(),
            0d, 0d, false, version);
}
