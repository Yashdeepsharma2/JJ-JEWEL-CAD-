using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

public sealed class NativeSettingCommandCompilerTests
{
    private static GemstoneDefinition Stone() => GemstoneDefinition.Create("Test stone", GemstoneCategory.Other,
        GemstoneShape.Round, GemstoneCut.RoundBrilliant, GemstoneDimensions.FromMillimeters(6, 6, 3.66));
    [Theory] [InlineData(3)] [InlineData(4)] [InlineData(6)] [InlineData(8)]
    public void ProngRequestsPreserveStoneIdentityAndSeatInputs(int count)
    {
        var stone = Stone();
        var payload = Prong(stone, count);
        Assert.Null(payload.Validate()); Assert.Equal(RhinoSettingCategory.Prong, payload.Category);
        Assert.Equal(stone.Id, payload.Stone.GemstoneId); Assert.Equal(count, payload.Prong!.ProngCount);
        Assert.Equal(0.6, payload.SeatDepthMillimeters); Assert.Null(payload.Bezel);
        Assert.Equal(payload.Stone.OutlineX.Length, payload.Stone.OutlineY.Length);
        Assert.True(payload.Stone.OutlineX.Length >= 8);
    }
    [Theory] [InlineData(0)] [InlineData(2)] [InlineData(5)] [InlineData(100000)]
    public void UnsupportedCountsReject(int count) => Assert.ThrowsAny<ArgumentException>(() => Prong(Stone(), count));
    [Theory] [InlineData(-1)] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)] [InlineData(50)]
    public void InvalidProngDimensionsReject(double diameter) => Assert.ThrowsAny<ArgumentException>(() =>
        NativeProngCommandCompiler.Compile(Stone(), 6, diameter, 1.1, 2.4, 0.6, 0.3, 0.05, 0.25, 0.45, true, false));
    [Fact] public void MissingStoneIdentityRejects() => Assert.ThrowsAny<ArgumentException>(() => Prong(Stone() with { Id = "" }, 6));
    [Fact] public void FullBezelUsesCorrectUnionAndClearance()
    {
        var stone = Stone(); var payload = Bezel(stone);
        Assert.Null(payload.Validate()); Assert.Equal(RhinoSettingCategory.Bezel, payload.Category);
        Assert.Null(payload.Prong); Assert.Equal(RhinoSettingBezelStyle.Full, payload.Bezel!.Style);
        Assert.Equal(360, payload.Bezel.ArcDegrees); Assert.Equal(stone.Id, payload.Stone.GemstoneId);
        Assert.Equal(0.05, payload.ClearanceMillimeters); Assert.Equal(0.02, payload.ToleranceMillimeters);
    }
    [Fact] public void BezelRimMustBeLowerThanHeight() => Assert.ThrowsAny<ArgumentException>(() =>
        NativeBezelCommandCompiler.Compile(Stone(), 0.85, 0.4, 0.8, 0.7, 0.05, 0.35, 0.05));
    [Fact] public void SharedMapperPreservesOutlineAndConfiguration()
    {
        var stone = Stone();
        var definition = SettingDefinition.Create("Test", SettingStoneReference.FromGemstone(stone), ProngSettingConfiguration.Default);
        var wire = SettingContractMapper.ToContract(definition);
        Assert.Equal(definition.Stone.StoneSignature, wire.Stone.StoneSignature);
        Assert.Equal(definition.Stone.Outline.Select(p => p.X), wire.Stone.OutlineX);
        Assert.Equal(4, wire.Prong!.ProngCount);
    }
    [Fact] public void ExplicitLayoutSurvivesTypedTransportRoundtrip()
    {
        var wire = NativeProngCommandCompiler.Compile(Stone(), 6, 0.8, 1.1, 2.4, 0.6, 0.3, 0.05, 0.25, 0.45,
            true, false, ProngLayout.SixSidePairs);
        Assert.Equal(RhinoProngLayout.SixSidePairs, wire.Prong!.Layout);
        var json = System.Text.Json.JsonSerializer.Serialize(wire);
        var roundtrip = System.Text.Json.JsonSerializer.Deserialize<RhinoSettingParameters>(json);
        Assert.NotNull(roundtrip); Assert.Null(roundtrip!.Validate());
        Assert.Equal(RhinoProngLayout.SixSidePairs, roundtrip.Prong!.Layout);
    }
    [Fact] public void SidePairsWithFourProngsRejects() => Assert.ThrowsAny<ArgumentException>(() =>
        NativeProngCommandCompiler.Compile(Stone(), 4, 0.8, 1.1, 2.4, 0.6, 0.3, 0.05, 0.25, 0.45, true, false, ProngLayout.SixSidePairs));
    private static RhinoSettingParameters Prong(GemstoneDefinition stone, int count) =>
        NativeProngCommandCompiler.Compile(stone, count, 0.8, 1.1, 2.4, 0.6, 0.3, 0.05, 0.25, 0.45, true, false);
    private static RhinoSettingParameters Bezel(GemstoneDefinition stone) =>
        NativeBezelCommandCompiler.Compile(stone, 0.85, 2.4, 0.4, 0.7, 0.05, 0.35, 0.05);
}
