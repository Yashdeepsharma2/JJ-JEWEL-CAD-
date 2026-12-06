using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
public sealed class NativeBraceletCommandTests
{
    private static NativeBraceletDimensions D => new(180, 12, 5, 5, 3, 1.2, 4.2);
    [Fact] public void LinkBraceletUsesExplicitDimensionsAndNoMechanisms()
    {
        var wire = NativeBraceletCommandCompiler.Compile(D);
        Assert.Null(wire.Validate()); Assert.Equal(RhinoBandKind.Bracelet, wire.Kind); Assert.Equal("Link", wire.Style);
        Assert.Equal(168 / Math.PI, wire.InnerDiameterMillimeters, 10);
        Assert.Equal(4.2, wire.LinkPitchMillimeters); Assert.False(wire.HasClasp); Assert.False(wire.HasHinge); Assert.Equal(0, wire.StoneCount);
    }
    [Fact] public void NonFiniteLengthRejects() => Assert.Throws<DomainValidationException>(() => NativeBraceletCommandCompiler.Compile(D with { LengthMm = double.NaN }));
    [Fact] public void OverlappingPitchRejects() => Assert.Throws<DomainValidationException>(() => NativeBraceletCommandCompiler.Compile(D with { LinkPitchMm = 0.1 }));
    [Fact] public void ExcessiveAllowanceRejects() => Assert.Throws<DomainValidationException>(() => NativeBraceletCommandCompiler.Compile(D with { FitAllowanceMm = 200 }));
    [Fact] public void NoImplicitStoneCreation() => Assert.Null(NativeBraceletCommandCompiler.Compile(D).GemstoneId);
}
