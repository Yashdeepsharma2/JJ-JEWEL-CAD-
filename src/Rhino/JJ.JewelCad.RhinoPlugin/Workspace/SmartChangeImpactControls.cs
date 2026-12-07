using System.Globalization;
using System.Text.Json;
using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal static class SmartChangeImpactControls
{
    internal static void Show(RhinoDoc doc)
    {
        using var dialog=new Dialog{Title="JJ — selected smart parameter change impact",MinimumSize=new Size(740,530)};
        var layout=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,8)};
        var parameter=new TextBox{PlaceholderText="Exact numeric parameter name from selected definition"};var value=new TextBox{PlaceholderText="Explicit proposed value (invariant, schema units)"};
        var details=new TextArea{ReadOnly=true,Height=300,Wrap=true};var preview=new Button{Text="Capture selected source / calculate impact"};var review=new Button{Text="Review independent-source actual geometry update",Enabled=false};var close=new Button{Text="Close"};
        SmartParameterImpact? impact=null;Guid sourceObject=Guid.Empty;string? revision=null;string? baseline=null;
        void Invalidate(){impact=null;review.Enabled=false;revision=null;baseline=null;}
        parameter.TextChanged+=(_,_)=>{Invalidate();details.Text="Parameter edited; capture a fresh preview.";};value.TextChanged+=(_,_)=>{Invalidate();details.Text="Value edited; capture a fresh preview.";};
        void Current(){if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber)throw new ArgumentException("Wrong active document.");}
        void Guard(Action action){try{Current();action();}catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or JsonException or OperationCanceledException){Invalidate();details.Text="Impact/update refused: "+ex.Message+"\nNo successful update claimed. Inspect Rhino failure/recovery messages if execution was attempted.";}}
        preview.Click+=(_,_)=>Guard(()=>{
            Invalidate();var selected=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();
            if(selected.Length!=1)throw new ArgumentException("Select exactly one actual smart-library object.");var target=selected[0];
            if(target.IsLocked||target.IsHidden||target.IsReference)throw new ArgumentException("Source is protected.");
            var source=SmartComponentHost.Read(target);var definition=source.Validate(SmartComponentHost.Catalogue);
            var schema="Available parameters (canonical length mm or dimensionless Number):\n"+string.Join("\n",definition.ParameterSchema.Select(p=>p.Name+" · "+p.Kind+" · saved="+(source.Values.TryGetValue(p.Name,out var old)?old.ToString("G17",CultureInfo.InvariantCulture):"unknown")));
            if(!double.TryParse(value.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var proposed)){details.Text=schema+"\nEnter exact parameter name and explicit proposed value, then capture again.";return;}
            var objects=doc.Objects.Where(o=>o.Attributes.GetUserString(SmartComponentHost.Key)is not null).Take(2001).ToArray();if(objects.Length>2000)throw new ArgumentException("2000smart-instance budget exceeded.");
            var states=objects.Select(o=>SmartComponentHost.Read(o)).ToArray();var captured=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("No revision.");
            var result=SmartParameterChangeImpact.Preview(states,SmartComponentHost.Catalogue,source.InstanceId,parameter.Text??string.Empty,proposed);
            if(JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=captured)throw new ArgumentException("Document changed during impact calculation.");
            impact=result;sourceObject=target.Id;revision=captured;baseline=target.Attributes.GetUserString(SmartComponentHost.Key);
            details.Text=schema+"\nCHANGE "+result.Parameter+": "+result.PreviousValue.ToString("G17",CultureInfo.InvariantCulture)+" → "+result.ProposedValue.ToString("G17",CultureInfo.InvariantCulture)+"\nConservative dependency-order scope:\n"+string.Join("\n",result.Affected.Select(a=>a.InstanceId+" · manual="+a.RequiresManualIntervention+" · "+a.Reason))+"\nSource prerequisites: "+string.Join(", ",source.Dependencies)+"\n"+(result.CanReviewIndependentUpdate?"Independent source can enter EXISTING detached geometry/native approval path. No mutation yet.":"BLOCKED: dependent/upstream relationships need explicit regeneration rules; source will NOT update alone.")+"\nUnknown/unrecorded relationships are not included. This is not a whole-design impact certificate.";
            review.Enabled=result.CanReviewIndependentUpdate;
        });
        review.Click+=(_,_)=>Guard(()=>{
            var candidate=impact??throw new ArgumentException("Capture a preview first.");if(!candidate.CanReviewIndependentUpdate||revision is null)throw new ArgumentException("No supported independent update.");
            var selected=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();if(selected.Length!=1||selected[0].Id!=sourceObject||selected[0].Attributes.GetUserString(SmartComponentHost.Key)!=baseline||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=revision)throw new ArgumentException("Source/selection/revision changed; recapture.");
            var receipt=JsonSerializer.Serialize(new{schemaVersion=1,operation="IndependentSmartParameterImpactUpdate",parameter=candidate.Parameter,previous=candidate.PreviousValue,proposed=candidate.ProposedValue,affected=candidate.Affected.Select(a=>a.InstanceId).ToArray(),scope="No dependent regeneration. Actual native preview/approval and postconditions follow."});
            var result=SmartComponentHost.Execute(doc,candidate.Candidate,revision,sourceObject,receipt);Invalidate();details.Text="Existing native update path returned "+result+". Read actual Rhino outcome; undo/save-reopen not runtime-verified. No dependent assembly update claimed.";
        });
        close.Click+=(_,_)=>dialog.Close();layout.AddRow(new Label{Text="Explicit numeric impact preview on actual smart-library source. No inferred gemstone/prong/assembly rules.\nEnter an invalid/empty value and Capture to list selected definition parameters.\nOnly independent sources may enter native geometry preview/approval; dependent edits remain blocked."});layout.AddRow(parameter,value);layout.AddRow(preview,review);layout.AddRow(details);layout.AddRow(close);dialog.Content=layout;dialog.ShowModal(RhinoEtoApp.MainWindow);
    }
}
