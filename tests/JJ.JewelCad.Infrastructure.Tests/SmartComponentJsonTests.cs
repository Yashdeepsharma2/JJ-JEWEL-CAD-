using System.Text.Json;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Serialization;
using Xunit;
namespace JJ.JewelCad.Infrastructure.Tests;
public sealed class SmartComponentJsonTests
{
    private static SmartComponentConfiguration Configuration()
    {
        var d=SmartComponentCatalogue.Standard().Resolve("prong-round",1);
        return new(1,Guid.NewGuid(),d.ComponentId,d.Version,d.DefaultValues.ToDictionary(p=>p.Key,p=>p.Value),1,2,3,45,Array.Empty<Guid>());
    }
    [Fact] public void RoundTripKeepsIdentityAndValues()
    {
        var c=SmartComponentCatalogue.Standard();var original=Configuration();var parsed=SmartComponentJson.Parse(SmartComponentJson.Serialize(original,c),c);
        Assert.Equal(original.InstanceId,parsed.InstanceId);Assert.Equal(original.DefinitionId,parsed.DefinitionId);Assert.Equal(original.Values,parsed.Values);Assert.Equal(45,parsed.RotationDegrees);
    }
    [Fact] public void DuplicateUnknownAndMissingFieldsRefused()
    {
        var c=SmartComponentCatalogue.Standard();var json=SmartComponentJson.Serialize(Configuration(),c);
        Assert.Throws<JsonException>(()=>SmartComponentJson.Parse(json.Replace("\"schemaVersion\":1","\"schemaVersion\":1,\"schemaVersion\":1"),c));
        Assert.Throws<JsonException>(()=>SmartComponentJson.Parse(json.Replace("\"schemaVersion\":1","\"schemaVersion\":1,\"script\":\"anything\""),c));
        Assert.Throws<JsonException>(()=>SmartComponentJson.Parse(json.Replace("\"xmm\":1,",""),c));
    }
    [Fact] public void ExplicitV0RenameMigrationPreservesIdentity()
    {
        var c=SmartComponentCatalogue.Standard();var original=Configuration();var old=SmartComponentJson.Serialize(original,c).Replace("\"schemaVersion\":1","\"schemaVersion\":0").Replace("\"definitionId\"","\"componentId\"");
        var migrated=SmartComponentJson.Parse(SmartComponentJson.MigrateV0(old,c),c);Assert.Equal(original.InstanceId,migrated.InstanceId);Assert.Equal(1,migrated.SchemaVersion);
    }
    [Fact] public void ManifestRoundTripAndDuplicateDetection()
    {
        var c=SmartComponentCatalogue.Standard();var json=SmartComponentJson.SerializeManifest(c.Components,c);Assert.Equal(c.Components.Count,SmartComponentJson.ParseManifest(json,c).Count);
        var duplicate="{\"schemaVersion\":1,\"definitions\":[{\"componentId\":\"prong-round\",\"version\":1},{\"componentId\":\"prong-round\",\"version\":1}]}";
        Assert.Throws<JsonException>(()=>SmartComponentJson.ParseManifest(duplicate,c));
    }
}
