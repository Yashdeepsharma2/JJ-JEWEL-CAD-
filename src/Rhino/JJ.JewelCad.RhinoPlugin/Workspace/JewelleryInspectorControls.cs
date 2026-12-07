using System.Globalization;
using System.Text.Json;
using Eto.Forms;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Configuration;
using Rhino;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;
/// <summary>Read-only inspector plus explicit native scoped correction review. No automatic repair.</summary>
internal sealed class JewelleryInspectorControls : IDisposable
{
    private readonly Func<AiProviderEndpointOptions?> _provider;private readonly DropDown _scope=new();private readonly ListBox _findings=new(){Height=140};
    private readonly TextArea _details=new(){Height=140,Wrap=true,ReadOnly=true};private readonly TextArea _explanation=new(){Height=95,ReadOnly=true,Wrap=true};private readonly Label _summary=new(){Text="No inspection has run."};
    private readonly CheckBox _preference=new(){Text="Apply MY preferred world-envelope X/Z ratio (not a manufacturing standard)"};
    private readonly NumericStepper _minimum=NativePatternConnectorTools.Field(0.01,1000,1);private readonly NumericStepper _maximum=NativePatternConnectorTools.Field(0.01,1000,20);
    private readonly CheckBox _consent=new(){Text="Send ONLY this selected finding's code/classification/evidence text to provider for an explanation. No object IDs, document names, geometry or full inspection uploaded."};
    private JewelleryInspectionSnapshot? _snapshot;private CancellationTokenSource? _request;private bool _disposed;
    internal JewelleryInspectorControls(DynamicLayout layout,Func<AiProviderEndpointOptions?> provider)
    {
        _provider=provider;_scope.Items.Add("Selected objects (never expands implicitly)");_scope.Items.Add("Whole document (max64 objects)");_scope.SelectedIndex=0;
        var run=new Button{Text="Inspect actual Rhino geometry"};run.Click+=(_,_)=>Inspect(false);
        var again=new Button{Text="Reinspect SAME object boundary / compare"};again.Click+=(_,_)=>Inspect(true);
        var highlight=new Button{Text="Select affected objects in Rhino"};highlight.Click+=(_,_)=>Navigate(false);
        var zoom=new Button{Text="Zoom to selected finding"};zoom.Click+=(_,_)=>Navigate(true);
        var explain=new Button{Text="Ask AI to explain this finding (commentary only)"};explain.Click+=async(_,_)=>await Explain();
        var cancel=new Button{Text="Cancel explanation"};cancel.Click+=(_,_)=>_request?.Cancel();
        var correct=new Button{Text="Propose supported scalar correction for selected finding…"};correct.Click+=(_,_)=>Correct();
        var planarCap=new Button{Text="Review planar-hole caps on independent open Brep…"};
        planarCap.Click+=(_,_)=>RepairPlanarCap();
        var orientationRepair=new Button{Text="Review inward independent-Brep orientation repair…"};
        orientationRepair.Click+=(_,_)=>RepairOrientation();
        _findings.SelectedIndexChanged+=(_,_)=>{_request?.Cancel();_consent.Checked=false;_explanation.Text=string.Empty;var f=Selected();_details.Text=f is null?string.Empty:f.Code+"\nSeverity: "+f.Severity+" / evidence: "+f.Evidence+"\n"+f.Message+"\nMethod: "+f.Method+"\nObjects: "+string.Join(", ",f.ObjectIds);};
        layout.AddRow(new Label{Text="Jewellery Design Inspector — deterministic geometry evidence first"});layout.AddRow(_scope);layout.AddRow(_preference);layout.AddRow(new Label{Text="Preferred ratio min / max"},_minimum,_maximum);layout.AddRow(run,again);layout.AddRow(_summary);layout.AddRow(_findings);layout.AddRow(_details);layout.AddRow(highlight,zoom);layout.AddRow(_consent);layout.AddRow(explain,cancel);layout.AddRow(_explanation);layout.AddRow(correct);layout.AddRow(orientationRepair);layout.AddRow(planarCap);
    }
    private void RepairPlanarCap()
    {
        try
        {
            _request?.Cancel();_consent.Checked=false;_explanation.Text=string.Empty;
            var doc=Current();var finding=Selected()??throw new ArgumentException("Select one actual naked-edge warning.");
            if(finding.Code!="brep.naked"||finding.Evidence!=JewelleryInspectionEvidence.GeometryCheck||finding.Severity!=GeometryValidationSeverity.Warning||finding.ObjectIds.Count!=1)
                throw new ArgumentException("Planar capping requires a deterministic naked-edge warning on one independent Brep.");
            if(NativeOrientationRepair.ReviewPlanarCap(doc,finding.ObjectIds[0],_snapshot!.Revision))Inspect(true);
            else _summary.Text="Capping cancelled/failed; no repair success claim. Inspect document state before retry.";
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException){_summary.Text="Capping refused: "+ex.Message;}
    }
    private void RepairOrientation()
    {
        try
        {
            _request?.Cancel();_consent.Checked=false;_explanation.Text=string.Empty;
            var doc=Current();var finding=Selected()??throw new ArgumentException("Select the inward Brep orientation finding first.");
            if(finding.Code!="brep.orientation"||finding.Evidence!=JewelleryInspectionEvidence.GeometryCheck||finding.Severity!=GeometryValidationSeverity.Warning||finding.ObjectIds.Count!=1)
                throw new ArgumentException("This repair requires one deterministic inward-Brep orientation warning, not an AI suggestion or other defect.");
            var repaired=NativeOrientationRepair.Review(doc,finding.ObjectIds[0],_snapshot!.Revision);
            if(repaired)Inspect(true);
            else _summary.Text="Orientation repair cancelled/failed; inspect actual document state before retrying. No repair success claimed.";
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException)
        {_summary.Text="Orientation repair refused: "+ex.Message;}
    }
    private JewelleryInspectionFinding? Selected()=>_snapshot is not null&&_findings.SelectedIndex>=0&&_findings.SelectedIndex<_snapshot.Findings.Count?_snapshot.Findings[_findings.SelectedIndex]:null;
    private RhinoDoc Current(bool requireRevision=true)
    {
        var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("Open a Rhino document.");
        if(_snapshot is null||doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture)!=_snapshot.Document||requireRevision&&JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=_snapshot.Revision)throw new ArgumentException("Inspection is stale/wrong document; reinspect before selecting, explaining or correcting.");
        return doc;
    }
    private void Inspect(bool sameBoundary)
    {
        try
        {
            _request?.Cancel();_consent.Checked=false;_explanation.Text=string.Empty;
            var previous=_snapshot;var doc=sameBoundary?Current(false):RhinoDoc.ActiveDoc??throw new ArgumentException("Open a Rhino document.");
            var ids=sameBoundary?previous!.ObjectIds.ToArray():(_scope.SelectedIndex==1?doc.Objects.Select(o=>o.Id):doc.Objects.GetSelectedObjects(false,false).Select(o=>o.Id)).Take(65).ToArray();
            if(ids.Length>64)throw new ArgumentException("Scope exceeds64 objects. Narrow selection; no partial clean result is shown.");
            var preference=_preference.Checked==true?new JewelleryProportionPreference("bbox.x.mm","bbox.z.mm",_minimum.Value,_maximum.Value):null;
            var current=JewelleryGeometryInspector.Inspect(doc,ids,preference);_snapshot=current;_findings.Items.Clear();
            foreach(var f in current.Findings)_findings.Items.Add(f.Severity+" / "+f.Evidence+" / "+f.Code);
            _summary.Text=current.Summary;
            if(sameBoundary&&previous is not null)
            {
                var comparison=JewelleryInspectionComparison.Compare(previous,current);
                _summary.Text+="\nRepeated supported checks: "+comparison.ResolvedByRepeatedCheck.Count+" prior issues now clear on the SAME check; "+comparison.StillReported.Count+" remain; "+comparison.NoLongerReportedUnconfirmed.Count+" no longer reported but NOT confirmed resolved. Inspect coverage details; not manufacturing certification.";
            }
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException){_snapshot=null;_findings.Items.Clear();_details.Text=string.Empty;_summary.Text="Inspection not completed: "+ex.Message+" No fresh findings are available; rerun inspection.";}
    }
    private void Navigate(bool zoom)
    {
        try
        {
            var doc=Current();var finding=Selected()??throw new ArgumentException("Choose a finding.");var objects=finding.ObjectIds.Select(id=>doc.Objects.FindId(id)??throw new ArgumentException("Finding target disappeared.")).ToArray();
            if(objects.Any(o=>o.IsHidden||o.IsLocked||o.IsReference))throw new ArgumentException("Hidden/locked/reference targets cannot be selected; no flags are changed.");
            doc.Objects.UnselectAll();foreach(var o in objects)o.Select(true);
            if(zoom)
            {
                var box=BoundingBox.Empty;foreach(var o in objects)box.Union(o.Geometry.GetBoundingBox(true));
                if(!box.IsValid)throw new ArgumentException("No valid extent for zoom.");doc.Views.ActiveView?.ActiveViewport.ZoomBoundingBox(box);
            }
            doc.Views.Redraw();
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException){_summary.Text="Navigation refused: "+ex.Message;}
    }
    private async Task Explain()
    {
        if(_request is not null)return;
        if(_consent.Checked!=true){_explanation.Text="Explicit finding-only consent required.";return;}
        using var request=new CancellationTokenSource();_request=request;
        try
        {
            Current();var f=Selected()??throw new ArgumentException("Choose a finding.");var p=_provider()??throw new ArgumentException("Select configured provider/model.");var snapshot=_snapshot;
            var evidence=JsonSerializer.Serialize(new{code=f.Code,severity=f.Severity.ToString(),evidence=f.Evidence.ToString(),message=f.Message,method=f.Method});
            var result=await JJJewelCadPlugin.Instance!.NativeAi.ExplainInspectionAsync(p.Id,p.Model,p.Endpoint,evidence,true,request.Token);
            request.Token.ThrowIfCancellationRequested();if(_disposed||_snapshot!=snapshot)return;Current();
            _explanation.Text="UNVERIFIED AI COMMENTARY — does not alter measurements/severity or authorize repair.\n"+result.Explanation+"\nSuggestion/opinion: "+result.Suggestion;
        }
        catch(OperationCanceledException){if(!_disposed)_explanation.Text="Explanation cancelled/timed out; deterministic findings unchanged.";}
        catch(Exception){if(!_disposed)_explanation.Text="Explanation unavailable/stale/invalid; deterministic findings remain authoritative. No automatic retry.";}
        finally{_request=null;if(!_disposed)_consent.Checked=false;}
    }
    private void Correct()
    {
        try
        {
            var doc=Current();var finding=Selected()??throw new ArgumentException("Choose a finding.");
            if(finding.ObjectIds.Count!=1)throw new ArgumentException("Only an explicitly selected single managed component can use scalar correction. No automatic intersection or topology repair.");
            var target=doc.Objects.FindId(finding.ObjectIds[0])??throw new ArgumentException("Finding target missing.");
            if(target.IsHidden||target.IsLocked||target.IsReference)throw new ArgumentException("Target is not editable.");
            using var dialog=new Dialog<bool>{Title="JJ — explicit scalar correction proposal"};var layout=NativePatternConnectorTools.Layout();
            layout.AddRow(new Label{Text="This action does NOT automatically repair the finding. Choose an exact supported numeric parameter/value; all other fields remain unchanged. Geometry validity/relationship/fit errors may require different repair tools. Selection will be scoped to this target only."});
            var name=new TextBox();var value=NativePatternConnectorTools.Field(-1000,1000,0);var notes=new Label{Text="No parameter/value is inferred from an AI opinion."};
            var apply=new Button{Text="Build typed correction plan"};var cancel=new Button{Text="Cancel"};apply.Click+=(_,_)=>dialog.Close(true);cancel.Click+=(_,_)=>dialog.Close(false);dialog.AbortButton=cancel;
            layout.AddRow(new Label{Text="Exact parameter name"},name);layout.AddRow(new Label{Text="Explicit new value (schema units)"},value);layout.AddRow(notes);layout.AddRow(cancel,apply);dialog.Content=layout;
            if(!dialog.ShowModal(Rhino.UI.RhinoEtoApp.MainWindow))return;
            Current();doc.Objects.UnselectAll();target.Select(true);
            var capture=ScopedDesignEditingHost.Capture(doc,false);if(capture.Context.ObjectId!=target.Id)throw new ArgumentException("Correction target changed.");
            var plan=new JewelleryDesignModificationPlan(capture.Context,new(name.Text??string.Empty,JewelleryParameterEditMode.Set,value.Value),new[]{"User-requested scalar correction candidate. Resolution of the inspection finding is NOT assumed; actual reinspection is required."},Array.Empty<string>());
            ScopedDesignEditingHost.ValidateGeometryRecipe(capture,plan);
            var result=ScopedDesignEditingHost.Review(doc,capture,plan);_summary.Text="Correction host result: "+result+"; no resolution claim until reinspection.";
            if(result==Rhino.Commands.Result.Success)Inspect(true);
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or System.Text.Json.JsonException){_summary.Text="Correction unavailable/refused: "+ex.Message;}
    }
    public void Dispose(){_disposed=true;_request?.Cancel();_snapshot=null;}
}
