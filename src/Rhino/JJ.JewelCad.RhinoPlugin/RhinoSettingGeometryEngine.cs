using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Converts the wire payload into a domain setting definition, generates the host-independent geometry, then converts
/// every part mesh into a genuine Rhino Mesh and closed Brep. Nothing here guesses a stone's size: the stone snapshot
/// in the payload carries the real outline and pavilion depth used by the seat engine.
/// </summary>
internal static class RhinoSettingGeometryEngine
{
    public const string EngineVersion = "rhino-setting/1.0.0";

    /// <summary>Builds the domain definition from a validated payload. Throws <see cref="DomainValidationException"/> on bad input.</summary>
    public static SettingDefinition ToDefinition(RhinoSettingParameters parameters, string settingName)
    {
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));

        var outline = new OutlinePoint[parameters.Stone.OutlineX.Length];
        for (var index = 0; index < outline.Length; index++)
            outline[index] = new OutlinePoint(parameters.Stone.OutlineX[index], parameters.Stone.OutlineY[index]);

        // The wire payload does not carry a gemstone shape/cut enum (the domain snapshot is authoritative for the
        // outline and pavilion). A custom outline is the honest representation of "geometry supplied by the caller".
        var stone = new SettingStoneReference(
            parameters.Stone.GemstoneId,
            parameters.Stone.DisplayName,
            GemstoneShape.Custom,
            GemstoneCut.MixedCut,
            parameters.Stone.LengthMillimeters,
            parameters.Stone.WidthMillimeters,
            parameters.Stone.HeightMillimeters,
            parameters.Stone.GirdleHeightMillimeters,
            parameters.Stone.PavilionDepthMillimeters,
            outline,
            parameters.Stone.StoneSignature);

        var seat = new StoneSeatParameters(
            ToSeatMode(parameters.SeatMode),
            parameters.SeatDepthMillimeters,
            parameters.BearingWidthMillimeters,
            parameters.GirdleOverlapMillimeters,
            AddReliefCutout: parameters.SeatMode is RhinoSettingSeatMode.GirdleBearings or RhinoSettingSeatMode.ChannelGroove);

        var dimensions = new SettingDimensions(
            parameters.WallThicknessMillimeters,
            parameters.HeightMillimeters,
            parameters.ClearanceMillimeters,
            parameters.ToleranceMillimeters,
            parameters.BaseThicknessMillimeters);

        ISettingConfiguration configuration = parameters.Category switch
        {
            RhinoSettingCategory.Prong => ToProng(parameters.Prong!),
            RhinoSettingCategory.Bezel => ToBezel(parameters.Bezel!),
            RhinoSettingCategory.Channel => ToChannel(parameters.Channel!),
            RhinoSettingCategory.Pave => ToPave(parameters.Pave!),
            RhinoSettingCategory.Advanced => ToAdvanced(parameters.Advanced!),
            _ => throw new DomainValidationException("The setting category is unsupported.", nameof(parameters))
        };

        return SettingDefinition.Create(settingName, stone, configuration, seat, dimensions);
    }

    /// <summary>Generates the geometry and converts every part to real Rhino geometry.</summary>
    public static bool TryBuildBrepParts(
        SettingDefinition definition,
        ISettingEngine engine,
        double documentTolerance,
        out IReadOnlyList<(SettingPart Part, Mesh Mesh, Brep Brep)> parts,
        out SettingGenerationResult? result)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (engine is null) throw new ArgumentNullException(nameof(engine));

        // Runs through the engine (not the generator directly) so the last-valid model and revision bookkeeping apply.
        var outcome = engine.Generate(definition);
        var generated = outcome.Result ?? new SettingGenerationResult(
            definition.Id, definition.Revision, Array.Empty<SettingPart>(), outcome.Issues,
            Array.Empty<GeometryValidationIssue>(), 0d, 0d, false, EngineVersion);
        result = generated;
        var built = new List<(SettingPart, Mesh, Brep)>(generated.Parts.Count);
        parts = built;

        if (!generated.IsValid) return false;

        var weldTolerance = documentTolerance > 0d ? documentTolerance : 1e-6d;
        foreach (var part in generated.Parts)
        {
            var mesh = ToRhinoMesh(part.Mesh);
            var brep = Brep.CreateFromMesh(mesh, false);
            if (brep is null || !brep.IsValid || !brep.IsSolid)
            {
                brep?.Dispose(); mesh.Dispose();
                result = new SettingGenerationResult(
                    generated.SettingId, generated.Revision, Array.Empty<SettingPart>(),
                    new[]
                    {
                        new GeometryValidationIssue("setting.brep.invalid",
                            $"Part '{part.Label}' could not be converted to a valid closed Rhino Brep.", GeometryValidationSeverity.Error)
                    },
                    generated.Diagnostics, generated.StoneClearanceMillimeters, 0d, generated.IsTensionModel, generated.EngineVersion);
                return false;
            }
            built.Add((part, mesh, brep));
        }
        _ = weldTolerance;
        return true;
    }

    private static Mesh ToRhinoMesh(SettingMesh source)
    {
        var mesh = new Mesh();
        foreach (var vertex in source.Vertices) mesh.Vertices.Add(vertex.X, vertex.Y, vertex.Z);
        var indices = source.TriangleIndices;
        for (var index = 0; index + 2 < indices.Count; index += 3)
            mesh.Faces.AddFace(indices[index], indices[index + 1], indices[index + 2]);
        mesh.Normals.ComputeNormals();
        mesh.Compact();
        return mesh;
    }

    private static StoneSeatMode ToSeatMode(RhinoSettingSeatMode mode) => mode switch
    {
        RhinoSettingSeatMode.GirdleBearings => StoneSeatMode.GirdleBearings,
        RhinoSettingSeatMode.FullBezel => StoneSeatMode.FullBezel,
        RhinoSettingSeatMode.PavilionBearing => StoneSeatMode.PavilionBearing,
        RhinoSettingSeatMode.ChannelGroove => StoneSeatMode.ChannelGroove,
        RhinoSettingSeatMode.PressureContact => StoneSeatMode.PressureContact,
        _ => throw new DomainValidationException("The seat mode is unsupported.", nameof(mode))
    };

    private static ProngSettingConfiguration ToProng(RhinoProngSettingParameters wire) => new(
        (ProngStyle)wire.Style,
        wire.ProngCount,
        new ProngDimensions(
            wire.ProngDiameterMillimeters,
            wire.ProngBaseDiameterMillimeters,
            wire.ProngHeightMillimeters,
            wire.ProngAngleDegrees,
            wire.ProngTipLengthMillimeters),
        (ProngTipShape)wire.TipShape,
        ProngBaseShape.Straight,
        wire.GirdleGripMillimeters,
        wire.AddGalleryRail,
        wire.AddBasket, (ProngLayout)wire.Layout);

    private static BezelSettingConfiguration ToBezel(RhinoBezelSettingParameters wire) => new(
        (BezelStyle)wire.Style,
        wire.WallThicknessMillimeters,
        wire.HeightMillimeters,
        wire.RimThicknessMillimeters,
        wire.SeatDepthMillimeters,
        wire.ClearanceMillimeters,
        wire.ArcDegrees,
        wire.RolledRim,
        wire.DecorativeMilgrain);

    private static ChannelSettingConfiguration ToChannel(RhinoChannelSettingParameters wire) => new(
        (ChannelStyle)wire.Style,
        wire.WallThicknessMillimeters,
        wire.WallHeightMillimeters,
        wire.FloorThicknessMillimeters,
        wire.GrooveDepthMillimeters,
        wire.StoneSpacingMillimeters,
        wire.CurvatureDegrees,
        wire.ClosedEnds,
        wire.DecorativeRim,
        wire.StoneCount);

    private static PaveSettingConfiguration ToPave(RhinoPaveSettingParameters wire) => new(
        (PaveStyle)wire.Style,
        wire.Rows,
        wire.StonesPerRow,
        wire.StoneSpacingMillimeters,
        wire.RowSpacingMillimeters,
        wire.BeadDiameterMillimeters,
        wire.PatternRotationDegrees,
        wire.SurfaceCurvatureRadiusMillimeters,
        wire.UseBeads,
        wire.DrillDepthMillimeters);

    private static AdvancedSettingConfiguration ToAdvanced(RhinoAdvancedSettingParameters wire) => new(
        (AdvancedSettingStyle)wire.Style,
        wire.WallThicknessMillimeters,
        wire.HeightMillimeters,
        wire.SettingDepthMillimeters,
        wire.ClearanceMillimeters,
        wire.BandWidthMillimeters,
        wire.BandThicknessMillimeters,
        wire.BarAngleDegrees,
        wire.ClusterStoneCount,
        wire.OpenGallery,
        wire.ReportStructuralLimits);
}
