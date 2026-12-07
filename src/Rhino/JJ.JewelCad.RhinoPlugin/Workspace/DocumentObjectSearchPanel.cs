using System.Runtime.InteropServices;
using System.Globalization;
using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Search;
using Rhino;
using Rhino.Geometry;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

[Guid("03299D36-9557-4F62-BA40-71A38CE30362")]
public sealed class DocumentObjectSearchPanel:LiveWorkspacePanel
{
    private readonly TextBox _query=new(){Text="find all objects"};
    private readonly ListBox _results=new(){Height=250};
    private readonly TextArea _details=new(){ReadOnly=true,Height=160,Wrap=true};
    private readonly Label _status=new(){Text="No index/search yet. Source not runtime verified."};
    private DocumentObjectSearchIndex? _index;private string? _key;private CadObjectMatch[] _matches=Array.Empty<CadObjectMatch>();
    public DocumentObjectSearchPanel(uint documentSerialNumber)
    {
        var layout=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,8)};
        layout.AddRow(new Label{Text="JJ — local document object search"});layout.AddRow(DocumentStatus);layout.AddRow(_query);
        var run=new Button{Text="Capture / search actual active document"};run.Click+=(_,_)=>Guard(Search);layout.AddRow(run);
        layout.AddRow(_status);layout.AddRow(_results);layout.AddRow(_details);
        var select=new Button{Text="Select result"};select.Click+=(_,_)=>Guard(()=>Navigate(false,false));
        var zoom=new Button{Text="Select / zoom result"};zoom.Click+=(_,_)=>Guard(()=>Navigate(true,false));
        var all=new Button{Text="Select ALL matched objects"};all.Click+=(_,_)=>Guard(()=>Navigate(false,true));layout.AddRow(select,zoom,all);
        var properties=new Button{Text="Open contextual properties"};properties.Click+=(_,_)=>Panels.OpenPanel(typeof(JewelleryPropertiesPanel).GUID);layout.AddRow(properties);
        _results.SelectedIndexChanged+=(_,_)=>{if(_results.SelectedIndex>=0&&_results.SelectedIndex<_matches.Length)_details.Text=_matches[_results.SelectedIndex].MatchType+"\n"+_matches[_results.SelectedIndex].Evidence;};
        _query.TextChanged+=(_,_)=>ClearResults("Query edited; search again. No old results retained.");
        layout.AddRow(new Label{Text="Local grammar: find all objects/breps/curves/meshes/subd objects/extrusions/points;\nfind objects named <literal>; find objects on layer <exact full layer path>;\nfind registered category Ring/StoneSetting/Earring/Pendant/Necklace/Bracelet/Bangle/General;\nfind objects missing smart metadata; find objects with invalid smart metadata.\nNo provider upload. No semantic shape/material/assembly/parameter inference, similarity, hidden/isolate actions or project-file search.\nCapture max2000objects; larger documents refuse, never show partial search as complete."});
        Content=new Scrollable{Content=layout};
    }
    private static string Key(RhinoDoc doc)=>doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture)+"/"+(JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("No revision."));
    private void ClearResults(string message){_matches=Array.Empty<CadObjectMatch>();_results.Items.Clear();_details.Text=string.Empty;_status.Text=message;}
    private void Guard(Action action){try{action();}catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or OperationCanceledException){_index=null;_key=null;ClearResults("Search incomplete/refused: "+ex.Message);}}
    private void Search()
    {
        ClearResults("Preparing bounded local index…");var request=LocalObjectSearchLanguage.Interpret(_query.Text??string.Empty);
        var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("No active document.");var key=Key(doc);
        if(_index is null||_key!=key)
        {
            var objects=doc.Objects.Take(2001).ToArray();if(objects.Length>2000)throw new ArgumentException("Index budget exceeded; no complete result. Narrowing by selection is not implicit.");
            var rows=new List<IndexedCadObject>();
            foreach(var o in objects)
            {
                var geometry=o.Geometry??throw new ArgumentException("Object has no geometry.");
                var kind=geometry switch{Brep=>SearchGeometryKind.Brep,Curve=>SearchGeometryKind.Curve,Mesh=>SearchGeometryKind.Mesh,SubD=>SearchGeometryKind.SubD,Extrusion=>SearchGeometryKind.Extrusion,Rhino.Geometry.Point=>SearchGeometryKind.Point,_=>SearchGeometryKind.Other};
                var state=SearchMetadataState.Absent;ComponentCategory? category=null;
                if(o.Attributes.GetUserString(SmartComponentHost.Key) is not null)
                {
                    try{var config=SmartComponentHost.Read(o);category=config.Validate(SmartComponentHost.Catalogue).Category;state=SearchMetadataState.ValidatedSmartConfiguration;}
                    catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or System.Text.Json.JsonException){state=SearchMetadataState.InvalidSmartConfiguration;}
                }
                var name=o.Attributes.Name??string.Empty;var layer=doc.Layers.FindIndex(o.Attributes.LayerIndex)?.FullPath??string.Empty;
                if(name.Length>200||layer.Length>200)throw new ArgumentException("Object name/layer exceeds index field budget; no truncated matching.");
                rows.Add(new(o.Id,name,layer,kind,state,category));
            }
            if(Key(doc)!=key||RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber)throw new ArgumentException("Document changed during indexing.");
            _index=new(doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture),key,rows);_key=key;
        }
        _matches=_index.Find(request,doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture),key).ToArray();
        foreach(var match in _matches){var obj=doc.Objects.FindId(match.ObjectId)??throw new ArgumentException("Result disappeared.");_results.Items.Add(match.ObjectId+" · "+obj.ObjectType+" · "+new string((obj.Attributes.Name??string.Empty).Where(c=>!char.IsControl(c)).ToArray()));}
        _status.Text=_matches.Length==0?"No matches in the captured ObjectTable scope. Unsupported properties are not inferred.":_matches.Length+" actual object references matched. Review evidence; stale/protected objects cannot be selected by this panel.";
    }
    private void Navigate(bool zoom,bool all)
    {
        var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("No active document.");if(_index is null||_key!=Key(doc))throw new ArgumentException("Stale/wrong document; search again.");
        var ids=all?_matches.Select(m=>m.ObjectId).ToArray():_results.SelectedIndex>=0?new[]{_matches[_results.SelectedIndex].ObjectId}:throw new ArgumentException("Choose a result.");
        if(ids.Length==0)throw new ArgumentException("No matching objects.");
        var objects=ids.Select(id=>doc.Objects.FindId(id)??throw new ArgumentException("Deleted result; search again.")).ToArray();
        if(objects.Any(o=>o.IsHidden||o.IsLocked||o.IsReference))throw new ArgumentException("One or more results are protected; no selection changed.");
        var bounds=BoundingBox.Empty;if(zoom){foreach(var o in objects)bounds.Union(o.Geometry.GetBoundingBox(true));if(!bounds.IsValid)throw new ArgumentException("No valid zoom bounds.");if(doc.Views.ActiveView is null)throw new ArgumentException("No active viewport.");}
        doc.Objects.UnselectAll();foreach(var o in objects)if(o.Select(true)==0)throw new ArgumentException("Rhino refused selection; selection may be partial. Geometry unchanged.");
        if(zoom)doc.Views.ActiveView!.ActiveViewport.ZoomBoundingBox(bounds);doc.Views.Redraw();
        _status.Text="Selection/zoom API invoked on actual references; no geometry modified. Search again if revision changed.";
    }
    protected override void RefreshDocument(RhinoDoc? document)
    {
        if(_index is not null&&(document is null||Key(document)!=_key)){_index=null;_key=null;ClearResults("STALE — active document/revision changed. Capture/search again.");}
    }
}
