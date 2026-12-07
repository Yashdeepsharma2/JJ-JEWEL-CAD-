using System.Globalization;
using System.Text;
using System.Text.Json;
using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.AI;
using JJ.JewelCad.RhinoPlugin.Commands;
using Rhino;
using Rhino.Commands;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Bounded workflow JSON editor and dependency view; NOT a drag-and-drop node designer.</summary>
internal static class CadWorkflowReviewControls
{
    internal static void Show(RhinoDoc doc)
    {
        using var dialog=new Dialog{Title="JJ — workflow definition / dependency review",MinimumSize=new Size(850,700)};
        var layout=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,6)};
        var editor=new TextArea{Height=270,Wrap=true};var graph=new TextArea{ReadOnly=true,Height=150,Wrap=true};
        var timeline=new TextArea{ReadOnly=true,Height=120,Wrap=true};var status=new Label{Text="DRAFT — paste/import a bounded definition. No workflow AI planning or node drag editor in this increment."};
        var assumptions=new CheckBox{Text="I reviewed all enabled nodes, dimensions, assumptions and ordering-only dependencies",Checked=false};
        var execute=new Button{Text="Review whole workflow's actual native output",Enabled=false};
        var validate=new Button{Text="Validate / show dependency order"};var import=new Button{Text="Import definition JSON"};var export=new Button{Text="Export validated definition JSON"};var close=new Button{Text="Close"};
        CadWorkflowDefinition? snapshot=null;CadWorkflowReview? reviewed=null;string? revision=null;var document=doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture);
        var events=new Queue<string>();bool executing=false;
        void Event(string text){events.Enqueue(DateTimeOffset.UtcNow.ToString("O")+" "+text);while(events.Count>128)events.Dequeue();timeline.Text=string.Join("\n",events);}
        void Invalidate(){snapshot=null;reviewed=null;execute.Enabled=false;assumptions.Checked=false;graph.Text=string.Empty;status.Text="DRAFT — edits invalidate prior review. No execution approval retained.";}
        editor.TextChanged+=(_,_)=>Invalidate();assumptions.CheckedChanged+=(_,_)=>execute.Enabled=!executing&&reviewed?.CanReview==true&&assumptions.Checked==true;
        bool Validate()
        {
            try
            {
                if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber)throw new ArgumentException("Active document changed.");
                snapshot=CadWorkflowDefinitions.Parse(editor.Text??string.Empty);
                // Record assumption review separately; this preview never grants native execution authority.
                reviewed=CadWorkflowDefinitions.Review(snapshot,assumptions.Checked==true);
                graph.Text=string.Join("\n",snapshot.Nodes.Select(n=>$"[{(n.Enabled?"enabled":"disabled")}] {n.NodeId} {n.Name} ← {string.Join(",",n.Dependencies)}"))+"\nORDER: "+string.Join(" → ",reviewed.OrderedNodes)+"\n"+string.Join("\n",reviewed.Errors.Concat(reviewed.Warnings));
                revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("No revision.");
                execute.Enabled=reviewed.CanReview&&assumptions.Checked==true;status.Text=reviewed.CanReview?"WAITING FOR APPROVAL — definition validated only, no geometry executed.":"VALIDATION FAILED — correct missing/invalid inputs and review assumptions.";
                Event(reviewed.CanReview?"Definition validation passed. No geometry completion implied.":"Definition validation failed. No operations executed.");return reviewed.CanReview;
            }
            catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or JsonException)
            {Invalidate();status.Text="VALIDATION FAILED: "+ex.Message;Event("Definition parse/validation refused.");return false;}
        }
        validate.Click+=(_,_)=>Validate();
        import.Click+=(_,_)=>{
            try
            {
                using var file=new OpenFileDialog{Title="Import data-only CAD workflow"};file.Filters.Add(new FileFilter("Workflow JSON",".json"));
                if(file.ShowDialog(dialog)!=DialogResult.Ok)return;
                using var stream=new FileStream(file.FileName,FileMode.Open,FileAccess.Read,FileShare.Read);
                if(stream.Length>960000)throw new ArgumentException("Workflow file exceeds byte budget.");
                using var reader=new StreamReader(stream,Encoding.UTF8,true);var text=reader.ReadToEnd();
                _=CadWorkflowDefinitions.Parse(text);editor.Text=text;Event("Definition imported; no execution state restored. Fresh validation required.");
            }
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException){status.Text="Import refused: "+ex.GetType().Name;}
        };
        export.Click+=(_,_)=>{
            try
            {
                if(!Validate()||snapshot is null)return;
                using var file=new SaveFileDialog{Title="Export workflow definition ONLY",FileName="cad-workflow.json"};file.Filters.Add(new FileFilter("Workflow JSON",".json"));
                if(file.ShowDialog(dialog)!=DialogResult.Ok)return;
                File.WriteAllText(file.FileName,CadWorkflowDefinitions.Serialize(snapshot),new UTF8Encoding(false));Event("Definition exported. Execution state, approvals and Rhino geometry are NOT exported.");
            }
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException){status.Text="Export failed: "+ex.GetType().Name;}
        };
        execute.Click+=(_,_)=>{
            if(executing||snapshot is null||reviewed is null||revision is null||assumptions.Checked!=true)return;
            try
            {
                var currentRevision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc);
                if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber||currentRevision is null||!CadWorkflowDefinitions.MatchesApproval(snapshot,reviewed.DefinitionDigest,document,revision,document,currentRevision))throw new ArgumentException("Changed workflow/document; validate afresh.");
                var final=CadWorkflowDefinitions.Review(snapshot,true);if(!final.CanReview)throw new ArgumentException("Workflow no longer valid.");
                var proposals=final.OrderedNodes.Select(id=>NativeToolProposal.Parse(snapshot.Nodes.Single(n=>n.NodeId==id).ProposalJson)).ToArray();
                executing=true;execute.Enabled=false;Event("Submitted enabled nodes to existing detached batch preparation/native review. NOT node completion.");
                var result=JJMultiEnginePlanCommand.ReviewProposals(doc,proposals,revision);
                Event("Native batch returned "+result+". No per-node completion or post-inspection result inferred.");
                status.Text=result==Result.Success?"Batch host reports committed. Inspect actual objects; full workflow acceptance not established.":"Not completed: batch refused/cancelled/failed. Check Rhino diagnostic for rollback or recovery-required state.";
            }
            catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or JsonException){status.Text="Workflow refused: "+ex.Message;Event("Workflow submission refused; no automatic retry.");}
            finally{executing=false;snapshot=null;reviewed=null;execute.Enabled=false;assumptions.Checked=false;}
        };
        close.Click+=(_,_)=>dialog.Close();
        layout.AddRow(new Label{Text="Data-only workflow editor. 1–8 motif/connector nodes only. Dependencies order preparation; no geometry bindings.\nWorld-origin independent outputs may overlap. Not ring/halo templates. Import never restores approval or resumes execution."});
        layout.AddRow(editor);layout.AddRow(import,export,validate);layout.AddRow(assumptions);layout.AddRow(graph);layout.AddRow(status);layout.AddRow(execute,close);layout.AddRow(timeline);dialog.Content=layout;dialog.ShowModal(RhinoEtoApp.MainWindow);
    }
}
