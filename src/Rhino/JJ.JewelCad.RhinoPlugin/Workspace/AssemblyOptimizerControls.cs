using System.Globalization;
using Eto.Forms;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.AiDesign;
using JJ.JewelCad.Application.Cad;
using Rhino;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Explicit bounded assembly Pareto search. Reuses connected-metal builder and scoped final review.</summary>
internal sealed class AssemblyOptimizerControls : IDisposable
{
    private readonly TextArea _axes=new(){Height=70,Text="",Wrap=true};
    private readonly CheckBox _volume=new(){Text="Minimize metal volume"},_area=new(){Text="Minimize metal surface area"},_envelope=new(){Text="Minimize world-envelope change (NOT appearance)"};
    private readonly NumericStepper _cap=NativePatternConnectorTools.Field(0,95,10);
    private readonly CheckBox _probes=new(){Text="Run bounded sampled Brep wall/clearance DIAGNOSTICS (not global; at most 16 candidates)"};
    private readonly TextBox _wall=new(),_clearance=new();
    private readonly CheckBox _consent=new(){Text="I approve searching ONLY my listed fields/samples. Size, stone, counts, style, supports and seat/grip remain fixed. No structural/security certification."};
    private readonly ListBox _choices=new(){Height=100};private readonly TextArea _details=new(){ReadOnly=true,Height=130,Wrap=true};
    private JewelleryDesignSpecification? _original;private string? _revision;private uint _doc;private Guid _selected;
    private ProngLayout _layout;private IReadOnlyList<NativeAssemblySupport> _supports=Array.Empty<NativeAssemblySupport>();
    private MultiParameterOptimizationResult? _result;private CancellationTokenSource? _running;private bool _disposed;
    internal AssemblyOptimizerControls(DynamicLayout layout)
    {
        var search=new Button{Text="Capture selected connected ring & search Pareto alternatives"};search.Click+=async(_,_)=>await Search();
        var cancel=new Button{Text="Reject/cancel assembly alternatives"};cancel.Click+=(_,_)=>Invalidate();
        var apply=new Button{Text="Review selected assembly alternative (explicit final approval)"};apply.Click+=(_,_)=>Apply();
        _axes.TextChanged+=(_,_)=>Invalidate();_cap.ValueChanged+=(_,_)=>Invalidate();_wall.TextChanged+=(_,_)=>Invalidate();_clearance.TextChanged+=(_,_)=>Invalidate();
        foreach(var box in new[]{_volume,_area,_envelope,_consent,_probes})box.CheckedChanged+=(_,_)=>Invalidate();
        layout.AddRow(new Label{Text="Connected-ring multi-parameter / Pareto optimizer — metal metrics only"});
        layout.AddRow(new Label{Text="One axis per line: exact field=sample,sample. Up to 6 axes / 256 combinations. Shank.* and prong.* may be combined in one atomic reviewed scope; no implicit bounds.\nAllowed: "+string.Join(", ",AssemblyOptimizationRecipe.SupportedFields)});
        layout.AddRow(_axes);layout.AddRow(_volume,_area,_envelope);layout.AddRow(new Label{Text="Maximum reduction %"},_cap);
        layout.AddRow(new Label{Text="Optional required measured wall / clearance mm. Global measurement currently unavailable: entering either rejects all candidates, never substitutes nominal dimensions."});layout.AddRow(_wall,_clearance);layout.AddRow(_probes);layout.AddRow(_consent);layout.AddRow(search,cancel);layout.AddRow(_choices);layout.AddRow(_details);layout.AddRow(apply);
    }
    private void Invalidate(){_running?.Cancel();_result=null;_choices.Items.Clear();_details.Text="No approved result; document unchanged by search/invalidation.";}
    private RhinoDoc Current()
    {
        var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No active document.");
        var selected=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();
        if(doc.RuntimeSerialNumber!=_doc||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=_revision||selected.Length!=1||selected[0].Id!=_selected)
            throw new DomainValidationException("Document/selection/revision changed; rerun search.");
        return doc;
    }
    private static double? Optional(string text)=>string.IsNullOrWhiteSpace(text)?null:double.TryParse(text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var v)?v:throw new DomainValidationException("Explicit finite mm value required.");
    private async Task Search()
    {
        if(_running is not null)return;Invalidate();if(_consent.Checked!=true){_details.Text="Explicit objectives, samples and consent required.";return;}
        using var cts=new CancellationTokenSource();_running=cts;
        try
        {
            var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No active document.");var plugin=JJJewelCadPlugin.Instance??throw new DomainValidationException("Plugin unavailable.");
            var selected=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();
            if(selected.Length!=1||!plugin.TryReadNativeAssembly(doc,selected[0],out var original,out _layout,out _supports,out _)||original is null)throw new DomainValidationException("Select exactly one managed connected-ring assembly object.");
            _doc=doc.RuntimeSerialNumber;_selected=selected[0].Id;_revision=plugin.WorkspaceRevision(doc);_original=original;
            var axes=OptimizationAxisInput.Parse(_axes.Text);
            if(axes.Count==0||axes.Any(a=>!AssemblyOptimizationRecipe.SupportedFields.Contains(a.Name)))throw new DomainValidationException("Use only explicit supported shank/prong fields; unrelated fields stay fixed.");
            var objectives=new List<OptimizationMetric>();if(_volume.Checked==true)objectives.Add(OptimizationMetric.VolumeMm3);if(_area.Checked==true)objectives.Add(OptimizationMetric.AreaMm2);if(_envelope.Checked==true)objectives.Add(OptimizationMetric.RelativeEnvelopeChange);
            var runProbes=_probes.Checked==true;
            var request=new MultiParameterOptimizationRequest(axes,objectives,new[]{"ringSize","stoneDimensions","stonePlacement","prongCount","supports","style","seat","grip"},runProbes?16:256,_cap.Value/100,minimumMeasuredWallMm:Optional(_wall.Text),minimumMeasuredClearanceMm:Optional(_clearance.Text));
            using var baselineGeometry=RhinoRingAssemblyGeometry.Build(original,_layout,doc.ModelAbsoluteTolerance,cts.Token,_supports);
            var actualMetal=doc.Objects.GetObjectList(Rhino.DocObjects.ObjectType.Brep).Where(o=>o.Attributes.GetUserString("JJ.JewelCad.DesignId")==original.DesignId.ToString()&&o.Attributes.GetUserString("JJ.JewelCad.Assembly.Role")=="metal").ToArray();
            if(actualMetal.Length!=1||!GeometryBase.GeometryEquals(actualMetal[0].Geometry,baselineGeometry.Metal))throw new DomainValidationException("Live metal differs from recipe baseline or identity is ambiguous; no overwrite.");
            var actualStone=doc.Objects.GetObjectList(Rhino.DocObjects.ObjectType.Brep).Where(o=>o.Attributes.GetUserString("JJ.JewelCad.DesignId")==original.DesignId.ToString()&&o.Attributes.GetUserString("JJ.JewelCad.Assembly.Role")=="stone").ToArray();
            if(actualStone.Length!=1||!GeometryBase.GeometryEquals(actualStone[0].Geometry,baselineGeometry.Stone))throw new DomainValidationException("Live stone differs from fixed recipe baseline; no overwrite.");
            var baseline=RhinoOptimizationMetrics.Measure(doc,(Brep)actualMetal[0].Geometry);
            Task<OptimizationGeometryEvidence> Evaluate(IReadOnlyDictionary<string,double> values,CancellationToken token)
            {
                var completion=new TaskCompletionSource<OptimizationGeometryEvidence>(TaskCreationOptions.RunContinuationsAsynchronously);
                var registration=token.Register(()=>completion.TrySetCanceled(token));_=completion.Task.ContinueWith(_=>registration.Dispose(),TaskScheduler.Default);
                Eto.Forms.Application.Instance.AsyncInvoke(()=>{try{token.ThrowIfCancellationRequested();if(_disposed)throw new OperationCanceledException(token);completion.TrySetResult(RhinoAssemblyOptimization.Evaluate(Current(),original,values,_layout,_supports,token,runProbes));}catch(Exception ex){completion.TrySetException(ex);}});
                return completion.Task;
            }
            var result=await MultiParameterJewelleryOptimizer.SearchAsync(request,baseline,Evaluate,cts.Token);cts.Token.ThrowIfCancellationRequested();if(_disposed)return;Current();
            _result=result;foreach(var alternative in result.ParetoFront)_choices.Items.Add(string.Join("; ",alternative.Values.Select(p=>p.Key+"="+p.Value.ToString("G9",CultureInfo.InvariantCulture)))+" / scores="+string.Join(",",alternative.Scores));
            _details.Text="Original metal volume="+baseline.VolumeMm3+" mm³; original area="+baseline.AreaMm2+" mm². Evaluations="+result.Evaluations+". Objectives in score order: "+string.Join(",",objectives)+"\n"+string.Join("\n",result.Diagnostics);
        }
        catch(Exception ex){if(!_disposed){_result=null;_choices.Items.Clear();_details.Text=ex is OperationCanceledException?"Cancelled; original unchanged.":"Search refused; no document changes requested: "+ex.Message;}}
        finally{_running=null;}
    }
    private void Apply()
    {
        if(_running is not null||_consent.Checked!=true||_result is null||_original is null||_choices.SelectedIndex<0||_choices.SelectedIndex>=_result.ParetoFront.Count)return;
        try
        {
            var doc=Current();var values=_result.ParetoFront[_choices.SelectedIndex].Values;var candidate=AssemblyOptimizationRecipe.Apply(_original,values);
            var shank=values.Keys.Any(k=>k.StartsWith("shank.",StringComparison.Ordinal));var setting=values.Keys.Any(k=>k.StartsWith("prong.",StringComparison.Ordinal));
            var target=shank&&setting?JewelleryEditTarget.ShankAndSetting:shank?JewelleryEditTarget.Shank:JewelleryEditTarget.Setting;
            _details.Text="Review result: "+NativeRingAssemblyTool.Run(doc,true,candidate,_revision,target)+". Inspect actual geometry; search scores are not post-commit measurements.";
            _result=null;_choices.Items.Clear();
        }
        catch(Exception ex){_result=null;_choices.Items.Clear();_details.Text="Apply not confirmed: "+ex.Message+" Inspect actual document before retrying.";}
    }
    public void Dispose(){_disposed=true;_running?.Cancel();_result=null;_original=null;}
}
