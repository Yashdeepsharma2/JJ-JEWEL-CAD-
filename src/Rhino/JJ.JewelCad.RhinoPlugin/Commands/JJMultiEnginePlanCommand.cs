using System.Text.Json;
using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;
using Rhino.Geometry;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Commands;

/// <summary>Bounded create-only independent motif/connector batch. No dependent-output binding or source editing.</summary>
public sealed class JJMultiEnginePlanCommand:Command
{
    public override string EnglishName=>"JJMULTIENGINEPLAN";
    protected override Result RunCommand(RhinoDoc doc,RunMode mode)=>Review(doc);
    internal static Result Review(RhinoDoc doc)
    {
        try
        {
            var revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc);
            if(revision is null||doc.ModelUnitSystem!=UnitSystem.Millimeters||doc.Objects.GetSelectedObjects(false,false).Any())throw new ArgumentException("Create-only plan requires mm document and empty selection; no existing targets are edited.");
            using var dialog=new Dialog<bool>{Title="JJ — bounded independent multi-engine plan",MinimumSize=new Size(700,480)};
            var layout=new DynamicLayout{Padding=new Padding(12),DefaultSpacing=new Size(8,8)};var input=new TextArea{Height=330,Wrap=true};
            layout.AddRow(new Label{Text="Paste JSON array of 1–8 existing typed NativeToolProposal objects.\nONLY OriginalMotif and Connector engines are registered for this batch adapter.\nAll explicit dimensions/assumptions must be reviewed. Unknowns refuse the entire batch.\nCreate-only at WORLD ORIGIN; overlaps may be intentional, NOT a connected assembly.\nNo source edits, output dependencies, external references, arbitrary commands or scripts.\nEvery output prepares first; one whole-batch preview/approval and existing undo/rollback follows."});layout.AddRow(input);
            var prepare=new Button{Text="Validate full plan / prepare detached output"};var cancel=new Button{Text="Cancel"};prepare.Click+=(_,_)=>dialog.Close(true);cancel.Click+=(_,_)=>dialog.Close(false);dialog.AbortButton=cancel;layout.AddRow(cancel,prepare);dialog.Content=layout;
            if(!dialog.ShowModal(RhinoEtoApp.MainWindow))return Result.Cancel;
            var text=input.Text??string.Empty;if(text.Length>60000)throw new ArgumentException("Batch input exceeds 60000 characters.");
            using var json=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=16});
            if(json.RootElement.ValueKind!=JsonValueKind.Array||json.RootElement.GetArrayLength()<1||json.RootElement.GetArrayLength()>8)throw new ArgumentException("Supply 1–8 typed proposals.");
            var proposals=json.RootElement.EnumerateArray().Select(e=>NativeToolProposal.Parse(e.GetRawText())).ToArray();
            return ReviewProposals(doc,proposals,revision);
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or JsonException)
        {RhinoApp.WriteLine("Multi-engine batch refused: "+ex.Message);return Result.Failure;}
    }
    internal static Result ReviewProposals(RhinoDoc doc,NativeToolProposal[] proposals,string revision)
    {
        try
        {
            if(proposals is null||proposals.Length<1||proposals.Length>8||RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=revision||doc.ModelUnitSystem!=UnitSystem.Millimeters||doc.Objects.GetSelectedObjects(false,false).Any())
                throw new ArgumentException("Invalid batch or stale/selected/wrong document; recapture plan.");
            var planner=new JewelleryOperationPlanner(new[]{NativeProposalTool.OriginalMotif,NativeProposalTool.Connector}.Select(t=>new JewelleryEngineCapability(t,true,"Explicit typed dimensions; independent create only","Detached closed solid")));
            // Preserve caller's reviewed preparation sequence; dependencies here are ordering only.
            var operationIds=proposals.Select(_=>Guid.NewGuid()).ToArray();
            var operations=proposals.Select((p,i)=>new JewelleryPlannedOperation(operationIds[i],p.Tool,NativeToolProposal.Serialize(p),i==0?Array.Empty<Guid>():new[]{operationIds[i-1]})).ToArray();
            var route=planner.Review(operations,true,CancellationToken.None);if(!route.CanEnterLocalReview)throw new ArgumentException(string.Join("; ",route.Errors));
            var recipe=JsonSerializer.Serialize(new{schemaVersion=1,semantics="IndependentCreateOnlyBatch",proposals=operations.Select(o=>o.ProposalJson)});
            if(recipe.Length>64000)throw new ArgumentException("Normalized plan exceeds recipe budget.");
            if(doc.Objects.Any(o=>o.Attributes.GetUserString("JJ.JewelCad.Finishing.Recipe.v1")==recipe))throw new ArgumentException("Identical batch recipe already exists; duplicate insertion refused.");
            using var draft=new NativePreparedGeometry{Recipe=recipe};
            foreach(var id in route.OrderedOperations)
            {
                var p=proposals[Array.FindIndex(operations,o=>o.OperationId==id)];SettingMesh mesh;
                if(p.Tool==NativeProposalTool.OriginalMotif)mesh=OriginalDesignCompiler.Compile(p.Read<RadialMotifParameters>()).Geometry;
                else
                {
                    var c=p.Read<ConnectorConfiguration>();var errors=c.Validate().Where(i=>i.Severity==GeometryValidationSeverity.Error).ToArray();
                    if(errors.Length>0)throw new ArgumentException(string.Join("; ",errors.Select(e=>e.Message)));
                    mesh=OrnamentClaspBuilder.Build(c,out var diagnostics);
                    if(diagnostics.Any(i=>i.Severity==GeometryValidationSeverity.Error))throw new ArgumentException("Connector engine returned errors; entire batch refused.");
                }
                var solid=RhinoTextGeometryEngine.ToSolidBrep(doc,mesh)??throw new ArgumentException("A batch output failed solid conversion; nothing committed.");
                draft.Parts.Add(solid);
                if(draft.Parts.Take(draft.Parts.Count-1).Any(b=>GeometryBase.GeometryEquals(b,solid)))throw new ArgumentException("Duplicate output geometry in batch; entire batch refused.");
            }
            if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=revision||doc.Objects.GetSelectedObjects(false,false).Any())throw new ArgumentException("Document/selection changed; recapture plan.");
            return NativeFinishingReview.ReviewAndCommit(doc,draft,"Independent multi-engine batch",revision,"All outputs prepared. Approve the WHOLE batch only after reviewing every dimension/assumption.\nOne common insertion transaction with per-object receipts/rollback. No inter-output links, collision clearance, dependency regeneration or general assembly claim.")?Result.Success:Result.Failure;
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or JsonException)
        {RhinoApp.WriteLine("Multi-engine batch refused: "+ex.Message);return Result.Failure;}
    }

}
