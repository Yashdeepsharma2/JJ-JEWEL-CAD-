using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Converts an ornament wire payload into a domain component, generates the host-independent geometry, then converts
/// every part mesh into a genuine Rhino Mesh and closed Brep. Nothing here fabricates geometry: every solid comes from
/// the domain generators, and a single invalid Brep rejects the whole ornament.
/// </summary>
internal static class RhinoOrnamentGeometryEngine
{
    public const string EngineVersion = "rhino-ornament/1.0.0";

    /// <summary>Builds the domain component from a validated payload. Throws <see cref="DomainValidationException"/> on bad input.</summary>
    public static OrnamentComponent ToComponent(
        RhinoOrnamentParameters parameters, string componentId, IReadOnlyList<AttachmentPoint>? attachments = null)
    {
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));

        var dimensions = new OrnamentDimensions(
            parameters.WidthMillimeters,
            parameters.HeightMillimeters,
            parameters.ThicknessMillimeters,
            parameters.WallThicknessMillimeters,
            parameters.ProfileRadiusMillimeters);

        var configuration = parameters.Category switch
        {
            RhinoOrnamentCategory.Earring => (IOrnamentConfiguration)ToEarring(parameters.Earring!, dimensions),
            RhinoOrnamentCategory.Pendant => ToPendant(parameters.Pendant!, dimensions),
            RhinoOrnamentCategory.Necklace => ToNecklace(parameters.Necklace!, dimensions),
            _ => throw new DomainValidationException("The ornament category is unsupported.", nameof(parameters))
        };

        return new OrnamentComponent(componentId, parameters.DisplayName, ToRole(parameters.Role), ToSide(parameters.Side),
            configuration, attachments);
    }

    /// <summary>Generates the ornament and converts every part to real Rhino geometry.</summary>
    public static bool TryBuildBrepParts(
        OrnamentComponent component,
        IOrnamentEngine engine,
        out IReadOnlyList<(OrnamentPart Part, Mesh Mesh, Brep Brep)> parts,
        out OrnamentGenerationResult? result)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (engine is null) throw new ArgumentNullException(nameof(engine));

        // Runs through the engine so last-valid bookkeeping applies, exactly as the setting engine does.
        var outcome = engine.Generate(component);
        result = outcome.Result;
        var built = new List<(OrnamentPart, Mesh, Brep)>(outcome.Result.Parts.Count);
        parts = built;

        if (!outcome.Succeeded || !outcome.Result.IsValid) return false;

        foreach (var part in outcome.Result.Parts)
        {
            var mesh = ToRhinoMesh(part.Mesh);
            var brep = Brep.CreateFromMesh(mesh, false);
            if (brep is null || !brep.IsValid || !brep.IsSolid)
            {
                brep?.Dispose(); mesh.Dispose();
                result = OrnamentGenerationResult.Failure(component.ComponentId, "ornament.brep.invalid",
                    $"Part '{part.Label}' could not be converted to a valid Rhino Brep.");
                return false;
            }
            built.Add((part, mesh, brep));
        }
        return true;
    }

    /// <summary>
    /// Builds one instance per placement from a single source mesh. This is the instancing path for long chains: the
    /// document receives N transformed copies of one Brep template rather than N independently generated solids.
    /// </summary>
    public static bool TryBuildInstancedParts(
        OrnamentComponent component,
        NecklaceGenerator generator,
        out IReadOnlyList<(OrnamentPart Part, Mesh Mesh, Brep Brep)> parts,
        out InstancedOrnamentGenerationResult? result)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (generator is null) throw new ArgumentNullException(nameof(generator));

        result = generator.GenerateInstanced(component);
        var built = new List<(OrnamentPart, Mesh, Brep)>(result.Instances.Count);
        parts = built;
        if (!result.Succeeded) return false;

        // One Brep per source part, duplicated in the document by the command service using the placement table.
        foreach (var part in result.SourceParts)
        {
            var mesh = ToRhinoMesh(part.Mesh);
            var brep = Brep.CreateFromMesh(mesh, false);
            if (brep is null || !brep.IsValid || !brep.IsSolid)
            {
                brep?.Dispose(); mesh.Dispose(); result = null;
                return false;
            }
            built.Add((part, mesh, brep));
        }
        return true;
    }

    internal static Mesh ToRhinoMesh(SettingMesh source)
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

    private static EarringConfiguration ToEarring(RhinoEarringParameters block, OrnamentDimensions dimensions) =>
        new(ToEarringStyle(block.Style), dimensions, ToBackStyle(block.BackStyle), ToSide(block.Side),
            block.StoneCount, block.StoneDiameterMillimeters, block.AddDropConnector, block.AddDecorativeFrame,
            block.PostLengthMillimeters, block.HoopDiameterMillimeters, ToStoneSeat(block.Seat));

    private static PendantConfiguration ToPendant(RhinoPendantParameters block, OrnamentDimensions dimensions) =>
        new(ToPendantStyle(block.Style), dimensions, block.StoneCount, block.StoneDiameterMillimeters,
            block.HollowConstruction, block.CavityDepthMillimeters, block.BailInnerDiameterMillimeters,
            block.BailWireMillimeters, block.RaisedBezel, block.RecessedCentre, block.InitialText, ToStoneSeat(block.Seat));

    private static NecklaceConfiguration ToNecklace(RhinoNecklaceParameters block, OrnamentDimensions dimensions)
    {
        _ = dimensions;
        return new NecklaceConfiguration(ToNecklaceStyle(block.Style), block.LengthMillimeters,
            block.LinkLengthMillimeters, block.LinkWidthMillimeters, block.LinkThicknessMillimeters,
            block.LinkPitchMillimeters, block.FigureEightRepeat, block.AddClasp, ToClaspStyle(block.Clasp),
            block.LinkThicknessMillimeters < block.LinkWidthMillimeters * 0.45d, block.BeadCount,
            block.BeadDiameterMillimeters);
    }

    /// <summary>
    /// Wire seat shape to domain seat shape. Explicit and exhaustive on purpose: a new domain outline cannot silently
    /// fall through to Round, and the contract enum ordinals match the domain so the mapping is auditable at a glance.
    /// </summary>
    internal static StoneSeatShape ToStoneSeat(RhinoStoneSeatShape seat) => seat switch
    {
        RhinoStoneSeatShape.Round => StoneSeatShape.Round,
        RhinoStoneSeatShape.Oval => StoneSeatShape.Oval,
        RhinoStoneSeatShape.Pear => StoneSeatShape.Pear,
        RhinoStoneSeatShape.Marquise => StoneSeatShape.Marquise,
        RhinoStoneSeatShape.Cushion => StoneSeatShape.Cushion,
        RhinoStoneSeatShape.Heart => StoneSeatShape.Heart,
        _ => throw new ArgumentOutOfRangeException(nameof(seat), seat, "Unsupported stone seat shape.")
    };

    internal static EarringStyle ToEarringStyle(RhinoEarringStyle style) => style switch
    {
        RhinoEarringStyle.Stud => EarringStyle.Stud,
        RhinoEarringStyle.Drop => EarringStyle.Drop,
        RhinoEarringStyle.Dangle => EarringStyle.Dangle,
        RhinoEarringStyle.Hoop => EarringStyle.Hoop,
        RhinoEarringStyle.Huggie => EarringStyle.Huggie,
        RhinoEarringStyle.Jhumka => EarringStyle.Jhumka,
        RhinoEarringStyle.Chandelier => EarringStyle.Chandelier,
        RhinoEarringStyle.Cluster => EarringStyle.Cluster,
        RhinoEarringStyle.EarCuff => EarringStyle.EarCuff,
        _ => EarringStyle.Custom
    };

    internal static EarringBackStyle ToBackStyle(RhinoEarringBackStyle style) => style switch
    {
        RhinoEarringBackStyle.None => EarringBackStyle.None,
        RhinoEarringBackStyle.PushBack => EarringBackStyle.PushBack,
        RhinoEarringBackStyle.ScrewBack => EarringBackStyle.ScrewBack,
        RhinoEarringBackStyle.Butterfly => EarringBackStyle.Butterfly,
        RhinoEarringBackStyle.LeverBack => EarringBackStyle.LeverBack,
        RhinoEarringBackStyle.HoopHinge => EarringBackStyle.HoopHinge,
        _ => EarringBackStyle.PaddleBack
    };

    internal static PendantStyle ToPendantStyle(RhinoPendantStyle style) => style switch
    {
        RhinoPendantStyle.Solitaire => PendantStyle.Solitaire,
        RhinoPendantStyle.Halo => PendantStyle.Halo,
        RhinoPendantStyle.Initial => PendantStyle.Initial,
        RhinoPendantStyle.Name => PendantStyle.Name,
        RhinoPendantStyle.ReligiousSymbol => PendantStyle.ReligiousSymbol,
        RhinoPendantStyle.Geometric => PendantStyle.Geometric,
        RhinoPendantStyle.Floral => PendantStyle.Floral,
        RhinoPendantStyle.PhotoLocket => PendantStyle.PhotoLocket,
        RhinoPendantStyle.HeartLocket => PendantStyle.HeartLocket,
        _ => PendantStyle.Custom
    };

    internal static NecklaceStyle ToNecklaceStyle(RhinoNecklaceStyle style) => style switch
    {
        RhinoNecklaceStyle.Cable => NecklaceStyle.Cable,
        RhinoNecklaceStyle.Box => NecklaceStyle.Box,
        RhinoNecklaceStyle.Rope => NecklaceStyle.Rope,
        RhinoNecklaceStyle.Snake => NecklaceStyle.Snake,
        RhinoNecklaceStyle.Curb => NecklaceStyle.Curb,
        RhinoNecklaceStyle.Figaro => NecklaceStyle.Figaro,
        RhinoNecklaceStyle.Ball => NecklaceStyle.Ball,
        RhinoNecklaceStyle.LinkChain => NecklaceStyle.LinkChain,
        RhinoNecklaceStyle.BeadNecklace => NecklaceStyle.BeadNecklace,
        _ => NecklaceStyle.Custom
    };

    internal static ClaspStyle ToClaspStyle(RhinoClaspStyle style) => style switch
    {
        RhinoClaspStyle.SpringRing => ClaspStyle.SpringRing,
        RhinoClaspStyle.Lobster => ClaspStyle.Lobster,
        RhinoClaspStyle.Toggle => ClaspStyle.Toggle,
        RhinoClaspStyle.Magnetic => ClaspStyle.Magnetic,
        RhinoClaspStyle.Box => ClaspStyle.Box,
        RhinoClaspStyle.Hook => ClaspStyle.Hook,
        RhinoClaspStyle.JumpRing => ClaspStyle.JumpRing,
        RhinoClaspStyle.Bail => ClaspStyle.Bail,
        RhinoClaspStyle.EndCap => ClaspStyle.EndCap,
        _ => ClaspStyle.Custom
    };

    internal static OrnamentComponentRole ToRole(RhinoOrnamentComponentRole role) => role switch
    {
        RhinoOrnamentComponentRole.Body => OrnamentComponentRole.Body,
        RhinoOrnamentComponentRole.Post => OrnamentComponentRole.Post,
        RhinoOrnamentComponentRole.Back => OrnamentComponentRole.Back,
        RhinoOrnamentComponentRole.Hinge => OrnamentComponentRole.Hinge,
        RhinoOrnamentComponentRole.Bail => OrnamentComponentRole.Bail,
        RhinoOrnamentComponentRole.Clasp => OrnamentComponentRole.Clasp,
        RhinoOrnamentComponentRole.Connector => OrnamentComponentRole.Connector,
        RhinoOrnamentComponentRole.Drop => OrnamentComponentRole.Drop,
        RhinoOrnamentComponentRole.Link => OrnamentComponentRole.Link,
        RhinoOrnamentComponentRole.Stone => OrnamentComponentRole.Stone,
        _ => OrnamentComponentRole.Decorative
    };

    internal static OrnamentSide ToSide(RhinoOrnamentSide side) => side switch
    {
        RhinoOrnamentSide.Left => OrnamentSide.Left,
        RhinoOrnamentSide.Right => OrnamentSide.Right,
        _ => OrnamentSide.Centre
    };
}
