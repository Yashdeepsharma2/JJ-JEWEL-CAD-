using System.Text.Json;
using JJ.JewelCad.AI;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Animation;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
public sealed class JewelleryAnimationJsonTests
{
    private static JewelleryAnimationProject Project()
    {
        var time=AnimationTime.Create(24,4);var timeline=CameraAnimation.BuildTurntable(AnimationVector.Zero,10,time,"studio","Orbit");
        return new(Guid.NewGuid(),"42","42:1",new[]{Guid.NewGuid()},timeline,JewelleryCameraMotion.Orbit,AnimationVector.Zero,10,50,20);
    }
    [Fact]public void ProjectAndKeysRoundTrip(){var original=Project();var parsed=JewelleryAnimationJson.Parse(JewelleryAnimationJson.Serialize(original));Assert.Equal(original.Id,parsed.Id);Assert.Equal(original.ObjectIds,parsed.ObjectIds);Assert.Equal(original.Timeline.Tracks[0].Keyframes.Select(k=>k.Frame),parsed.Timeline.Tracks[0].Keyframes.Select(k=>k.Frame));Assert.Equal(original.Pose(33).Location,parsed.Pose(33).Location);}
    [Fact]public void ExtraScriptRefused(){var json=JewelleryAnimationJson.Serialize(Project());Assert.Throws<JsonException>(()=>JewelleryAnimationJson.Parse(json.Insert(1,"\"script\":\"anything\",")));}
    [Fact]public void DuplicateSchemaRefused(){var json=JewelleryAnimationJson.Serialize(Project());Assert.Throws<JsonException>(()=>JewelleryAnimationJson.Parse(json.Insert(1,"\"schemaVersion\":1,")));}
    [Fact]public void UnknownSchemaRefused()=>Assert.Throws<JsonException>(()=>JewelleryAnimationJson.Parse(JewelleryAnimationJson.Serialize(Project()).Replace("\"schemaVersion\":1","\"schemaVersion\":9")));
    [Fact]public void NumericEnumRefused()=>Assert.Throws<JsonException>(()=>JewelleryAnimationJson.Parse(JewelleryAnimationJson.Serialize(Project()).Replace("\"motion\":\"Orbit\"","\"motion\":\"0\"")));
    private const string Suggestion="""{"kind":"Orbit","fps":24,"durationSeconds":4,"unsupported":[]}""";
    [Fact]public void ValidAiTimingBecomesDataOnly(){var p=JewelleryAnimationJson.ParseSuggestion(Suggestion);Assert.Equal("Orbit",p.Kind);Assert.Equal(24,p.FramesPerSecond);}
    [Fact]public void UnsupportedExplosionCannotBecomeCameraFallback()=>Assert.Throws<DomainValidationException>(()=>JewelleryAnimationJson.ParseSuggestion(Suggestion.Replace("\"unsupported\":[]","\"unsupported\":[\"explode components\"]")));
    [Fact]public void UnknownVideoOperationRefused()=>Assert.Throws<JsonException>(()=>JewelleryAnimationJson.ParseSuggestion(Suggestion.Replace("Orbit","ExportVideo")));
    [Fact]public void MissingTimingRefused()=>Assert.Throws<JsonException>(()=>JewelleryAnimationJson.ParseSuggestion("{\"kind\":\"Orbit\",\"unsupported\":[]}"));
    [Fact]public void UiFpsCannotBeSilentlyClamped()=>Assert.Throws<DomainValidationException>(()=>JewelleryAnimationJson.ParseSuggestion(Suggestion.Replace("\"fps\":24","\"fps\":120")));
    [Fact]public void OversizeProjectRefused()=>Assert.Throws<JsonException>(()=>JewelleryAnimationJson.Parse(new string('x',524289)));
}
