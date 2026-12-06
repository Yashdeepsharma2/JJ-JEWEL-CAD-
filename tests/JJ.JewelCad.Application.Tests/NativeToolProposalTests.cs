using System.Text.Json;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.AI;
using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
public sealed class NativeToolProposalTests
{
    private const string Valid = """{"schemaVersion":1,"tool":"Pattern","parameters":{"kind":"Circular","copies":5,"pitchOrRadiusMm":10,"centreXmm":0,"centreYmm":0,"centreZmm":0,"startAngleDegrees":0},"assumptions":[],"unknowns":[]}""";
    [Fact] public void CompletePatternParses() { var p = NativeToolProposal.Parse(Valid); Assert.Equal(NativeProposalTool.Pattern, p.Tool); p.Read<NativePatternParameters>().Validate(); }
    [Fact] public void MissingDimensionRefused() => Assert.Throws<JsonException>(() => NativeToolProposal.Parse(Valid.Replace("\"centreZmm\":0,", "")));
    [Fact] public void DuplicateDimensionRefused() => Assert.Throws<JsonException>(() => NativeToolProposal.Parse(Valid.Replace("\"copies\":5", "\"copies\":5,\"copies\":6")));
    [Fact] public void NullCriticalDimensionRefused() => Assert.Throws<JsonException>(() => NativeToolProposal.Parse(Valid.Replace("\"copies\":5", "\"copies\":null")));
    [Fact] public void ScriptFieldRefused() => Assert.Throws<JsonException>(() => NativeToolProposal.Parse(Valid.Replace("\"copies\":5", "\"script\":\"anything\",\"copies\":5")));
    [Fact] public void TargetIdsCannotBeSupplied() => Assert.Throws<JsonException>(() => NativeToolProposal.Parse(Valid.Replace("\"schemaVersion\":1", "\"targetIds\":[],\"schemaVersion\":1")));
    [Fact] public void NumericToolEnumRefused() => Assert.Throws<JsonException>(() => NativeToolProposal.Parse(Valid.Replace("\"Pattern\"", "7")));
    [Fact] public void UnknownToolRefused() => Assert.Throws<JsonException>(() => NativeToolProposal.Parse(Valid.Replace("\"Pattern\"", "\"RunScript\"")));
    [Fact] public void UnknownsRetainedNotSilentlyDiscarded() { var p = NativeToolProposal.Parse(Valid.Replace("\"unknowns\":[]", "\"unknowns\":[\"Need pitch confirmation\"]")); Assert.Single(p.Unknowns); }
    [Fact] public void RoundTripKeepsExactRecipe() { var p = NativeToolProposal.Parse(Valid); Assert.Equal(p.Read<NativePatternParameters>(), NativeToolProposal.Parse(NativeToolProposal.Serialize(p)).Read<NativePatternParameters>()); }
    [Fact] public void AiCannotInventSmartLibraryDefinition()
    {
        const string json = """{"schemaVersion":1,"tool":"LibraryComponent","parameters":{"definitionId":"invented-component","definitionVersion":1,"values":{},"xmm":0,"ymm":0,"zmm":0,"rotationDegrees":0},"assumptions":[],"unknowns":[]}""";
        Assert.Throws<DomainValidationException>(()=>NativeToolProposal.Parse(json));
    }
}
