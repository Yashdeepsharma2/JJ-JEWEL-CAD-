using Eto.Forms;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

[System.Runtime.InteropServices.Guid("D1C2B65C-2F78-4599-A102-1770B73894DA")]
public sealed class PatternDesignerPanel : LiveWorkspacePanel
{
    private readonly DropDown _kind=new();private readonly TextBox _source=new(),_guide=new(),_exclude=new();
    private readonly TextBox _origin=new(){Text="0,0,0"},_direction=new(){Text="1,0,0"};
    private readonly NumericStepper _count=NativePatternConnectorTools.Field(1,128,8),_pitch=NativePatternConnectorTools.Field(.001,500,2),_radius=NativePatternConnectorTools.Field(.001,500,10),_start=NativePatternConnectorTools.Field(-360,360,0),_sweep=NativePatternConnectorTools.Field(-360,360,360),_rotation=NativePatternConnectorTools.Field(-360,360,0),_scale=NativePatternConnectorTools.Field(-1,1,0),_columns=NativePatternConnectorTools.Field(1,128,4);
    private readonly CheckBox _approval=new(){Text="Approve exact preview and warnings as independent NEW copies (not live Smart/setting instances)."};
    private readonly TextArea _status=new(){ReadOnly=true,Height=220,Wrap=true};private PatternDesignerSession? _session;private NativeGeometryPreview? _preview;private bool _applying;
    public PatternDesignerPanel(uint documentSerialNumber)
    {
        var layout=NativePatternConnectorTools.Layout();layout.AddRow(DocumentStatus);layout.AddRow(new Label{Text="JJ Pattern & Array Designer — same Rhino document. Bounded 1–128 independent editable copies. No complete pavé/halo/assembly claim."});
        foreach(var name in Enum.GetNames(typeof(JewelleryPatternKind)))_kind.Items.Add(name);_kind.SelectedIndex=0;layout.AddRow(_kind);
        layout.AddRow(new Label{Text="Actual source GUID / optional actual curve or single-face Brep guide GUID"});layout.AddRow(_source);layout.AddRow(_guide);
        Add(layout,"Use exactly one selected source",()=>_source.Text=Selected());Add(layout,"Use exactly one selected guide",()=>_guide.Text=Selected());
        layout.AddRow(new Label{Text="Count / fixed pitch mm / circular radius mm"},_count,_pitch,_radius);
        layout.AddRow(new Label{Text="Circle start / signed sweep degrees; full circles omit duplicated seam"},_start,_sweep);
        layout.AddRow(new Label{Text="Rotation step degrees / additive scale step / UV columns"},_rotation,_scale,_columns);
        layout.AddRow(new Label{Text="Linear/circle origin mm (X,Y,Z) / linear direction vector. Mirror plane is world YZ through origin."});layout.AddRow(_origin,_direction);
        layout.AddRow(new Label{Text="Explicit zero-based exclusions, comma separated; remaining indexes retain original positions"});layout.AddRow(_exclude);
        layout.AddRow(new Label{Text="Source pivot = actual bounding-box centre; source local frame = world XY. Curve target Z follows tangent; surface target Z follows oriented normal. SurfaceUV samples cell centres in underlying UV domain, NOT equal physical spacing. CurveLength uses arc length; CurveParameter does NOT. Curve/surface modes ignore origin/direction/pitch/radius; circle uses XY plane only."});
        Add(layout,"Build actual detached preview & validate",Build);
        layout.AddRow(_approval);Add(layout,"Apply reviewed independent instances",()=>{var s=_session??throw new DomainValidationException("Build preview first.");try{_applying=true;s.Apply(_approval.Checked==true,CancellationToken.None);}finally{_applying=false;}Invalidate();_status.Text="Insertion checks passed; inspect editable instances. Original retained. Use Rhino Undo/Redo. Stored recipe is provenance only, NOT automatic live reconstruction.";});
        Add(layout,"Cancel / reset preview",()=>{Invalidate();_status.Text="Detached preview discarded, no document objects inserted.";});
        layout.AddRow(new Label{Text="Not available: linked parametric regeneration/source replacement, exact collision/clearance, attractors/random variation, multi-source assemblies, specialized pavé/halo/cluster settings, footprint boundary clearance or AI execution. Existing setting engines remain separate; repeating one stone does NOT generate a connected setting."});layout.AddRow(_status);
        foreach(var field in new[]{_source,_guide,_exclude,_origin,_direction})field.TextChanged+=(_,_)=>Invalidate();foreach(var field in new[]{_count,_pitch,_radius,_start,_sweep,_rotation,_scale,_columns})field.ValueChanged+=(_,_)=>Invalidate();_kind.SelectedIndexChanged+=(_,_)=>Invalidate();
        Disposed+=(_,_)=>Invalidate();Content=new Scrollable{Content=layout};
    }
    private static string Selected(){var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No active Rhino document.");var selection=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();if(selection.Length!=1)throw new DomainValidationException("Select exactly one actual object.");return selection[0].Id.ToString("D");}
    private void Add(DynamicLayout layout,string text,Action action){var button=new Button{Text=text};button.Click+=(_,_)=>{try{action();}catch(Exception ex){Invalidate();_status.Text="Pattern refused/failed: "+ex.Message;}};layout.AddRow(button);}
    private void Invalidate(){_approval.Checked=false;_preview?.Dispose();_preview=null;_session?.Dispose();_session=null;}
    private void Build()
    {
        Invalidate();var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No active document.");var o=SurfaceWorkshopPlan.ParsePoints(_origin.Text);var v=SurfaceWorkshopPlan.ParsePoints(_direction.Text);if(o.Count!=1||v.Count!=1)throw new DomainValidationException("One explicit origin and direction required.");
        var excluded=(_exclude.Text??"").Split(new[]{',',' '},StringSplitOptions.RemoveEmptyEntries).Select(int.Parse);
        var definition=new JewelleryPatternDefinition((JewelleryPatternKind)_kind.SelectedIndex,(int)_count.Value,_pitch.Value,_radius.Value,_start.Value,_sweep.Value,_rotation.Value,_scale.Value,(int)_columns.Value,excluded);
        _session=PatternDesignerSession.Build(doc,Guid.Parse(_source.Text),string.IsNullOrWhiteSpace(_guide.Text)?null:Guid.Parse(_guide.Text),definition,new Point3d(o[0].X,o[0].Y,o[0].Z),new Vector3d(v[0].X,v[0].Y,v[0].Z),CancellationToken.None);
        _preview=new NativeGeometryPreview(doc,_session.Output);_preview.Show();_status.Text=$"Detached actual geometry: {_session.Output.Count} copies.\n"+string.Join("\n",_session.Warnings);
    }
    protected override void RefreshDocument(RhinoDoc? document){if(_applying||_session is null)return;try{_session.Check();}catch(Exception ex){Invalidate();_status.Text="Preview invalidated: "+ex.Message;}}
}
