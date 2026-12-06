using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Contracts.Cad;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

public sealed class GemstoneEditingTests
{
    [Fact] public void DimensionEditPreservesShapeCutAndMetadataAndIncrementsVersion()
    {
        var original = NativeGemstoneCommandCompiler.Compile(RhinoGemstoneShapeKind.Oval, RhinoGemstoneCutKind.MixedCut, 8, 6, 60);
        var edited = NativeGemstoneCommandCompiler.EditDimensions(original, 9, 7, 60);
        Assert.Equal(original.Shape, edited.Shape); Assert.Equal(original.Cut, edited.Cut);
        Assert.Equal(original.Category, edited.Category); Assert.Equal(original.DisplayName, edited.DisplayName);
        Assert.Equal(original.MaterialPresetId, edited.MaterialPresetId); Assert.Equal(original.ParameterVersion + 1, edited.ParameterVersion);
        Assert.Equal(9, edited.LengthMillimeters); Assert.InRange(Math.Abs(edited.HeightMillimeters - 4.8), 0, 0.000001);
        Assert.Null(edited.Validate());
    }
    [Theory] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)] [InlineData(-1)] [InlineData(1000)]
    public void InvalidDimensionsReject(double width)
    {
        var original = NativeGemstoneCommandCompiler.Compile(RhinoGemstoneShapeKind.Oval, RhinoGemstoneCutKind.MixedCut, 8, 6, 60);
        Assert.ThrowsAny<ArgumentException>(() => NativeGemstoneCommandCompiler.EditDimensions(original, 8, width, 60));
    }
    [Theory] [InlineData(0, 0, 0, 0)] [InlineData(100, -100, 20, 180)]
    public void SupportedPoseIsBounded(double x, double y, double z, double angle) => Assert.Null(new RhinoGemstonePose(x, y, z, angle).Validate());
    [Theory] [InlineData(double.NaN, 0)] [InlineData(101, 0)] [InlineData(0, 181)] [InlineData(double.PositiveInfinity, 0)]
    public void InvalidPoseIsRejected(double x, double angle) => Assert.NotNull(new RhinoGemstonePose(x, 0, 0, angle).Validate());
    [Fact] public void EditAndPlacementRequireManagedStoneSelection()
    {
        foreach (var id in new[] { NativeCadCommandId.EditGemstoneDimensions, NativeCadCommandId.PlaceGemstone })
        {
            Assert.NotNull(NativeCadCommandCatalog.UnavailableReason(id, true, "RingBand", true));
            Assert.Null(NativeCadCommandCatalog.UnavailableReason(id, true, "AdvancedGemstone", true));
        }
    }
}
