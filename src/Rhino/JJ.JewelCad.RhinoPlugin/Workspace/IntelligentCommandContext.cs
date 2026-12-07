using System.Globalization;
using JJ.JewelCad.AI;
using Rhino;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>UI-thread local snapshot; no full-model enumeration, geometry serialization or provider upload.</summary>
internal static class IntelligentCommandContext
{
    internal static CadCommandContext Capture(RhinoDoc doc)
    {
        if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber)throw new ArgumentException("Wrong active document.");
        var selected=doc.Objects.GetSelectedObjects(false,false).Take(65).ToArray();
        if(selected.Length>64)throw new ArgumentException("Command context supports at most64selected objects; narrow selection.");
        static string Bound(string? value)=>new string((value??string.Empty).Where(c=>!char.IsControl(c)).Take(200).ToArray());
        var context=new CadCommandContext(doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture),
            JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("Missing document revision."),
            doc.ModelUnitSystem.ToString(),doc.ModelAbsoluteTolerance,selected.Select(o=>new CadCommandObject(o.Id,o.ObjectType.ToString(),Bound(o.Attributes.Name),
                Bound(o.Attributes.LayerIndex>=0&&o.Attributes.LayerIndex<doc.Layers.Count?doc.Layers[o.Attributes.LayerIndex]?.FullPath:null),!o.IsLocked&&!o.IsHidden&&!o.IsReference)).ToArray());
        IntelligentCadCommandReview.ValidateContext(context);return context;
    }
}
