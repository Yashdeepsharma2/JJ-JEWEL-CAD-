using Eto.Forms;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Geometry;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

[System.Runtime.InteropServices.Guid("18EF4C7D-17F5-433D-B3EF-647D3D5BA568")]
public sealed class DecorationDesignerPanel : LiveWorkspacePanel
{
    private readonly DropDown _operation=new();private readonly TextBox _path=new(),_host=new(),_direction=new(){Text="0,0,-1"};
    private readonly NumericStepper _width=NativePatternConnectorTools.Field(.02,20,1),_depth=NativePatternConnectorTools.Field(.01,10,.5),_count=NativePatternConnectorTools.Field(1,64,12);
    private readonly CheckBox _approve=new(){Text="Reviewed exact geometry/warnings. Approve NEW projected curves or separately confirm host replacement in final review."};
    private readonly TextArea _status=new(){ReadOnly=true,Height=220,Wrap=true};private NativePreparedGeometry? _draft;private SurfaceWorkshopSession? _projection;private NativeGeometryPreview? _preview;
    private RhinoDoc? _doc;private string? _revision;private double _tolerance,_angleTolerance;private bool _applying;
    public DecorationDesignerPanel(uint documentSerialNumber)
    {
        var layout=NativePatternConnectorTools.Layout();layout.AddRow(DocumentStatus);layout.AddRow(new Label{Text="Surface Decoration & Engraving — geometry mode, NOT render texture. Explicit mm. Existing text/finishing/surface/pattern engines reused."});
        foreach(var name in Enum.GetNames(typeof(JewelleryDecorationOperation)))_operation.Items.Add(name);_operation.Items.Add("ProjectDecorationCurves");_operation.SelectedIndex=0;
        layout.AddRow(_operation);layout.AddRow(new Label{Text="Actual source curve GUID / optional host or projection Brep GUID"});layout.AddRow(_path);layout.AddRow(_host);
        Add(layout,"Capture exactly one selected path",()=>_path.Text=Selection());Add(layout,"Capture exactly one selected host/target",()=>_host.Text=Selection());
        layout.AddRow(new Label{Text="Bead or pipe diameter mm / planar relief height-depth mm / bead count"},_width,_depth,_count);
        layout.AddRow(new Label{Text="Spheres: full sphere diameter, equal arc-length centres, one row; no surface fitting. Pipe: round section, path is centreline, depth field must equal radius; actual cut depth depends on placement. Relief: width determined by closed boundary, extrusion along inferred curve-plane normal (+ raised / − recessed). Explicit preview required."});
        layout.AddRow(new Label{Text="Projection direction vector (used ONLY by ProjectDecorationCurves)"});layout.AddRow(_direction);
        Add(layout,"Build actual detached preview & validation",Build);layout.AddRow(_approve);Add(layout,"Apply reviewed decoration",Apply);
        Add(layout,"Cancel/reset preview",()=>{Invalidate();_status.Text="Detached preview discarded; no document objects changed.";});
        Add(layout,"Existing text engraving — separate explicit text review",()=>{Invalidate();NativeTextTool.Run(RhinoDoc.ActiveDoc??throw new DomainValidationException("No document."),true);});
        Add(layout,"Existing raised text — separate explicit text review",()=>{Invalidate();NativeTextTool.Run(RhinoDoc.ActiveDoc??throw new DomainValidationException("No document."),false,true);});
        Add(layout,"Pattern & Array Designer — independent geometry only",()=>Panels.OpenPanel(typeof(PatternDesignerPanel).GUID));
        layout.AddRow(new Label{Text="NOT IMPLEMENTED here: arbitrary-surface text, multi-row/variable milgrain, inlay pairs, filigree network/openwork, texture families, Smart profile storage, live parametric regeneration, advanced AI decoration plans. Existing text tool supports its own explicit planar/cylindrical mapping, installed exact fonts and separate approvals—not arbitrary surface conformity."});
        layout.AddRow(_status);
        _operation.SelectedIndexChanged+=(_,_)=>Invalidate();foreach(var t in new[]{_path,_host,_direction})t.TextChanged+=(_,_)=>Invalidate();foreach(var n in new[]{_width,_depth,_count})n.ValueChanged+=(_,_)=>Invalidate();
        Disposed+=(_,_)=>Invalidate();Content=new Scrollable{Content=layout};
    }
    private static string Selection(){var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No document.");var s=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();if(s.Length!=1)throw new DomainValidationException("Select exactly one actual object.");return s[0].Id.ToString("D");}
    private void Add(DynamicLayout layout,string label,Action action){var b=new Button{Text=label};b.Click+=(_,_)=>{try{action();}catch(Exception ex){Invalidate();_status.Text="Decoration refused/failed: "+ex.Message;}};layout.AddRow(b);}
    private void Invalidate(){_approve.Checked=false;_preview?.Dispose();_preview=null;_draft?.Dispose();_draft=null;_projection?.Dispose();_projection=null;_doc=null;_revision=null;}
    private void Check(){if(_doc is null||RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=_doc.RuntimeSerialNumber||JJJewelCadPlugin.Instance?.WorkspaceRevision(_doc)!=_revision||_doc.ModelAbsoluteTolerance!=_tolerance||_doc.ModelAngleToleranceRadians!=_angleTolerance)throw new DomainValidationException("Decoration preview stale; rebuild.");_projection?.Check();}
    private void Build()
    {
        Invalidate();var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No document.");_doc=doc;_tolerance=doc.ModelAbsoluteTolerance;_angleTolerance=doc.ModelAngleToleranceRadians;_revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new DomainValidationException("No revision service.");
        var pathId=Guid.Parse(_path.Text);Guid? hostId=string.IsNullOrWhiteSpace(_host.Text)?null:Guid.Parse(_host.Text);
        if(_operation.SelectedIndex==Enum.GetValues(typeof(JewelleryDecorationOperation)).Length)
        {
            var direction=SurfaceWorkshopPlan.ParsePoints(_direction.Text);if(direction.Count!=1||!hostId.HasValue)throw new DomainValidationException("One direction vector and actual target Brep required.");var v=direction[0];
            _projection=SurfaceWorkshopSession.ProjectDecoration(doc,pathId,hostId.Value,new Vector3d(v.X,v.Y,v.Z),CancellationToken.None);_preview=new NativeGeometryPreview(doc,_projection.Output);_status.Text=_projection.Diagnostics;
        }
        else
        {
            var definition=new JewelleryDecorationDefinition((JewelleryDecorationOperation)_operation.SelectedIndex,_width.Value,_depth.Value,(int)_count.Value);
            _draft=NativeDecorationBuilder.Build(doc,pathId,hostId,definition,CancellationToken.None);_preview=new NativeGeometryPreview(doc,_draft.Parts);
            _status.Text=$"Detached valid closed solids: {_draft.Parts.Count}. "+(_draft.ReplacementId.HasValue?"Final Apply opens a second review of the ACTUAL replacement host; original host ID retained, previous parametric regeneration invalidated. ":"Independent beads ONLY; source path unchanged; no attachment/assembly claim. ")+"Self-intersection kernel query ran on source curve; bead-sphere pair distances checked where applicable; Boolean operations require one valid solid and directional volume change per tool. Global wall thickness, local feature/edge clearance, structural security, tool accessibility and production suitability NOT evaluated. No live parametric definition/reconstruction.";
        }
        Check();_preview.Show();
    }
    private void Apply()
    {
        Check();if(_approve.Checked!=true)throw new DomainValidationException("Explicit preview approval required.");bool done=false;
        try{_applying=true;if(_projection is not null){_projection.Apply(true,CancellationToken.None);done=true;}else if(_draft is not null)done=NativeFinishingReview.ReviewAndCommit(_doc!,_draft,"Surface decoration",_revision!,_status.Text);else throw new DomainValidationException("Build preview first.");}
        finally{_applying=false;Invalidate();}
        _status.Text=done?"Reviewed geometry insertion/replacement checks passed. Inspect actual Rhino output; use native Undo/Redo. No runtime/manufacturing certification.":"Final review cancelled/refused. Inspect Rhino messages for any failure/recovery status; no successful commit claimed.";
    }
    protected override void RefreshDocument(RhinoDoc? document){if(_applying||_doc is null)return;try{Check();}catch(Exception ex){Invalidate();_status.Text="Preview invalidated: "+ex.Message;}}
}
