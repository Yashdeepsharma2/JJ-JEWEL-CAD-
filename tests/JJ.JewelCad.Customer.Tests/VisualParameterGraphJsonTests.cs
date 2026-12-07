using System.Text.Json;
using JJ.JewelCad.AI;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.VisualProgramming;
using Xunit;
namespace JJ.JewelCad.Customer.Tests;
public sealed class VisualParameterGraphJsonTests
{
    private static SavedParameterGraph Definition()=>new(1,Guid.NewGuid(),1,"Length tool",new[]{new ParameterGraphNode(Guid.NewGuid(),"Length",ParameterNodeOperation.Length,2,LengthUnit.Centimeters,Array.Empty<Guid>())});
    [Fact]public void RoundtripKeepsIdentityAndUnit(){var d=Definition();var r=VisualParameterGraphJson.Parse(VisualParameterGraphJson.Serialize(d));Assert.Equal(d.GraphId,r.GraphId);Assert.Equal(d.Nodes[0].Id,r.Nodes[0].Id);Assert.Equal(20,new VisualParameterGraph(r.GraphId,r.Nodes).Values[r.Nodes[0].Id].AsLength().Millimeters);}
    [Fact]public void EmptyIdentityRefused()=>Assert.Throws<DomainValidationException>(()=>VisualParameterGraphJson.Serialize(Definition() with{GraphId=Guid.Empty}));
    [Fact]public void UnsupportedSchemaRefused()=>Assert.Throws<ArgumentException>(()=>VisualParameterGraphJson.Serialize(Definition() with{SchemaVersion=2}));
    [Fact]public void VersionRequired()=>Assert.Throws<ArgumentException>(()=>VisualParameterGraphJson.Serialize(Definition() with{Version=0}));
    [Fact]public void OversizeJsonRefused()=>Assert.Throws<ArgumentException>(()=>VisualParameterGraphJson.Parse(new string('x',160001)));
    [Fact]public void ScriptFieldRefused(){var text=VisualParameterGraphJson.Serialize(Definition());Assert.Throws<ArgumentException>(()=>VisualParameterGraphJson.Parse(text.Replace("\"schemaVersion\":1","\"schemaVersion\":1,\"script\":\"bad\"")));}
    [Fact]public void DuplicateFieldRefused(){var text=VisualParameterGraphJson.Serialize(Definition());Assert.Throws<ArgumentException>(()=>VisualParameterGraphJson.Parse(text.Replace("\"schemaVersion\":1","\"schemaVersion\":1,\"schemaVersion\":1")));}
    [Fact]public void MissingUnitRefused(){var text=VisualParameterGraphJson.Serialize(Definition());Assert.Throws<ArgumentException>(()=>VisualParameterGraphJson.Parse(text.Replace(",\"unit\":\"Centimeters\"",string.Empty)));}
    [Fact]public void IntegerEnumRefused(){var text=VisualParameterGraphJson.Serialize(Definition());Assert.Throws<JsonException>(()=>VisualParameterGraphJson.Parse(text.Replace("\"operation\":\"Length\"","\"operation\":1")));}
    [Fact]public void ImportedCycleRefused(){var d=Definition();var id=d.Nodes[0].Id;var cycle=d with{Nodes=new[]{new ParameterGraphNode(id,"Cycle",ParameterNodeOperation.RadiusFromDiameter,0,LengthUnit.Millimeters,new[]{id})}};Assert.Throws<DomainValidationException>(()=>VisualParameterGraphJson.Serialize(cycle));}
    [Fact]public void ImportedUnregisteredNodeRefused(){var d=Definition();d=d with{Nodes=new[]{d.Nodes[0] with{Operation=(ParameterNodeOperation)1000}}};Assert.Throws<DomainValidationException>(()=>VisualParameterGraphJson.Serialize(d));}
    [Fact]public void NoCachedEvaluationStored(){var text=VisualParameterGraphJson.Serialize(Definition());Assert.DoesNotContain("approval",text);Assert.DoesNotContain("results",text);Assert.DoesNotContain("script",text);}
}
