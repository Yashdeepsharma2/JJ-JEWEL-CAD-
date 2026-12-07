using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.AI;
using Rhino;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal static class StudioReferenceControls
{
    private const string Key="JJ.JewelCad.Studio.ReferenceSnapshot.v1";
    internal static void Show(RhinoDoc doc)
    {
        using var dialog=new Dialog{Title="JJ — document-linked reference bookmark",MinimumSize=new Size(650,430)};
        var layout=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,8)};
        var text=new TextArea{ReadOnly=true,Height=250,Wrap=true};var load=new Button{Text="Read / resolve stored references"};var store=new Button{Text="Review replacing bookmark with current selection"};var close=new Button{Text="Close"};
        void Current(){if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber)throw new ArgumentException("Active document changed.");}
        void Guard(Action action){try{Current();action();}catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or OverflowException or System.Text.Json.JsonException){text.Text="Reference operation refused: "+ex.Message+"\nNo automatic geometry or metadata repair performed.";}}
        load.Click+=(_,_)=>Guard(()=>{
            var value=doc.Strings.GetValue(Key);if(string.IsNullOrEmpty(value)){text.Text="No saved bookmark in this document. No history/recovery state inferred.";return;}
            var saved=StudioReferenceSnapshots.Parse(value);
            var missing=StudioReferenceSnapshots.Missing(saved,saved.ObjectIds.Where(id=>doc.Objects.FindId(id) is not null));
            text.Text="Bookmark "+saved.SnapshotId+" version "+saved.Version+"\nUnits at capture: "+saved.Units+"; current: "+doc.ModelUnitSystem+"\nMissing references: "+missing.Length+"\n"+string.Join("\n",saved.ObjectIds.Select(id=>id+(missing.Contains(id)?" MISSING — deliberate recovery required":" resolves (geometry/metadata not verified)")))+"\nReferences only. No reattachment, recreation, approvals, replay, full project history or validity pass.";
        });
        store.Click+=(_,_)=>Guard(()=>{
            var selected=doc.Objects.GetSelectedObjects(false,false).Take(257).Select(o=>o.Id).ToArray();
            if(selected.Length<1||selected.Length>256)throw new ArgumentException("Select1–256existing objects to bookmark; empty selection never expands to whole document.");
            var prior=doc.Strings.GetValue(Key);var old=string.IsNullOrEmpty(prior)?null:StudioReferenceSnapshots.Parse(prior);
            var snapshot=new StudioReferenceSnapshot(1,old?.SnapshotId??Guid.NewGuid(),checked((old?.Version??0)+1),DateTimeOffset.UtcNow,doc.ModelUnitSystem.ToString(),selected);
            var value=StudioReferenceSnapshots.Serialize(snapshot);var revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("No revision.");
            using var approve=new Dialog<bool>{Title="Approve document metadata bookmark"};var controls=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,8)};
            controls.AddRow(new Label{Text="Replace ONE document string with these object references. Prior bookmark is overwritten, not archived.\nNo geometry changed. Persist with native Rhino Save; this does not save the file.\nRhino undo for document strings is NOT established. Cancel preserves metadata."});controls.AddRow(new TextArea{ReadOnly=true,Height=200,Text=string.Join("\n",selected)});
            var yes=new Button{Text="Approve metadata replacement"};var no=new Button{Text="Cancel"};yes.Click+=(_,_)=>approve.Close(true);no.Click+=(_,_)=>approve.Close(false);approve.AbortButton=no;controls.AddRow(no,yes);approve.Content=controls;
            if(!approve.ShowModal(RhinoEtoApp.MainWindow)){text.Text="Cancelled; bookmark unchanged.";return;}
            Current();if(JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=revision||doc.Strings.GetValue(Key)!=prior||!doc.Objects.GetSelectedObjects(false,false).Select(o=>o.Id).OrderBy(id=>id).SequenceEqual(selected.OrderBy(id=>id)))throw new ArgumentException("Document, bookmark or selection changed; recapture.");
            try
            {
                doc.Strings.SetString(Key,value);
                if(doc.Strings.GetValue(Key)!=value)throw new InvalidOperationException("Metadata postcondition failed.");
                doc.Modified=true;
            }
            catch
            {
                try{if(string.IsNullOrEmpty(prior))doc.Strings.Delete(Key);else doc.Strings.SetString(Key,prior);var restored=doc.Strings.GetValue(Key);if(string.IsNullOrEmpty(prior)?!string.IsNullOrEmpty(restored):restored!=prior)RhinoApp.WriteLine("REFERENCE METADATA RECOVERY REQUIRED: prior bookmark restoration not confirmed.");}
                catch{RhinoApp.WriteLine("REFERENCE METADATA RECOVERY REQUIRED: rollback failed. Inspect document strings before saving.");}
                throw;
            }
            text.Text="Bookmark written to active document metadata. Use native Save, reopen and resolve to verify persistence. No file save or geometry recovery claimed.";
        });
        close.Click+=(_,_)=>dialog.Close();layout.AddRow(new Label{Text="Small reference bookmark inside the authoritative Rhino document. NOT unified design history or recovery.\nMissing references are reported, never silently deleted or recreated."});layout.AddRow(load,store);layout.AddRow(text);layout.AddRow(close);dialog.Content=layout;dialog.ShowModal(RhinoEtoApp.MainWindow);
    }
}
