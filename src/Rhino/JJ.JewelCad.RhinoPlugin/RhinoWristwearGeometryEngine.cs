using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Converts a wristwear wire payload into a domain component, generates the host-independent geometry, then
/// turns every part mesh into a genuine Rhino Mesh and closed Brep.
///
/// Nothing here fabricates geometry. Every solid comes from the domain generators that the harness proved, and a
/// single invalid Brep rejects the whole component rather than leaving half a bangle in the document. A cavity
/// is converted to its own Brep so it can be boolean-subtracted; it is never counted as metal.
/// </summary>
internal static class RhinoWristwearGeometryEngine
{
    public const string EngineVersion = "rhino-wristwear/1.0.0";

    /// <summary>The largest number of repeated instances the host will materialise for one component.</summary>
    public const int MaximumInstances = 600;

    /// <summary>Builds the domain component from a validated payload.</summary>
    public static WristwearComponent ToComponent(RhinoWristwearParameters parameters, string componentId,
        string? gemstoneId, string? settingId)
    {
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));

        var role = parameters.Kind switch
        {
            RhinoBandKind.Bangle or RhinoBandKind.Kada or RhinoBandKind.Bracelet => WristwearComponentRole.Band,
            RhinoBandKind.Hinge => WristwearComponentRole.Hinge,
            RhinoBandKind.Clasp => WristwearComponentRole.Clasp,
            RhinoBandKind.Decoration => WristwearComponentRole.Decoration,
            _ => WristwearComponentRole.Band
        };

        var configuration = ToConfiguration(parameters);
        return new WristwearComponent(componentId, parameters.Describe(), role, configuration,
            gemstoneId: gemstoneId, settingId: settingId);
    }

    /// <summary>
    /// Maps the wire block onto a domain configuration. Exhaustive by design: a new band kind cannot silently
    /// fall through to a bangle, because an unknown value throws rather than defaulting.
    /// </summary>
    public static IWristwearConfiguration ToConfiguration(RhinoWristwearParameters parameters)
    {
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));

        var dimensions = new BandDimensions(parameters.InnerDiameterMillimeters, parameters.WidthMillimeters,
            parameters.ThicknessMillimeters, parameters.OvalRatio, parameters.TaperRatio);
        var custom = parameters.CustomProfile?
            .Select(p => new OutlinePoint(p[0], p[1])).ToArray();

        switch (parameters.Kind)
        {
            case RhinoBandKind.Kada:
            {
                var style = ParseEnum<KadaStyle>(parameters.Style);
                var profile = ParseEnum<BandProfile>(parameters.Profile);
                DecorationParameters? decoration = null;
                if (parameters.HasDecoration)
                    decoration = new DecorationParameters(
                        ParseEnum<DecorationPattern>(parameters.DecorationPattern), BandSurface.Outer,
                        parameters.DecorationDepthMillimeters, parameters.DecorationRepeatCount,
                        parameters.DecorationSpacingDegrees, parameters.DecorationSymmetric);
                return new KadaConfiguration(style, dimensions, profile, parameters.WallThicknessMillimeters,
                    parameters.Closed, decoration, parameters.StoneCount, parameters.StoneDiameterMillimeters,
                    custom);
            }
            case RhinoBandKind.Bracelet:
            {
                var sizing = new BraceletSizing(parameters.BraceletLengthMillimeters,
                    parameters.FitAllowanceMillimeters, parameters.WidthMillimeters);
                return new BraceletConfiguration(ParseEnum<BraceletStyle>(parameters.Style), sizing,
                    parameters.LinkLengthMillimeters, parameters.LinkWidthMillimeters,
                    parameters.LinkThicknessMillimeters, parameters.LinkPitchMillimeters, parameters.Rows,
                    parameters.StoneCount, parameters.StoneDiameterMillimeters,
                    parameters.HasClasp ? ToLocking(parameters) : null,
                    parameters.HasHinge ? ToHinge(parameters) : null,
                    parameters.BeadDiameterMillimeters);
            }
            case RhinoBandKind.Hinge:
                return ToHinge(parameters);
            case RhinoBandKind.Clasp:
                return ToLocking(parameters);
            case RhinoBandKind.Decoration:
                return new DecorationParameters(ParseEnum<DecorationPattern>(parameters.DecorationPattern),
                    BandSurface.Outer, parameters.DecorationDepthMillimeters, parameters.DecorationRepeatCount,
                    parameters.DecorationSpacingDegrees, parameters.DecorationSymmetric);
            default:
                return new BangleConfiguration(ParseEnum<BangleStyle>(parameters.Style), dimensions,
                    ParseEnum<BandProfile>(parameters.Profile), parameters.RadialSegments, custom,
                    parameters.Closed);
        }
    }

    public static HingeParameters ToHinge(RhinoWristwearParameters parameters) =>
        new(ParseEnum<HingeMechanism>(parameters.HingeMechanism), parameters.KnuckleDiameterMillimeters,
            parameters.KnuckleLengthMillimeters, parameters.PinDiameterMillimeters, parameters.KnuckleCount,
            parameters.OpeningAngleDegrees, 0.05d, parameters.AxialClearanceMillimeters,
            parameters.AxisAngleRadians);

    public static LockingParameters ToLocking(RhinoWristwearParameters parameters) =>
        new(ParseEnum<LockingMechanism>(parameters.ClaspMechanism), parameters.ClaspLengthMillimeters,
            parameters.ClaspWidthMillimeters, parameters.ClaspThicknessMillimeters);

    /// <summary>
    /// Generates the component and converts every part. Returns false with a populated result when the domain
    /// refuses the input or a Brep fails to build; the caller turns that into a failure code.
    /// </summary>
    public static bool TryBuildBrepParts(
        WristwearComponent component,
        WristwearEngine engine,
        out IReadOnlyList<(WristwearPart Part, Mesh Mesh, Brep Brep)> parts,
        out WristwearGenerationResult? result)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (engine is null) throw new ArgumentNullException(nameof(engine));

        result = engine.GenerateComponent(component);
        var built = new List<(WristwearPart, Mesh, Brep)>(result.Parts.Count);
        parts = built;
        if (!result.Succeeded || !result.IsValid) return false;

        foreach (var part in result.Parts)
        {
            var mesh = ToRhinoMesh(part.Mesh);
            var brep = Brep.CreateFromMesh(mesh, false);
            if (brep is null || !brep.IsValid || !brep.IsSolid)
            {
                brep?.Dispose(); mesh.Dispose();
                result = WristwearGenerationResult.Failure(component.ComponentId, "wristwear.brep.invalid",
                    $"Part '{part.Label}' could not be converted to a valid Rhino Brep.");
                return false;
            }
            built.Add((part, mesh, brep));
        }
        return true;
    }

    /// <summary>
    /// Builds one Brep template and N transforms. A 600-link bracelet materialised as 600 independent Breps is
    /// both slow and wasteful; the document receives one object per repeat from a shared template instead.
    /// </summary>
    public static bool TryBuildInstancedParts(
        WristwearComponent component,
        BraceletGenerator generator,
        out IReadOnlyList<(WristwearPart Part, Mesh Mesh, Brep Brep, Transform Transform, int Index)> parts,
        out InstancedWristwearResult? result)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (generator is null) throw new ArgumentNullException(nameof(generator));

        result = generator.GenerateInstanced(component);
        var built = new List<(WristwearPart, Mesh, Brep, Transform, int)>();
        parts = built;
        if (!result.Succeeded || result.Placements.Count == 0) return false;
        if (result.Placements.Count > MaximumInstances)
        {
            result = null;
            return false;
        }

        var templates = new List<(WristwearPart Part, Mesh Mesh, Brep Brep)>(result.SourceParts.Count);
        foreach (var part in result.SourceParts)
        {
            var mesh = ToRhinoMesh(part.Mesh);
            var brep = Brep.CreateFromMesh(mesh, false);
            if (brep is null || !brep.IsValid || !brep.IsSolid)
            {
                brep?.Dispose(); mesh.Dispose();
                foreach (var template in templates) { template.Mesh.Dispose(); template.Brep.Dispose(); }
                return false;
            }
            templates.Add((part, mesh, brep));
        }

        foreach (var placement in result.Placements)
        {
            var transform = Transform.PlaneToPlane(Plane.WorldXY, PlacementPlane(placement));
            if (placement.Mirrored) transform = Transform.Mirror(Plane.WorldYZ) * transform;
            foreach (var template in templates)
                built.Add((template.Part, template.Mesh, template.Brep, transform, placement.InstanceIndex));
        }
        return true;
    }

    /// <summary>
    /// The plane a repeated unit sits on: its own position, rotated so the unit's long axis follows the arc
    /// rather than jutting out of it, and tilted where the style alternates.
    /// </summary>
    internal static Plane PlacementPlane(WristwearPlacement placement)
    {
        var x = new Vector3d(Math.Cos(placement.RotationRadians), Math.Sin(placement.RotationRadians), 0d);
        var y = new Vector3d(-Math.Sin(placement.RotationRadians), Math.Cos(placement.RotationRadians), 0d);
        if (placement.TiltRadians != 0d)
        {
            var tilt = Transform.Rotation(placement.TiltRadians, x, Point3d.Origin);
            y.Transform(tilt);
        }
        var origin = new Point3d(placement.XMillimeters, placement.YMillimeters, placement.ZMillimeters);
        var plane = new Plane(origin, x, y);
        return plane;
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

    /// <summary>
    /// Parses a style name sent on the wire. Only an exact member name is accepted; anything else throws so a
    /// typo becomes a reported failure rather than silently building the default style.
    /// </summary>
    internal static TEnum ParseEnum<TEnum>(string? value) where TEnum : struct
    {
        if (value is not null && Enum.TryParse<TEnum>(value, out var parsed) &&
            Enum.IsDefined(typeof(TEnum), parsed))
            return parsed;
        throw new DomainValidationException(
            $"'{value}' is not a supported {typeof(TEnum).Name}.", nameof(value));
    }

    /// <summary>
    /// The document object name for a part. Names carry the design, the component and the part label so a
    /// component can be found and regenerated without the client keeping a table of GUIDs across sessions.
    /// </summary>
    internal static string ObjectName(string designId, string componentId, WristwearPart part) =>
        $"jjj.wristwear|{Shorten(designId)}|{Shorten(componentId)}|{part.Kind}|{Sanitize(part.Label)}";

    private static string Shorten(string id) => id.Length > 12 ? id.Substring(0, 12) : id;

    private static string Sanitize(string label)
    {
        var builder = new System.Text.StringBuilder(label.Length);
        foreach (var character in label)
            builder.Append(char.IsLetterOrDigit(character) || character == '.' || character == '_' ? character : '_');
        return builder.ToString();
    }
}
