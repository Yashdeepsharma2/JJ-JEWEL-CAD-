using System.Runtime.InteropServices;
using System.Globalization;
using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Knowledge;
using Rhino;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

[Guid("67B867DB-19DD-427B-A763-240FDAF25063")]
public sealed class DesignKnowledgePanel:LiveWorkspacePanel
{
    private readonly ListBox _nodes=new(){Height=220};private readonly TextArea _details=new(){ReadOnly=true,Height=230,Wrap=true};private readonly Label _status=new(){Text="Graph not captured."};
    private DesignKnowledgeGraph? _graph;private string? _key;
    public DesignKnowledgePanel(uint documentSerialNumber)
    {
        var layout=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,8)};
        layout.AddRow(new Label{Text="JJ — evidence graph / relationship inspector"});layout.AddRow(DocumentStatus);
        var capture=new Button{Text="Capture actual object/layer/dependency graph"};capture.Click+=(_,_)=>Guard(Capture);layout.AddRow(capture);layout.AddRow(_status);layout.AddRow(_nodes);layout.AddRow(_details);
        var requires=new Button{Text="Outgoing DEPENDS_ON (transitive)"};requires.Click+=(_,_)=>Guard(()=>Query(false));var dependents=new Button{Text="Incoming DEPENDS_ON (transitive)"};dependents.Click+=(_,_)=>Guard(()=>Query(true));layout.AddRow(requires,dependents);
        var select=new Button{Text="Select graph object's actual Rhino geometry"};select.Click+=(_,_)=>Guard(()=>{
            var doc=Current();var node=Selected();if(node.Type!=DesignKnowledgeNodeType.RhinoObject)throw new ArgumentException("Layer nodes do not represent selectable geometry.");
            var obj=doc.Objects.FindId(node.ReferenceId)??throw new ArgumentException("Deleted reference; recapture.");if(obj.IsLocked||obj.IsHidden||obj.IsReference)throw new ArgumentException("Protected object; selection unchanged.");
            doc.Objects.UnselectAll();if(obj.Select(true)==0)throw new ArgumentException("Rhino selection refused; selection may have changed. No geometry mutation.");doc.Views.Redraw();
        });layout.AddRow(select);
        _nodes.SelectedIndexChanged+=(_,_)=>Guard(()=>{if(_graph is null||_nodes.SelectedIndex<0)return;Current();var node=Selected();_details.Text=node.Id+"\n"+string.Join("\n",_graph.Edges.Where(e=>e.Source==node.Id||e.Target==node.Id).Select(e=>e.Source+" — "+e.Relation+" → "+e.Target+"\nEvidence: "+e.Evidence+" (declared/document reference, not measured attachment)"));});
        layout.AddRow(new Label{Text="Evidence-backed object/layer graph only. List/relationship view, not scalable graph canvas.\nDEPENDS_ON means saved Smart instance metadata, NOT physical attachment/support/fit.\nMissing/duplicate references are unresolved; no proximity inference, automatic repairs, provider upload or saved graph."});Content=new Scrollable{Content=layout};
    }
    private static string Key(RhinoDoc doc)=>doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture)+"/"+(JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("No revision."));
    private void Guard(Action action){try{action();}catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or OperationCanceledException or System.Text.Json.JsonException){_graph=null;_key=null;_nodes.Items.Clear();_details.Text=string.Empty;_status.Text="Graph refused/incomplete: "+ex.Message;}}
    private RhinoDoc Current(){var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("No document.");if(_graph is null||_key!=Key(doc))throw new ArgumentException("Wrong/stale graph; capture again.");return doc;}
    private DesignKnowledgeNode Selected()=>_graph is not null&&_nodes.SelectedIndex>=0?_graph.Nodes[_nodes.SelectedIndex]:throw new ArgumentException("Choose a graph node.");
    private void Capture()
    {
        _graph=null;_key=null;_nodes.Items.Clear();_details.Text=string.Empty;
        var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("No document.");var key=Key(doc);var objects=doc.Objects.Take(1001).ToArray();if(objects.Length>1000)throw new ArgumentException("1000object graph budget exceeded; no partial graph claimed complete.");
        var observations=new List<KnowledgeObjectObservation>();var badMetadata=0;
        foreach(var obj in objects)
        {
            var layer=doc.Layers.FindIndex(obj.Attributes.LayerIndex)??throw new ArgumentException("Missing actual layer reference.");Guid? instance=null;Guid[] dependencies=Array.Empty<Guid>();
            if(obj.Attributes.GetUserString(SmartComponentHost.Key) is not null)
            {
                try{var c=SmartComponentHost.Read(obj);instance=c.InstanceId;dependencies=c.Dependencies;}
                catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or System.Text.Json.JsonException){badMetadata++;}
            }
            var name=obj.Attributes.Name??string.Empty;if(name.Length>200)throw new ArgumentException("Object name exceeds graph budget; no truncated identity labels.");
            observations.Add(new(obj.Id,layer.Id,name,instance,dependencies));
        }
        if(Key(doc)!=key||RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber)throw new ArgumentException("Document changed during capture.");
        _graph=new(doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture),key,observations);_key=key;
        foreach(var node in _graph.Nodes)_nodes.Items.Add(node.Type+" · "+node.ReferenceId+" · "+new string(node.Label.Where(c=>!char.IsControl(c)).ToArray()));
        _status.Text=_graph.Nodes.Count+" nodes / "+_graph.Edges.Count+" evidence links / "+_graph.Unresolved.Count+" unresolved references; "+badMetadata+" invalid Smart records omitted from dependency discovery (object/layer nodes retained).";
        _details.Text=string.Join("\n",_graph.Unresolved.Select(r=>r.ObjectId+" → instance "+r.InstanceId+": "+r.Reason))+"\nNo geometric/structural compatibility or cycle-free assembly verdict. Source not runtime verified.";
    }
    private void Query(bool incoming)
    {
        var doc=Current();var node=Selected();var result=_graph!.Traverse(node.Id,DesignKnowledgeRelation.DependsOn,incoming,32,doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture),_key!);
        _details.Text=(incoming?"Dependents":"Prerequisites")+" within32hops, excluding starting node: "+result.Count+"\n"+string.Join("\n",result.Select(n=>n.Id+" · "+n.Label))+"\nTraversal is cycle-safe, not a graph-acyclicity or physical-attachment check.";
    }
    protected override void RefreshDocument(RhinoDoc? document)
    {if(_graph is not null&&(document is null||Key(document)!=_key)){_graph=null;_key=null;_nodes.Items.Clear();_details.Text=string.Empty;_status.Text="STALE — document/revision changed. Rebuild before queries/navigation.";}}
}
