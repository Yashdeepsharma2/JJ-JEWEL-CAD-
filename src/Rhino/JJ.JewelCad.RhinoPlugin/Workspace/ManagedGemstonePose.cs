using System.Text.Json;
using JJ.JewelCad.Contracts.Cad;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal static class ManagedGemstonePose
{
    internal const string Key = "JJ.JewelCad.GemstonePose.v1";
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { MaxDepth = 4,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
    internal static bool TryRead(ObjectAttributes attributes, out RhinoGemstonePose pose)
    {
        pose = new RhinoGemstonePose(0, 0, 0, 0);
        var json = attributes.GetUserString(Key);
        if (json is null) return true;
        if (json.Length > 2000) return false;
        try { var value = JsonSerializer.Deserialize<RhinoGemstonePose>(json, Options); if (value is null || value.Validate() is not null) return false; pose = value; return true; }
        catch (JsonException) { return false; }
    }
    internal static bool Apply(Brep brep, RhinoDoc document, RhinoGemstonePose pose)
    {
        if (pose.Validate() is not null) return false;
        var scale = RhinoMath.UnitScale(UnitSystem.Millimeters, document.ModelUnitSystem);
        if (!double.IsFinite(scale) || scale <= 0) return false;
        return brep.Transform(Transform.Rotation(pose.RotationZDegrees * Math.PI / 180, Vector3d.ZAxis, Point3d.Origin)) &&
               brep.Transform(Transform.Translation(pose.XMm * scale, pose.YMm * scale, pose.ZMm * scale));
    }
    internal static bool HasSettingDependencies(RhinoDoc document, string componentId)
    {
        if (!Guid.TryParse(componentId, out var component)) return true;
        var options = new ObjectEnumeratorSettings { NormalObjects = true, LockedObjects = true, HiddenObjects = true, ActiveObjects = true, ReferenceObjects = true };
        var objects = document.Objects.GetObjectList(options).ToArray();
        var designs = objects.Where(o => Guid.TryParse(o.Attributes.GetUserString("JJ.JewelCad.ComponentId"), out var id) && id == component)
            .Select(o => o.Attributes.GetUserString("JJ.JewelCad.DesignId")).Where(id => Guid.TryParse(id, out _))
            .Select(id => Guid.Parse(id!)).ToHashSet();
        if (designs.Count != 1) return true; // Missing or ambiguous document identity: fail closed.
        return objects.Any(o => o.Attributes.GetUserString("JJ.JewelCad.Category") == "Setting" &&
            ((Guid.TryParse(o.Attributes.GetUserString("JJ.JewelCad.GemstoneId"), out var stone) && stone == component) ||
             (Guid.TryParse(o.Attributes.GetUserString("JJ.JewelCad.DesignId"), out var design) && designs.Contains(design))));
    }
}
