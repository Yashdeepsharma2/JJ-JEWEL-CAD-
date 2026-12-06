using System.Globalization;
using System.Text.Json;
using Eto.Forms;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Manufacturing;
using JJ.JewelCad.Infrastructure.Configuration;
using Rhino;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;
/// <summary>One explicit scalar search, detached candidates, measured Rhino metrics and existing reviewed replacement.</summary>
internal sealed class JewelleryOptimizerControls : IDisposable
{
    private readonly Func<AiProviderEndpointOptions?> _provider;private readonly DropDown _parameter=new();private readonly DropDown _goal=new();private readonly ListBox _alternatives=new(){Height=100};
    private readonly NumericStepper _minimum=NativePatternConnectorTools.Field(-1000,1000,0),_maximum=NativePatternConnectorTools.Field(-1000,1000,0),_samples=NativePatternConnectorTools.Field(2,17,7),_maxReduction=NativePatternConnectorTools.Field(0,95,10);
    private readonly CheckBox _useEnvelope=new(){Text="Enforce MY world-axis envelope limits in mm (not wall thickness/ring size/stone clearance)"};
    private readonly TextBox _envelope=new(){PlaceholderText="minX,maxX,minY,maxY,minZ,maxZ — explicit mm, decimal point"};
    private readonly CheckBox _confirmed=new(){Text="I explicitly allow ONLY the chosen scalar to change within MY bounds/reduction cap. All other source parameters stay fixed. This is not a visual-equivalence, strength or manufacturing guarantee."};
    private readonly CheckBox _useDensity=new(){Text="Use my explicitly entered UNVERIFIED density g/cm³ for model-mass estimates only"};private readonly TextBox _density=new(),_densitySource=new();
    private readonly TextArea _details=new(){ReadOnly=true,Height=180,Wrap=true};private readonly Label _status=new(){Text="No original metrics captured. Supports standalone smart numeric components/original motifs, not generic ring assemblies, setting layouts or surface optimization."};
    private readonly CheckBox _aiConsent=new(){Text="Send only selected candidate's deterministic metric comparison to provider for commentary. No object IDs, geometry, recipe or material source text sent."};
    private (ScopedDesignCapture Before,string Parameter,string AfterRevision,double AfterValue)? _restore;
    private ScopedDesignCapture? _capture;private SolidGeometryMetrics? _baseline;private ScalarOptimizationRequest? _requestSpec;private ScalarOptimizationResult? _result;private JewelleryMaterial? _material;private CancellationTokenSource? _request;private bool _disposed;
    internal JewelleryOptimizerControls(DynamicLayout layout,Func<AiProviderEndpointOptions?> provider)
    {
        _provider=provider;_goal.Items.Add("Reduce selected component volume");_goal.Items.Add("Reduce estimated model mass (explicit density)");_goal.SelectedIndex=0;
        var capture=new Button{Text="Capture selected original / actual metrics"};capture.Click+=(_,_)=>Capture();
        var search=new Button{Text="Generate bounded alternatives (NO document changes)"};search.Click+=async(_,_)=>await Search();
        var cancel=new Button{Text="Cancel search / explanation"};cancel.Click+=(_,_)=>_request?.Cancel();
        var apply=new Button{Text="Review chosen optimization & actual geometry"};apply.Click+=(_,_)=>Apply();
        var reject=new Button{Text="Reject alternatives / keep original"};reject.Click+=(_,_)=>Invalidate();
        var restore=new Button{Text="Propose original scalar restore (new approval required)"};restore.Click+=(_,_)=>Restore();
        var explain=new Button{Text="Explain deterministic trade-off (AI commentary only)"};explain.Click+=async(_,_)=>await Explain();
        _parameter.SelectedIndexChanged+=(_,_)=>{Invalidate();_confirmed.Checked=false;};_alternatives.SelectedIndexChanged+=(_,_)=>{_request?.Cancel();_aiConsent.Checked=false;ShowAlternative();};
        _minimum.ValueChanged+=(_,_)=>Invalidate();_maximum.ValueChanged+=(_,_)=>Invalidate();_samples.ValueChanged+=(_,_)=>Invalidate();_maxReduction.ValueChanged+=(_,_)=>Invalidate();_goal.SelectedIndexChanged+=(_,_)=>Invalidate();_useDensity.CheckedChanged+=(_,_)=>Invalidate();_density.TextChanged+=(_,_)=>Invalidate();_densitySource.TextChanged+=(_,_)=>Invalidate();
        _confirmed.CheckedChanged+=(_,_)=>{if(_confirmed.Checked!=true)Invalidate();};
        _aiConsent.CheckedChanged+=(_,_)=>{if(_aiConsent.Checked!=true)_request?.Cancel();};
        _useEnvelope.CheckedChanged+=(_,_)=>Invalidate();_envelope.TextChanged+=(_,_)=>Invalidate();
        layout.AddRow(_useEnvelope);layout.AddRow(_envelope);
        layout.AddRow(new Label{Text="Jewellery Design Optimizer — explicit scalar grid, deterministic geometry metrics"});layout.AddRow(capture);layout.AddRow(_goal);layout.AddRow(new Label{Text="Free parameter (all others fixed)"},_parameter);layout.AddRow(new Label{Text="YOUR minimum / maximum (source schema units)"},_minimum,_maximum);layout.AddRow(new Label{Text="Grid samples / maximum allowed volume or fixed-density mass reduction % (cancellation between kernel calls)"},_samples,_maxReduction);layout.AddRow(_useDensity);layout.AddRow(new Label{Text="Density g/cm³ (no default) / source note"},_density,_densitySource);layout.AddRow(_confirmed);layout.AddRow(search,cancel);layout.AddRow(_status);layout.AddRow(_alternatives);layout.AddRow(_details);layout.AddRow(reject,apply);layout.AddRow(restore);layout.AddRow(_aiConsent);layout.AddRow(explain);
    }
    private static bool Protected(string name)
    {var normalized=new string(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());return normalized.Contains("ringsize")||normalized.Contains("innerdiameter")||normalized.Contains("stone")||normalized.Contains("gem");}
    private void Invalidate(bool preserveDetails=false){_request?.Cancel();_result=null;_requestSpec=null;_alternatives.Items.Clear();_aiConsent.Checked=false;if(!preserveDetails)_details.Text="Results invalidated. Capture/rerun before applying; no geometry changed by invalidation.";}
    private RhinoDoc Current()
    {
        var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("No active Rhino document.");if(_capture is null)throw new ArgumentException("Capture original context first.");
        var current=ScopedDesignEditingHost.Capture(doc,false);
        if(current.Context.Document!=_capture.Context.Document||current.Context.Revision!=_capture.Context.Revision||current.Context.ObjectId!=_capture.Context.ObjectId||current.Recipe!=_capture.Recipe)throw new ArgumentException("Original document/selection/revision/recipe changed. Recapture and rerun optimization.");
        return doc;
    }
    private void Capture()
    {
        Invalidate();_capture=null;_baseline=null;_confirmed.Checked=false;_parameter.Items.Clear();
        try
        {
            var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("Open a millimetre Rhino document.");var capture=ScopedDesignEditingHost.Capture(doc,false);
            var target=doc.Objects.FindId(capture.Context.ObjectId)??throw new ArgumentException("Original disappeared.");if(target.Geometry is not Brep solid)throw new ArgumentException("Only supported closed Brep components can be optimized.");
            var field=capture.Context.Values.Keys.First();using var prepared=ScopedDesignEditingHost.PrepareOptimizationGeometry(doc,capture,field,capture.Context.Values[field]);
            if(prepared.Parts.Count!=1||!GeometryBase.GeometryEquals(solid,prepared.Parts[0]))throw new ArgumentException("Original differs from saved parametric baseline. Manual/linked changes are not overwritten.");
            _baseline=RhinoOptimizationMetrics.Measure(doc,solid);_capture=capture;
            foreach(var name in capture.Context.Values.Keys.Where(k=>!Protected(k)).OrderBy(k=>k,StringComparer.Ordinal))_parameter.Items.Add(name);
            _parameter.SelectedIndex=-1;_details.Text=Metrics("ORIGINAL actual Rhino geometry",_baseline,null)+"\nCaptured parameters: "+string.Join(", ",capture.Context.Values.Select(p=>p.Key+"="+p.Value.ToString(CultureInfo.InvariantCulture)))+"\nRing-size/inner-diameter/gem/stone-labelled parameters are protected, not search targets. No physical material inferred.";
            _status.Text="Original captured without mutation. Select one allowed field and explicitly set bounds including its baseline. All other fields are fixed.";
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or System.Text.Json.JsonException){_capture=null;_baseline=null;_status.Text="Optimization unavailable: "+ex.Message;}
    }
    private static string Metrics(string label,SolidGeometryMetrics metrics,JewelleryMaterial? material)
    {return label+": volume="+metrics.VolumeMm3.ToString("G9",CultureInfo.InvariantCulture)+" mm³; area="+metrics.AreaMm2.ToString("G9",CultureInfo.InvariantCulture)+" mm²; world extents="+metrics.Xmm+", "+metrics.Ymm+", "+metrics.Zmm+" mm. Component count1. "+(material is null?"Mass unavailable (density not supplied).":"Estimated MODEL mass="+metrics.EstimateMass(material).Grams.ToString("G8",CultureInfo.InvariantCulture)+" g; not measured finished weight.");}
    private async Task Search()
    {
        if(_request is not null)return;Invalidate();
        if(_capture is null||_baseline is null||_confirmed.Checked!=true||_parameter.SelectedIndex<0){_status.Text="Capture original; choose one scalar and explicitly confirm bounds/fixed-feature requirements.";return;}
        using var cts=new CancellationTokenSource();_request=cts;
        try
        {
            var doc=Current();var capture=_capture;var baseline=_baseline;var names=capture.Context.Values.Keys.Where(k=>!Protected(k)).OrderBy(k=>k,StringComparer.Ordinal).ToArray();var name=names[_parameter.SelectedIndex];
            if(_samples.Value!=Math.Truncate(_samples.Value))throw new ArgumentException("Grid sample count must be an integer.");
            JewelleryMaterial? material=null;
            if(_useDensity.Checked==true)
            {
                if(!double.TryParse(_density.Text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var density)||string.IsNullOrWhiteSpace(_densitySource.Text))throw new ArgumentException("Enter explicit density with decimal point and source note; no appearance-based/default density.");
                material=new JewelleryMaterial("user-optimization-density","User-entered unverified nominal density",PreciousMetalFamily.Other,density,MaterialValueConfidence.UserProvidedUnverified,_densitySource.Text);
            }
            OptimizationEnvelopeConstraints? envelope=null;
            if(_useEnvelope.Checked==true)
            {
                var parts=_envelope.Text.Split(',');
                if(parts.Length!=6)throw new ArgumentException("Enter all six explicit envelope limits in mm.");
                var values=parts.Select(p=>double.TryParse(p.Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var v)?v:throw new ArgumentException("Invalid envelope mm value; no dimensions assumed.")).ToArray();
                envelope=new(values[0],values[1],values[2],values[3],values[4],values[5]);
            }
            var spec=new ScalarOptimizationRequest(name,capture.Context.Values[name],_minimum.Value,_maximum.Value,(int)_samples.Value,_maxReduction.Value/100,_goal.SelectedIndex==1?JewelleryOptimizationObjective.ReduceEstimatedMass:JewelleryOptimizationObjective.ReduceVolume,capture.Context.Values.Keys.Where(k=>k!=name),envelope);
            Task<SolidGeometryMetrics> Evaluate(double value,CancellationToken token)
            {
                var completion=new TaskCompletionSource<SolidGeometryMetrics>(TaskCreationOptions.RunContinuationsAsynchronously);
                var registration=token.Register(()=>completion.TrySetCanceled(token));
                _=completion.Task.ContinueWith(_=>registration.Dispose(),TaskScheduler.Default);
                Eto.Forms.Application.Instance.AsyncInvoke(()=>{
                    try
                    {
                        token.ThrowIfCancellationRequested();if(_disposed)throw new OperationCanceledException(token);
                        RhinoDoc current;try{current=Current();}catch(ArgumentException){throw new InvalidOperationException("Optimization context changed; abort rather than evaluate stale candidates.");}
                        using var draft=ScopedDesignEditingHost.PrepareOptimizationGeometry(current,capture,name,value);
                        if(draft.Parts.Count!=1)throw new DomainValidationException("Candidate is not a single supported solid.");
                        completion.TrySetResult(RhinoOptimizationMetrics.Measure(current,draft.Parts[0]));
                    }
                    catch(OperationCanceledException){completion.TrySetCanceled(token);}
                    catch(ArgumentException ex){completion.TrySetException(new DomainValidationException("Candidate refused by original geometry generator: "+ex.GetType().Name));}
                    catch(Exception ex){completion.TrySetException(ex);}
                });
                return completion.Task;
            }
            var result=await ScalarJewelleryOptimizer.SearchAsync(spec,baseline,Evaluate,material,cts.Token);cts.Token.ThrowIfCancellationRequested();if(_disposed)return;Current();
            _requestSpec=spec;_result=result;_material=material;_alternatives.Items.Clear();foreach(var a in result.Alternatives)_alternatives.Items.Add(name+"="+a.Value.ToString("G7",CultureInfo.InvariantCulture)+" / volume reduction="+(a.VolumeReductionFraction*100).ToString("F3",CultureInfo.InvariantCulture)+"%");
            _details.Text=Metrics("ORIGINAL actual",baseline,material)+"\n"+string.Join("\n",result.Diagnostics);_status.Text="Search completed: "+result.Evaluations+" evaluations; "+result.Alternatives.Count+" allowed improving candidates. Original unchanged. Geometry validity is NOT engineering approval.";
        }
        catch(OperationCanceledException){if(!_disposed){_result=null;_requestSpec=null;_status.Text="Optimization cancelled. Original unchanged; no partial result is approved.";}}
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or System.Text.Json.JsonException){if(!_disposed){_result=null;_requestSpec=null;_status.Text="Optimization refused: "+ex.Message;}}
        catch(Exception){if(!_disposed){_result=null;_requestSpec=null;_status.Text="Unexpected metric/generator failure; search aborted, no document modification requested.";}}
        finally{_request=null;}
    }
    private void ShowAlternative()
    {
        if(_result is null||_baseline is null||_requestSpec is null||_alternatives.SelectedIndex<0||_alternatives.SelectedIndex>=_result.Alternatives.Count)return;
        var a=_result.Alternatives[_alternatives.SelectedIndex];_details.Text=Metrics("ORIGINAL",_baseline,_material)+"\n"+Metrics("CANDIDATE measured detached Rhino Brep",a.Metrics,_material)+"\nONLY "+_requestSpec.Parameter+": "+_requestSpec.Baseline+" -> "+a.Value+"\nVolume reduction="+(_baseline.VolumeMm3-a.Metrics.VolumeMm3).ToString("G8",CultureInfo.InvariantCulture)+" mm³; "+(a.VolumeReductionFraction*100).ToString("F4",CultureInfo.InvariantCulture)+"%.\nAll other recipe fields fixed. Explicit world-envelope constraints, when enabled, passed on detached candidate; no wall/clearance constraint implied. No stone security, strength, casting/surface finish, exact silhouette preservation or global optimality claim.";
    }
    private void Apply()
    {
        if(_confirmed.Checked!=true||_request is not null||_result is null||_requestSpec is null||_capture is null||_baseline is null||_alternatives.SelectedIndex<0){_status.Text="Select a validated alternative first.";return;}
        var committed=false;
        try
        {
            var doc=Current();var a=_result.Alternatives[_alternatives.SelectedIndex];var spec=_requestSpec;var original=_capture;
            using(var check=ScopedDesignEditingHost.PrepareOptimizationGeometry(doc,original,spec.Parameter,a.Value))
            {var metrics=RhinoOptimizationMetrics.Measure(doc,check.Parts[0]);if(spec.Envelope is not null&&!spec.Envelope.Allows(metrics))throw new ArgumentException("Reprepared candidate violates envelope constraints.");if(Math.Abs(metrics.VolumeMm3-a.Metrics.VolumeMm3)>Math.Max(1e-8,a.Metrics.VolumeMm3*1e-8))throw new ArgumentException("Candidate metrics changed; rerun search.");}
            var plan=new JewelleryDesignModificationPlan(original.Context,new(spec.Parameter,JewelleryParameterEditMode.Set,a.Value),new[]{"User-bounded scalar optimization candidate. Other source fields remain fixed. Geometry reduction does not establish strength, visual equivalence, stone security or manufacturing readiness.",
                "Envelope limits mm (minX,maxX,minY,maxY,minZ,maxZ): "+(spec.Envelope is null?"not requested; no dimension constraints inferred":string.Join(",",new[]{spec.Envelope.MinimumX,spec.Envelope.MaximumX,spec.Envelope.MinimumY,spec.Envelope.MaximumY,spec.Envelope.MinimumZ,spec.Envelope.MaximumZ}.Select(v=>v.ToString("G17",CultureInfo.InvariantCulture)))),
                "Requested objective="+spec.Objective+"; free parameter="+spec.Parameter+"; explicit bounds=["+spec.Minimum.ToString("G17",CultureInfo.InvariantCulture)+","+spec.Maximum.ToString("G17",CultureInfo.InvariantCulture)+"]; maximum reduction fraction="+spec.MaximumReductionFraction.ToString("G17",CultureInfo.InvariantCulture)+".",
                "Prepared candidate comparison (not weighed metal): original volume="+_baseline.VolumeMm3.ToString("G17",CultureInfo.InvariantCulture)+" mm3; candidate volume="+a.Metrics.VolumeMm3.ToString("G17",CultureInfo.InvariantCulture)+" mm3. "+(_material is null?"No density supplied; no mass estimate.":"User-supplied UNVERIFIED density="+_material.DensityGramsPerCubicCentimeter.ToString("G17",CultureInfo.InvariantCulture)+" g/cm3; estimates only.")},Array.Empty<string>());
            var ids=new[]{original.Context.ObjectId};var result=ScopedDesignEditingHost.Review(doc,original,plan);_status.Text="Optimization host result: "+result+". No verified undo/recovery guarantee.";
            if(result==Rhino.Commands.Result.Success)
            {
                committed=true;var revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("No post-commit revision.");
                _restore=(original,spec.Parameter,revision,a.Value);
                var actual=doc.Objects.FindId(original.Context.ObjectId)?.Geometry as Brep??throw new ArgumentException("Committed target missing/not Brep.");
                _details.Text+="\nPOST-COMMIT "+Metrics("Actual Rhino target",RhinoOptimizationMetrics.Measure(doc,actual),_material);
                var after=JewelleryGeometryInspector.Inspect(doc,ids);_details.Text+="\nPOST-COMMIT ACTUAL REINSPECTION: "+after.Summary;Invalidate(true);_capture=null;_baseline=null;
            }
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or System.Text.Json.JsonException)
        {
            if(committed){Invalidate();_capture=null;_baseline=null;_status.Text="Geometry committed, but post-commit measurements/reinspection failed: "+ex.Message+" Do NOT repeat apply; inspect the actual document.";}
            else _status.Text="Optimization not confirmed: "+ex.Message+" Inspect document before retrying.";
        }
    }
    private void Restore()
    {
        if(_request is not null||_restore is null){_status.Text="No unchanged session optimization is available for a reviewed scalar restore.";return;}
        try
        {
            var saved=_restore.Value;var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("Document disconnected.");var current=ScopedDesignEditingHost.Capture(doc,false);
            if(current.Context.Document!=saved.Before.Context.Document||current.Context.ObjectId!=saved.Before.Context.ObjectId||current.Context.ComponentId!=saved.Before.Context.ComponentId||current.Context.Revision!=saved.AfterRevision||!current.Context.Values.TryGetValue(saved.Parameter,out var value)||value!=saved.AfterValue||current.Context.Values.Count!=saved.Before.Context.Values.Count||saved.Before.Context.Values.Any(p=>p.Key!=saved.Parameter&&(!current.Context.Values.TryGetValue(p.Key,out var now)||now!=p.Value)))throw new ArgumentException("Optimization state changed; no automatic history overwrite. Use deliberate component recovery instead.");
            var plan=new JewelleryDesignModificationPlan(current.Context,new(saved.Parameter,JewelleryParameterEditMode.Set,saved.Before.Context.Values[saved.Parameter]),new[]{"Explicitly approved restoration of the original scalar only; not a certified undo/crash recovery operation."},Array.Empty<string>());
            var result=ScopedDesignEditingHost.Review(doc,current,plan);_status.Text="Original-scalar restore host result: "+result;
            if(result==Rhino.Commands.Result.Success){_restore=null;Invalidate();_capture=null;_baseline=null;_details.Text="Restored target reinspection: "+JewelleryGeometryInspector.Inspect(doc,new[]{current.Context.ObjectId}).Summary;}
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or System.Text.Json.JsonException){_status.Text="Restore refused/not confirmed: "+ex.Message+" Inspect actual document before retry.";}
    }
    private async Task Explain()
    {
        if(_request is not null||_result is null||_alternatives.SelectedIndex<0||_requestSpec is null||_baseline is null){_status.Text="Select a deterministic result first.";return;}
        if(_aiConsent.Checked!=true){_status.Text="Explicit comparison-only consent required.";return;}
        using var cts=new CancellationTokenSource();_request=cts;
        try
        {
            Current();var provider=_provider()??throw new ArgumentException("Select configured provider/model.");var a=_result.Alternatives[_alternatives.SelectedIndex];
            var evidence=JsonSerializer.Serialize(new{kind="Deterministic bounded optimization comparison, NOT manufacturing certification",parameter=_requestSpec.Parameter,before=_requestSpec.Baseline,after=a.Value,originalVolumeMm3=_baseline.VolumeMm3,candidateVolumeMm3=a.Metrics.VolumeMm3,reductionFraction=a.VolumeReductionFraction,unchanged="All other recipe fields; user bounds apply; density unverified if provided"});
            var result=await JJJewelCadPlugin.Instance!.NativeAi.ExplainInspectionAsync(provider.Id,provider.Model,provider.Endpoint,evidence,true,cts.Token);cts.Token.ThrowIfCancellationRequested();if(_disposed)return;Current();_details.Text+="\nUNVERIFIED AI COMMENTARY (no new measurements/approval): "+result.Explanation+"\n"+result.Suggestion;
        }
        catch(OperationCanceledException){if(!_disposed)_status.Text="Optimization commentary cancelled; no geometry changed.";}
        catch(Exception){if(!_disposed)_status.Text="AI commentary unavailable/stale; deterministic results remain authoritative.";}
        finally{_request=null;if(!_disposed)_aiConsent.Checked=false;}
    }
    public void Dispose(){_disposed=true;_request?.Cancel();_capture=null;_result=null;}
}
