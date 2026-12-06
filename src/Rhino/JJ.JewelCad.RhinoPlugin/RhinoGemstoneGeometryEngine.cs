using System.Globalization;
using JJ.JewelCad.Application.Geometry;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Builds a genuine Rhino gemstone solid from the host-independent topology engine: the domain mesh is
/// converted to a Rhino Mesh, welded, and converted to a closed Brep (<see cref="Brep.CreateFromMesh(Mesh, bool)"/>).
/// Volume is derived from the closed mesh (divergence theorem) so the carat estimate is based on the exact
/// generated solid rather than a bounding box. Nothing here has been executed against a Rhino 8 host.
/// </summary>
internal static class RhinoGemstoneGeometryEngine
{
    /// <summary>
    /// Converts the wire payload to a domain definition, builds the mesh, and returns the Rhino Brep.
    /// Returns null with populated <paramref name="validation"/> when anything fails.
    /// </summary>
    public static GemstoneBuildResult? Create(
        RhinoGemstoneDefinitionParameters parameters,
        double documentTolerance,
        out GeometryValidationResult validation)
    {
        validation = GeometryValidationResult.Valid;
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));

        var wireError = parameters.Validate();
        if (wireError is not null)
        {
            validation = new GeometryValidationResult(new[]
            {
                new GeometryValidationIssue("gemstone.payload.invalid", wireError, GeometryValidationSeverity.Error)
            });
            return null;
        }

        GemstoneDefinition definition;
        try
        {
            definition = ToDefinition(parameters);
        }
        catch (DomainValidationException exception)
        {
            validation = new GeometryValidationResult(new[]
            {
                new GeometryValidationIssue("gemstone.definition.invalid", exception.Message, GeometryValidationSeverity.Error)
            });
            return null;
        }

        var mesh = GemstoneMeshBuilder.Build(definition, out validation);
        if (mesh is null) return null;

        var volume = mesh.VolumeCubicMillimeters();
        var rhinoMesh = ToRhinoMesh(mesh);
        try
        {
            rhinoMesh.Normals.ComputeNormals();
            rhinoMesh.Compact();
            // Weld at the document's own absolute tolerance so the mesh and the Brep agree on coincidence;
            // the topology engine already emits shared vertices, so this only removes numeric drift.
            var weldTolerance = documentTolerance > 0d ? documentTolerance : 1e-6d;
            rhinoMesh.Weld(weldTolerance);
            if (!rhinoMesh.IsClosed)
            {
                validation = new GeometryValidationResult(new[]
                {
                    new GeometryValidationIssue("gemstone.mesh.open", "The converted Rhino mesh is not closed; a solid cannot be built.", GeometryValidationSeverity.Error)
                });
                return null;
            }

            var brep = Brep.CreateFromMesh(rhinoMesh, false);
            if (brep is null || !brep.IsValid || !brep.IsSolid)
            {
                validation = new GeometryValidationResult(new[]
                {
                    new GeometryValidationIssue("gemstone.brep.invalid", "Rhino could not build a valid closed solid from the gemstone mesh.", GeometryValidationSeverity.Error)
                });
                return null;
            }

            return new GemstoneBuildResult(definition, brep, volume, rhinoMesh.Vertices.Count, rhinoMesh.Faces.Count);
        }
        finally
        {
            rhinoMesh.Dispose();
        }
    }

    /// <summary>Converts the domain mesh into a Rhino Mesh (one shared vertex per mesh vertex, one face per triangle).</summary>
    internal static Mesh ToRhinoMesh(GemstoneMesh mesh)
    {
        var rhinoMesh = new Mesh();
        foreach (var vertex in mesh.Vertices)
            rhinoMesh.Vertices.Add(vertex.X, vertex.Y, vertex.Z);
        var indices = mesh.TriangleIndices;
        for (var index = 0; index < indices.Count; index += 3)
            rhinoMesh.Faces.AddFace(indices[index], indices[index + 1], indices[index + 2]);
        return rhinoMesh;
    }

    /// <summary>Maps the closed wire payload onto the domain definition. Throws only for semantically impossible input (already validated).</summary>
    internal static GemstoneDefinition ToDefinition(RhinoGemstoneDefinitionParameters parameters)
    {
        var facets = new FacetArrangement(
            parameters.CutParameters.Facets.MainFacetCount,
            parameters.CutParameters.Facets.StarFacetCount,
            parameters.CutParameters.Facets.BezelFacetCount,
            parameters.CutParameters.Facets.UpperGirdleFacetCount,
            parameters.CutParameters.Facets.LowerGirdleFacetCount,
            parameters.CutParameters.Facets.CuletFacetCount);
        var cutParameters = new GemstoneCutParameters(
            parameters.CutParameters.TablePercentage,
            parameters.CutParameters.CrownHeightPercentage,
            parameters.CutParameters.CrownAngleDegrees,
            parameters.CutParameters.PavilionDepthPercentage,
            parameters.CutParameters.PavilionAngleDegrees,
            parameters.CutParameters.GirdleThicknessPercentage,
            parameters.CutParameters.CuletPercentage,
            facets);
        var dimensions = GemstoneDimensions.FromMillimeters(
            parameters.LengthMillimeters, parameters.WidthMillimeters, parameters.HeightMillimeters);
        IReadOnlyList<OutlinePoint>? outline = null;
        if (parameters.Shape == RhinoGemstoneShapeKind.Custom)
        {
            outline = new List<OutlinePoint>(parameters.CustomOutlineX!.Length);
            for (var index = 0; index < parameters.CustomOutlineX.Length; index++)
                ((List<OutlinePoint>)outline).Add(new OutlinePoint(parameters.CustomOutlineX[index], parameters.CustomOutlineY![index]));
            outline = GemstoneOutline.ValidateCustom(outline);
        }

        return GemstoneDefinition.Create(
            parameters.DisplayName,
            MapCategory(parameters.Category),
            MapShape(parameters.Shape),
            MapCut(parameters.Cut),
            dimensions,
            cutParameters,
            parameters.MaterialPresetId,
            outline);
    }

    internal static GemstoneCategory MapCategory(RhinoGemstoneCategoryKind kind) => kind switch
    {
        RhinoGemstoneCategoryKind.Diamond => GemstoneCategory.Diamond,
        RhinoGemstoneCategoryKind.Ruby => GemstoneCategory.Ruby,
        RhinoGemstoneCategoryKind.Sapphire => GemstoneCategory.Sapphire,
        RhinoGemstoneCategoryKind.Emerald => GemstoneCategory.Emerald,
        RhinoGemstoneCategoryKind.Amethyst => GemstoneCategory.Amethyst,
        RhinoGemstoneCategoryKind.Topaz => GemstoneCategory.Topaz,
        RhinoGemstoneCategoryKind.Garnet => GemstoneCategory.Garnet,
        RhinoGemstoneCategoryKind.Aquamarine => GemstoneCategory.Aquamarine,
        RhinoGemstoneCategoryKind.Tourmaline => GemstoneCategory.Tourmaline,
        _ => GemstoneCategory.Other
    };

    internal static GemstoneShape MapShape(RhinoGemstoneShapeKind kind) => kind switch
    {
        RhinoGemstoneShapeKind.Round => GemstoneShape.Round,
        RhinoGemstoneShapeKind.Oval => GemstoneShape.Oval,
        RhinoGemstoneShapeKind.Princess => GemstoneShape.Princess,
        RhinoGemstoneShapeKind.Emerald => GemstoneShape.Emerald,
        RhinoGemstoneShapeKind.Asscher => GemstoneShape.Asscher,
        RhinoGemstoneShapeKind.Radiant => GemstoneShape.Radiant,
        RhinoGemstoneShapeKind.Baguette => GemstoneShape.Baguette,
        RhinoGemstoneShapeKind.Marquise => GemstoneShape.Marquise,
        RhinoGemstoneShapeKind.Pear => GemstoneShape.Pear,
        RhinoGemstoneShapeKind.Cushion => GemstoneShape.Cushion,
        RhinoGemstoneShapeKind.Heart => GemstoneShape.Heart,
        RhinoGemstoneShapeKind.Trillion => GemstoneShape.Trillion,
        RhinoGemstoneShapeKind.Hexagonal => GemstoneShape.Hexagonal,
        RhinoGemstoneShapeKind.Octagonal => GemstoneShape.Octagonal,
        _ => GemstoneShape.Custom
    };

    internal static GemstoneCut MapCut(RhinoGemstoneCutKind kind) => kind switch
    {
        RhinoGemstoneCutKind.StepCut => GemstoneCut.StepCut,
        RhinoGemstoneCutKind.MixedCut => GemstoneCut.MixedCut,
        RhinoGemstoneCutKind.RoseCut => GemstoneCut.RoseCut,
        RhinoGemstoneCutKind.SingleCut => GemstoneCut.SingleCut,
        RhinoGemstoneCutKind.Cabochon => GemstoneCut.Cabochon,
        _ => GemstoneCut.RoundBrilliant
    };

    /// <summary>Wire-side canonical numbers: round-trippable, invariant culture (used in fingerprints only).</summary>
    internal static string Canonical(RhinoGemstoneDefinitionParameters parameters)
    {
        var cut = parameters.CutParameters;
        var facets = cut.Facets;
        return string.Join("|",
            parameters.Category.ToString(),
            parameters.Shape.ToString(),
            parameters.Cut.ToString(),
            parameters.DisplayName,
            parameters.LengthMillimeters.ToString("R", CultureInfo.InvariantCulture),
            parameters.WidthMillimeters.ToString("R", CultureInfo.InvariantCulture),
            parameters.HeightMillimeters.ToString("R", CultureInfo.InvariantCulture),
            cut.TablePercentage.ToString("R", CultureInfo.InvariantCulture),
            cut.CrownHeightPercentage.ToString("R", CultureInfo.InvariantCulture),
            cut.CrownAngleDegrees.ToString("R", CultureInfo.InvariantCulture),
            cut.PavilionDepthPercentage.ToString("R", CultureInfo.InvariantCulture),
            cut.PavilionAngleDegrees.ToString("R", CultureInfo.InvariantCulture),
            cut.GirdleThicknessPercentage.ToString("R", CultureInfo.InvariantCulture),
            cut.CuletPercentage.ToString("R", CultureInfo.InvariantCulture),
            facets.MainFacetCount.ToString(CultureInfo.InvariantCulture),
            facets.StarFacetCount.ToString(CultureInfo.InvariantCulture),
            facets.BezelFacetCount.ToString(CultureInfo.InvariantCulture),
            facets.UpperGirdleFacetCount.ToString(CultureInfo.InvariantCulture),
            facets.LowerGirdleFacetCount.ToString(CultureInfo.InvariantCulture),
            facets.CuletFacetCount.ToString(CultureInfo.InvariantCulture),
            parameters.MaterialPresetId ?? string.Empty,
            parameters.CustomOutlineX is null ? "0" : parameters.CustomOutlineX.Length.ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>Everything the command service needs from one successful geometry build.</summary>
internal sealed class GemstoneBuildResult : IDisposable
{
    public GemstoneBuildResult(GemstoneDefinition definition, Brep brep, double volumeCubicMillimeters, int vertexCount, int faceCount)
    {
        Definition = definition;
        Brep = brep;
        VolumeCubicMillimeters = volumeCubicMillimeters;
        VertexCount = vertexCount;
        FaceCount = faceCount;
    }

    public GemstoneDefinition Definition { get; }
    public Brep Brep { get; }
    public void Dispose() => Brep.Dispose();
    public double VolumeCubicMillimeters { get; }
    public int VertexCount { get; }
    public int FaceCount { get; }
}
