using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using System.Text.Json;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
public sealed class ScopedParameterProposalTests
{
    private const string Json="""{"schemaVersion":1,"tool":"ParameterEdit","parameters":{"parameterName":"thicknessMm","mode":"Decrease","value":0.2},"assumptions":[],"unknowns":[]}""";
    [Fact]public void TypedParameterProposalIsDataOnly(){var p=NativeToolProposal.Parse(Json);Assert.Equal(NativeProposalTool.ParameterEdit,p.Tool);Assert.Equal(JewelleryParameterEditMode.Decrease,p.Read<NativeParameterEditProposal>().Mode);}
    [Fact]public void ProviderCannotSupplyTarget()=>Assert.Throws<JsonException>(()=>NativeToolProposal.Parse(Json.Replace("\"parameterName\"","\"targetObjectId\":\"invented\",\"parameterName\"")));
    [Fact]public void ProviderCannotSupplyScript()=>Assert.Throws<JsonException>(()=>NativeToolProposal.Parse(Json.Replace("\"value\":0.2","\"value\":0.2,\"script\":\"anything\"")));
    [Fact]public void MissingAmountRefused()=>Assert.Throws<JsonException>(()=>NativeToolProposal.Parse(Json.Replace(",\"value\":0.2","")));
    [Fact]public void RelativeZeroRefused()=>Assert.Throws<DomainValidationException>(()=>NativeToolProposal.Parse(Json.Replace("\"value\":0.2","\"value\":0")));
    [Fact]public void UnsupportedEditUnknownsRetained(){var p=NativeToolProposal.Parse(Json.Replace("\"unknowns\":[]","\"unknowns\":[\"halo engine unavailable\"]"));Assert.Single(p.Unknowns);}
}
