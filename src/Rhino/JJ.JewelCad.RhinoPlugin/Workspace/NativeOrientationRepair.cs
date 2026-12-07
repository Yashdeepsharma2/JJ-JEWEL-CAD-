using System.Text.Json;
using Rhino;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>One explicit repair: inward orientation on a valid closed independent Brep. No automatic repairs.</summary>
internal static class NativeOrientationRepair
{
    internal static bool Review(RhinoDoc doc,Guid objectId,string expectedRevision)
    {
        if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=expectedRevision)
            throw new ArgumentException("Inspection is stale/wrong document; reinspect.");
        var source=doc.Objects.FindId(objectId)??throw new ArgumentException("Repair target disappeared.");
        if(source.IsHidden||source.IsLocked||source.IsReference||source.Geometry is not Brep brep||!brep.IsValid||!brep.IsSolid||brep.SolidOrientation!=BrepSolidOrientation.Inward)
            throw new ArgumentException("Repair supports only editable valid closed inward Breps, not open/invalid/general geometry.");
        // A flip changes the saved source representation. Do not stale any supported managed recipe/dependency.
        var tags=source.Attributes.GetUserStrings();
        if(tags is not null&&tags.AllKeys.Any(k=>k is not null&&k.StartsWith("JJ.JewelCad.",StringComparison.Ordinal)))
            throw new ArgumentException("Managed jewellery geometry requires engine-scoped regeneration; generic orientation repair refused.");
        using var draft=new NativePreparedGeometry{ReplacementId=objectId,Original=brep.DuplicateBrep(),
            Recipe=JsonSerializer.Serialize(new{schemaVersion=1,operation="FlipIndependentClosedBrepOrientation",sourceObjectId=objectId,expectedRevision,
                originalOrientation=brep.SolidOrientation.ToString(),expectedOrientation="Outward",limitation="Orientation only; no shape, clearance, thickness or manufacturing repair."})};
        var output=brep.DuplicateBrep();draft.Parts.Add(output);output.Flip();
        if(!output.IsValid||!output.IsSolid||output.SolidOrientation!=BrepSolidOrientation.Outward)
            throw new ArgumentException("Detached flip failed validity/closed/outward postconditions. Source unchanged.");
        return NativeFinishingReview.ReviewAndCommit(doc,draft,"Repair independent Brep orientation",expectedRevision,
            "Defect: actual valid closed Brep has inward solid orientation.\nProposed repair: flip a detached copy, preserving source object ID and existing attributes via approved replacement.\nRisk: parameterization/normals change; material appearance can change. No seam, topology, clearance or shape repair.\nNo geometry committed before approval. Cancel preserves original. Reinspect the exact target after commit.");
    }
    internal static bool ReviewPlanarCap(RhinoDoc doc,Guid objectId,string expectedRevision)
    {
        if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=expectedRevision||
            !double.IsFinite(doc.ModelAbsoluteTolerance)||doc.ModelAbsoluteTolerance<=0)
            throw new ArgumentException("Wrong/stale document or invalid capping tolerance.");
        var source=doc.Objects.FindId(objectId)??throw new ArgumentException("Target disappeared.");
        if(source.IsLocked||source.IsHidden||source.IsReference||source.Geometry is not Brep brep||!brep.IsValid||brep.IsSolid||RhinoManufacturingInspector.CountNakedEdges(brep)==0)
            throw new ArgumentException("Planar cap requires one editable valid OPEN Brep with actual naked edges.");
        var tags=source.Attributes.GetUserStrings();
        if(tags is not null&&tags.AllKeys.Any(k=>k is not null&&k.StartsWith("JJ.JewelCad.",StringComparison.Ordinal)))
            throw new ArgumentException("Managed source must use engine-scoped regeneration; generic capping refused.");
        using var draft=new NativePreparedGeometry{ReplacementId=objectId,Original=brep.DuplicateBrep(),Recipe=JsonSerializer.Serialize(new{
            schemaVersion=1,operation="CapIndependentPlanarBrepHoles",sourceObjectId=objectId,expectedRevision,tolerance=doc.ModelAbsoluteTolerance,
            risk="Adds planar faces to EVERY eligible planar opening. Open geometry may be intentional; no arbitrary gap bridging or nonplanar repair."})};
        var capped=brep.CapPlanarHoles(doc.ModelAbsoluteTolerance)??throw new ArgumentException("Rhino could not cap eligible planar holes; source unchanged.");
        draft.Parts.Add(capped);
        if(!NativeFinishingReview.Valid(capped)||RhinoManufacturingInspector.CountNakedEdges(capped)!=0||RhinoManufacturingInspector.CountNonManifoldEdges(capped)!=0)
            throw new ArgumentException("Detached cap did not produce a valid closed outward manifold Brep; entire repair refused.");
        return NativeFinishingReview.ReviewAndCommit(doc,draft,"Cap independent planar Brep openings",expectedRevision,
            "Actual naked edges on a valid open independent Brep. Proposed repair adds planar cap faces at document tolerance.\nRISK: openings may be intentional; ALL eligible openings are capped, not one selected boundary. No shape/fit/strength certification.\nApprove only after inspecting the exact detached output. Cancel preserves source; existing ID/attributes and undo/rollback path reused.");
    }
}
