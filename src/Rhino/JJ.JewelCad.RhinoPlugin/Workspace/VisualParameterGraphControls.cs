using JJ.JewelCad.AI;
using System.Text;
using System.Text.Json;
using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.VisualProgramming;
using Rhino;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Scripting-free parameter-node form. No geometry preview/commit or drag-canvas claim.</summary>
internal static class VisualParameterGraphControls
{
    internal static void Show(RhinoDoc doc)
    {
        using var dialog=new Dialog{Title="JJ — typed parameter node laboratory",MinimumSize=new Size(760,560)};
        var layout=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,6)};
        var nodes=new List<ParameterGraphNode>();var undo=new Stack<ParameterGraphNode[]>();var redo=new Stack<ParameterGraphNode[]>();
        var graphId=Guid.NewGuid();var version=1;var graphName="My CAD parameter graph";
        var kinds=VisualParameterGraph.Catalogue().ToArray();var operation=new DropDown();foreach(var k in kinds)operation.Items.Add(k.Operation.ToString());operation.SelectedIndex=0;
        var name=new TextBox{Text="Parameter"};var value=new TextBox{Text="1"};var unit=new DropDown();foreach(var u in Enum.GetNames(typeof(LengthUnit)))unit.Items.Add(u);unit.SelectedIndex=0;
        var first=new DropDown();var second=new DropDown();var list=new ListBox{Height=180};var output=new TextArea{ReadOnly=true,Height=150,Wrap=true};
        var add=new Button{Text="Add node"};var delete=new Button{Text="Delete selected node"};var evaluate=new Button{Text="Validate / evaluate"};var back=new Button{Text="Undo edit"};var forward=new Button{Text="Redo edit"};var close=new Button{Text="Close"};
        void Refresh()
        {
            list.Items.Clear();first.Items.Clear();second.Items.Clear();first.Items.Add("No source");second.Items.Add("No source");
            foreach(var n in nodes){list.Items.Add(n.Name+" · "+n.Operation+" · "+n.Id.ToString("N").Substring(0,8));first.Items.Add(n.Name+" · "+n.Id);second.Items.Add(n.Name+" · "+n.Id);}
            first.SelectedIndex=second.SelectedIndex=0;output.Text="Graph changed; previous evaluation discarded. No document mutation.";
        }
        void SaveUndo(){undo.Push(nodes.ToArray());while(undo.Count>64){var keep=undo.Take(64).Reverse().ToArray();undo.Clear();foreach(var entry in keep)undo.Push(entry);}redo.Clear();}
        void Report(Action action){try{if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber)throw new ArgumentException("Active document changed.");action();}catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or JsonException or OverflowException){output.Text="Graph refused: "+ex.Message;}}
        add.Click+=(_,_)=>Report(()=>{
            if(nodes.Count>=128)throw new ArgumentException("Maximum128nodes.");
            var kind=kinds[operation.SelectedIndex].Operation;var signature=VisualParameterGraph.Signature(kind);var inputs=new List<Guid>();
            var selected=new[]{first.SelectedIndex-1,second.SelectedIndex-1};
            for(var p=0;p<signature.Inputs.Length;p++)
            {
                if(selected[p]<0||selected[p]>=nodes.Count)throw new ArgumentException("Choose each required source port.");
                var source=nodes[selected[p]];if(!VisualParameterGraph.CanConnect(source.Operation,kind,p))throw new ArgumentException("Port type incompatible; no automatic scalar/length coercion.");inputs.Add(source.Id);
            }
            if(!double.TryParse(value.Text,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var number))throw new ArgumentException("Enter an explicit finite invariant numeric value.");
            var candidate=new ParameterGraphNode(Guid.NewGuid(),name.Text??string.Empty,kind,number,(LengthUnit)unit.SelectedIndex,inputs.ToArray());
            _=new VisualParameterGraph(Guid.NewGuid(),nodes.Append(candidate));SaveUndo();nodes.Add(candidate);Refresh();
        });
        var edit=new Button{Text="Update selected input value/name"};
        edit.Click+=(_,_)=>Report(()=>{
            if(list.SelectedIndex<0)throw new ArgumentException("Select input node first.");
            var i=list.SelectedIndex;var existing=nodes[i];
            if(existing.Operation is not ParameterNodeOperation.Number and not ParameterNodeOperation.Length)throw new ArgumentException("Only input nodes accept direct value edits.");
            if(!double.TryParse(value.Text,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var number))throw new ArgumentException("Explicit invariant number required.");
            var candidate=existing with{Name=name.Text??string.Empty,InputValue=number,Unit=(LengthUnit)unit.SelectedIndex};
            var changed=nodes.ToArray();changed[i]=candidate;
            _=new VisualParameterGraph(Guid.NewGuid(),changed);SaveUndo();nodes=changed.ToList();Refresh();
        });
        delete.Click+=(_,_)=>Report(()=>{if(list.SelectedIndex<0)return;var target=nodes[list.SelectedIndex];if(nodes.Any(n=>n.Inputs.Contains(target.Id)))throw new ArgumentException("Delete dependent nodes first; no silent broken edges.");SaveUndo();nodes.RemoveAt(list.SelectedIndex);Refresh();});
        back.Click+=(_,_)=>{if(undo.Count==0)return;redo.Push(nodes.ToArray());nodes=undo.Pop().ToList();Refresh();};forward.Click+=(_,_)=>{if(redo.Count==0)return;undo.Push(nodes.ToArray());nodes=redo.Pop().ToList();Refresh();};
        evaluate.Click+=(_,_)=>Report(()=>{var graph=new VisualParameterGraph(Guid.NewGuid(),nodes);output.Text=string.Join("\n",nodes.Select(n=>n.Name+" ["+n.Id+"] = "+graph.Values[n.Id].Number.ToString("G17",System.Globalization.CultureInfo.InvariantCulture)+(graph.Values[n.Id].Kind==ParametricParameterKind.Length?" mm":" dimensionless")))+"\nNumeric evaluation only. NO Rhino geometry generated or committed.";});
        var load=new Button{Text="Open validated parameter graph"};var save=new Button{Text="Save parameter graph definition"};
        load.Click+=(_,_)=>Report(()=>{
            using var file=new OpenFileDialog{Title="Open data-only parameter graph"};file.Filters.Add(new FileFilter("Parameter graph JSON",".json"));
            if(file.ShowDialog(dialog)!=DialogResult.Ok)return;
            using var stream=new FileStream(file.FileName,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(stream.Length>640000)throw new ArgumentException("Graph file exceeds byte budget.");
            using var reader=new StreamReader(stream,Encoding.UTF8,true);
            var loaded=VisualParameterGraphJson.Parse(reader.ReadToEnd());
            nodes=loaded.Nodes.Select(n=>n with{Inputs=(Guid[])n.Inputs.Clone()}).ToList();graphId=loaded.GraphId;version=loaded.Version;graphName=loaded.Name;
            undo.Clear();redo.Clear();Refresh();output.Text="Validated graph loaded. Definition only; no approvals/results restored or Rhino geometry changed. Undo history reset at document boundary.";
        });
        save.Click+=(_,_)=>Report(()=>{
            var next=checked(version+1);var saved=new SavedParameterGraph(1,graphId,next,graphName,nodes.ToArray());
            var text=VisualParameterGraphJson.Serialize(saved);
            using var file=new SaveFileDialog{Title="Save definition only — no execution state",FileName="cad-parameter-graph.json"};file.Filters.Add(new FileFilter("Parameter graph JSON",".json"));
            if(file.ShowDialog(dialog)!=DialogResult.Ok)return;
            // Encode and flush a same-directory temporary file before replacing the chosen destination.
            var path=Path.GetFullPath(file.FileName);var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {var bytes=new UTF8Encoding(false).GetBytes(text);stream.Write(bytes,0,bytes.Length);stream.Flush(true);}
                File.Move(temp,path,true);version=next;
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
            output.Text="Saved validated definition version "+version+". No version archive, Rhino geometry, execution results or approvals stored.";
        });
        close.Click+=(_,_)=>dialog.Close();
        layout.AddRow(new Label{Text="Typed parameter nodes only: number arithmetic and radius/diameter conversion.\nSelect source nodes for ordered input ports. Length units normalize to mm, never document changes.\nNo scripts, geometry nodes, live preview or document execution. Save/Open stores parameter definitions only."});
        layout.AddRow(load,save);layout.AddRow(operation,name);layout.AddRow(new Label{Text="Input value (invariant) / unit"},value,unit);layout.AddRow(new Label{Text="Port0 source"},first);layout.AddRow(new Label{Text="Port1 source"},second);layout.AddRow(add,delete,edit);layout.AddRow(back,forward,evaluate);layout.AddRow(list);layout.AddRow(output);layout.AddRow(close);dialog.Content=layout;Refresh();dialog.ShowModal(RhinoEtoApp.MainWindow);
    }
}
