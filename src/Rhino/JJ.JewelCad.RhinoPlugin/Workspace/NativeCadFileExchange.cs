using System.Security.Cryptography;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Interoperability;
using Rhino;
using Rhino.FileIO;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal sealed record NativeCadInspection(string Hash,int ObjectCount,string Units,string Diagnostic);
/// <summary>Bounded native archive adapter; does not equate file creation with geometry round-trip or metadata preservation.</summary>
internal static class NativeCadFileExchange
{
    internal static UnitSystem Units(CadLengthUnit unit)=>unit switch{CadLengthUnit.Millimeters=>UnitSystem.Millimeters,CadLengthUnit.Centimeters=>UnitSystem.Centimeters,CadLengthUnit.Meters=>UnitSystem.Meters,CadLengthUnit.Inches=>UnitSystem.Inches,_=>throw new DomainValidationException("Unsupported unit.")};
    internal static NativeCadInspection Inspect(CadImportRequest request,CancellationToken token)
    {
        if(request.Format!=CadExchangeFormat.ThreeDm)throw new DomainValidationException("Only native 3DM inspection is enabled. Other extensions are not proof of installed read capability.");
        token.ThrowIfCancellationRequested();var info=new FileInfo(request.Path);
        if(!info.Exists||info.Length is <32 or >268435456)throw new DomainValidationException("Readable nonempty native archive within 256 MiB required.");
        string hash;using(var stream=File.OpenRead(request.Path))hash=Convert.ToHexString(SHA256.HashData(stream));
        using var file=File3dm.Read(request.Path)??throw new DomainValidationException("Rhino could not parse this 3DM archive.");
        token.ThrowIfCancellationRequested();
        if(file.Settings.ModelUnitSystem!=Units(request.ExpectedUnits))throw new DomainValidationException("Detected archive units differ from explicit expected units. No automatic scaling performed.");
        var count=0;foreach(var obj in file.Objects){token.ThrowIfCancellationRequested();if(++count>1000)throw new DomainValidationException("Archive exceeds 1000-object inspection budget.");if(obj.Geometry is null||!obj.Geometry.IsValid)throw new DomainValidationException("Invalid archive geometry; no successful inspection claimed.");}
        if(count==0)throw new DomainValidationException("Archive contains no objects.");
        return new(hash,count,file.Settings.ModelUnitSystem.ToString(),"Native archive parsed; individual geometry validity checked. NOT a global topology/production check. Layers, blocks, materials and plugin parameter editability not round-trip verified. No live-document import or replacement performed.");
    }
    internal static string Export(RhinoDoc doc,CadExportRequest request,CancellationToken token)
    {
        if(request.Format!=CadExchangeFormat.ThreeDm||doc.ModelUnitSystem!=Units(request.Units))throw new DomainValidationException("Native 3DM adapter only; output units must match document. No silent scaling.");
        var revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new DomainValidationException("Revision service unavailable.");
        var targets=request.Scope==CadExchangeScope.Selection?request.ObjectIds.Select(id=>doc.Objects.FindId(id)??throw new DomainValidationException("Missing export target.")).ToArray():doc.Objects.GetObjectList(Rhino.DocObjects.ObjectType.AnyObject).ToArray();
        if(targets.Length is <1 or >1000||targets.Any(o=>o.IsHidden||o.IsLocked||o.IsReference||!o.Geometry.IsValid||o.Geometry is not (Brep or Mesh or Curve or Surface or Extrusion or Point)))throw new DomainValidationException("Export accepts 1–1000 editable valid geometry objects only. Hidden/locked/reference/block/annotation or unsupported content refused, not silently omitted.");
        if(File.Exists(request.Path)||!Directory.Exists(Path.GetDirectoryName(request.Path)))throw new DomainValidationException("Choose NEW output file in existing directory.");
        var originals=targets.Select(o=>(Id:o.Id,Geometry:o.Geometry.Duplicate(),Name:o.Attributes.Name)).ToArray();
        var selected=doc.Objects.GetSelectedObjects(false,false).Select(o=>o.Id).ToArray();
        var temporary=Path.Combine(Path.GetDirectoryName(request.Path)!,".jj-exchange-"+Guid.NewGuid().ToString("N")+".3dm");
        void Check(){token.ThrowIfCancellationRequested();if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=revision||doc.ModelUnitSystem!=Units(request.Units)||originals.Any(o=>doc.Objects.FindId(o.Id) is not {} current||!GeometryBase.GeometryEquals(current.Geometry,o.Geometry)))throw new DomainValidationException("Source/document changed; export refused.");}
        try
        {
            Check();doc.Objects.UnselectAll();foreach(var obj in targets)if(obj.Select(true)==0)throw new DomainValidationException("Cannot select exact export targets.");
            if(!doc.ExportSelected(temporary)||!File.Exists(temporary)||new FileInfo(temporary).Length==0)throw new DomainValidationException("Native exporter failed or produced no archive.");
            Check();using(var reopened=File3dm.Read(temporary)??throw new DomainValidationException("Exported archive cannot be reparsed."))
            {
                if(reopened.Settings.ModelUnitSystem!=doc.ModelUnitSystem||reopened.Objects.Count!=originals.Length)throw new DomainValidationException("Round-trip units/object count differ.");
                var objects=reopened.Objects.ToDictionary(o=>o.Attributes.ObjectId);
                foreach(var source in originals){token.ThrowIfCancellationRequested();if(!objects.TryGetValue(source.Id,out var item)||!item.Geometry.IsValid||!GeometryBase.GeometryEquals(source.Geometry,item.Geometry)||item.Attributes.Name!=source.Name)throw new DomainValidationException("Exact native geometry/identity/name round-trip differs; no verified export published.");}
            }
            Check();File.Move(temporary,request.Path);
            return "NEW 3DM reparsed; exact geometry, object IDs, object names, object count and unit system compared. No coordinate transform. Full layer/material/group/block/plugin-metadata equivalence NOT verified; no parametric-history guarantee.";
        }
        finally{foreach(var o in originals)o.Geometry.Dispose();if(File.Exists(temporary))File.Delete(temporary);doc.Objects.UnselectAll();foreach(var id in selected)doc.Objects.FindId(id)?.Select(true);doc.Views.Redraw();}
    }
}
