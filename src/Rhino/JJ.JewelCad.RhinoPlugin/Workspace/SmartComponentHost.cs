using JJ.JewelCad.Domain;
using JJ.JewelCad.Serialization;
using Rhino;
using Rhino.Commands;
using Rhino.DocObjects;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;
internal static class SmartComponentHost
{
    internal const string Key = "JJ.JewelCad.Smart.Configuration.v1";
    private static readonly Lazy<SmartComponentCatalogue> Library = new(SmartComponentCatalogue.Standard);
    internal static SmartComponentCatalogue Catalogue => Library.Value;
    internal static SmartComponentConfiguration Read(RhinoObject target) => SmartComponentJson.Parse(target.Attributes.GetUserString(Key) ?? throw new ArgumentException("Select one smart-library object."), Catalogue);
    internal static NativePreparedGeometry Prepare(RhinoDoc document, SmartComponentConfiguration configuration)
    {
        if (document.ModelUnitSystem != UnitSystem.Millimeters) throw new ArgumentException("Smart library requires a millimetre Rhino document.");
        var definition = configuration.Validate(Catalogue);
        var mesh = definition.Generate(configuration.Values);
        var brep = RhinoTextGeometryEngine.ToSolidBrep(document, mesh) ?? throw new ArgumentException("Domain mesh could not become a Rhino solid.");
        var draft = new NativePreparedGeometry { Recipe = SmartComponentJson.Serialize(configuration, Catalogue) };
        draft.Parts.Add(brep);
        try
        {
            if (!brep.Transform(Transform.Rotation(configuration.RotationDegrees * Math.PI / 180, Vector3d.ZAxis, Point3d.Origin)) ||
                !brep.Transform(Transform.Translation(configuration.Xmm, configuration.Ymm, configuration.Zmm)) || !NativeFinishingReview.Valid(brep))
                throw new ArgumentException("Invalid positioned Rhino solid; nothing committed.");
            draft.SmartMetadata[Key] = draft.Recipe;
            draft.SmartMetadata["JJ.JewelCad.Smart.Definition"] = definition.ComponentId + "@" + definition.Version;
            return draft;
        }
        catch { draft.Dispose(); throw; }
    }
    internal static Result Execute(RhinoDoc document, SmartComponentConfiguration configuration, string expectedRevision, Guid? targetId = null, string? editReceipt = null)
    {
        var plugin = JJJewelCadPlugin.Instance;
        if (plugin?.WorkspaceRevision(document) != expectedRevision || RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber) return Result.Failure;
        var objects = document.Objects.Where(o => o.Attributes.GetUserString(Key) is not null).Take(2001).ToArray();
        if (objects.Length > 2000) throw new ArgumentException("Smart-instance scan budget exceeded; no mutation.");
        var states = objects.Select(o => (Object: o, Configuration: Read(o))).ToArray(); // invalid managed state refuses rather than ignoring dependencies
        if (configuration.Dependencies.Any(id => states.Count(s => s.Configuration.InstanceId == id) != 1)) throw new ArgumentException("Missing/ambiguous instance dependency; nothing inserted.");
        // Audit the whole bounded captured instance graph before generating or changing geometry.
        // Replacement must not hide an unrelated duplicate or introduce a directed cycle.
        _ = new SmartComponentDependencyIndex(states.Select(s=>s.Configuration),Catalogue);
        var proposedStates=states.Where(s=>!targetId.HasValue||s.Object.Id!=targetId.Value).Select(s=>s.Configuration).Append(configuration);
        _ = new SmartComponentDependencyIndex(proposedStates,Catalogue);
        using var draft = Prepare(document, configuration);
        if(editReceipt is not null){if(editReceipt.Length>8000)throw new ArgumentException("Edit receipt too large.");draft.SmartMetadata["JJ.JewelCad.Smart.EditReceipt.v1"]=editReceipt;}
        if (targetId.HasValue)
        {
            var target = document.Objects.FindId(targetId.Value) ?? throw new ArgumentException("Smart target disappeared.");
            var prior = Read(target);
            ScopedEditReceipts.Append(draft,target,editReceipt);
            if(editReceipt is not null)draft.SmartMetadata["JJ.JewelCad.Smart.Previous.Configuration.v1"]=SmartComponentJson.Serialize(prior,Catalogue);
            if (target.IsLocked || target.IsHidden || target.IsReference || prior.InstanceId != configuration.InstanceId) throw new ArgumentException("Identity/editability mismatch.");
            if (states.Count(s => s.Configuration.InstanceId == prior.InstanceId) != 1) throw new ArgumentException("Duplicate instance identity; recover deliberately.");
            if (prior.Dependencies.Length > 0 || states.Any(s => s.Configuration.Dependencies.Contains(prior.InstanceId))) throw new ArgumentException("Dependent instances exist; this bounded editor refuses unplanned dependency changes.");
            var oldDefinition = Catalogue.Resolve(prior.DefinitionId, prior.DefinitionVersion);
            var newDefinition = Catalogue.Resolve(configuration.DefinitionId, configuration.DefinitionVersion);
            if (oldDefinition.Category != newDefinition.Category)
                throw new ArgumentException("Replacement is incompatible: category differs.");
            var oldAnchors = oldDefinition.Compatibility.Select(a => a.Name + "/" + a.Kind).OrderBy(a => a,StringComparer.Ordinal);
            var newAnchors = newDefinition.Compatibility.Select(a => a.Name + "/" + a.Kind).OrderBy(a => a,StringComparer.Ordinal);
            if (oldDefinition.ComponentId != newDefinition.ComponentId && !oldAnchors.SequenceEqual(newAnchors))
                throw new ArgumentException("Replacement anchor signatures differ; no automatic mating or dependency repair is available.");
            using var baseline = Prepare(document, prior);
            if (!GeometryBase.GeometryEquals(target.Geometry, baseline.Parts[0])) throw new ArgumentException("Geometry differs from saved parametric baseline; manual edits are not overwritten.");
            draft.ReplacementId = target.Id; draft.Original = ((Brep)target.Geometry).DuplicateBrep();
        }
        else if (states.Any(s => s.Configuration.InstanceId == configuration.InstanceId)) throw new ArgumentException("Duplicate smart instance ID; create a fresh insertion identity.");
        return NativeFinishingReview.ReviewAndCommit(document, draft, targetId.HasValue ? "Edit smart component" : "Insert smart component", expectedRevision,
            "Exact definition/version and dimensions below. Material label is metadata, not actual appearance/composition.\nIndependent component; no automatic fit, fusion or manufacturing certification.") ? Result.Success : Result.Failure;
    }
}
