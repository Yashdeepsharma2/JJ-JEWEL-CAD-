using Eto.Forms;
using JJ.JewelCad.Domain;
using Rhino;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

[System.Runtime.InteropServices.Guid("7C466DA2-C4F7-4115-902F-5A45CD4A3F44")]
public sealed class SurfaceWorkshopPanel : LiveWorkspacePanel
{
    private readonly DropDown _operation=new();private readonly TextArea _points=new(){Height=100},_targets=new(){Height=85},_status=new(){ReadOnly=true,Height=190,Wrap=true};
    private readonly NumericStepper _degree=NativePatternConnectorTools.Field(1,5,3),_amount=NativePatternConnectorTools.Field(-1000,1000,0),_start=NativePatternConnectorTools.Field(0,1,.5),_end=NativePatternConnectorTools.Field(0,1,1);
    private readonly CheckBox _approve=new(){Text="Approve this exact valid preview as NEW geometry. Sources remain unchanged; no manufacturing/continuity certification."};
    private bool _applying;private SurfaceWorkshopSession? _session;private NativeGeometryPreview? _preview;
    public SurfaceWorkshopPanel(uint documentSerialNumber)
    {
        var layout=NativePatternConnectorTools.Layout();layout.AddRow(DocumentStatus);layout.AddRow(new Label{Text="Advanced Surface Workshop — actual native curve/Brep/SubD output in the same Rhino document. Explicit mm only."});
        foreach(var name in Enum.GetNames(typeof(SurfaceWorkshopOperation)))_operation.Items.Add(name);_operation.SelectedIndex=0;layout.AddRow(_operation);
        layout.AddRow(new Label{Text="Explicit X,Y,Z mm points: one per line (curve creation). No dimensions inferred."});layout.AddRow(_points);
        layout.AddRow(new Label{Text="ORDERED target GUIDs, one per line. Loft section order is YOUR order; Sweep1: rail,profile; Sweep2: rail1,rail2,profile. Creation: clear targets."});layout.AddRow(_targets);
        Add(layout,"Capture actual selection IDs, then REVIEW/REORDER",()=>{Invalidate();var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No document.");_targets.Text=string.Join("\n",doc.Objects.GetSelectedObjects(false,false).Take(17).Select(o=>o.Id));_status.Text="Captured selection. Enumeration order is not geometric section order: review/reorder IDs explicitly before building.";});
        layout.AddRow(new Label{Text="Curve degree / explicit size or +Z extrusion mm"},_degree,_amount);
        layout.AddRow(new Label{Text="Normalized curve-domain start (split point) / trim end; NOT arc-length fractions"},_start,_end);
        Add(layout,"Build & inspect actual detached preview",Build);layout.AddRow(_approve);
        Add(layout,"Apply reviewed preview as NEW editable objects",()=>{var session=_session??throw new DomainValidationException("Build preview first.");try{_applying=true;session.Apply(_approve.Checked==true,CancellationToken.None);}finally{_applying=false;}Invalidate();_status.Text="Native insertion postconditions passed. Sources retained; inspect editable output. No manufacturing or continuity verdict.";});
        Add(layout,"Cancel/discard preview — document unchanged",()=>{Invalidate();_status.Text="Detached preview discarded; no document mutation.";});
        layout.AddRow(new Label{Text="LeafOutline is only an original symmetric cubic curve silhouette in world XY, length=explicit size, width derived as 0.6×size control-net width; NOT a pendant/holder/assembly. Revolve axis=world Z, full 360°. Extrude=+Z, uncapped. SubdBox reuses existing domain quad cage; RefineSubd uses actual Rhino SubD subdivision, not mesh smoothing. SubD→NURBS loses cage editability in the NEW copy."});
        layout.AddRow(new Label{Text="Not implemented here: interactive face/edge/vertex/crease/bridge/SubD symmetry editing; network/patch/blend/fillet/match/rebuild surfaces; general organic assemblies; seam-wide G0/G1/G2/curvature analysis. Native Rhino tools can edit inserted output; no JJ command equivalence claimed."});layout.AddRow(_status);
        _operation.SelectedIndexChanged+=(_,_)=>Invalidate();_points.TextChanged+=(_,_)=>Invalidate();_targets.TextChanged+=(_,_)=>Invalidate();foreach(var field in new[]{_degree,_amount,_start,_end})field.ValueChanged+=(_,_)=>Invalidate();
        Disposed+=(_,_)=>Invalidate();Content=new Scrollable{Content=layout};
    }
    private void Add(DynamicLayout layout,string text,Action action){var b=new Button{Text=text};b.Click+=(_,_)=>{try{action();}catch(Exception ex){Invalidate();_status.Text="Surface operation refused/failed: "+ex.Message;}};layout.AddRow(b);}
    private void Invalidate(){_approve.Checked=false;_preview?.Dispose();_preview=null;_session?.Dispose();_session=null;}
    private void Build()
    {
        Invalidate();var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No document.");
        var ids=(_targets.Text??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToArray();
        var plan=new SurfaceWorkshopPlan((SurfaceWorkshopOperation)_operation.SelectedIndex,SurfaceWorkshopPlan.ParsePoints(_points.Text??""),ids,(int)_degree.Value,_amount.Value,_start.Value,_end.Value);
        _session=SurfaceWorkshopSession.Build(doc,plan,CancellationToken.None);_preview=new NativeGeometryPreview(doc,_session.Output);_preview.Show();_status.Text=_session.Diagnostics;
    }
    protected override void RefreshDocument(RhinoDoc? document){if(_applying||_session is null)return;try{_session.Check();}catch(Exception ex){Invalidate();_status.Text="Preview invalidated: "+ex.Message;}}
}
