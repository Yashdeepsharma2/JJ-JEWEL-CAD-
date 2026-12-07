using System.Runtime.InteropServices;
using System.Globalization;
using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.Domain.History;
using JJ.JewelCad.Contracts;
using Rhino;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

[Guid("7A1A9867-E3BB-4CBD-BA05-330ED2851067")]
public sealed class OperationHistoryPanel:LiveWorkspacePanel
{
    private readonly ListBox _events=new(){Height=230};private readonly TextArea _details=new(){ReadOnly=true,Height=190,Wrap=true};private readonly Label _status=new(){Text="No captured events."};
    private readonly List<RhinoDocumentChange> _rows=new();private uint? _document;private long _cursor;private bool _truncated;
    public OperationHistoryPanel(uint documentSerialNumber)
    {
        var layout=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,8)};layout.AddRow(new Label{Text="JJ — native history controls / actual change feed"});layout.AddRow(DocumentStatus);layout.AddRow(_status);layout.AddRow(_events);layout.AddRow(_details);
        var undo=new Button{Text="Review native Undo LAST action"};undo.Click+=(_,_)=>Act(NativeHistoryAction.UndoLast);
        var redo=new Button{Text="Review native Redo LAST undone action"};redo.Click+=(_,_)=>Act(NativeHistoryAction.RedoLast);layout.AddRow(undo,redo);
        var select=new Button{Text="Select event's currently resolvable objects"};select.Click+=(_,_)=>{
            try
            {
                var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("No document.");if(_document!=doc.RuntimeSerialNumber||_events.SelectedIndex<0)throw new ArgumentException("Select a current-document event.");
                var entry=_rows[_events.SelectedIndex];var ids=entry.ObjectIds.Select(id=>Guid.TryParse(id,out var parsed)?parsed:Guid.Empty).ToArray();
                if(ids.Length==0||ids.Any(id=>id==Guid.Empty))throw new ArgumentException("Event has no usable object IDs; not every event represents geometry.");
                var objects=ids.Select(id=>doc.Objects.FindId(id)??throw new ArgumentException("Historical object is deleted/unavailable; no restoration inferred.")).ToArray();
                if(objects.Any(o=>o.IsLocked||o.IsHidden||o.IsReference))throw new ArgumentException("Protected historical object; selection unchanged.");
                doc.Objects.UnselectAll();foreach(var obj in objects)if(obj.Select(true)==0)throw new ArgumentException("Selection refused; may be partial, geometry unchanged.");doc.Views.Redraw();
            }
            catch(Exception ex)when(ex is ArgumentException or InvalidOperationException){_details.Text="Navigation refused: "+ex.Message;}
        };layout.AddRow(select);
        _events.SelectedIndexChanged+=(_,_)=>{if(_events.SelectedIndex>=0&&_events.SelectedIndex<_rows.Count){var e=_rows[_events.SelectedIndex];_details.Text="Event sequence: "+e.Sequence+"\nDocument: "+e.DocumentId+"\nRevision: "+e.DocumentRevision+"\nKind: "+e.Kind+"\nUTC: "+e.OccurredAt.ToString("O")+"\nObjects (possibly truncated by existing feed): "+string.Join(", ",e.ObjectIds)+"\nEvent observation only. No operation-level success, approval, native undo-record mapping or recovery checkpoint inferred.";}};
        layout.AddRow(new Label{Text="Native Rhino undo stack remains authoritative. Buttons do NOT target the selected event/receipt.\nFeed is bounded, session-only and may include selection/attribute events—not a reversible operation log.\nNo selective historical undo, custom redo replay, checkpoint restore or interruption recovery is implemented.\nNo unrestricted commands/scripts. Geometry validation/related-component integrity must be inspected after native undo/redo."});Content=new Scrollable{Content=layout};
    }
    private static NativeHistoryContext Capture(RhinoDoc doc)
    {
        if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber)throw new ArgumentException("Wrong active document.");
        if(doc.InCommand(false)>0)throw new ArgumentException("Finish the active Rhino command before native undo/redo review.");
        return new(doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture),JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("No revision."),doc.NextUndoRecordSerialNumber,doc.UndoRecordingIsActive,doc.UndoActive,doc.RedoActive,doc.UndoRecordingEnabled);
    }
    private void Act(NativeHistoryAction action)
    {
        try
        {
            var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("No active document.");var captured=Capture(doc);NativeUndoReview.Validate(action,captured,captured);
            using var dialog=new Dialog<bool>{Title="Approve native "+action};var layout=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,8)};
            layout.AddRow(new Label{Text="Invoke Rhino's sequential "+action+" on active document "+captured.DocumentId+".\nNOT the selected historical event. Last native action may be external/non-JJ.\nStack availability and recovery coverage are UNKNOWN until native API responds.\nNo new undo record/checkpoint will be created by this control. No selective dependency-safe reversal claim.\nInspect resulting geometry/parameters/constraints using existing tools."});
            var yes=new Button{Text="Approve native sequential action"};var no=new Button{Text="Cancel"};yes.Click+=(_,_)=>dialog.Close(true);no.Click+=(_,_)=>dialog.Close(false);dialog.AbortButton=no;layout.AddRow(no,yes);dialog.Content=layout;
            if(!dialog.ShowModal(RhinoEtoApp.MainWindow)){_details.Text="Cancelled; no native undo/redo invoked.";return;}
            NativeUndoReview.Validate(action,captured,Capture(doc));
            // No BeginUndoRecord and no custom replay: let Rhino own its undo/redo stack.
            var outcome=action==NativeHistoryAction.UndoLast?doc.Undo():doc.Redo();doc.Views.Redraw();
            _details.Text="Native "+action+" returned "+outcome+". "+(outcome?"Rhino reports action performed; expected geometry/metadata postconditions have NOT been independently verified.":"No successful action claimed; stack may be empty or action refused.");
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException){_details.Text="Native history action refused/failed: "+ex.Message+". No recovery success claimed.";}
    }
    protected override void RefreshDocument(RhinoDoc? document)
    {
        if(document is null||_document!=document.RuntimeSerialNumber){_document=document?.RuntimeSerialNumber;_cursor=0;_rows.Clear();_events.Items.Clear();_details.Text=string.Empty;_truncated=false;}
        if(document is null){_status.Text="No active document; history cleared.";return;}
        var feed=JJJewelCadPlugin.Instance?.WorkspaceChanges(document,_cursor);if(feed is null){_status.Text="Actual change feed unavailable.";return;}
        _truncated|=feed.HistoryTruncated;_cursor=feed.Cursor;
        if(feed.Changes.Length>0)
        {
            _rows.AddRange(feed.Changes);if(_rows.Count>200){_rows.RemoveRange(0,_rows.Count-200);_truncated=true;}
            _events.Items.Clear();foreach(var e in _rows)_events.Items.Add(e.Sequence+" · "+e.OccurredAt.ToString("HH:mm:ss")+" · "+e.Kind+" · IDs="+e.ObjectIds.Length);
        }
        _status.Text="Retained local events: "+_rows.Count+"; truncated="+_truncated+"; more feed pages="+feed.HasMore+". Undo/redo availability: UNKNOWN; no per-event stack mapping.";
    }
}
