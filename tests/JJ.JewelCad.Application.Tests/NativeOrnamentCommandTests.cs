using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
/// <summary>Pure typed recipe tests, not live geometry.</summary>
public sealed class NativeOrnamentCommandTests
{
    private static NativeOrnamentDimensions Dimensions => new(10, 10, 1.5, 0.8, 0.3, 10, 12, 4, 0.8, 400, 5, 3, 0.8, 4);
    [Theory] [InlineData(NativeOrnamentKind.Stud)] [InlineData(NativeOrnamentKind.Drop)]
    [InlineData(NativeOrnamentKind.Hoop)] [InlineData(NativeOrnamentKind.Dangle)]
    [InlineData(NativeOrnamentKind.Huggie)] [InlineData(NativeOrnamentKind.EarCuff)] [InlineData(NativeOrnamentKind.FloralPendant)]
    [InlineData(NativeOrnamentKind.BoxNecklace)] [InlineData(NativeOrnamentKind.RopeNecklace)]
    [InlineData(NativeOrnamentKind.CurbNecklace)] [InlineData(NativeOrnamentKind.SnakeNecklace)]
    [InlineData(NativeOrnamentKind.GeometricPendant)] [InlineData(NativeOrnamentKind.CableNecklace)]
    public void BoundedRecipesValidateWithoutExecuting(NativeOrnamentKind kind)
    {
        var parameters = NativeOrnamentCommandCompiler.Compile(kind, Dimensions);
        Assert.Null(parameters.Validate()); Assert.Equal(RhinoOrnamentSide.Centre, parameters.Side);
        Assert.Equal(1, (parameters.Earring is null ? 0 : 1) + (parameters.Pendant is null ? 0 : 1) + (parameters.Necklace is null ? 0 : 1));
    }
    [Fact] public void StudHasNoImplicitStonesOrBack()
    {
        var p = NativeOrnamentCommandCompiler.Compile(NativeOrnamentKind.Stud, Dimensions);
        Assert.Equal(0, p.Earring!.StoneCount); Assert.Equal(RhinoEarringBackStyle.None, p.Earring.BackStyle);
    }
    [Fact] public void CircularStudCannotSilentlyShrinkHeight() => Assert.Throws<DomainValidationException>(() =>
        NativeOrnamentCommandCompiler.Compile(NativeOrnamentKind.Stud, Dimensions with { HeightMm = 20 }));
    [Fact] public void ChainDoesNotInventClasp() => Assert.False(NativeOrnamentCommandCompiler.Compile(NativeOrnamentKind.CableNecklace, Dimensions).Necklace!.AddClasp);
    [Fact] public void ChainBudgetCannotSilentlyTruncate() => Assert.Throws<DomainValidationException>(() =>
        NativeOrnamentCommandCompiler.Compile(NativeOrnamentKind.CableNecklace, Dimensions with { ChainLengthMm = 2000, LinkPitchMm = 2 }));
    [Fact] public void NonFiniteInputRejects() => Assert.Throws<DomainValidationException>(() =>
        NativeOrnamentCommandCompiler.Compile(NativeOrnamentKind.Drop, Dimensions with { WidthMm = double.NaN }));
    [Fact] public void UnknownFamilyRejects() => Assert.Throws<DomainValidationException>(() =>
        NativeOrnamentCommandCompiler.Compile((NativeOrnamentKind)999, Dimensions));
}
