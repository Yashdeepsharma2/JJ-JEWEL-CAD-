namespace JJ.JewelCad.Domain;

/// <summary>
/// Generator for the remaining families: flush, gypsy, tension, bar, shared-prong, cluster, basket, gallery and
/// peg-head settings. Geometry is always real metal sized from the stone's own dimensions; the tension family
/// additionally emits an explicit structural/material limits report and makes no safety claim.
/// </summary>
public sealed class AdvancedSettingGenerator : ISettingGenerator
{
    public const string Version = "1.0.0";

    public SettingCategory Category => SettingCategory.Advanced;
    public string EngineVersion => Version;

    public SettingGenerationResult Generate(SettingDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (definition.Configuration is not AdvancedSettingConfiguration configuration)
            return SettingResultFactory.Error(definition, "setting.advanced.configuration", "The advanced generator received a non-advanced configuration.", Version);

        var issues = new List<GeometryValidationIssue>(configuration.Validate());
        foreach (var issue in definition.Seat.ValidatedSafe()) issues.Add(issue);
        if (SettingResultFactory.HasErrors(issues))
            return SettingResultFactory.Error(definition, issues, Version);

        var diagnostics = new List<GeometryValidationIssue>();
        var parts = new List<SettingPart>();
        var envelope = new StoneEnvelope(definition.Stone);
        var (centreX, centreY) = envelope.Centre;
        var stone = definition.Stone;

        switch (configuration.Style)
        {
            case AdvancedSettingStyle.Flush:
            case AdvancedSettingStyle.Gypsy:
                BuildFlushStyle(parts, definition, configuration, envelope);
                diagnostics.Add(new GeometryValidationIssue("setting.flush.geometry",
                    $"{configuration.Style} setting: the stone sits below the surface in a {configuration.WallThicknessMillimeters:0.00} mm "
                    + "bearing ring, with a seat cut generated from the real stone outline.",
                    GeometryValidationSeverity.Information));
                break;

            case AdvancedSettingStyle.Tension:
                BuildTensionStyle(parts, definition, configuration, envelope);
                diagnostics.AddRange(TensionLimits.Report(definition, configuration));
                break;

            case AdvancedSettingStyle.Bar:
                BuildBarStyle(parts, definition, configuration, envelope);
                break;

            case AdvancedSettingStyle.SharedProng:
                BuildSharedProngStyle(parts, definition, configuration, envelope);
                break;

            case AdvancedSettingStyle.Cluster:
                BuildClusterStyle(parts, definition, configuration, envelope, diagnostics);
                break;

            case AdvancedSettingStyle.Basket:
                BuildBasketStyle(parts, definition, configuration, envelope);
                break;

            case AdvancedSettingStyle.Gallery:
                BuildGalleryStyle(parts, definition, configuration, envelope);
                break;

            case AdvancedSettingStyle.PegHead:
                BuildPegHeadStyle(parts, definition, configuration, envelope);
                break;

            default:
                BuildFlushStyle(parts, definition, configuration, envelope);
                diagnostics.Add(new GeometryValidationIssue("setting.advanced.custom",
                    "Custom advanced settings reuse the validated parametric families with per-parameter overrides; "
                    + "no arbitrary geometry is accepted.", GeometryValidationSeverity.Information));
                break;
        }

        // Every advanced family except tension carries a bearing seat.
        if (configuration.Style != AdvancedSettingStyle.Tension)
        {
            var analysis = StoneSeatEngine.Analyse(stone, definition.Seat, null, 4, definition.Seat.BearingWidthMillimeters);
            issues.AddRange(analysis.Issues);
            parts.AddRange(StoneSeatEngine.BuildSeatGeometry(stone, definition.Seat, analysis, definition.Seat.SeatDepthMillimeters * 0.7d));
        }

        var metalVolume = 0d;
        foreach (var part in parts) metalVolume += part.VolumeCubicMillimeters;
        var minimum = double.MaxValue;
        foreach (var part in parts)
        {
            if (!part.Mesh.IsClosedManifold())
                issues.Add(new GeometryValidationIssue("setting.geometry.open", $"Part '{part.Label}' is not a closed manifold.", GeometryValidationSeverity.Error));
            if (!part.Mesh.HasNoDegenerateTriangles())
                issues.Add(new GeometryValidationIssue("setting.geometry.degenerate", $"Part '{part.Label}' contains degenerate triangles.", GeometryValidationSeverity.Error));
            var report = SettingPlacement.MeasureBelowGirdleClearance(envelope, part.Mesh, 0d);
            if (report.MinimumMillimeters < minimum) minimum = report.MinimumMillimeters;
            if (!report.IsSatisfied)
                issues.Add(new GeometryValidationIssue("setting.geometry.interference",
                    $"Part '{part.Label}' penetrates the pavilion by {Math.Abs(report.MinimumMillimeters):0.000} mm.",
                    GeometryValidationSeverity.Error));
        }
        if (minimum == double.MaxValue) minimum = 0d;

        if (parts.Count == 0)
            issues.Add(new GeometryValidationIssue("setting.geometry.empty", "The generator produced no geometry.", GeometryValidationSeverity.Error));

        if (SettingResultFactory.HasErrors(issues))
            return new SettingGenerationResult(definition.Id, definition.Revision, Array.Empty<SettingPart>(), issues.AsReadOnly(),
                diagnostics.AsReadOnly(), minimum, 0d, configuration.IsTension, Version);

        return new SettingGenerationResult(definition.Id, definition.Revision, parts.AsReadOnly(), issues.AsReadOnly(),
            diagnostics.AsReadOnly(), minimum, metalVolume, configuration.IsTension, Version);
    }

    private static void BuildFlushStyle(
        List<SettingPart> parts, SettingDefinition definition, AdvancedSettingConfiguration configuration, StoneEnvelope envelope)
    {
        var (centreX, centreY) = envelope.Centre;
        var girdle = envelope.RadiusAt(Math.PI / 2d);
        var ringOuter = girdle + configuration.ClearanceMillimeters + configuration.WallThicknessMillimeters;
        var ringInner = girdle + configuration.ClearanceMillimeters;
        var top = Math.Max(0.1d, configuration.HeightMillimeters - configuration.SettingDepthMillimeters);
        var bottom = -configuration.SettingDepthMillimeters;
        var ring = SettingMeshPrimitives.AnnulusPrism(
            OutlineShapes.Circle(ringOuter, 48), OutlineShapes.Circle(ringInner, 48), bottom, top);
        parts.Add(new SettingPart(SettingPartKind.Bearing, configuration.Style == AdvancedSettingStyle.Gypsy ? "Gypsy bearing ring" : "Flush bearing ring",
            SettingMeshPrimitives.Move(ring, centreX, centreY, 0d)));

        // A back plate closes the setting from below so the stone is never floating on a ring alone.
        var plate = SettingMeshPrimitives.AnnulusPrism(
            OutlineShapes.Circle(ringOuter, 48), OutlineShapes.Circle(Math.Max(0.2d, ringInner * 0.4d), 48),
            bottom - configuration.WallThicknessMillimeters, bottom);
        parts.Add(new SettingPart(SettingPartKind.BasePlate, "Setting floor", SettingMeshPrimitives.Move(plate, centreX, centreY, 0d)));
    }

    private static void BuildTensionStyle(
        List<SettingPart> parts, SettingDefinition definition, AdvancedSettingConfiguration configuration, StoneEnvelope envelope)
    {
        var (centreX, centreY) = envelope.Centre;
        var stone = definition.Stone;
        // Two curved arms grip the stone at the girdle, joined to the band below.
        var gripHeight = Math.Max(0.4d, stone.GirdleHeightMillimeters * 0.35d);
        var armRadius = Math.Max(0.6d, configuration.BandThicknessMillimeters * 0.45d);
        for (var side = -1; side <= 1; side += 2)
        {
            var ringRadius = stone.AverageDiameterMillimeters / 2d + armRadius * 0.65d;
            var span = Math.PI * 0.72d;
            var start = side < 0 ? Math.PI / 2d - span / 2d : -Math.PI / 2d - span / 2d + Math.PI;
            var arm = SettingMeshPrimitives.TorusArc(ringRadius, armRadius, start, start + span, 28, 10);
            var centred = SettingMeshPrimitives.Move(arm, centreX, centreY, gripHeight);
            parts.Add(new SettingPart(SettingPartKind.TensionBand, side < 0 ? "Tension arm (left)" : "Tension arm (right)", centred));
        }

        // The band: a real ring below the stone, wide and thick enough to be manufactured.
        var bandRingRadius = stone.AverageDiameterMillimeters / 2d + configuration.BandThicknessMillimeters;
        var bandProfile = new List<(double Radius, double Z)>
        {
            (bandRingRadius - configuration.BandThicknessMillimeters / 2d, -stone.HeightMillimeters),
            (bandRingRadius + configuration.BandThicknessMillimeters / 2d, -stone.HeightMillimeters),
            (bandRingRadius + configuration.BandThicknessMillimeters / 2d, -stone.HeightMillimeters + configuration.BandWidthMillimeters),
            (bandRingRadius - configuration.BandThicknessMillimeters / 2d, -stone.HeightMillimeters + configuration.BandWidthMillimeters)
        };
        var band = SettingMeshPrimitives.Revolve(bandProfile, 48);
        parts.Add(new SettingPart(SettingPartKind.BasePlate, "Tension band", SettingMeshPrimitives.Move(band, centreX, centreY, 0d)));
    }

    private static void BuildBarStyle(
        List<SettingPart> parts, SettingDefinition definition, AdvancedSettingConfiguration configuration, StoneEnvelope envelope)
    {
        var (centreX, centreY) = envelope.Centre;
        var girdle = envelope.RadiusAt(0d);
        var barRadius = configuration.BandThicknessMillimeters / 2d;
        var length = girdle * 2d + configuration.WallThicknessMillimeters * 2d;
        var rotation = configuration.BarAngleDegrees * Math.PI / 180d;
        for (var index = 0; index < 2; index++)
        {
            var bar = BarSolid(length, barRadius, configuration.WallThicknessMillimeters);
            var rotated = SettingMeshPrimitives.Rotate(bar, rotation + index * Math.PI / 2d);
            parts.Add(new SettingPart(SettingPartKind.ChannelWall, $"Bar {index + 1}", SettingMeshPrimitives.Move(rotated, centreX, centreY, -definition.Seat.SeatDepthMillimeters)));
        }
    }

    private static SettingMesh BarSolid(double length, double radius, double height)
    {
        var outline = new List<OutlinePoint>
        {
            new(-length / 2d, -radius), new(length / 2d, -radius), new(length / 2d, radius), new(-length / 2d, radius)
        };
        return SettingMeshPrimitives.Extrude(outline, -height / 2d, height / 2d);
    }

    private static void BuildSharedProngStyle(
        List<SettingPart> parts, SettingDefinition definition, AdvancedSettingConfiguration configuration, StoneEnvelope envelope)
    {
        var (centreX, centreY) = envelope.Centre;
        var angles = OutlineGeometry.EvenAngles(4);
        foreach (var angle in angles)
        {
            var girdle = envelope.RadiusAt(angle);
            var offset = SettingPlacement.ProngRadialPosition(envelope, angle, definition.Seat.SeatDepthMillimeters,
                configuration.WallThicknessMillimeters / 2d, definition.Seat.GirdleOverlapMillimeters, 0.2d);
            var mesh = SettingMeshPrimitives.Prong(
                configuration.WallThicknessMillimeters / 2d, configuration.WallThicknessMillimeters * 0.35d,
                Math.Max(0.8d, configuration.HeightMillimeters * 0.8d), 16,
                configuration.WallThicknessMillimeters * 0.3d,
                centreX + Math.Cos(angle) * offset, centreY + Math.Sin(angle) * offset,
                -definition.Seat.SeatDepthMillimeters);
            parts.Add(new SettingPart(SettingPartKind.Prong, $"Shared prong {angle * 180d / Math.PI:0}°", mesh));
            _ = girdle;
        }
    }

    private static void BuildClusterStyle(
        List<SettingPart> parts, SettingDefinition definition, AdvancedSettingConfiguration configuration,
        StoneEnvelope envelope, List<GeometryValidationIssue> diagnostics)
    {
        var (centreX, centreY) = envelope.Centre;
        var clusterRadius = envelope.AverageWidth() + configuration.WallThicknessMillimeters;
        var count = configuration.ClusterStoneCount;
        for (var index = 0; index < count; index++)
        {
            var angle = Math.PI * 2d * index / count + Math.PI / 2d;
            var x = centreX + Math.Cos(angle) * clusterRadius;
            var y = centreY + Math.Sin(angle) * clusterRadius;
            var arm = SettingMeshPrimitives.Prong(
                configuration.WallThicknessMillimeters * 0.45d,
                configuration.WallThicknessMillimeters * 0.3d,
                configuration.HeightMillimeters, 14,
                configuration.WallThicknessMillimeters * 0.28d, x, y, -configuration.SettingDepthMillimeters);
            parts.Add(new SettingPart(SettingPartKind.ClusterArm, $"Cluster arm {index + 1}", arm));
        }
        var hub = SettingMeshPrimitives.Revolve(new List<(double Radius, double Z)>
        {
            (configuration.WallThicknessMillimeters * 0.5d, -configuration.SettingDepthMillimeters),
            (configuration.WallThicknessMillimeters, -configuration.SettingDepthMillimeters),
            (configuration.WallThicknessMillimeters, 0d),
            (configuration.WallThicknessMillimeters * 0.5d, 0d)
        }, 32);
        parts.Add(new SettingPart(SettingPartKind.ProngBasket, "Cluster hub", SettingMeshPrimitives.Move(hub, centreX, centreY, 0d)));
        diagnostics.Add(new GeometryValidationIssue("setting.cluster.layout",
            $"{count} cluster arms are distributed around the centre stone; companion stones must be placed in Rhino and "
            + "validated against the arms.", GeometryValidationSeverity.Information));
    }

    private static void BuildBasketStyle(
        List<SettingPart> parts, SettingDefinition definition, AdvancedSettingConfiguration configuration, StoneEnvelope envelope)
    {
        var (centreX, centreY) = envelope.Centre;
        var girdle = envelope.RadiusAt(Math.PI / 2d);
        var basketRadius = girdle + configuration.ClearanceMillimeters + configuration.WallThicknessMillimeters * 0.5d;
        var bottom = -configuration.SettingDepthMillimeters - definition.Seat.SeatDepthMillimeters;
        var profile = new List<(double Radius, double Z)>
        {
            (basketRadius * 0.55d, bottom),
            (basketRadius, bottom),
            (basketRadius, 0d),
            (basketRadius * 0.72d, 0d)
        };
        var mesh = SettingMeshPrimitives.Revolve(profile, 40);
        parts.Add(new SettingPart(SettingPartKind.ProngBasket, "Basket", SettingMeshPrimitives.Move(mesh, centreX, centreY, 0d)));
        var rail = SettingMeshPrimitives.TorusArc(basketRadius, Math.Max(0.12d, configuration.WallThicknessMillimeters * 0.22d),
            0d, Math.PI * 2d, 48, 10);
        parts.Add(new SettingPart(SettingPartKind.GalleryRail, "Basket rail", SettingMeshPrimitives.Move(rail, centreX, centreY, bottom * 0.35d)));
    }

    private static void BuildGalleryStyle(
        List<SettingPart> parts, SettingDefinition definition, AdvancedSettingConfiguration configuration, StoneEnvelope envelope)
    {
        var (centreX, centreY) = envelope.Centre;
        var girdle = envelope.RadiusAt(Math.PI / 2d);
        var railRadius = girdle + configuration.ClearanceMillimeters + configuration.WallThicknessMillimeters * 0.4d;
        for (var level = 0; level < 2; level++)
        {
            var z = -definition.Seat.SeatDepthMillimeters - level * configuration.WallThicknessMillimeters;
            var rail = SettingMeshPrimitives.TorusArc(railRadius, Math.Max(0.12d, configuration.WallThicknessMillimeters * 0.25d),
                0d, Math.PI * 2d, 48, 10);
            parts.Add(new SettingPart(SettingPartKind.GalleryRail, $"Gallery rail {level + 1}", SettingMeshPrimitives.Move(rail, centreX, centreY, z)));
        }
        if (configuration.OpenGallery)
        {
            // Open gallery: real pierced collets rather than a solid cup.
            var count = 8;
            for (var index = 0; index < count; index++)
            {
                var angle = Math.PI * 2d * index / count;
                var mesh = SettingMeshPrimitives.Prong(0.22d, 0.16d, configuration.HeightMillimeters * 0.6d, 12, 0.14d,
                    centreX + Math.Cos(angle) * (railRadius + 0.1d), centreY + Math.Sin(angle) * (railRadius + 0.1d),
                    -definition.Seat.SeatDepthMillimeters);
                parts.Add(new SettingPart(SettingPartKind.Decorative, $"Gallery pier {index + 1}", mesh));
            }
        }
    }

    private static void BuildPegHeadStyle(
        List<SettingPart> parts, SettingDefinition definition, AdvancedSettingConfiguration configuration, StoneEnvelope envelope)
    {
        var (centreX, centreY) = envelope.Centre;
        var pegRadius = Math.Max(0.5d, envelope.AverageWidth() * 0.28d);
        var pegBottom = -configuration.SettingDepthMillimeters - configuration.HeightMillimeters * 0.9d;
        var profile = new List<(double Radius, double Z)>
        {
            (pegRadius * 0.92d, pegBottom),
            (pegRadius, pegBottom),
            (pegRadius, -configuration.SettingDepthMillimeters),
            (pegRadius * 0.92d, -configuration.SettingDepthMillimeters)
        };
        var peg = SettingMeshPrimitives.Revolve(profile, 32);
        parts.Add(new SettingPart(SettingPartKind.Bearing, "Peg", SettingMeshPrimitives.Move(peg, centreX, centreY, 0d)));
        var seat = SettingMeshPrimitives.AnnulusPrism(
            OutlineShapes.Circle(pegRadius + configuration.WallThicknessMillimeters, 32),
            OutlineShapes.Circle(pegRadius * 0.9d, 32),
            -configuration.SettingDepthMillimeters, 0d);
        parts.Add(new SettingPart(SettingPartKind.Seat, "Peg seat", SettingMeshPrimitives.Move(seat, centreX, centreY, 0d)));
    }
}

internal static class StoneEnvelopeExtensions
{
    internal static double AverageWidth(this StoneEnvelope envelope) =>
        envelope.Stone.AverageDiameterMillimeters / 2d;
}
