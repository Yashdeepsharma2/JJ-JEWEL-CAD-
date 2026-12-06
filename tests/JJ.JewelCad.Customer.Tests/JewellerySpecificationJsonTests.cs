using JJ.JewelCad.AI;
using System.Text.Json;
using Xunit;

namespace JJ.JewelCad.Customer.Tests;

public sealed class JewellerySpecificationJsonTests
{
    [Fact]
    public void CompleteSpecificationRoundTripsThroughStrictBoundary()
    {
        var original = JewelleryShankCommandCompilerTests.Spec();
        var json = JewellerySpecificationJson.Serialize(original);
        var restored = JewellerySpecificationJson.Parse(json);
        Assert.Equal(original.DesignId, restored.DesignId);
        Assert.Equal(original.ShankWidthMm, restored.ShankWidthMm);
        Assert.Equal(json, JewellerySpecificationJson.Serialize(restored));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"schemaVersion\":1,\"schemaVersion\":2}")]
    [InlineData("{\"script\":\"import rhinoscriptsyntax\"}")]
    [InlineData("```json\n{}\n```")]
    [InlineData("[]")]
    public void IncompleteDuplicateOrExecutablePayloadIsRejected(string payload) =>
        Assert.Throws<JsonException>(() => JewellerySpecificationJson.Parse(payload));
}
