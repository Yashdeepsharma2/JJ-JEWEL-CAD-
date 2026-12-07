using System.Runtime.InteropServices;
using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Cad;
using Rhino;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Live native-panel integration hub. Existing registry/dispatchers own modelling and approvals.</summary>
[Guid("3DD5E7BC-21C1-4E35-B302-92AD6E2A4160")]
public sealed class MasterDesignStudioPanel:LiveWorkspacePanel
{
    private readonly TextBox _search=new(){PlaceholderText="Search registered native CAD tools…"};
    private readonly StackLayout _tools=new(){Spacing=5};
    private readonly TextArea _selection=new(){ReadOnly=true,Height=150,Wrap=true};
    private readonly TextArea _history=new(){ReadOnly=true,Height=150,Wrap=true};
    private readonly Label _status=new(){Text="SOURCE CODE ONLY — runtime verification outstanding. Native review/approval still required."};
    private string? _contextKey;private bool _hasDocument;private bool _mm;private string? _category;
    public MasterDesignStudioPanel(uint documentSerialNumber)
    {
        var layout=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,8)};
        layout.AddRow(new Label{Text="JJ — Master Design Studio · integration hub"});layout.AddRow(DocumentStatus);layout.AddRow(_status);
        AddPanel(layout,"Operation history / native sequential Undo-Redo review",typeof(OperationHistoryPanel));
        AddPanel(layout,"Design Knowledge — evidence relationships",typeof(DesignKnowledgePanel));
        AddPanel(layout,"Object Search — deterministic active-document retrieval",typeof(DocumentObjectSearchPanel));
        AddPanel(layout,"Design Intelligence — actual bounded document analytics",typeof(DesignIntelligencePanel));
        AddPanel(layout,"AI Workshop — consented proposals / inspection / optimization",typeof(AiWorkshopPanel));
        AddPanel(layout,"Contextual properties / native tools",typeof(JewelleryPropertiesPanel));
        AddPanel(layout,"Smart component library",typeof(SmartComponentLibraryPanel));
        AddPanel(layout,"Setting workspace",typeof(IntelligentSettingPanel));
        AddPanel(layout,"Surface modelling",typeof(SurfaceWorkshopPanel));
        AddPanel(layout,"Patterns / arrays",typeof(PatternDesignerPanel));
        AddPanel(layout,"Decoration / engraving",typeof(DecorationDesignerPanel));
        AddPanel(layout,"Rendering / visualization (backend limits apply)",typeof(JewelleryRenderingPanel));
        AddPanel(layout,"Animation (camera/viewport support)",typeof(JewelleryAnimationPanel));
        AddPanel(layout,"CAD archive / export",typeof(CadFileWorkspacePanel));
        AddPanel(layout,"Geometry preparation / STL",typeof(JewelleryManufacturingPanel));
        var workflows=new Button{Text="Bounded workflow definition editor"};workflows.Click+=(_,_)=>WithDocument(CadWorkflowReviewControls.Show);layout.AddRow(workflows);
        var graph=new Button{Text="Typed parameter graph / save-open"};graph.Click+=(_,_)=>WithDocument(VisualParameterGraphControls.Show);layout.AddRow(graph);
        var dependencies=new Button{Text="Actual smart instances / dependency impact"};dependencies.Click+=(_,_)=>WithDocument(ComponentDependencyControls.Show);layout.AddRow(dependencies);
        var versions=new Button{Text="Compare two saved3DM versions — read-only"};versions.Click+=(_,_)=>VersionComparisonControls.Show();layout.AddRow(versions);
        var circleConstraints=new Button{Text="Actual circle constraints — read-only residual evaluation"};circleConstraints.Click+=(_,_)=>WithDocument(CircleConstraintControls.Show);layout.AddRow(circleConstraints);
        var impact=new Button{Text="Selected smart numeric change — impact preview"};impact.Click+=(_,_)=>WithDocument(SmartChangeImpactControls.Show);layout.AddRow(impact);
        var references=new Button{Text="Document-linked reference bookmark / missing-reference check"};references.Click+=(_,_)=>WithDocument(StudioReferenceControls.Show);layout.AddRow(references);
        layout.AddRow(new Label{Text="Live selection (bounded) — no automatic fit/validity inference"});layout.AddRow(_selection);
        layout.AddRow(new Label{Text="Selected-object stored execution receipts — not full design history"});layout.AddRow(_history);
        layout.AddRow(new Label{Text="Geometry validity, constraints, attachment, render/export readiness: NOT CHECKED HERE.\nOpen the relevant inspector; absence of errors in this hub is not a pass.\nRhino remains authoritative. Use native File/Save, Undo/Redo and docking; no replacement viewport or independent CAD undo."});
        layout.AddRow(_search);layout.AddRow(_tools);_search.TextChanged+=(_,_)=>RebuildTools();RebuildTools();
        Content=new Scrollable{Content=layout};
    }
    private static void AddPanel(DynamicLayout layout,string title,Type type)
    {
        var button=new Button{Text=title,ToolTip="Open existing registered native panel; SOURCE CODE ONLY, not runtime-certified."};
        button.Click+=(_,_)=>Panels.OpenPanel(type.GUID);layout.AddRow(button);
    }
    private void WithDocument(Action<RhinoDoc> action)
    {
        try{var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("Open a Rhino document first.");action(doc);_contextKey=null;}
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException){_status.Text="Studio action refused: "+ex.Message;}
    }
    private void RebuildTools()
    {
        _tools.Items.Clear();var query=_search.Text??string.Empty;
        // One existing catalogue; this panel does NOT own another command/parameter definition list.
        foreach(var command in NativeCadCommandCatalog.Commands.Where(c=>(c.Category+" "+c.Name).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0))
        {
            var reason=NativeCadCommandCatalog.UnavailableReason(command.Id,_hasDocument,_category,_mm);
            var button=new Button{Text=command.Category+" · "+command.Name,Enabled=reason is null,ToolTip=reason??command.InputSchema+" — native parameter validation/approval follows; source not runtime verified."};
            button.Click+=(_,_)=>WithDocument(doc=>{
                // Never trust timer-cached availability for execution. Dispatcher also rechecks context.
                var selected=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();
                var category=selected.Length==1&&selected[0].Attributes.GetUserString("JJ.JewelCad.Managed")=="1"?selected[0].Attributes.GetUserString("JJ.JewelCad.Category"):null;
                var fresh=NativeCadCommandCatalog.UnavailableReason(command.Id,true,category,doc.ModelUnitSystem==UnitSystem.Millimeters);
                if(fresh is not null)throw new ArgumentException(fresh);
                _status.Text="Native dispatcher returned: "+NativeCadCommandDispatcher.Run(doc,command.Id)+". Inspect actual geometry/results; no assembly/readiness inference.";
            });
            _tools.Items.Add(button);
        }
        if(_tools.Items.Count==0)_tools.Items.Add(new Label{Text="No registered native tools match."});
    }
    protected override void RefreshDocument(RhinoDoc? document)
    {
        var selected=document?.Objects.GetSelectedObjects(false,false).Take(17).ToArray();
        var category=selected is{Length:1}&&selected[0].Attributes.GetUserString("JJ.JewelCad.Managed")=="1"?selected[0].Attributes.GetUserString("JJ.JewelCad.Category"):null;
        var mm=document?.ModelUnitSystem==UnitSystem.Millimeters;
        if(_hasDocument!=(document is not null)||_category!=category||_mm!=mm){_hasDocument=document is not null;_category=category;_mm=mm;RebuildTools();}
        if(document is null||selected is null){_contextKey=null;_selection.Text="No active document.";_history.Text="No selected-object receipts.";return;}
        var key=document.RuntimeSerialNumber+"/"+JJJewelCadPlugin.Instance?.WorkspaceRevision(document)+"/"+string.Join(",",selected.Select(o=>o.Id));
        if(key==_contextKey)return;_contextKey=key;
        _selection.Text=selected.Length==0?"No selection. Select objects in genuine Rhino.":string.Join("\n",selected.Take(16).Select(o=>o.Id+" · "+o.ObjectType+" · "+new string((o.Attributes.Name??string.Empty).Where(c=>!char.IsControl(c)).Take(120).ToArray())+" · locked="+o.IsLocked+" reference="+o.IsReference));
        var lines=new List<string>();
        foreach(var obj in selected.Take(16))
        {
            try
            {
                var text=obj.Attributes.GetUserString("JJ.JewelCad.Smart.ExecutionHistory.v1");if(text is null)continue;
                foreach(var receipt in CadExecutionReceiptHistory.Read(text))
                    lines.Add(obj.Id+" | "+receipt.RecordedUtc.ToString("O")+" | "+receipt.Operation+" | "+(receipt.ObjectId==obj.Id?"object-write record":"COPIED/MISMATCHED receipt object ID; not evidence for this object")+"\n"+receipt.EvidenceScope);
            }
            catch(Exception ex)when(ex is ArgumentException or System.Text.Json.JsonException){lines.Add(obj.Id+" | Receipt metadata invalid; no history inferred. Deliberate recovery needed.");}
        }
        if(selected.Length>16){_selection.Text+="\nSelection truncated to16objects; refine in Rhino.";lines.Add("History limited to first16selected objects,8stored receipts each.");}
        _history.Text=lines.Count==0?"No stored common-executor receipts on selected objects. This does NOT mean no operations occurred.":string.Join("\n",lines);
    }
}
