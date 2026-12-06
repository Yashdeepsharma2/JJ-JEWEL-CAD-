using System.Runtime.InteropServices;
using System.Text.Json;
using Eto.Drawing;
using Eto.Forms;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Serialization;
using Rhino;
using Rhino.Commands;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

[Guid("6C26E9EC-733E-4C5C-8C20-FED6B7E73030")]
public sealed class SmartComponentLibraryPanel : LiveWorkspacePanel
{
    private readonly DropDown _category = new();
    private readonly TextBox _search = new() { PlaceholderText = "Search name, description, exact component ID…" };
    private readonly ListBox _list = new() { Height = 210 };
    private readonly TextArea _details = new() { ReadOnly = true, Height = 190, Wrap = true };
    private readonly Label _status = new();
    private readonly CheckBox _onlyFavourites = new() { Text = "Favourites only" };
    private readonly CheckBox _recent = new() { Text = "Recently used first" };
    private readonly Drawable _thumbnail = new() { Height = 130 };
    private HashSet<string>? _loadedIds;
    private SettingMesh? _mesh;
    private List<SmartJewelleryComponent> _visible = new();
    private readonly HashSet<string> _favourites = new(StringComparer.Ordinal);
    private readonly List<string> _recents = new();
    private readonly string _statePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JJ-JEWEL-CAD","SmartLibraryPreferences.v1.json");
    public SmartComponentLibraryPanel(uint documentSerialNumber)
    {
        var layout = NativePatternConnectorTools.Layout();
        layout.AddRow(new Label { Text = "JJ — Smart Jewellery Component Library" }); layout.AddRow(DocumentStatus);
        _category.Items.Add("All categories"); foreach(var c in Enum.GetNames(typeof(ComponentCategory))) _category.Items.Add(c); _category.SelectedIndex=0;
        layout.AddRow(_category); layout.AddRow(_search); layout.AddRow(_onlyFavourites,_recent); layout.AddRow(_list);
        layout.AddRow(new Label { Text = "Thumbnail: generated source mesh, NOT Rhino verification" }); layout.AddRow(_thumbnail); layout.AddRow(_details); layout.AddRow(_status);
        var favourite = new Button { Text="Toggle favourite" }; favourite.Click += (_,_) => Safe(() => { if(Current is {} c) { if(!_favourites.Add(c.ComponentId)) _favourites.Remove(c.ComponentId); SaveState(); Reload(); } });
        var insert = new Button { Text="Configure / preview / insert" }; insert.Click += (_,_) => Safe(()=> Configure(false,false));
        var edit = new Button { Text="Edit selected Rhino component / pose" }; edit.Click += (_,_) => Safe(()=> Configure(true,false));
        var replace = new Button { Text="Replace selected with browsed component" }; replace.Click += (_,_) => Safe(()=>Configure(true,true));
        var save = new Button { Text="Save selected configuration…" }; save.Click += (_,_) => Safe(SaveConfiguration);
        var load = new Button { Text="Load configuration & review insertion…" }; load.Click += (_,_) => Safe(LoadConfiguration);
        var exportLibrary = new Button { Text="Export canonical library manifest…" }; exportLibrary.Click += (_,_)=>Safe(()=> {
            using var dialog=new SaveFileDialog {Title="Export smart library references",FileName="jj-smart-library.json"};
            if(dialog.ShowDialog(this)==DialogResult.Ok)AtomicWrite(dialog.FileName,SmartComponentJson.SerializeManifest(SmartComponentHost.Catalogue.Components,SmartComponentHost.Catalogue));
        });
        var importLibrary = new Button {Text="Load validated library manifest…"}; importLibrary.Click += (_,_)=>Safe(()=> {
            using var dialog=new OpenFileDialog {Title="Load canonical library references"};if(dialog.ShowDialog(this)!=DialogResult.Ok)return;
            if(new FileInfo(dialog.FileName).Length>256000)throw new ArgumentException("Manifest budget exceeded.");
            var resolved=SmartComponentJson.ParseManifest(File.ReadAllText(dialog.FileName),SmartComponentHost.Catalogue);
            _loadedIds=resolved.Select(c=>c.ComponentId).ToHashSet(StringComparer.Ordinal);Reload();_status.Text="Manifest resolved to exact bundled IDs/versions; no executable definitions were loaded.";
        });
        var allLibrary = new Button {Text="Show all bundled definitions"};allLibrary.Click += (_,_)=>Safe(()=>{_loadedIds=null;Reload();});
        layout.AddRow(exportLibrary,importLibrary);layout.AddRow(allLibrary);
        layout.AddRow(favourite,insert); layout.AddRow(edit); layout.AddRow(replace); layout.AddRow(save,load);
        layout.AddRow(new Label { Text="This browser reuses StandardComponentLibrary builders; static parts expose pose only. More native ring/gem/setting tools remain in Jewellery Properties. No auto-fitting, mechanism or manufacturing claim." });
        _search.TextChanged += (_,_)=>Safe(Reload); _category.SelectedIndexChanged += (_,_)=>Safe(Reload);
        _onlyFavourites.CheckedChanged += (_,_)=>Safe(Reload); _recent.CheckedChanged += (_,_)=>Safe(Reload); _list.SelectedIndexChanged += (_,_)=>Safe(ShowDetails);
        _thumbnail.Paint += (_,e)=> DrawThumbnail(e.Graphics);
        Content=new Scrollable { Content=layout }; Safe(()=>{ LoadState(); Reload(); });
    }
    private SmartJewelleryComponent? Current => _list.SelectedIndex>=0 && _list.SelectedIndex<_visible.Count ? _visible[_list.SelectedIndex] : null;
    private void Safe(Action action) { try { action(); } catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or JsonException) { _status.Text="Refused: "+ex.Message; } }
    private void Reload()
    {
        var catalogue=SmartComponentHost.Catalogue;
        var found=catalogue.Search(_search.Text,_category.SelectedIndex<=0?null:(ComponentCategory?)(_category.SelectedIndex-1))
            .Where(c=>(_loadedIds is null || _loadedIds.Contains(c.ComponentId)) && (_onlyFavourites.Checked!=true || _favourites.Contains(c.ComponentId)));
        if(_recent.Checked==true) found=found.OrderBy(c=>_recents.Contains(c.ComponentId)?_recents.IndexOf(c.ComponentId):int.MaxValue);
        _visible=found.ToList(); _list.Items.Clear(); foreach(var c in _visible) _list.Items.Add(c.Name+" · "+c.ComponentType+" · v"+c.Version);
        _list.SelectedIndex=_visible.Count>0?0:-1; ShowDetails();
    }
    private void ShowDetails()
    {
        _mesh=null; if(Current is not {} c) { _details.Text="No matching component."; _thumbnail.Invalidate(); return; }
        _details.Text=c.ComponentId+"@"+c.Version+" | schema "+c.SchemaVersion+" | "+c.Category+"\n"+c.Description+"\n"+
            c.GenerationDefinition+"\nParameters: "+string.Join("; ",c.ParameterSchema.Select(p=>p.Name+" = "+p.DefaultValue.Number+" ["+p.Minimum?.Number+", "+p.Maximum?.Number+"] "+p.Kind))+"\n"+
            "Dependencies: "+string.Join(", ",c.Dependencies)+"\nAnchors: "+string.Join(", ",c.Compatibility.Select(a=>a.Name+"/"+a.Kind))+"\n"+c.MaterialDisclaimer+"\n"+c.PreviewDisclaimer;
        _mesh=c.Generate(c.DefaultValues); _thumbnail.Invalidate();
    }
    private void DrawThumbnail(Graphics graphics)
    {
        if(_mesh is null)return;
        var vertices=_mesh.Vertices; var points=vertices.Select(v=>new PointF((float)(v.X-v.Y*.5),(float)(v.Z+v.Y*.35))).ToArray();
        var minX=points.Min(p=>p.X);var maxX=points.Max(p=>p.X);var minY=points.Min(p=>p.Y);var maxY=points.Max(p=>p.Y);
        var scale=(float)Math.Min(Math.Max(1,_thumbnail.Width-16)/Math.Max(.01,maxX-minX),Math.Max(1,_thumbnail.Height-16)/Math.Max(.01,maxY-minY));
        using var pen=new Pen(Colors.Goldenrod,1); var indices=_mesh.TriangleIndices; var step=Math.Max(1,indices.Count/1800)*3;
        for(var i=0;i+2<indices.Count;i+=step) for(var edge=0;edge<3;edge++) { var a=points[indices[i+edge]];var b=points[indices[i+(edge+1)%3]];
            graphics.DrawLine(pen,8+(a.X-minX)*scale,_thumbnail.Height-8-(a.Y-minY)*scale,8+(b.X-minX)*scale,_thumbnail.Height-8-(b.Y-minY)*scale); }
    }
    private void Configure(bool editing,bool replacement)
    {
        var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("Open a Rhino document.");var revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("Revision unavailable.");
        SmartComponentConfiguration? prior=null; Guid? target=null;
        if(editing) { var selected=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray(); if(selected.Length!=1)throw new ArgumentException("Select exactly one smart-library object."); target=selected[0].Id;prior=SmartComponentHost.Read(selected[0]); }
        var definition=editing&&!replacement?SmartComponentHost.Catalogue.Resolve(prior!.DefinitionId,prior.DefinitionVersion):Current??throw new ArgumentException("Choose a library component.");
        if(replacement && prior is not null && definition.ComponentId!=prior.DefinitionId) prior=prior with {DefinitionId=definition.ComponentId,DefinitionVersion=definition.Version,Values=new Dictionary<string,double>(definition.DefaultValues)};
        using var editor=new SmartComponentParameterDialog(definition,prior); if(!editor.ShowModal(RhinoEtoApp.MainWindow)||editor.Configuration is null)return;
        // Replacement baseline must be read from target metadata by the host, never from the proposed replacement.
        var result=SmartComponentHost.Execute(doc,editor.Configuration,revision,target);_status.Text="Smart component host result: "+result;
        if(result==Result.Success)
        {
            _recents.Remove(definition.ComponentId);_recents.Insert(0,definition.ComponentId);if(_recents.Count>40)_recents.RemoveAt(_recents.Count-1);
            try { SaveState(); } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { _status.Text="Geometry committed; recent-preference save failed. Do not repeat insertion to retry preferences."; }
        }
        else _status.Text="Host did not confirm success (cancel/refusal/failure). Inspect Rhino operation log before retrying.";
    }
    private void SaveConfiguration()
    {
        var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("Open a document.");var selected=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();if(selected.Length!=1)throw new ArgumentException("Select one smart component.");
        var config=SmartComponentHost.Read(selected[0]);using var dialog=new SaveFileDialog { Title="Save smart component configuration",FileName=config.DefinitionId+".smart.json" };
        if(dialog.ShowDialog(this)!=DialogResult.Ok)return; AtomicWrite(dialog.FileName,SmartComponentJson.Serialize(config,SmartComponentHost.Catalogue));_status.Text="Configuration saved; this is parameter data, not a .3dm or inventory item.";
    }
    private void LoadConfiguration()
    {
        using var dialog=new OpenFileDialog {Title="Load smart component configuration"};if(dialog.ShowDialog(this)!=DialogResult.Ok)return;
        if(new FileInfo(dialog.FileName).Length>32000)throw new ArgumentException("Configuration exceeds budget.");
        var config=SmartComponentJson.Parse(File.ReadAllText(dialog.FileName),SmartComponentHost.Catalogue) with { InstanceId=Guid.NewGuid() };
        var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("Open a document.");var revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("Revision unavailable.");
        using var editor=new SmartComponentParameterDialog(SmartComponentHost.Catalogue.Resolve(config.DefinitionId,config.DefinitionVersion),config);
        if(editor.ShowModal(RhinoEtoApp.MainWindow)&&editor.Configuration is not null)_status.Text="Loaded configuration host result: "+SmartComponentHost.Execute(doc,editor.Configuration,revision);
    }
    private sealed record Preferences(int SchemaVersion,string[] Favourites,string[] Recents);
    private void LoadState()
    {
        if(!File.Exists(_statePath))return;if(new FileInfo(_statePath).Length>32000)throw new ArgumentException("Preference file too large.");
        var p=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(_statePath),new JsonSerializerOptions {UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow})??throw new ArgumentException("Missing preferences.");
        if(p.SchemaVersion!=1||p.Favourites is null||p.Recents is null||p.Favourites.Length>2000||p.Recents.Length>40||p.Favourites.Distinct().Count()!=p.Favourites.Length||p.Recents.Distinct().Count()!=p.Recents.Length)throw new ArgumentException("Invalid preferences.");
        var ids=SmartComponentHost.Catalogue.Components.Select(c=>c.ComponentId).ToHashSet(StringComparer.Ordinal);if(p.Favourites.Concat(p.Recents).Any(id=>!ids.Contains(id)))throw new ArgumentException("Preferences reference missing component IDs.");
        _favourites.UnionWith(p.Favourites);_recents.AddRange(p.Recents);
    }
    private void SaveState()=>AtomicWrite(_statePath,JsonSerializer.Serialize(new Preferences(1,_favourites.OrderBy(s=>s,StringComparer.Ordinal).ToArray(),_recents.ToArray())));
    private static void AtomicWrite(string path,string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);var temporary=path+".tmp-"+Guid.NewGuid().ToString("N");
        try{File.WriteAllText(temporary,content);File.Move(temporary,path,true);}finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    protected override void RefreshDocument(RhinoDoc? document) { if(document is null)_status.Text="Open a Rhino document for insertion/editing."; }
}
