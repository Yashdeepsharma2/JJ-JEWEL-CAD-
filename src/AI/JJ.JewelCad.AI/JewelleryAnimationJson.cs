using System.Text.Json;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Animation;
namespace JJ.JewelCad.AI;

/// <summary>Strict bounded interchange; rehydrates through validated constructors, never trusts deserialized domain objects.</summary>
public sealed record AnimationStudioSuggestion(string Kind,int FramesPerSecond,double DurationSeconds);
public static class JewelleryAnimationJson
{
    public static AnimationStudioSuggestion ParseSuggestion(string json)
    {
        if(string.IsNullOrWhiteSpace(json)||json.Length>4000)throw new JsonException("Bounded animation suggestion required.");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=3});var root=doc.RootElement;
        Fields(root,"kind","fps","durationSeconds","unsupported");
        var kind=root.GetProperty("kind").GetString();if(kind is not ("Orbit" or "Walkaround" or "CloseUp"))throw new JsonException("Only supported camera sequences accepted.");
        var unsupported=root.GetProperty("unsupported");if(unsupported.ValueKind!=JsonValueKind.Array||unsupported.GetArrayLength()!=0)throw new DomainValidationException("Unsupported animation/unknown timing requires clarification; no silent fallback.");
        var time=AnimationTime.Create(root.GetProperty("fps").GetInt32(),root.GetProperty("durationSeconds").GetDouble());
        if(time.FramesPerSecond>60||time.DurationSeconds>60||time.TotalFrames is <2 or >1800)throw new DomainValidationException("Supported studio budget is 2–1800 frames.");
        return new(kind,time.FramesPerSecond,time.DurationSeconds);
    }
    public static string Serialize(JewelleryAnimationProject p)=>JsonSerializer.Serialize(new{
        schemaVersion=1,id=p.Id,documentId=p.DocumentId,revision=p.Revision,objectIds=p.ObjectIds,
        motion=p.Motion.ToString(),axis=p.Axis.ToString(),orthographic=p.Orthographic,
        centre=new[]{p.Centre.X,p.Centre.Y,p.Centre.Z},radiusMm=p.RadiusMm,lensMm=p.LensMm,elevationDegrees=p.ElevationDegrees,
        fps=p.Timeline.Time.FramesPerSecond,duration=p.Timeline.Time.DurationSeconds,loop=p.Timeline.Loop,
        keys=p.Timeline.Tracks[0].Keyframes.Select(k=>new{frame=k.Frame,interpolation=k.Interpolation.ToString(),position=new[]{k.Position!.X,k.Position.Y,k.Position.Z},target=new[]{k.RotationDegrees!.X,k.RotationDegrees.Y,k.RotationDegrees.Z}})});
    public static JewelleryAnimationProject Parse(string json)
    {
        if(string.IsNullOrWhiteSpace(json)||json.Length>524288)throw new JsonException("Bounded animation JSON required.");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=6});var root=doc.RootElement;
        Fields(root,"schemaVersion","id","documentId","revision","objectIds","motion","axis","orthographic","centre","radiusMm","lensMm","elevationDegrees","fps","duration","loop","keys");
        if(root.GetProperty("schemaVersion").GetInt32()!=1)throw new JsonException("Unsupported animation schema.");
        var objects=root.GetProperty("objectIds");if(objects.ValueKind!=JsonValueKind.Array||objects.GetArrayLength()>200)throw new JsonException("Bounded object identities required.");
        var keys=root.GetProperty("keys");if(keys.ValueKind!=JsonValueKind.Array||keys.GetArrayLength()>4000)throw new JsonException("Bounded camera keys required.");
        var frames=new List<AnimationKeyframe>();
        foreach(var key in keys.EnumerateArray())
        {
            Fields(key,"frame","interpolation","position","target");
            frames.Add(AnimationKeyframe.Create(key.GetProperty("frame").GetInt32(),Choice<AnimationInterpolation>(key.GetProperty("interpolation")),Vector(key.GetProperty("position")),Vector(key.GetProperty("target"))));
        }
        var time=AnimationTime.Create(root.GetProperty("fps").GetInt32(),root.GetProperty("duration").GetDouble());
        var timeline=AnimationTimeline.Create("studio","Jewellery camera presentation",time,new[]{AnimationTrack.Create("camera","Camera",AnimationTrackTarget.Camera,"active-viewport",frames)},loop:root.GetProperty("loop").GetBoolean());
        return new JewelleryAnimationProject(root.GetProperty("id").GetGuid(),root.GetProperty("documentId").GetString()!,root.GetProperty("revision").GetString()!,objects.EnumerateArray().Select(i=>i.GetGuid()),timeline,Choice<JewelleryCameraMotion>(root.GetProperty("motion")),Vector(root.GetProperty("centre")),root.GetProperty("radiusMm").GetDouble(),root.GetProperty("lensMm").GetDouble(),root.GetProperty("elevationDegrees").GetDouble(),Choice<JewelleryOrbitAxis>(root.GetProperty("axis")),root.GetProperty("orthographic").GetBoolean());
    }
    private static T Choice<T>(JsonElement e)where T:struct
    {if(e.ValueKind!=JsonValueKind.String||!Enum.TryParse<T>(e.GetString(),false,out var value)||!Enum.IsDefined(typeof(T),value)||e.GetString()!=value.ToString())throw new JsonException("Named allowlisted enum required.");return value;}
    private static AnimationVector Vector(JsonElement e){if(e.ValueKind!=JsonValueKind.Array||e.GetArrayLength()!=3)throw new JsonException("Three finite coordinates required.");var v=e.EnumerateArray().Select(x=>x.GetDouble()).ToArray();return new(v[0],v[1],v[2]);}
    private static void Fields(JsonElement e,params string[] names)
    {
        if(e.ValueKind!=JsonValueKind.Object)throw new JsonException("Object required.");var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var p in e.EnumerateObject())if(!names.Contains(p.Name)||!seen.Add(p.Name))throw new JsonException("Unknown/duplicate animation field.");
        if(seen.Count!=names.Length)throw new JsonException("Missing animation field.");
    }
}
