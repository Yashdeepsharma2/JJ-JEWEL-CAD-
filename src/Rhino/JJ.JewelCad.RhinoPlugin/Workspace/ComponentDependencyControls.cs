using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.DocObjects;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Live read-only smart INSTANCE graph browser. No physical compatibility claims or regeneration.</summary>
internal static class ComponentDependencyControls
{
    internal static void Show(RhinoDoc doc)
    {
        using var dialog=new Dialog{Title="JJ — smart component dependencies",MinimumSize=new Size(850,550)};
        var layout=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,6)};
        var list=new ListBox{Height=220};var detail=new TextArea{ReadOnly=true,Height=180,Wrap=true};
        var refresh=new Button{Text="Capture actual smart instances"};var affected=new Button{Text="Show affected references"};var select=new Button{Text="Select inspected object in Rhino"};var close=new Button{Text="Close"};
        (RhinoObject Object,SmartComponentConfiguration Configuration)[] states=Array.Empty<(RhinoObject,SmartComponentConfiguration)>();
        SmartComponentDependencyIndex? index=null;string? revision=null;
        void Current()
        {
            if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber||revision is null||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=revision)throw new ArgumentException("Document changed; capture again before using references.");
        }
        void Guard(Action action){try{action();}catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or System.Text.Json.JsonException){index=null;detail.Text="Component analysis refused: "+ex.Message+"\nNo geometry updated. Correct missing/duplicate/corrupt references deliberately; no automatic recovery.";}}
        refresh.Click+=(_,_)=>Guard(()=>{
            states=Array.Empty<(RhinoObject,SmartComponentConfiguration)>();index=null;list.Items.Clear();
            if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber)throw new ArgumentException("Wrong active document.");
            var objects=doc.Objects.Where(o=>o.Attributes.GetUserString(SmartComponentHost.Key)is not null).Take(2001).ToArray();
            if(objects.Length>2000)throw new ArgumentException("Scan budget2000exceeded; no partial clean verdict.");
            states=objects.Select(o=>(Object:o,Configuration:SmartComponentHost.Read(o))).ToArray();
            index=new SmartComponentDependencyIndex(states.Select(s=>s.Configuration),SmartComponentHost.Catalogue);
            revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("No revision.");
            foreach(var s in states){var definition=s.Configuration.Validate(SmartComponentHost.Catalogue);list.Items.Add(definition.Name+" @"+definition.Version+" · "+s.Configuration.InstanceId);}
            detail.Text=states.Length+" live smart-object references captured. Units: "+doc.ModelUnitSystem+". Dependency metadata graph is acyclic/resolved ONLY.\nNOT geometry-baseline, attachment, fit, collision, complete-assembly or structural validation. Objects outside Smart.Configuration are excluded.";
        });
        list.SelectedIndexChanged+=(_,_)=>Guard(()=>{
            if(list.SelectedIndex<0||index is null)return;Current();var s=states[list.SelectedIndex];var c=s.Configuration;var definition=c.Validate(SmartComponentHost.Catalogue);
            detail.Text="Object ID: "+s.Object.Id+"\nInstance: "+c.InstanceId+"\nDefinition: "+c.DefinitionId+"@"+c.DefinitionVersion+"\nCategory: "+definition.Category+"\nEditable: "+(!s.Object.IsLocked&&!s.Object.IsHidden&&!s.Object.IsReference)+"\nDeclared position mm: "+c.Xmm+", "+c.Ymm+", "+c.Zmm+"\nInstance dependencies: "+string.Join(", ",c.Dependencies)+"\nAnchor names: "+string.Join(", ",definition.Compatibility.Select(a=>a.Name))+"\nRequested material: "+definition.RequestedMaterial+"\n"+definition.MaterialDisclaimer+"\nMetadata may differ from manually changed geometry; no automatic fit/rebuild inference.";
        });
        affected.Click+=(_,_)=>Guard(()=>{Current();if(index is null||list.SelectedIndex<0)throw new ArgumentException("Capture and select an instance first.");var ids=index.Affected(states[list.SelectedIndex].Configuration.InstanceId);detail.Text="Metadata-dependent update scope (includes selected instance):\n"+string.Join("\n",ids.Select(id=>id+" → object "+states.Single(s=>s.Configuration.InstanceId==id).Object.Id))+"\nNo regeneration performed. Unrecorded attachments/dependencies are unknown.";});
        select.Click+=(_,_)=>Guard(()=>{Current();if(index is null||list.SelectedIndex<0)throw new ArgumentException("Select a captured instance.");var id=states[list.SelectedIndex].Object.Id;var target=doc.Objects.FindId(id)??throw new ArgumentException("Object disappeared.");if(target.IsHidden||target.IsLocked||target.IsReference)throw new ArgumentException("Protected object: no selection state changed.");doc.Objects.UnselectAll();if(target.Select(true)==0)throw new ArgumentException("Rhino refused selection.");doc.Views.Redraw();});
        close.Click+=(_,_)=>dialog.Close();layout.AddRow(new Label{Text="Read-only smart-library instance/dependency browser. No geometry assembly, fit recommendation or update execution.\nCapture includes only actual objects carrying validated Smart.Configuration metadata."});layout.AddRow(refresh,affected,select);layout.AddRow(list);layout.AddRow(detail);layout.AddRow(close);dialog.Content=layout;dialog.ShowModal(RhinoEtoApp.MainWindow);
    }
}
