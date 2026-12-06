using System.Text.Json;
using JJ.JewelCad.AI;
using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
public sealed class VisualizationProposalTests
{
    private const string Valid="""{"appearanceId":"jj.appearance.metal.gold.yellow.polished","appearanceVersion":1,"rigId":null,"cameraId":null,"unsupported":[]}""";
    [Fact]public void KnownAppearanceAcceptedAsDataOnly()=>Assert.Equal(1,VisualizationProposalJson.Parse(Valid).AppearanceVersion);
    [Fact]public void ScriptPropertyRefused()=>Assert.Throws<JsonException>(()=>VisualizationProposalJson.Parse(Valid.Replace("\"unsupported\":[]","\"unsupported\":[],\"script\":\"anything\"")));
    [Fact]public void OutputPathRefused()=>Assert.Throws<JsonException>(()=>VisualizationProposalJson.Parse(Valid.Replace("\"unsupported\":[]","\"unsupported\":[],\"path\":\"output.png\"")));
    [Fact]public void DuplicatePropertyRefused()=>Assert.Throws<JsonException>(()=>VisualizationProposalJson.Parse(Valid.Replace("\"cameraId\":null","\"cameraId\":null,\"cameraId\":null")));
    [Fact]public void UnknownFeaturePreventsSilentFallback()=>Assert.Throws<DomainValidationException>(()=>VisualizationProposalJson.Parse(Valid.Replace("\"unsupported\":[]","\"unsupported\":[\"physical dispersion\"]")));
    [Fact]public void UnknownPresetRefused()=>Assert.Throws<DomainValidationException>(()=>VisualizationProposalJson.Parse(Valid.Replace("jj.appearance.metal.gold.yellow.polished","made-up")));
    [Fact]public void MissingUnsupportedListRefused()=>Assert.Throws<JsonException>(()=>VisualizationProposalJson.Parse(Valid.Replace(",\"unsupported\":[]","")));
    [Fact]public void NonintegerVersionRefused()=>Assert.Throws<JsonException>(()=>VisualizationProposalJson.Parse(Valid.Replace("\"appearanceVersion\":1","\"appearanceVersion\":1.5")));
    [Fact]public void StringVersionRefused()=>Assert.Throws<JsonException>(()=>VisualizationProposalJson.Parse(Valid.Replace("\"appearanceVersion\":1","\"appearanceVersion\":\"1\"")));
    [Fact]public void MaterialVersionRoundTripsThroughStrictProposalBoundary()
    {
        var first=VisualizationProposalJson.Parse(Valid);
        var json=JsonSerializer.Serialize(new{appearanceId=first.AppearanceId,appearanceVersion=first.AppearanceVersion,rigId=first.RigId,cameraId=first.CameraId,unsupported=Array.Empty<string>()});
        var second=VisualizationProposalJson.Parse(json);Assert.Equal(first.AppearanceId,second.AppearanceId);Assert.Equal(first.AppearanceVersion,second.AppearanceVersion);
    }
}
