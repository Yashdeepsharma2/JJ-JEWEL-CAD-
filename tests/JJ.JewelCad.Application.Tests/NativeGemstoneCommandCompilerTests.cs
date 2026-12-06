using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

public sealed class NativeGemstoneCommandCompilerTests
{
    [Fact] public void ShapesAreUniqueAndCustomIsNotSilentlyApproximated()
    {
        Assert.Equal(14, NativeGemstoneCommandCompiler.Shapes.Count);
        Assert.Equal(14, NativeGemstoneCommandCompiler.Shapes.Distinct().Count());
        Assert.DoesNotContain(RhinoGemstoneShapeKind.Custom, NativeGemstoneCommandCompiler.Shapes);
        Assert.ThrowsAny<ArgumentException>(() => Compile(RhinoGemstoneShapeKind.Custom));
        Assert.ThrowsAny<ArgumentException>(() => Compile((RhinoGemstoneShapeKind)999));
    }
    [Theory]
    [InlineData(RhinoGemstoneShapeKind.Oval)] [InlineData(RhinoGemstoneShapeKind.Pear)]
    [InlineData(RhinoGemstoneShapeKind.Marquise)] [InlineData(RhinoGemstoneShapeKind.Emerald)]
    [InlineData(RhinoGemstoneShapeKind.Cushion)] [InlineData(RhinoGemstoneShapeKind.Radiant)]
    [InlineData(RhinoGemstoneShapeKind.Heart)]
    public void NonRoundShapesPreserveNamedShapeAndTypedDimensions(RhinoGemstoneShapeKind shape)
    {
        var result = Compile(shape);
        Assert.Equal(shape, result.Shape); Assert.Null(result.Validate());
        Assert.Equal(8, result.LengthMillimeters); Assert.Equal(6, result.WidthMillimeters);
        Assert.InRange(Math.Abs(result.HeightMillimeters - 4.2), 0, 0.000001);
    }
    [Theory]
    [InlineData(-1)] [InlineData(0)] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)] [InlineData(31)]
    public void InvalidDimensionsReject(double length) => Assert.ThrowsAny<ArgumentException>(() =>
        NativeGemstoneCommandCompiler.Compile(RhinoGemstoneShapeKind.Oval, RhinoGemstoneCutKind.MixedCut, length, 6, 60));
    [Fact] public void SquareShapesRejectUnequalDimensions() => Assert.ThrowsAny<ArgumentException>(() => Compile(RhinoGemstoneShapeKind.Princess));
    [Fact] public void RoundBrilliantCompilesWithDerivedHeight()
    {
        var p = NativeGemstoneCommandCompiler.Compile(RhinoGemstoneShapeKind.Round, RhinoGemstoneCutKind.RoundBrilliant, 6, 6, 61);
        Assert.InRange(Math.Abs(p.HeightMillimeters - 3.66), 0, 0.000001);
        Assert.Equal(43, p.CutParameters.PavilionDepthPercentage);
    }
    [Theory] [InlineData(RhinoGemstoneCutKind.RoseCut)] [InlineData(RhinoGemstoneCutKind.Cabochon)]
    public void CrownBaseFamiliesRetainTheirDomainDefaults(RhinoGemstoneCutKind cut)
    {
        var depth = NativeGemstoneCommandCompiler.DefaultDepthPercentage(cut);
        Assert.Null(NativeGemstoneCommandCompiler.Compile(RhinoGemstoneShapeKind.Oval, cut, 8, 6, depth).Validate());
        Assert.ThrowsAny<ArgumentException>(() => NativeGemstoneCommandCompiler.Compile(RhinoGemstoneShapeKind.Oval, cut, 8, 6, depth + 1));
    }
    [Fact] public void OutOfFamilyProportionsReject() => Assert.ThrowsAny<ArgumentException>(() =>
        NativeGemstoneCommandCompiler.Compile(RhinoGemstoneShapeKind.Oval, RhinoGemstoneCutKind.MixedCut, 8, 6, 5));
    private static RhinoGemstoneDefinitionParameters Compile(RhinoGemstoneShapeKind shape) =>
        NativeGemstoneCommandCompiler.Compile(shape, RhinoGemstoneCutKind.MixedCut, 8, 6, 60);
}
