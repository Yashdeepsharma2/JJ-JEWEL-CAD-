using JJ.JewelCad.AI;
using System.Text.Json;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
public sealed class InspectionExplanationTests
{
    private const string Valid="""{"explanation":"Rhino detected an open boundary; inspect the deterministic finding for the edge count.","suggestion":"If a solid was intended, examine the boundary before deciding on repair. This is not setting certification."}""";
    [Fact]public void ExplanationDoesNotChangeFinding(){var e=JewelleryInspectionExplanationJson.Parse(Valid);Assert.Contains("deterministic",e.Explanation);}
    [Fact]public void NumericMeasurementClaimRefused()=>Assert.Throws<JsonException>(()=>JewelleryInspectionExplanationJson.Parse(Valid.Replace("open boundary","0.2 mm wall")));
    [Fact]public void AlternateSeverityRefused()=>Assert.Throws<JsonException>(()=>JewelleryInspectionExplanationJson.Parse(Valid.Replace("\"explanation\"","\"severity\":\"passed\",\"explanation\"")));
    [Fact]public void OperationPayloadRefused()=>Assert.Throws<JsonException>(()=>JewelleryInspectionExplanationJson.Parse(Valid.Replace("\"explanation\"","\"script\":\"anything\",\"explanation\"")));
    [Fact]public void DuplicateExplanationRefused()=>Assert.Throws<JsonException>(()=>JewelleryInspectionExplanationJson.Parse(Valid.Replace("\"explanation\"","\"explanation\":\"other\",\"explanation\"")));
    [Fact]public void MissingSuggestionRefused()=>Assert.Throws<JsonException>(()=>JewelleryInspectionExplanationJson.Parse("{\"explanation\":\"Unknown until checked.\"}"));
}
