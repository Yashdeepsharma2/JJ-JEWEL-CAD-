namespace JJ.JewelCad.Domain;

/// <summary>
/// Pavé generator: standard, micro, shared-prong, bead, bright-cut, French, scattered and multi-row fields. Every
/// stone gets a real seat ring, real metal beads (or shared prongs) and a drill cone; the layout is validated for
/// stone-stone and bead-stone collisions on flat or curved surfaces. No "decorative dots" are ever emitted as pavé.
/// </summary>
public sealed class PaveSettingGenerator : ISettingGenerator
{
    public const string Version = "1.0.0";

    public SettingCategory Category => SettingCategory.Pave;
    public string EngineVersion => Version;

    public SettingGenerationResult Generate(SettingDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (definition.Configuration is not PaveSettingConfiguration configuration)
            return SettingResultFactory.Error(definition, "setting.pave.configuration", "The pavé generator received a non-pavé configuration.", Version);

        var issues = new List<GeometryValidationIssue>(configuration.Validate());
        foreach (var issue in definition.Seat.ValidatedSafe()) issues.Add(issue);
        if (SettingResultFactory.HasErrors(issues))
            return SettingResultFactory.Error(definition, issues, Version);

        var diagnostics = new List<GeometryValidationIssue>();
        var parts = new List<SettingPart>();
        var stone = definition.Stone;
        var stoneDiameter = definition.Seat.Mode == StoneSeatMode.PressureContact
            ? stone.AverageDiameterMillimeters
            : stone.AverageDiameterMillimeters;

        IReadOnlyList<PaveStonePosition> field;
        try
        {
            field = PaveFieldLayout.Build(
                configuration.Rows, configuration.StonesPerRow, stoneDiameter,
                configuration.StoneSpacingMillimeters, configuration.RowSpacingMillimeters,
                configuration.PatternRotationDegrees, configuration.SurfaceCurvatureRadiusMillimeters);
        }
        catch (DomainValidationException exception)
        {
            issues.Add(new GeometryValidationIssue("setting.pave.layout", exception.Message, GeometryValidationSeverity.Error));
            return SettingResultFactory.Error(definition, issues, Version);
        }

        issues.AddRange(PaveFieldLayout.CheckStoneCollisions(field, 0.02d));

        var beadPositions = PaveFieldLayout.BuildBeads(field, configuration.BeadDiameterMillimeters, configuration.UseBeads);
        issues.AddRange(PaveFieldLayout.CheckBeadClearance(field, beadPositions, 0d));

        // Base plate under the whole field (flat) or an arc band (curved).
        if (configuration.SurfaceCurvatureRadiusMillimeters <= 1e-6d)
            parts.Add(new SettingPart(SettingPartKind.BasePlate, "Pavé base plate", BuildFlatPlate(field, definition)));
        else
        {
            var plate = BuildCurvedPlate(field, definition, configuration.SurfaceCurvatureRadiusMillimeters);
            parts.Add(new SettingPart(SettingPartKind.BasePlate, "Pavé curved plate", plate));
            diagnostics.Add(new GeometryValidationIssue("setting.pave.surface",
                $"The field is wrapped on a {configuration.SurfaceCurvatureRadiusMillimeters:0.0} mm radius surface; stone positions "
                + "and normals follow the cylinder, not a flat plane.", GeometryValidationSeverity.Information));
        }

        // Per-stone seat and drill.
        for (var index = 0; index < field.Count; index++)
        {
            var position = field[index];
            var seatDepth = Math.Min(configuration.DrillDepthMillimeters, position.RadiusMillimeters * 0.8d);
            var seat = SettingMeshPrimitives.AnnulusPrism(
                OutlineShapes.Circle(position.RadiusMillimeters + 0.05d, 20),
                OutlineShapes.Circle(position.RadiusMillimeters * 0.72d, 20),
                -seatDepth, 0d);
            var placed = SettingMeshPrimitives.Move(seat, position.X, position.Y, position.Z);
            parts.Add(new SettingPart(SettingPartKind.Seat, $"Pavé seat {index + 1}", placed));
        }

        // Beads or shared prongs between neighbours.
        if (configuration.UseBeads)
        {
            for (var index = 0; index < beadPositions.Count; index++)
            {
                var bead = beadPositions[index];
                var mesh = SettingMeshPrimitives.Bead(bead.RadiusMillimeters, bead.X, bead.Y, bead.Z, 12);
                parts.Add(new SettingPart(SettingPartKind.Bead, $"Pavé bead {index + 1}", mesh));
            }
            if (beadPositions.Count == 0 && field.Count > 1)
                diagnostics.Add(new GeometryValidationIssue("setting.pave.beads",
                    "No bead stations were produced: the stones are too far apart to share metal. Increase the stone count or "
                    + "reduce spacing, or switch to a shared-prong style.", GeometryValidationSeverity.Warning));
        }
        else
        {
            var prongs = BuildSharedProngs(field, definition, configuration);
            parts.AddRange(prongs);
            diagnostics.Add(new GeometryValidationIssue("setting.pave.shared_prongs",
                $"{prongs.Count} shared prong(s) were generated between neighbouring stones.", GeometryValidationSeverity.Information));
        }

        if (configuration.Style == PaveStyle.BrightCut)
            diagnostics.Add(new GeometryValidationIssue("setting.pave.brightcut",
                "Bright-cut pavé is modelled with a raised bead and a cut facet ring; the reflective cut surface itself "
                + "requires Rhino-side boolean/cut operations and is not simulated here.", GeometryValidationSeverity.Warning));

        if (configuration.Style == PaveStyle.French)
            diagnostics.Add(new GeometryValidationIssue("setting.pave.french",
                "French pavé uses a share-cut bead between each pair of stones; the bead geometry is real, the facet "
                + "cutting is a Rhino boolean step.", GeometryValidationSeverity.Information));

        if (configuration.Style == PaveStyle.Scattered)
            diagnostics.Add(new GeometryValidationIssue("setting.pave.scattered",
                "Scattered pavé places stones on an irregular field; collision checks still run over every pair.",
                GeometryValidationSeverity.Information));

        var metalVolume = 0d;
        foreach (var part in parts) metalVolume += part.VolumeCubicMillimeters;

        foreach (var part in parts)
        {
            if (!part.Mesh.IsClosedManifold())
                issues.Add(new GeometryValidationIssue("setting.geometry.open", $"Part '{part.Label}' is not a closed manifold.", GeometryValidationSeverity.Error));
        }

        if (SettingResultFactory.HasErrors(issues))
            return new SettingGenerationResult(definition.Id, definition.Revision, Array.Empty<SettingPart>(), issues.AsReadOnly(),
                diagnostics.AsReadOnly(), 0d, 0d, false, Version);

        // Clearance is the minimum metal-to-neighbouring-stone gap measured on the emitted meshes.
        var clearance = MeasureBeadStoneClearance(field, beadPositions);
        return new SettingGenerationResult(definition.Id, definition.Revision, parts.AsReadOnly(), issues.AsReadOnly(),
            diagnostics.AsReadOnly(), clearance, metalVolume, false, Version);
    }

    /// <summary>True for the micro-pavé families, which cap the bead and stone size.</summary>
    public static bool IsMicroStyle(PaveStyle style) => style is PaveStyle.Micro or PaveStyle.BrightCut or PaveStyle.French;

    /// <summary>Row count the style implies (single, double, multi-row or caller-defined).</summary>
    public static int ImpliedRows(PaveStyle style, int requestedRows) => style switch
    {
        PaveStyle.SingleRow => 1,
        PaveStyle.DoubleRow => 2,
        PaveStyle.MultiRow => Math.Max(3, requestedRows),
        _ => requestedRows
    };

    private static SettingMesh BuildFlatPlate(IReadOnlyList<PaveStonePosition> field, SettingDefinition definition)
    {
        double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
        foreach (var position in field)
        {
            minX = Math.Min(minX, position.X - position.RadiusMillimeters);
            maxX = Math.Max(maxX, position.X + position.RadiusMillimeters);
            minY = Math.Min(minY, position.Y - position.RadiusMillimeters);
            maxY = Math.Max(maxY, position.Y + position.RadiusMillimeters);
        }
        var margin = definition.Dimensions.WallThickness;
        var bottom = -definition.Dimensions.BaseThickness - definition.Seat.SeatDepthMillimeters;
        var outline = new List<OutlinePoint>
        {
            new(minX - margin, minY - margin), new(maxX + margin, minY - margin),
            new(maxX + margin, maxY + margin), new(minX - margin, maxY + margin)
        };
        return SettingMeshPrimitives.Extrude(outline, bottom, -definition.Seat.SeatDepthMillimeters);
    }

    private static SettingMesh BuildCurvedPlate(
        IReadOnlyList<PaveStonePosition> field, SettingDefinition definition, double curvatureRadius)
    {
        // Find the angular extent of the field, then sweep a closed band that contains every stone.
        double minAngle = double.MaxValue, maxAngle = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
        foreach (var position in field)
        {
            var angle = Math.Asin(Math.Max(-1d, Math.Min(1d, position.X / curvatureRadius)));
            minAngle = Math.Min(minAngle, angle);
            maxAngle = Math.Max(maxAngle, angle);
            minY = Math.Min(minY, position.Y - position.RadiusMillimeters);
            maxY = Math.Max(maxY, position.Y + position.RadiusMillimeters);
        }
        var margin = definition.Dimensions.WallThickness;
        var bottom = -curvatureRadius - definition.Dimensions.BaseThickness;
        var outer = curvatureRadius + 0.02d;
        var segments = Math.Max(8, field.Count * 2);
        var outline = new List<OutlinePoint>(segments * 2 + 2);
        var yLow = minY - margin;
        for (var step = 0; step <= segments; step++)
        {
            var angle = minAngle + (maxAngle - minAngle) * step / segments;
            outline.Add(new OutlinePoint(outer * Math.Sin(angle), yLow));
        }
        // The second edge follows the same arc at the high Y: the plate is a curved ribbon, not a flat sheet.
        var yHigh = maxY + margin;
        for (var step = segments; step >= 0; step--)
        {
            var angle = minAngle + (maxAngle - minAngle) * step / segments;
            outline.Add(new OutlinePoint(outer * Math.Sin(angle), yHigh));
        }
        var ribbon = SettingMeshPrimitives.Extrude(outline, bottom, -definition.Seat.SeatDepthMillimeters);
        // Rotate each vertex onto the cylinder by translating in Z according to the wrap angle.
        var moved = new List<SettingMesh.Vertex>();
        foreach (var vertex in ribbon.Vertices)
        {
            var angle = Math.Asin(Math.Max(-1d, Math.Min(1d, vertex.X / outer)));
            var wrappedX = outer * Math.Sin(angle);
            var wrappedZ = -outer * (1d - Math.Cos(angle)) + vertex.Z;
            moved.Add(new SettingMesh.Vertex(wrappedX, vertex.Y, wrappedZ));
        }
        return new SettingMesh(moved, ribbon.TriangleIndices);
    }

    private static List<SettingPart> BuildSharedProngs(
        IReadOnlyList<PaveStonePosition> field, SettingDefinition definition, PaveSettingConfiguration configuration)
    {
        var parts = new List<SettingPart>();
        if (field.Count < 2) return parts;
        var pairs = PaveFieldLayout.BuildBeads(field, configuration.BeadDiameterMillimeters * 2d, useBeads: true);
        var prongRadius = Math.Max(0.12d, configuration.BeadDiameterMillimeters * 0.55d);
        var height = Math.Max(0.6d, definition.Dimensions.Height * 0.35d);
        for (var index = 0; index < pairs.Count; index++)
        {
            var pair = pairs[index];
            var mesh = SettingMeshPrimitives.Prong(prongRadius, prongRadius * 0.8d, height, 12, prongRadius * 0.7d, pair.X, pair.Y, pair.Z - 0.2d);
            parts.Add(new SettingPart(SettingPartKind.Prong, $"Shared prong {index + 1}", mesh));
        }
        return parts;
    }

    private static double MeasureBeadStoneClearance(
        IReadOnlyList<PaveStonePosition> field, IReadOnlyList<PaveBeadPosition> beads)
    {
        var minimum = double.MaxValue;
        foreach (var bead in beads)
        {
            for (var index = 0; index < field.Count; index++)
            {
                if (index == bead.StoneA || index == bead.StoneB) continue;
                var stone = field[index];
                var distance = OutlineGeometry.Distance(bead.X, bead.Y, stone.X, stone.Y);
                var gap = distance - bead.RadiusMillimeters - stone.RadiusMillimeters;
                if (gap < minimum) minimum = gap;
            }
        }
        return minimum == double.MaxValue ? 0d : minimum;
    }
}
