using Eto.Forms;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Export;
using Rhino;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

[System.Runtime.InteropServices.Guid("E9BA8102-2C62-49BC-BA19-67154D8D1D39")]
public sealed class JewelleryManufacturingPanel : LiveWorkspacePanel
{
    private readonly TextBox _spec=new(),_wall=new(),_feature=new(),_gap=new(),_path=new();
    private readonly NumericStepper _chord=NativePatternConnectorTools.Field(.001,2,.01),_angle=NativePatternConnectorTools.Field(1,180,20);
    private readonly DropDown _process=new();private readonly ListBox _findings=new(){Height=240};
    private readonly TextArea _status=new(){ReadOnly=true,Height=140,Wrap=true};
    private readonly CheckBox _approval=new(){Text="I reviewed findings and unevaluated checks; export file integrity is NOT manufacturing certification."};
    private ManufacturingPreparationSession? _session;private NativeGeometryPreview? _preview;
    public JewelleryManufacturingPanel(uint documentSerialNumber)
    {
        var layout=NativePatternConnectorTools.Layout();layout.AddRow(DocumentStatus);
        layout.AddRow(new Label{Text="Manufacturing preparation — detached meshes, original editable geometry preserved. Explicit mm documents only."});
        foreach(var name in Enum.GetNames(typeof(ManufacturingCategory)))_process.Items.Add(name);_process.SelectedIndex=0;
        layout.AddRow(_process);layout.AddRow(new Label{Text="Identify YOUR process/user specification (required)"});layout.AddRow(_spec);
        layout.AddRow(new Label{Text="Wall / feature / clearance limits mm: blank = unknown, NOT passed"});layout.AddRow(_wall,_feature,_gap);
        layout.AddRow(new Label{Text="Mesh chord height mm / angle degrees (resolution, not manufacturing limits)"});layout.AddRow(_chord,_angle);
        Add(layout,"Validate actual selection & build detached meshes",Build);
        layout.AddRow(_findings);Add(layout,"Highlight finding source objects",Highlight);
        Add(layout,"Preview detached mesh wires",()=>{var s=Current();_preview?.Dispose();_preview=new NativeGeometryPreview(s.Document,s.Meshes.Select(m=>(Rhino.Geometry.GeometryBase)m.Mesh));_preview.Show();});
        Add(layout,"Hide mesh preview",()=>{_preview?.Dispose();_preview=null;});
        layout.AddRow(new Label{Text="NEW .stl output path (mm header convention; STL itself is unitless)"});layout.AddRow(_path);layout.AddRow(_approval);
        Add(layout,"Export approved binary STL & independently reparse bytes",Export);
        layout.AddRow(new Label{Text="No automatic repairs. Self-intersection, internal surfaces, global wall/feature/clearance, stone/prong security and production suitability remain unevaluated. 3MF unavailable: no verified licensed adapter. Existing 3DM workflows are separate."});layout.AddRow(_status);
        foreach(var field in new[]{_spec,_wall,_feature,_gap})field.TextChanged+=(_,_)=>Invalidate();
        _process.SelectedIndexChanged+=(_,_)=>Invalidate();_chord.ValueChanged+=(_,_)=>Invalidate();_angle.ValueChanged+=(_,_)=>Invalidate();
        Disposed+=(_,_)=>Invalidate();Content=new Scrollable{Content=layout};
    }
    private void Add(DynamicLayout layout,string text,Action action){var button=new Button{Text=text};button.Click+=(_,_)=>{try{action();}catch(Exception ex){_status.Text="Operation refused: "+ex.Message;}};layout.AddRow(button);}
    private void Invalidate(){_approval.Checked=false;_preview?.Dispose();_preview=null;_session?.Dispose();_session=null;_findings.Items.Clear();}
    private static double? Limit(TextBox field)=>string.IsNullOrWhiteSpace(field.Text)?null:double.Parse(field.Text,System.Globalization.CultureInfo.InvariantCulture);
    private ManufacturingPreparationSession Current(){var s=_session??throw new DomainValidationException("Run preparation first.");s.Check();return s;}
    private void Build()
    {
        Invalidate();var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No active Rhino document.");
        var profile=new JewelleryManufacturingProfile("user-process","User process",1,(ManufacturingCategory)_process.SelectedIndex,_spec.Text,Limit(_wall),Limit(_feature),Limit(_gap),MeshPreparationSettings.Create(MeshDensityPreset.Custom,_chord.Value,_angle.Value));
        _session=ManufacturingPreparationSession.Build(doc,profile,CancellationToken.None);
        foreach(var f in _session.Findings)_findings.Items.Add(f.Severity+" | "+f.Code+" | "+f.Message);
        _status.Text="Detached meshes: "+_session.Meshes.Count+". Topology permits bounded file export: "+_session.TopologyPermitsExport+". NOT a production-readiness verdict. Select findings for actual object highlighting. No corrections or source changes made.";
    }
    private void Highlight()
    {
        var s=Current();if(_findings.SelectedIndex<0)throw new DomainValidationException("Select a finding.");
        var f=s.Findings[_findings.SelectedIndex];s.Document.Objects.UnselectAll();foreach(var id in f.ObjectIds)s.Document.Objects.FindId(id)?.Select(true);s.Document.Views.Redraw();
        _status.Text=f.Message+"\nMethod: "+f.Method+"\nEvidence: "+f.Evidence;
    }
    private void Export()
    {
        var s=Current();if(_approval.Checked!=true)throw new DomainValidationException("Explicit review approval required.");
        var verification=VerifiedStlExport.Export(_path.Text,s.Triangles(),s.Check,CancellationToken.None);
        _approval.Checked=false;_status.Text="Verified NEW STL: "+verification.TriangleCount+" triangles; "+verification.ByteCount+" bytes. "+verification.Units+". "+verification.Limitation;
    }
    protected override void RefreshDocument(RhinoDoc? document){if(_session is null)return;try{_session.Check();}catch(Exception ex){Invalidate();_status.Text="Preparation invalidated: "+ex.Message;}}
}
