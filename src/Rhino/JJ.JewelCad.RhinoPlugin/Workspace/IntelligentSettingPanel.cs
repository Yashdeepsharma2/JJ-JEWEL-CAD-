using Eto.Forms;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

[System.Runtime.InteropServices.Guid("633B4EDB-5EE5-4184-83C5-7C184EB92C4C")]
public sealed class IntelligentSettingPanel : LiveWorkspacePanel
{
    private readonly TextArea _analysis=new(){ReadOnly=true,Height=200,Wrap=true},_status=new(){ReadOnly=true,Height=180,Wrap=true};
    private readonly CheckBox _approve=new(){Text="Review actual proposed metal and limitations; approve entering the existing final geometry review."};
    private IntelligentSettingSession? _session;private NativeGeometryPreview? _preview;private bool _busy;
    public IntelligentSettingPanel(uint documentSerialNumber)
    {
        var layout=NativePatternConnectorTools.Layout();layout.AddRow(DocumentStatus);layout.AddRow(new Label{Text="Intelligent Stone Setting — verified managed recipe analysis, existing engines, no universal dimensions or strength certification."});
        Add(layout,"Analyze selected actual managed gemstone",Capture);layout.AddRow(_analysis);
        Add(layout,"Configure prongs using existing validated editor",()=>Configure(false));Add(layout,"Configure full bezel using existing validated editor",()=>Configure(true));
        layout.AddRow(_approve);Add(layout,"Review & create linked setting",Apply);Add(layout,"Cancel / reset detached preview",()=>{Reset();_status.Text="Analysis/preview discarded, document unchanged.";});
        Add(layout,"Edit selected persisted setting — explicit single-value fields",()=>{Reset();NativeSettingEditTool.Run(RhinoDoc.ActiveDoc??throw new DomainValidationException("No active document."));_status.Text="See native result/recovery message. No full automatic optimization or individual prong movement claim.";});
        Add(layout,"Existing persisted-setting optimization / inspection",()=>{Reset();_status.Text="Select a part of an existing persisted setting and use the Setting Optimizer section in LEFT AI Workshop. It is a separate reviewed workflow; no automatic optimization performed here.";});
        Add(layout,"Pattern Designer — independent copies, not linked settings",()=>Panels.OpenPanel(typeof(PatternDesignerPanel).GUID));Add(layout,"Surface Decoration — separate approved operations",()=>Panels.OpenPanel(typeof(DecorationDesignerPanel).GUID));
        layout.AddRow(new Label{Text="This adapter supports one unchanged origin-based managed stone and existing round-prong/full-bezel editors only. Channel/pavé/advanced setting engines are preserved but not wired here. No automatic multi-stone association, imported-stone inference, individual prong movement, arbitrary placement, Smart profile replacement, live source propagation or advanced AI plan execution. Separate metal parts are not a connected ring/shank assembly."});layout.AddRow(_status);
        Disposed+=(_,_)=>Reset();Content=new Scrollable{Content=layout};
    }
    private void Add(DynamicLayout layout,string text,Action action){var b=new Button{Text=text};b.Click+=(_,_)=>{if(_busy)return;try{_busy=true;action();}catch(Exception ex){Reset();_status.Text="Setting operation refused/failed: "+ex.Message;}finally{_busy=false;}};layout.AddRow(b);}
    private void Reset(){_approve.Checked=false;_preview?.Dispose();_preview=null;_session?.Dispose();_session=null;}
    private void Capture()
    {
        Reset();_session=IntelligentSettingSession.Capture(RhinoDoc.ActiveDoc??throw new DomainValidationException("No active document."));var a=_session.Analysis;var r=a.Reference;
        _analysis.Text=$"Source component {a.Stone.Id}; {a.Stone.Name}; shape {a.Stone.Shape}; cut {a.Stone.Cut}\nRecipe L/W={r.LengthMillimeters:G9}/{r.WidthMillimeters:G9} mm; derived height={r.HeightMillimeters:G9} mm; sampled outline points={r.Outline.Count}.\n{a.MeasurementMethod}\nRecommendations are supported editor choices, NOT a fit verdict:\n"+string.Join("\n",a.Options.Select(o=>o.Id+": "+o.RequiredInputs+" "+o.Limitation));
        _status.Text="Recipe rebuilt and compared with actual selected stone by existing gemstone service. Geometry unchanged. Critical setting dimensions must be reviewed in the selected editor; defaults are proposals only.";
    }
    private void Configure(bool bezel)
    {
        var s=_session??throw new DomainValidationException("Analyze source first.");s.Check();_approve.Checked=false;_preview?.Dispose();_preview=null;
        using NativeSettingParameterDialog editor=bezel?new BezelParameterDialog(s.Analysis.Stone):new ProngParameterDialog(s.Analysis.Stone);
        if(!editor.ShowModal(RhinoEtoApp.MainWindow)||editor.Parameters is null){_status.Text="Parameter review cancelled; no creation approval.";return;}
        s.Configure(editor.Parameters);_preview=new NativeGeometryPreview(RhinoDoc.ActiveDoc!,s.Preview);_preview.Show();
        _status.Text=$"Actual detached metal parts: {s.Preview.Count}. Existing setting/seat generator validation ran; individual Brep output prepared. Full gemstone-vs-metal exact collision, stone-seat contact, global clearance/wall, connected assembly and load-bearing capability NOT established. Final executor rebuilds and separately previews geometry before committing. Original stone preserved.";
    }
    private void Apply()
    {
        var s=_session??throw new DomainValidationException("Analyze/configure first.");var result=s.Apply(_approve.Checked==true,CancellationToken.None);Reset();
        _status.Text=result.Succeeded?$"Existing executor reports created setting {result.SettingId}; parts {result.Parts.Count}. Inspect actual Rhino geometry and persisted gemstone links. No manufacturing certification.":$"No successful setting claim: {result.FailureCode}; {string.Join("; ",result.Errors)}. Inspect Rhino messages/state before retry.";
    }
    protected override void RefreshDocument(RhinoDoc? document){if(_busy||_session is null)return;try{_session.Check();}catch(Exception ex){Reset();_status.Text="Analysis/preview invalidated: "+ex.Message;}}
}
