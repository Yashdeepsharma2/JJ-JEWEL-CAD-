using JJ.JewelCad.Application.Geometry;
using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

/// <summary>
/// Topology-engine invariants. These assertions are authored against the pure algorithm and have not been
/// executed here (no .NET SDK in this environment); they encode the closure/winding/volume rules the engine
/// must satisfy before the Rhino bridge will ever be allowed to build a solid.
/// </summary>
public sealed class GemstoneMeshBuilderTests
{
    public static TheoryData<GemstoneShape, GemstoneCut> ShapeCutMatrix => new()
    {
        { GemstoneShape.Round, GemstoneCut.RoundBrilliant },
        { GemstoneShape.Oval, GemstoneCut.RoundBrilliant },
        { GemstoneShape.Princess, GemstoneCut.StepCut },
        { GemstoneShape.Emerald, GemstoneCut.StepCut },
        { GemstoneShape.Asscher, GemstoneCut.StepCut },
        { GemstoneShape.Baguette, GemstoneCut.StepCut },
        { GemstoneShape.Marquise, GemstoneCut.MixedCut },
        { GemstoneShape.Pear, GemstoneCut.MixedCut },
        { GemstoneShape.Cushion, GemstoneCut.RoundBrilliant },
        { GemstoneShape.Heart, GemstoneCut.RoundBrilliant },
        { GemstoneShape.Trillion, GemstoneCut.SingleCut },
        { GemstoneShape.Hexagonal, GemstoneCut.StepCut },
        { GemstoneShape.Octagonal, GemstoneCut.StepCut },
        { GemstoneShape.Round, GemstoneCut.Cabochon },
        { GemstoneShape.Round, GemstoneCut.RoseCut }
    };

    [Theory]
    [MemberData(nameof(ShapeCutMatrix))]
    public void Build_ProducesAClosedPositiveVolumeManifold(GemstoneShape shape, GemstoneCut cut)
    {
        var definition = BuildDefinition(shape, cut);
        var mesh = GemstoneMeshBuilder.Build(definition, out var validation);

        Assert.NotNull(mesh);
        Assert.True(validation.IsValid, string.Join(" | ", validation.Errors.Select(error => error.Code)));
        Assert.True(mesh!.IsClosedManifold());
        Assert.True(mesh.HasNoDegenerateTriangles());
        Assert.True(mesh.VolumeCubicMillimeters() > 0d);
        Assert.True(mesh.TriangleCount >= 4);
    }

    [Fact]
    public void Build_AcceptsTheDomainDefaultDimensions()
    {
        // The catalogue/library path builds definitions with the cut profile's default depth, which must
        // always satisfy domain validation; this guards against a profile default drifting out of range.
        var definition = BuildDefinition(GemstoneShape.Round, GemstoneCut.RoundBrilliant);
        Assert.True(definition.Validate().IsValid);
    }

    [Fact]
    public void Build_RespectsTheDeclaredGirdleEnvelope()
    {
        var definition = BuildDefinition(GemstoneShape.Round, GemstoneCut.RoundBrilliant);
        var mesh = GemstoneMeshBuilder.Build(definition, out var validation);
        Assert.NotNull(mesh);
        Assert.True(validation.IsValid);

        var bounds = mesh!.Bounds();
        Assert.Equal(0d, bounds.MinX, 2);
        Assert.Equal(0d, bounds.MaxX, 2);
        var width = bounds.MaxX - bounds.MinX;
        Assert.InRange(width, definition.Dimensions.LengthMillimeters - 0.05d, definition.Dimensions.LengthMillimeters + 0.05d);
    }

    [Fact]
    public void Build_RefusesADefinitionThatFailsDomainValidation()
    {
        var invalid = BuildDefinition(GemstoneShape.Round, GemstoneCut.RoundBrilliant) with
        {
            CutParameters = new GemstoneCutParameters(90d, 15d, 34.5d, 43d, 40.8d, 3d, 0d, FacetArrangement.RoundBrilliantDefault)
        };
        var mesh = GemstoneMeshBuilder.Build(invalid, out var validation);
        Assert.Null(mesh);
        Assert.False(validation.IsValid);
        Assert.Contains(validation.Errors, error => error.Code == "gemstone.cut.table_out_of_range");
    }

    [Fact]
    public void Build_DeepeningThePavilionIncreasesTheSolidVolume()
    {
        // Depth comes from the cut envelope, so the declared height is derived per variant rather than
        // copied; otherwise the height-versus-depth warning would (correctly) reject the deeper stone.
        var shallow = BuildDefinition(GemstoneShape.Round, GemstoneCut.RoundBrilliant);
        var deeperParameters = new GemstoneCutParameters(57d, 15d, 34.5d, 48d, 40.8d, 3d, 0d, FacetArrangement.RoundBrilliantDefault);
        var deep = shallow with
        {
            CutParameters = deeperParameters,
            Dimensions = DeriveDimensions(shallow.Dimensions.LengthMillimeters, shallow.Dimensions.WidthMillimeters, deeperParameters)
        };

        var shallowMesh = GemstoneMeshBuilder.Build(shallow, out var shallowValidation);
        var deepMesh = GemstoneMeshBuilder.Build(deep, out var deepValidation);

        Assert.NotNull(shallowMesh);
        Assert.NotNull(deepMesh);
        Assert.True(shallowValidation.IsValid);
        Assert.True(deepValidation.IsValid);
        Assert.True(deepMesh!.VolumeCubicMillimeters() > shallowMesh!.VolumeCubicMillimeters());
    }

    [Fact]
    public void CaratEstimate_FromMeasuredVolume_UsesDensityAndFlagsApproximation()
    {
        var dimensions = GemstoneDimensions.FromMillimeters(6.5d, 6.5d, 3.95d);
        var estimate = GemstoneCaratCalculator.FromGeometryVolume(153.5d, GemstoneCategory.Diamond, dimensions);

        Assert.Equal(CaratEstimateMethod.GeometryVolume, estimate.Method);
        Assert.Equal(3.52d, estimate.DensityGramsPerCubicCentimeter, 3);
        Assert.True(estimate.IsApproximation);
        Assert.Equal(153.5d / 1000d * 3.52d / 0.2d, estimate.WeightCarats, 6);
        Assert.Contains(estimate.Warnings, warning => warning.Contains("Not a gemological certification", StringComparison.Ordinal));
    }

    [Fact]
    public void CaratEstimate_UserDensityWithoutSource_IsRefused()
    {
        var dimensions = GemstoneDimensions.FromMillimeters(6.5d, 6.5d, 3.95d);
        Assert.Throws<DomainValidationException>(() =>
            GemstoneCaratCalculator.FromGeometryVolume(153.5d, GemstoneCategory.Diamond, dimensions, userDensityGramsPerCubicCentimeter: 3.51d));
    }

    private static GemstoneDefinition BuildDefinition(GemstoneShape shape, GemstoneCut cut)
    {
        var length = 6.5d;
        var width = shape switch
        {
            GemstoneShape.Round => 6.5d,
            GemstoneShape.Princess => 6.4d,
            GemstoneShape.Asscher => 6.4d,
            GemstoneShape.Baguette => 6.4d,
            _ => 4.6d
        };
        var cutParameters = GemstoneCutProfiles.For(cut).CreateDefaults();
        var dimensions = DeriveDimensions(length, width, cutParameters);
        return GemstoneDefinition.Create(
            $"{shape} {cut} test stone",
            GemstoneCategory.Diamond,
            shape,
            cut,
            dimensions,
            cutParameters);
    }

    private static GemstoneDimensions DeriveDimensions(double length, double width, GemstoneCutParameters cutParameters) =>
        GemstoneDimensions.FromMillimeters(length, width, cutParameters.TotalDepthPercentage / 100d * (length + width) / 2d);
}
