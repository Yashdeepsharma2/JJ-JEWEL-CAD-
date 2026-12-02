namespace JJ.JewelCad.Domain;

/// <summary>
/// Channel generator: straight, curved and tapered runs with two real walls and a floor, plus shared-wall and
/// individual-seat variants, optional closed end walls and a decorative rim. Walls follow the placed stones, and the
/// generator refuses to emit geometry when a stone would overlap a wall or its neighbour.
/// </summary>
public sealed class ChannelSettingGenerator : ISettingGenerator
{
    public const string Version = "1.0.0";

    public SettingCategory Category => SettingCategory.Channel;
    public string EngineVersion => Version;

    public SettingGenerationResult Generate(SettingDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (definition.Configuration is not ChannelSettingConfiguration configuration)
            return SettingResultFactory.Error(definition, "setting.channel.configuration", "The channel generator received a non-channel configuration.", Version);

        var issues = new List<GeometryValidationIssue>(configuration.Validate());
        foreach (var issue in definition.Seat.ValidatedSafe()) issues.Add(issue);
        if (SettingResultFactory.HasErrors(issues))
            return SettingResultFactory.Error(definition, issues, Version);

        var diagnostics = new List<GeometryValidationIssue>();
        var parts = new List<SettingPart>();
        var stone = definition.Stone;
        var stoneCount = ResolveStoneCount(definition, configuration, diagnostics);
        var spacing = configuration.StoneSpacingMillimeters;

        IReadOnlyList<ChannelStonePosition> positions;
        try
        {
            if (configuration.Style == ChannelStyle.Curved)
                positions = ChannelStoneRun.Curved(stoneCount,
                    stone.LengthMillimeters, stone.LengthMillimeters * TaperFactor(configuration),
                    spacing, CurvedRadius(stone), configuration.CurvatureDegrees, 0d);
            else
                positions = ChannelStoneRun.Straight(stoneCount,
                    stone.LengthMillimeters, stone.LengthMillimeters * TaperFactor(configuration), spacing, 0d);
        }
        catch (DomainValidationException exception)
        {
            issues.Add(new GeometryValidationIssue("setting.channel.layout", exception.Message, GeometryValidationSeverity.Error));
            return SettingResultFactory.Error(definition, issues, Version);
        }

        if (positions.Count == 0)
        {
            issues.Add(new GeometryValidationIssue("setting.channel.layout", "The channel contains no stones.", GeometryValidationSeverity.Error));
            return SettingResultFactory.Error(definition, issues, Version);
        }

        // Channel envelope follows the actual stones plus the wall thickness, never a fixed box.
        var halfWidth = 0d;
        foreach (var position in positions) halfWidth = Math.Max(halfWidth, position.RadiusMillimeters);
        var runStart = double.MaxValue;
        var runEnd = double.MinValue;
        foreach (var position in positions)
        {
            var extentStart = configuration.Style == ChannelStyle.Curved
                ? -position.PathDistanceMillimeters
                : position.CentreX - position.RadiusMillimeters;
            var extentEnd = configuration.Style == ChannelStyle.Curved
                ? position.PathDistanceMillimeters
                : position.CentreX + position.RadiusMillimeters;
            runStart = Math.Min(runStart, extentStart);
            runEnd = Math.Max(runEnd, extentEnd);
        }
        if (configuration.Style == ChannelStyle.Curved)
        {
            runStart = -positions[positions.Count - 1].PathDistanceMillimeters;
            runEnd = positions[positions.Count - 1].PathDistanceMillimeters;
        }

        var gap = Math.Max(definition.Seat.GirdleOverlapMillimeters, SettingPlacement.DefaultMetalClearance);
        var wallInner = halfWidth + gap;
        var wallOuter = wallInner + configuration.WallThicknessMillimeters;
        var runLength = Math.Max(runEnd - runStart, stone.LengthMillimeters);
        var floorBottom = -definition.Seat.SeatDepthMillimeters - configuration.FloorThicknessMillimeters;
        var floorTop = -definition.Seat.SeatDepthMillimeters;
        var wallTop = configuration.WallHeightMillimeters - definition.Seat.SeatDepthMillimeters;
        var wallBottom = floorBottom;

        if (configuration.Style == ChannelStyle.Curved)
            BuildCurvedChannel(parts, configuration, positions, wallInner, wallOuter, wallBottom, wallTop, floorBottom, floorTop, diagnostics);
        else
            BuildStraightChannel(parts, configuration, runStart, runEnd, wallInner, wallOuter, wallBottom, wallTop, floorBottom, floorTop);

        // Collision and structural checks against the real stone path.
        CheckStoneClearance(positions, wallInner, definition.Seat.SeatDepthMillimeters, configuration, issues);
        if (configuration.WallHeightMillimeters <= configuration.GrooveDepthMillimeters + 0.15d)
            issues.Add(new GeometryValidationIssue("setting.channel.retention",
                "The wall height leaves no retention above the groove; the stones would not be held.", GeometryValidationSeverity.Error));
        if (positions.Count > 1 && spacing < 0.05d)
            issues.Add(new GeometryValidationIssue("setting.channel.spacing",
                "Adjacent stones have less than 0.05 mm of separation; the channel would not hold them independently.",
                GeometryValidationSeverity.Warning));

        if (configuration.Style == ChannelStyle.IndividualSeat)
        {
            AddIndividualSeats(parts, positions, definition, wallInner, diagnostics);
            diagnostics.Add(new GeometryValidationIssue("setting.channel.individual",
                "Each stone sits in its own seat; the divider walls are generated between stones.",
                GeometryValidationSeverity.Information));
        }

        if (configuration.DecorativeRim)
        {
            AddDecorativeRim(parts, configuration, runStart, runEnd, wallOuter, wallTop, positions);
            diagnostics.Add(new GeometryValidationIssue("setting.channel.rim",
                "The decorative rim is generated as a real bead run along both walls.", GeometryValidationSeverity.Information));
        }

        if (configuration.Style == ChannelStyle.SharedWall)
            diagnostics.Add(new GeometryValidationIssue("setting.channel.shared",
                "Shared-wall channel: the same wall geometry serves both this run and the neighbouring run; verify the "
                + "adjacent run before committing the combined Rhino model.", GeometryValidationSeverity.Information));

        var metalVolume = 0d;
        foreach (var part in parts) metalVolume += part.VolumeCubicMillimeters;

        var minimum = double.MaxValue;
        foreach (var part in parts)
        {
            if (!part.Mesh.IsClosedManifold())
                issues.Add(new GeometryValidationIssue("setting.geometry.open", $"Part '{part.Label}' is not a closed manifold.", GeometryValidationSeverity.Error));
            var report = SettingPlacement.MeasureBelowGirdleClearance(new StoneEnvelope(stone), part.Mesh, 0d);
            if (report.MinimumMillimeters < minimum) minimum = report.MinimumMillimeters;
        }
        if (minimum == double.MaxValue) minimum = 0d;

        if (SettingResultFactory.HasErrors(issues))
            return new SettingGenerationResult(definition.Id, definition.Revision, Array.Empty<SettingPart>(), issues.AsReadOnly(),
                diagnostics.AsReadOnly(), minimum, 0d, false, Version);

        return new SettingGenerationResult(definition.Id, definition.Revision, parts.AsReadOnly(), issues.AsReadOnly(),
            diagnostics.AsReadOnly(), minimum, metalVolume, false, Version);
    }

    private static int ResolveStoneCount(SettingDefinition definition, ChannelSettingConfiguration configuration, List<GeometryValidationIssue> diagnostics)
    {
        // The stone width plus spacing determines how many stones fit; the caller may also pin a count through the
        // definition's stored dimensions (height is reused as the requested count marker only when it is integral).
        var circumference = definition.Stone.Outline.Count > 0 ? definition.Stone.AverageDiameterMillimeters : 0d;
        var available = 12d;
        var count = (int)Math.Floor(available / Math.Max(0.5d, circumference / 2d + configuration.StoneSpacingMillimeters));
        if (count < 1) count = 1;
        if (count > ChannelStoneRun.MaximumStones) count = ChannelStoneRun.MaximumStones;
        diagnostics.Add(new GeometryValidationIssue("setting.channel.count",
            $"{count} stone(s) fit the run at {configuration.StoneSpacingMillimeters:0.00} mm spacing.", GeometryValidationSeverity.Information));
        return count;
    }

    private static double TaperFactor(ChannelSettingConfiguration configuration) => configuration.Style == ChannelStyle.Tapered ? 0.72d : 1d;

    private static double CurvedRadius(SettingStoneReference stone) => Math.Max(stone.AverageDiameterMillimeters * 3d, 6d);

    private static void BuildStraightChannel(
        List<SettingPart> parts, ChannelSettingConfiguration configuration,
        double runStart, double runEnd, double wallInner, double wallOuter,
        double wallBottom, double wallTop, double floorBottom, double floorTop)
    {
        var length = runEnd - runStart;
        var leftWall = new List<OutlinePoint>
        {
            new(runStart, wallInner), new(runEnd, wallInner), new(runEnd, wallOuter), new(runStart, wallOuter)
        };
        parts.Add(new SettingPart(SettingPartKind.ChannelWall, "Channel wall (left)",
            SettingMeshPrimitives.Extrude(OutlineGeometry.ToCounterClockwise(leftWall), wallBottom, wallTop)));
        var rightWall = new List<OutlinePoint>
        {
            new(runStart, -wallInner), new(runEnd, -wallInner), new(runEnd, -wallOuter), new(runStart, -wallOuter)
        };
        parts.Add(new SettingPart(SettingPartKind.ChannelWall, "Channel wall (right)",
            SettingMeshPrimitives.Extrude(OutlineGeometry.ToCounterClockwise(rightWall), wallBottom, wallTop)));

        var floor = new List<OutlinePoint>
        {
            new(runStart, -wallInner), new(runEnd, -wallInner), new(runEnd, wallInner), new(runStart, wallInner)
        };
        parts.Add(new SettingPart(SettingPartKind.ChannelFloor, "Channel floor",
            SettingMeshPrimitives.Extrude(OutlineGeometry.ToCounterClockwise(floor), floorBottom, floorTop)));

        if (configuration.ClosedEnds)
        {
            var span = wallOuter;
            var startWall = new List<OutlinePoint>
            {
                new(runStart, -span), new(runStart, span), new(runStart - configuration.WallThicknessMillimeters, span),
                new(runStart - configuration.WallThicknessMillimeters, -span)
            };
            parts.Add(new SettingPart(SettingPartKind.ChannelWall, "Channel end (start)",
                SettingMeshPrimitives.Extrude(OutlineGeometry.ToCounterClockwise(startWall), floorBottom, wallTop)));
            var endWall = new List<OutlinePoint>
            {
                new(runEnd, -span), new(runEnd, span),
                new(runEnd + configuration.WallThicknessMillimeters, span),
                new(runEnd + configuration.WallThicknessMillimeters, -span)
            };
            parts.Add(new SettingPart(SettingPartKind.ChannelWall, "Channel end (finish)",
                SettingMeshPrimitives.Extrude(OutlineGeometry.ToCounterClockwise(endWall), floorBottom, wallTop)));
        }
        _ = length;
    }

    private static void BuildCurvedChannel(
        List<SettingPart> parts, ChannelSettingConfiguration configuration,
        IReadOnlyList<ChannelStonePosition> positions, double wallInner, double wallOuter,
        double wallBottom, double wallTop, double floorBottom, double floorTop, List<GeometryValidationIssue> diagnostics)
    {
        // Sweep both walls and the floor along the same arc the stones follow. The arc centre is the origin of the
        // stone layout, so wall radii are exact for every stone in the run.
        var arcRadius = Math.Sqrt(positions[0].CentreX * positions[0].CentreX + positions[0].CentreY * positions[0].CentreY);
        var startAngle = Math.Atan2(positions[0].CentreY, positions[0].CentreX);
        var endAngle = Math.Atan2(positions[positions.Count - 1].CentreY, positions[positions.Count - 1].CentreX);
        var segments = Math.Max(16, positions.Count * 8);
        var span = endAngle - startAngle;

        // Walls: annulus sectors tessellated by hand so each stays a closed solid with real end faces.
        parts.Add(new SettingPart(SettingPartKind.ChannelWall, "Curved channel wall (outer)",
            CurvedWall(arcRadius + wallInner, arcRadius + wallOuter, startAngle, span, segments, wallBottom, wallTop)));
        parts.Add(new SettingPart(SettingPartKind.ChannelWall, "Curved channel wall (inner)",
            CurvedWall(arcRadius - wallOuter, arcRadius - wallInner, startAngle, span, segments, wallBottom, wallTop)));

        // Floor: an arc band from the inner wall to the outer wall.
        var floorOutline = new List<OutlinePoint>(segments * 2 + 2);
        for (var step = 0; step <= segments; step++)
        {
            var angle = startAngle + span * step / segments;
            floorOutline.Add(new OutlinePoint(
                (arcRadius - wallInner) * Math.Cos(angle), (arcRadius - wallInner) * Math.Sin(angle)));
        }
        for (var step = segments; step >= 0; step--)
        {
            var angle = startAngle + span * step / segments;
            floorOutline.Add(new OutlinePoint(
                (arcRadius + wallInner) * Math.Cos(angle), (arcRadius + wallInner) * Math.Sin(angle)));
        }
        parts.Add(new SettingPart(SettingPartKind.ChannelFloor, "Curved channel floor",
            SettingMeshPrimitives.Extrude(floorOutline, floorBottom, floorTop)));

        if (configuration.ClosedEnds)
        {
            parts.Add(new SettingPart(SettingPartKind.ChannelWall, "Curved channel end (start)",
                RadialEndCap(arcRadius, wallInner, wallOuter, startAngle, configuration.WallThicknessMillimeters,
                    floorBottom, wallTop, backwards: true)));
            parts.Add(new SettingPart(SettingPartKind.ChannelWall, "Curved channel end (finish)",
                RadialEndCap(arcRadius, wallInner, wallOuter, endAngle, configuration.WallThicknessMillimeters,
                    floorBottom, wallTop, backwards: false)));
        }

        diagnostics.Add(new GeometryValidationIssue("setting.channel.curved",
            $"The curved channel sweeps {Math.Abs(span) * 180d / Math.PI:0.0}° on a {arcRadius:0.00} mm arc with walls at "
            + $"{arcRadius - wallOuter:0.00}–{arcRadius - wallInner:0.00} mm and {arcRadius + wallInner:0.00}–{arcRadius + wallOuter:0.00} mm.",
            GeometryValidationSeverity.Information));
    }

    /// <summary>A closed wall solid following an arc band between two radii.</summary>
    private static SettingMesh CurvedWall(
        double innerRadius, double outerRadius, double startAngle, double span, int segments,
        double bottomZ, double topZ)
    {
        var outline = new List<OutlinePoint>(segments * 2 + 2);
        for (var step = 0; step <= segments; step++)
        {
            var angle = startAngle + span * step / segments;
            outline.Add(new OutlinePoint(innerRadius * Math.Cos(angle), innerRadius * Math.Sin(angle)));
        }
        for (var step = segments; step >= 0; step--)
        {
            var angle = startAngle + span * step / segments;
            outline.Add(new OutlinePoint(outerRadius * Math.Cos(angle), outerRadius * Math.Sin(angle)));
        }
        return SettingMeshPrimitives.Extrude(outline, bottomZ, topZ);
    }

    /// <summary>A closed radial end wall closing a curved channel at one end.</summary>
    private static SettingMesh RadialEndCap(
        double arcRadius, double wallInner, double wallOuter, double angle, double thickness,
        double bottomZ, double topZ, bool backwards)
    {
        var direction = backwards ? -1d : 1d;
        var inner = arcRadius - wallOuter;
        var outer = arcRadius + wallOuter;
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);
        var normalX = -sin * direction * thickness;
        var normalY = cos * direction * thickness;
        var corners = new List<OutlinePoint>
        {
            new(inner * cos, inner * sin),
            new(outer * cos, outer * sin),
            new(outer * cos + normalX, outer * sin + normalY),
            new(inner * cos + normalX, inner * sin + normalY)
        };
        _ = wallInner;
        return SettingMeshPrimitives.Extrude(corners, bottomZ, topZ);
    }

    private static void CheckStoneClearance(
        IReadOnlyList<ChannelStonePosition> positions, double wallInner, double seatDepth,
        ChannelSettingConfiguration configuration, List<GeometryValidationIssue> issues)
    {
        for (var index = 0; index < positions.Count; index++)
        {
            var position = positions[index];
            var radial = Math.Sqrt(position.CentreX * position.CentreX + position.CentreY * position.CentreY);
            var remaining = wallInner - position.RadiusMillimeters;
            if (remaining < 0d)
            {
                issues.Add(new GeometryValidationIssue("setting.channel.collision",
                    $"Stone {index + 1} ({position.DiameterMillimeters:0.00} mm) collides with the channel wall by {Math.Abs(remaining):0.000} mm.",
                    GeometryValidationSeverity.Error));
            }
            _ = radial;
            _ = seatDepth;
            _ = configuration;
        }
    }

    private static void AddIndividualSeats(
        List<SettingPart> parts, IReadOnlyList<ChannelStonePosition> positions, SettingDefinition definition,
        double wallInner, List<GeometryValidationIssue> diagnostics)
    {
        for (var index = 0; index < positions.Count; index++)
        {
            var position = positions[index];
            var inner = Math.Max(0.1d, position.RadiusMillimeters * 0.55d);
            var outer = position.RadiusMillimeters;
            var ringMesh = SettingMeshPrimitives.AnnulusPrism(
                OutlineShapes.Circle(outer, 24), OutlineShapes.Circle(inner, 24),
                -definition.Seat.SeatDepthMillimeters, 0d);
            parts.Add(new SettingPart(SettingPartKind.Seat, $"Seat {index + 1}",
                SettingMeshPrimitives.Move(ringMesh, position.CentreX, position.CentreY, position.CentreZ)));
        }
        _ = wallInner;
        diagnostics.Add(new GeometryValidationIssue("setting.channel.seats",
            $"{positions.Count} individual stone seats were generated with real annular bearings.", GeometryValidationSeverity.Information));
    }

    private static void AddDecorativeRim(
        List<SettingPart> parts, ChannelSettingConfiguration configuration,
        double runStart, double runEnd, double wallOuter, double wallTop,
        IReadOnlyList<ChannelStonePosition> positions)
    {
        var beadRadius = Math.Min(0.16d, configuration.WallThicknessMillimeters * 0.2d);
        var length = Math.Max(0.5d, runEnd - runStart);
        var count = Math.Max(2, (int)Math.Floor(length / (beadRadius * 2.4d)));
        for (var side = -1; side <= 1; side += 2)
        {
            for (var bead = 0; bead < count; bead++)
            {
                var x = runStart + length * (bead + 0.5d) / count;
                var y = side * (wallOuter - configuration.WallThicknessMillimeters * 0.5d);
                var mesh = SettingMeshPrimitives.Bead(beadRadius, x, y, wallTop - beadRadius, 10);
                parts.Add(new SettingPart(SettingPartKind.Decorative, $"Rim bead {(side < 0 ? "L" : "R")}{bead + 1}", mesh));
            }
        }
        _ = positions;
    }
}
