using System.Globalization;
using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.DesignWorkspace;
using Rhino;
using Rhino.Commands;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Commands;

/// <summary>Non-destructive native document group; no new geometry, movement or engine identity rewrite.</summary>
public sealed class JJJewelleryWorkspaceCommand:Command
{
    public override string EnglishName=>"JJJEWELLERYWORKSPACE";
    protected override Result RunCommand(RhinoDoc doc,RunMode mode)
    {
        var plugin=JJJewelCadPlugin.Instance;var revision=plugin?.WorkspaceRevision(doc);
        var selected=doc.Objects.GetSelectedObjects(false,false).Take(257).ToArray();
        if(revision is null||selected.Length<1||selected.Length>256||selected.Any(o=>o.IsLocked||o.IsHidden||o.IsReference||!o.Geometry.IsValid))
        {RhinoApp.WriteLine("Select 1–256 editable, visible, valid document objects; reference/locked objects refused.");return Result.Failure;}
        var docId=doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture);
        var spec=new JewellerySetSpecification(1,Guid.NewGuid(),docId,revision,"Jewellery set",
            selected.Select(o=>new JewellerySetMember(o.Id,null,string.IsNullOrWhiteSpace(o.Attributes.Name)||o.Attributes.Name.Any(char.IsControl)?o.ObjectType.ToString():o.Attributes.Name.Substring(0,Math.Min(120,o.Attributes.Name.Length)))).ToArray());
        using var dialog=new Dialog<bool>{Title="JJ — Jewellery workspace / native group approval",MinimumSize=new Size(650,400)};
        var layout=new DynamicLayout{Padding=new Padding(12),DefaultSpacing=new Size(8,8)};
        layout.AddRow(new Label{Text="Create ONE native Rhino group referencing the selected existing objects.\nNo geometry added, transformed, unioned, deleted or replaced.\nSource gemstone/setting/Smart IDs, layers and existing groups remain unchanged.\nThis is CAD organization, NOT a connected or physically validated assembly.\nNo shared parameters, dependency regeneration or AI assembly execution added."});
        layout.AddRow(new TextArea{ReadOnly=true,Height=230,Text=string.Join("\n",spec.Members.Select(m=>m.ObjectId+" — "+m.Label))});
        var approve=new Button{Text="Approve native design group"};var cancel=new Button{Text="Cancel"};approve.Click+=(_,_)=>dialog.Close(true);cancel.Click+=(_,_)=>dialog.Close(false);dialog.AbortButton=cancel;layout.AddRow(cancel,approve);dialog.Content=layout;
        if(!dialog.ShowModal(RhinoEtoApp.MainWindow))return Result.Cancel;
        try
        {
            if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber)throw new DomainValidationException("Active document changed.");
            spec.CheckContext(docId,plugin!.WorkspaceRevision(doc)??string.Empty);
            foreach(var member in spec.Members)
            {
                var current=doc.Objects.FindId(member.ObjectId);
                if(current is null||current.IsLocked||current.IsHidden||current.IsReference||!current.Geometry.IsValid)throw new DomainValidationException("Source object missing/protected/invalid; recapture.");
            }
            var undo=doc.BeginUndoRecord("JJ jewellery set organization");if(undo==0)return Result.Failure;
            var group=-1;var succeeded=false;var uncertain=false;
            try
            {
                group=doc.Groups.Add("JJ-Set-"+spec.SetId.ToString("N"),spec.Members.Select(m=>m.ObjectId));
                if(group<0)throw new InvalidOperationException("Rhino group creation refused.");
                var actual=doc.Groups.GroupMembers(group).Select(o=>o.Id).ToHashSet();
                if(!actual.SetEquals(spec.Members.Select(m=>m.ObjectId)))throw new InvalidOperationException("Group membership did not match approved object references.");
                succeeded=true;
            }
            catch(Exception ex)
            {
                if(group>=0)try{if(!doc.Groups.Delete(group))uncertain=true;}catch{uncertain=true;}
                RhinoApp.WriteLine("Group operation failed: "+ex.Message);
            }
            finally{try{if(!doc.EndUndoRecord(undo))uncertain=true;}catch{uncertain=true;}doc.Views.Redraw();}
            RhinoApp.WriteLine($"Native group result: created={succeeded}, recovery uncertain={uncertain}. Existing geometry unchanged. Inspect document; use Rhino Undo/Redo. No save/reopen verification claim.");
            return succeeded&&!uncertain?Result.Success:Result.Failure;
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException)
        {RhinoApp.WriteLine("Workspace operation refused: "+ex.Message);return Result.Failure;}
    }
}
