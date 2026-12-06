using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Commands;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Fixed generator -> actual prepared Brep -> existing reviewed/checked transaction. No arbitrary execution.</summary>
internal static class OriginalMotifHost
{
    private const string Key="JJ.JewelCad.Smart.OriginalMotif.v1";
    private static Brep Prepare(RhinoDoc doc,RadialMotifParameters p)
    {
        if(doc.ModelUnitSystem!=UnitSystem.Millimeters)throw new ArgumentException("Original motif requires an explicit millimetre document.");
        return RhinoTextGeometryEngine.ToSolidBrep(doc,OriginalDesignCompiler.Compile(p).Geometry)??throw new ArgumentException("Motif could not become a valid Rhino solid.");
    }
    internal static NativeToolProposal ProposeLocalEdit(RhinoDoc doc,string prompt,bool restorePrevious=false)
    {
        var selected=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();
        if(selected.Length!=1)throw new ArgumentException("Select exactly one managed original motif; unrelated objects are never edited.");
        var current=NativeToolProposal.Parse(selected[0].Attributes.GetUserString(Key)??throw new ArgumentException("Selection is not a managed original motif."));
        if(current.Tool!=NativeProposalTool.OriginalMotif)throw new ArgumentException("Stored generator mismatch.");
        // Final host baseline/editability/revision checks remain mandatory at actual review/commit.
        if(restorePrevious)
        {
            var previous=NativeToolProposal.Parse(selected[0].Attributes.GetUserString("JJ.JewelCad.Smart.OriginalMotif.Previous.v1")??throw new ArgumentException("No previous motif recipe is stored."));
            if(previous.Tool!=NativeProposalTool.OriginalMotif)throw new ArgumentException("Previous generator mismatch.");
            return previous;
        }
        var parameters=RadialMotifEdit.Apply(current.Read<RadialMotifParameters>(),RadialMotifEdit.Parse(prompt));
        return current.WithOriginalMotif(parameters);
    }
    internal static Result Review(RhinoDoc doc,NativeToolProposal proposal,string revision,Guid[] targets,string? editReceipt=null)
    {
        if(proposal.Tool!=NativeProposalTool.OriginalMotif||proposal.Unknowns.Length!=0||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=revision||
            RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber) return Result.Failure;
        if(!targets.OrderBy(x=>x).SequenceEqual(doc.Objects.GetSelectedObjects(false,false).Select(o=>o.Id).OrderBy(x=>x)))return Result.Failure;
        using var draft=new NativePreparedGeometry{Recipe=NativeToolProposal.Serialize(proposal)};
        draft.Parts.Add(Prepare(doc,proposal.Read<RadialMotifParameters>()));
        draft.SmartMetadata[Key]=draft.Recipe;
        if(editReceipt is not null){if(editReceipt.Length>8000)throw new ArgumentException("Edit receipt too large.");draft.SmartMetadata["JJ.JewelCad.Smart.EditReceipt.v1"]=editReceipt;}
        var changes="Creation: all parameters require review.";
        if(targets.Length>0)
        {
            if(targets.Length!=1)throw new ArgumentException("Select exactly one managed original motif to regenerate; unrelated targets are refused.");
            var target=doc.Objects.FindId(targets[0])??throw new ArgumentException("Selected motif disappeared.");
            if(target.IsLocked||target.IsHidden||target.IsReference||target.Geometry is not Brep)throw new ArgumentException("Selected motif is not editable.");
            ScopedEditReceipts.Append(draft,target,editReceipt);
            var old=NativeToolProposal.Parse(target.Attributes.GetUserString(Key)??throw new ArgumentException("Selected object is not a managed original motif; clear selection to create new."));
            if(old.Tool!=NativeProposalTool.OriginalMotif)throw new ArgumentException("Stored generator mismatch.");
            using var baseline=Prepare(doc,old.Read<RadialMotifParameters>());
            if(!GeometryBase.GeometryEquals(baseline,target.Geometry))throw new ArgumentException("Manual geometry changes detected; refused to overwrite unrelated/manual work.");
            // General assembly dependency regeneration is not available: don't overwrite a smart-library member.
            var designId=target.Attributes.GetUserString("JJ.JewelCad.DesignId");
            if(string.IsNullOrWhiteSpace(designId)||doc.Objects.Where(o=>o.Attributes.GetUserString("JJ.JewelCad.DesignId")==designId).Take(2).Count()!=1)
                throw new ArgumentException("Missing/ambiguous or multi-object design identity; generic assembly edits are unavailable.");
            if(target.Attributes.GetUserString(SmartComponentHost.Key)is not null)throw new ArgumentException("Linked smart recipes require a separate assembly-scoped edit.");
            var previous=old.Read<RadialMotifParameters>();var proposed=proposal.Read<RadialMotifParameters>();
            changes="Changed parameters:\n"+string.Join("\n",typeof(RadialMotifParameters).GetProperties()
                .Where(p=>!Equals(p.GetValue(previous),p.GetValue(proposed))).Select(p=>p.Name+": "+p.GetValue(previous)+" -> "+p.GetValue(proposed)));
            if(previous==proposed)throw new ArgumentException("No parameter changes proposed; no mutation needed.");
            draft.SmartMetadata["JJ.JewelCad.Smart.OriginalMotif.Previous.v1"]=NativeToolProposal.Serialize(old);
            draft.ReplacementId=target.Id;draft.Original=((Brep)target.Geometry).DuplicateBrep();
        }
        return NativeFinishingReview.ReviewAndCommit(doc,draft,targets.Length==0?"Original radial motif":"Regenerate selected original motif",revision,
            "Original typed polar-wave annular motif in world XY, bottom Z=0. Faceted Brep; NOT smooth NURBS/SubD or complete jewellery.\nNo bail, stone, setting, finish or alloy is added. All other document objects stay outside scope. Review every explicit dimension/assumption.\n"+changes)?Result.Success:Result.Failure;
    }
}
