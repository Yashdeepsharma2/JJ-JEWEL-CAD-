using System.Globalization;
using System.Security.Cryptography;
using Eto.Forms;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts;
using Rhino;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal sealed class SettingOptimizerControls : IDisposable
{
    private readonly TextArea _axes=new(){Height=65,Wrap=true};
    private readonly CheckBox _volume=new(){Text="Minimize SUM of part volumes (not union/finished mass)"},_area=new(){Text="Minimize SUM of part areas"};
    private readonly CheckBox _confirmed=new(){Text="Search only MY explicit family fields/samples. Stone links, counts, style, seats, tolerance and features fixed; no global wall/clearance certification."};
    private readonly NumericStepper _cap=NativePatternConnectorTools.Field(0,95,10);
    private readonly ListBox _choices=new(){Height=90};private readonly TextArea _details=new(){ReadOnly=true,Height=130,Wrap=true};
    private SettingOptimizationCapture? _capture;private MultiParameterOptimizationResult? _result;private CancellationTokenSource? _running;private bool _disposed;
    internal SettingOptimizerControls(DynamicLayout layout)
    {
        var search=new Button{Text="Capture selected setting & search family alternatives"};search.Click+=async(_,_)=>await Search();
        var cancel=new Button{Text="Reject/cancel setting alternatives"};cancel.Click+=(_,_)=>Invalidate();
        var apply=new Button{Text="Preview & approve selected parametric setting regeneration"};apply.Click+=(_,_)=>Apply();
        _axes.TextChanged+=(_,_)=>Invalidate();_cap.ValueChanged+=(_,_)=>Invalidate();
        foreach(var control in new[]{_volume,_area,_confirmed})control.CheckedChanged+=(_,_)=>Invalidate();
        layout.AddRow(new Label{Text="Standalone setting-family optimizer: existing origin-based persisted prong / bezel / channel / pavé only"});
        layout.AddRow(new Label{Text="Explicit axes, one field=sample,sample per line; up to 6 axes / 64 combinations.\nBezel: wallMm,heightMm,rimMm,clearanceMm. Channel: wallMm,heightMm,floorMm,spacingMm. Pavé: spacingMm,rowSpacingMm,beadMm,rotationDegrees. Prong: diameterMm,baseDiameterMm,heightMm,angleDegrees,tipLengthMm."});
        layout.AddRow(_axes);layout.AddRow(_volume);layout.AddRow(_area);layout.AddRow(new Label{Text="Maximum permitted sum-of-parts volume reduction %"},_cap);layout.AddRow(_confirmed);layout.AddRow(search,cancel);layout.AddRow(_choices);layout.AddRow(_details);layout.AddRow(apply);
    }
    private void Invalidate(){_running?.Cancel();_result=null;_capture=null;_choices.Items.Clear();_details.Text="No approved setting alternative. Search/reject does not change the document.";}
    private RhinoDoc Current(SettingOptimizationCapture capture)
    {
        var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("Document disconnected.");
        var selected=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();
        if(doc.RuntimeSerialNumber!=capture.Document||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=capture.Revision||selected.Length!=1||selected[0].Id!=capture.Selected)throw new DomainValidationException("Setting document/selection/revision changed. Recapture and search again.");
        return doc;
    }
    private async Task Search()
    {
        if(_running is not null)return;Invalidate();if(_confirmed.Checked!=true){_details.Text="Explicit objectives, fields/samples and consent required.";return;}
        using var cts=new CancellationTokenSource();_running=cts;
        try
        {
            var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No active document.");var capture=SettingOptimizationHost.Capture(doc);
            var axes=OptimizationAxisInput.Parse(_axes.Text);
            var objectives=new List<OptimizationMetric>();if(_volume.Checked==true)objectives.Add(OptimizationMetric.VolumeMm3);if(_area.Checked==true)objectives.Add(OptimizationMetric.AreaMm2);
            var request=new MultiParameterOptimizationRequest(axes,objectives,new[]{"stone","counts","style","seat","tolerance","features"},64,_cap.Value/100);
            Task<OptimizationGeometryEvidence> Evaluate(IReadOnlyDictionary<string,double> values,CancellationToken token)
            {
                var completion=new TaskCompletionSource<OptimizationGeometryEvidence>(TaskCreationOptions.RunContinuationsAsynchronously);
                var registration=token.Register(()=>completion.TrySetCanceled(token));_=completion.Task.ContinueWith(_=>registration.Dispose(),TaskScheduler.Default);
                Eto.Forms.Application.Instance.AsyncInvoke(()=>{try{token.ThrowIfCancellationRequested();if(_disposed)throw new OperationCanceledException(token);var current=Current(capture);var candidate=SettingFamilyOptimization.Apply(capture.Definition,values);using var draft=SettingOptimizationHost.Prepare(current,candidate);token.ThrowIfCancellationRequested();completion.TrySetResult(new(SettingOptimizationHost.Measure(current,draft.Parts),null,null));}catch(Exception ex){completion.TrySetException(ex);}});
                return completion.Task;
            }
            var result=await MultiParameterJewelleryOptimizer.SearchAsync(request,capture.Baseline,Evaluate,cts.Token);cts.Token.ThrowIfCancellationRequested();if(_disposed)return;Current(capture);
            _capture=capture;_result=result;
            foreach(var alternative in result.ParetoFront)_choices.Items.Add(string.Join("; ",alternative.Values.Select(p=>p.Key+"="+p.Value.ToString("G9",CultureInfo.InvariantCulture)))+" / scores="+string.Join(",",alternative.Scores));
            _details.Text="BASELINE sum of part volumes="+capture.Baseline.VolumeMm3+" mm³; sum of areas="+capture.Baseline.AreaMm2+" mm². Scores ordered by "+string.Join(",",objectives)+". Overlaps may be double counted; not metal utilization or finished mass. Alternatives are detached.\n"+string.Join("\n",result.Diagnostics);
        }
        catch(Exception ex){if(!_disposed){_capture=null;_result=null;_choices.Items.Clear();_details.Text=ex is OperationCanceledException?"Cancelled. Original unchanged.":"Search refused, no document changes requested: "+ex.Message;}}
        finally{_running=null;}
    }
    private void Apply()
    {
        if(_running is not null||_confirmed.Checked!=true||_capture is null||_result is null||_choices.SelectedIndex<0||_choices.SelectedIndex>=_result.ParetoFront.Count)return;
        var attempted=false;
        try
        {
            var capture=_capture;var doc=Current(capture);var alternative=_result.ParetoFront[_choices.SelectedIndex];
            // Re-read metadata and actual geometry rather than trusting an old selection or source snapshot.
            var fresh=SettingOptimizationHost.Capture(doc);
            if(fresh.SettingId!=capture.SettingId||fresh.ComponentId!=capture.ComponentId||fresh.DesignId!=capture.DesignId||SettingPersistence.Serialize(fresh.Definition)!=SettingPersistence.Serialize(capture.Definition))throw new DomainValidationException("Setting baseline changed; recapture.");
            var candidate=SettingFamilyOptimization.Apply(capture.Definition,alternative.Values);
            using(var draft=SettingOptimizationHost.Prepare(doc,candidate))
            {
                var metrics=SettingOptimizationHost.Measure(doc,draft.Parts);
                if(metrics!=alternative.Evidence.Metrics)throw new DomainValidationException("Reprepared candidate metrics changed; search again.");
                var review="BEFORE summed volumes mm3="+capture.Baseline.VolumeMm3+"; AFTER="+metrics.VolumeMm3+". Summed parts, not union or finished metal mass. Original stone snapshot/count/style/seat/features fixed. No global wall/clearance certification.\n"+draft.Recipe;
                if(!NativeHostPreviewApproval.Review(doc,draft.Parts,"setting optimization comparison",review))return;
            }
            Current(capture);
            var request=new RhinoSettingRequest(RhinoSettingOperationKind.RegenerateSetting,doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture),capture.DesignId,capture.ComponentId,capture.SettingId,Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),SettingContractMapper.ToContract(candidate));
            var envelope=new IpcEnvelope<RhinoToolRequest>(Guid.NewGuid().ToString("D"),Guid.NewGuid().ToString("D"),RhinoIpcOperations.SettingOperationExecute,capture.Revision,DateTimeOffset.UtcNow.AddMinutes(1),new RhinoToolRequest(setting:request));
            attempted=true;var result=JJJewelCadPlugin.Instance!.ExecuteNativeSetting(doc,envelope,CancellationToken.None);
            _details.Text="Setting regeneration host result: "+result.Succeeded+"; "+result.FailureCode+". "+string.Join("; ",result.Errors)+"\nFinal host geometry approval is separate. Inspect document before retrying any unconfirmed change.";
            if(result.Succeeded)
            {
                var ids=result.Parts.Select(p=>Guid.Parse(p.ObjectId)).ToArray();
                _details.Text+="\nACTUAL POST-COMMIT INSPECTION: "+JewelleryGeometryInspector.Inspect(doc,ids).Summary;
            }
            _result=null;_capture=null;_choices.Items.Clear();
        }
        catch(Exception ex){_result=null;_capture=null;_choices.Items.Clear();_details.Text=(attempted?"Host mutation was attempted; inspect actual document before retrying. ":"Apply refused before host mutation request. ")+ex.Message;}
    }
    public void Dispose(){_disposed=true;_running?.Cancel();_result=null;_capture=null;}
}
