using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Contracts;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal sealed record SettingOptimizationCapture(uint Document,string Revision,Guid Selected,string DesignId,string ComponentId,string SettingId,SettingDefinition Definition,SolidGeometryMetrics Baseline);
/// <summary>Conservative origin-based persisted-setting adapter; never substitutes an assembly or generic imported object.</summary>
internal static class SettingOptimizationHost
{
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web){MaxDepth=32,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull};
    internal static SettingOptimizationCapture Capture(RhinoDoc doc)
    {
        if(doc.ModelUnitSystem!=UnitSystem.Millimeters)throw new DomainValidationException("Setting optimization requires explicit mm document units.");
        var revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new DomainValidationException("Revision service unavailable.");
        var selected=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();
        if(selected.Length!=1)throw new DomainValidationException("Select one part of one supported persisted setting.");
        var first=selected[0];string Tag(RhinoObject o,string key)=>o.Attributes.GetUserString("JJ.JewelCad."+key)??string.Empty;
        var setting=Tag(first,"SettingId");var design=Tag(first,"DesignId");var component=Tag(first,"ComponentId");
        if(!Guid.TryParse(setting,out _)||!Guid.TryParse(design,out _)||!Guid.TryParse(component,out _))throw new DomainValidationException("Persisted stable setting/design/component identity required.");
        var objects=doc.Objects.GetObjectList(new ObjectEnumeratorSettings{ActiveObjects=true,NormalObjects=true,LockedObjects=true,HiddenObjects=true,ReferenceObjects=true}).Where(o=>Tag(o,"SettingId")==setting).ToArray();
        var json=Tag(first,"Parameters");if(json.Length is <1 or >524288)throw new DomainValidationException("Missing/oversized setting recipe.");
        var fingerprint=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        if(objects.Length is <1 or >512||objects.Any(o=>o.IsLocked||o.IsHidden||o.IsReference||o.Geometry is not Brep||Tag(o,"Managed")!="true"||Tag(o,"Category")!="Setting"||Tag(o,"DesignId")!=design||Tag(o,"ComponentId")!=component||Tag(o,"Parameters")!=json||!string.Equals(Tag(o,"ParameterFingerprint"),fingerprint,StringComparison.OrdinalIgnoreCase)))throw new DomainValidationException("Conflicting, altered or unsupported setting identity/recipe.");
        var wire=JsonSerializer.Deserialize<RhinoSettingParameters>(json,Json)??throw new DomainValidationException("Missing setting parameters.");
        if(wire.Validate() is string error)throw new DomainValidationException(error);
        var parsed=RhinoSettingGeometryEngine.ToDefinition(wire,setting);
        var definition=SettingDefinition.Restore(setting,parsed.Name,parsed.Stone,parsed.Configuration,parsed.Seat,parsed.Dimensions,parsed.ParentComponentId,parsed.ComponentRole,parsed.IsTemplate,parsed.TemplateId,1,0);
        // A persisted setting recipe alone is not sufficient evidence of a current stone.
        // In particular, reject legacy seating-coordinate snapshots instead of silently regenerating them.
        var stones=doc.Objects.GetObjectList(new ObjectEnumeratorSettings{ActiveObjects=true,NormalObjects=true,LockedObjects=true,HiddenObjects=true,ReferenceObjects=true})
            .Where(o=>Tag(o,"ComponentId")==definition.Stone.GemstoneId&&Tag(o,"Category")=="AdvancedGemstone").Take(2).ToArray();
        if(stones.Length!=1||JJJewelCadPlugin.Instance is not {} plugin||
            !plugin.TryReadNativeStone(doc,stones[0],out var liveStone,out _)||liveStone is null||
            !ManagedGemstonePose.TryRead(stones[0].Attributes,out var pose)||pose.XMm!=0||pose.YMm!=0||pose.ZMm!=0||pose.RotationZDegrees!=0)
            throw new DomainValidationException("Unique unchanged origin-based source gemstone required for persisted setting edits.");
        if(definition.Stone.DiffersFrom(SettingStoneReference.FromGemstone(liveStone)) is string stale)
            throw new DomainValidationException("Setting stone/seating snapshot is stale: "+stale+". Explicit recreation/migration review required; old geometry not overwritten.");
        using var baseline=Prepare(doc,definition);
        if(baseline.Parts.Count!=objects.Length)throw new DomainValidationException("Setting part count differs from saved parametric baseline.");
        var indexes=new HashSet<int>();
        foreach(var obj in objects)
        {
            if(!int.TryParse(Tag(obj,"PartIndex"),NumberStyles.None,CultureInfo.InvariantCulture,out var index)||index<0||index>=baseline.Parts.Count||!indexes.Add(index)||!GeometryBase.GeometryEquals(obj.Geometry,baseline.Parts[index]))throw new DomainValidationException("Live setting differs from baseline; transformed, missing or manually edited parts will not be overwritten.");
        }
        return new(doc.RuntimeSerialNumber,revision,first.Id,design,component,setting,definition,Measure(doc,baseline.Parts));
    }
    internal static NativePreparedGeometry Prepare(RhinoDoc doc,SettingDefinition definition)
    {
        if(doc.ModelUnitSystem!=UnitSystem.Millimeters)throw new DomainValidationException("No assumed setting unit conversion.");
        var draft=new NativePreparedGeometry();
        IReadOnlyList<(SettingPart Part,Mesh Mesh,Brep Brep)> parts=Array.Empty<(SettingPart,Mesh,Brep)>();
        try
        {
            if(!RhinoSettingGeometryEngine.TryBuildBrepParts(definition,SettingEngine.CreateDefault(),doc.ModelAbsoluteTolerance,out parts,out var result)||result is null||!result.IsValid||parts.Count is <1 or >512)throw new DomainValidationException("Candidate refused by existing setting/seat/clearance generation.");
            foreach(var part in parts)draft.Parts.Add(part.Brep.DuplicateBrep());
            draft.Recipe=SettingPersistence.Serialize(definition);return draft;
        }
        catch{draft.Dispose();throw;}
        finally{foreach(var part in parts){part.Mesh.Dispose();part.Brep.Dispose();}}
    }
    // Sum-of-parts, not union volume: overlapping generated parts can be double counted and are explicitly labelled in UI.
    internal static SolidGeometryMetrics Measure(RhinoDoc doc,IReadOnlyList<Brep> parts)
    {
        if(parts.Count==0)throw new DomainValidationException("No measured setting parts.");
        double volume=0,area=0;var box=BoundingBox.Empty;
        foreach(var part in parts){var m=RhinoOptimizationMetrics.Measure(doc,part);volume+=m.VolumeMm3;area+=m.AreaMm2;box.Union(part.GetBoundingBox(true));}
        return new(volume,area,box.Max.X-box.Min.X,box.Max.Y-box.Min.Y,box.Max.Z-box.Min.Z);
    }
}
