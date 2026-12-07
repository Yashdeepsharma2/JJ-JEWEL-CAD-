using System.Collections.ObjectModel;
namespace JJ.JewelCad.Domain;

public enum OptimizationMetric { VolumeMm3, AreaMm2, RelativeEnvelopeChange }
/// <summary>Explicit discrete samples; no inferred range or unbounded Cartesian expansion.</summary>
public sealed class OptimizationAxis
{
    public OptimizationAxis(string name,IEnumerable<double> samples)
    {
        Name=Guard.Required(name,nameof(name),80);
        var values=samples?.Take(18).ToArray()??throw new DomainValidationException("Explicit samples required.");
        if(values.Length is <1 or >17||values.Any(v=>!Guard.IsFiniteValue(v))||values.Distinct().Count()!=values.Length)
            throw new DomainValidationException("Each axis needs 1–17 distinct finite samples.");
        Samples=Array.AsReadOnly(values);
    }
    public string Name{get;} public IReadOnlyList<double> Samples{get;}
}
/// <summary>Measured evidence from the candidate evaluator, NOT nominal recipe dimensions.</summary>
public sealed record OptimizationGeometryEvidence(SolidGeometryMetrics Metrics,double? MeasuredMinimumWallMm,double? MeasuredMinimumClearanceMm)
{
    public string? DiagnosticNote{get;init;}
}
public sealed class MultiParameterOptimizationRequest
{
    public MultiParameterOptimizationRequest(IEnumerable<OptimizationAxis> axes,IEnumerable<OptimizationMetric> objectives,
        IEnumerable<string> fixedParameters,int evaluationBudget,double maximumReductionFraction,
        OptimizationEnvelopeConstraints? envelope=null,double? minimumMeasuredWallMm=null,double? minimumMeasuredClearanceMm=null)
    {
        var a=axes?.Take(7).ToArray()??throw new DomainValidationException("Axes required.");
        var o=objectives?.Take(4).ToArray()??throw new DomainValidationException("Objectives required.");
        var f=fixedParameters?.Take(65).ToArray()??throw new DomainValidationException("Explicit fixed parameters required.");
        if(a.Length is <1 or >6||a.Any(x=>x is null)||a.Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=a.Length||
            o.Length is <1 or >3||o.Distinct().Count()!=o.Length||o.Any(x=>!Enum.IsDefined(typeof(OptimizationMetric),x))||
            f.Length>64||f.Any(string.IsNullOrWhiteSpace)||a.Any(x=>f.Contains(x.Name,StringComparer.OrdinalIgnoreCase))||
            evaluationBudget is <1 or >256||!Guard.IsFiniteValue(maximumReductionFraction)||maximumReductionFraction is <0 or >0.95)
            throw new DomainValidationException("Invalid axes/objectives/fixed names, 1–256 budget or explicit reduction cap.");
        long count=1;foreach(var axis in a)count*=axis.Samples.Count;
        if(count>evaluationBudget)throw new DomainValidationException("Complete Cartesian grid exceeds budget; narrow explicit samples. No silent truncation.");
        foreach(var limit in new[]{minimumMeasuredWallMm,minimumMeasuredClearanceMm})
            if(limit.HasValue&&(!Guard.IsFiniteValue(limit.Value)||limit.Value<0))throw new DomainValidationException("Engineering limits must be finite nonnegative mm.");
        Axes=Array.AsReadOnly(a);Objectives=Array.AsReadOnly(o);FixedParameters=Array.AsReadOnly(f);
        EvaluationBudget=evaluationBudget;MaximumReductionFraction=maximumReductionFraction;Envelope=envelope;
        MinimumMeasuredWallMm=minimumMeasuredWallMm;MinimumMeasuredClearanceMm=minimumMeasuredClearanceMm;
    }
    public IReadOnlyList<OptimizationAxis> Axes{get;} public IReadOnlyList<OptimizationMetric> Objectives{get;} public IReadOnlyList<string> FixedParameters{get;}
    public int EvaluationBudget{get;} public double MaximumReductionFraction{get;} public OptimizationEnvelopeConstraints? Envelope{get;}
    public double? MinimumMeasuredWallMm{get;} public double? MinimumMeasuredClearanceMm{get;}
}
public sealed record MultiParameterAlternative(IReadOnlyDictionary<string,double> Values,OptimizationGeometryEvidence Evidence,IReadOnlyList<double> Scores);
public sealed record MultiParameterOptimizationResult(IReadOnlyList<MultiParameterAlternative> ParetoFront,IReadOnlyList<string> Diagnostics,int Evaluations);
/// <summary>All objectives minimized; exact Pareto dominance, deterministic lexicographic presentation, no hidden weights.</summary>
public static class MultiParameterJewelleryOptimizer
{
    public static async Task<MultiParameterOptimizationResult> SearchAsync(MultiParameterOptimizationRequest request,SolidGeometryMetrics baseline,
        Func<IReadOnlyDictionary<string,double>,CancellationToken,Task<OptimizationGeometryEvidence>> evaluate,CancellationToken token)
    {
        if(request is null||baseline is null||evaluate is null)throw new DomainValidationException("Request, measured baseline and evaluator required.");
        var front=new List<MultiParameterAlternative>();var diagnostics=new List<string>();var evaluations=0;
        var indices=new int[request.Axes.Count];
        while(true)
        {
            token.ThrowIfCancellationRequested();
            var values=new ReadOnlyDictionary<string,double>(request.Axes.Select((a,i)=>(a.Name,Value:a.Samples[indices[i]])).ToDictionary(x=>x.Name,x=>x.Value,StringComparer.Ordinal));
            evaluations++;
            try
            {
                var evidence=await evaluate(values,token);token.ThrowIfCancellationRequested();
                if(evidence is null||evidence.Metrics is null)throw new DomainValidationException("Missing actual geometry metrics.");
                if(!(evidence.DiagnosticNote is null || string.IsNullOrWhiteSpace(evidence.DiagnosticNote)))diagnostics.Add("Sample "+evaluations+": "+evidence.DiagnosticNote);
                CheckMeasured(evidence.MeasuredMinimumWallMm,request.MinimumMeasuredWallMm,"wall");
                CheckMeasured(evidence.MeasuredMinimumClearanceMm,request.MinimumMeasuredClearanceMm,"clearance");
                var m=evidence.Metrics;var reduction=(baseline.VolumeMm3-m.VolumeMm3)/baseline.VolumeMm3;
                if(reduction>request.MaximumReductionFraction)throw new DomainValidationException("Maximum reduction exceeded.");
                if(request.Envelope is not null&&!request.Envelope.Allows(m))throw new DomainValidationException("Envelope violated.");
                var scores=request.Objectives.Select(o=>o switch{
                    OptimizationMetric.VolumeMm3=>m.VolumeMm3,
                    OptimizationMetric.AreaMm2=>m.AreaMm2,
                    OptimizationMetric.RelativeEnvelopeChange=>Math.Max(Math.Abs(m.Xmm/baseline.Xmm-1),Math.Max(Math.Abs(m.Ymm/baseline.Ymm-1),Math.Abs(m.Zmm/baseline.Zmm-1))),
                    _=>throw new DomainValidationException("Unsupported objective.")}).ToArray();
                if(scores.Any(v=>!Guard.IsFiniteValue(v)))throw new DomainValidationException("Objective overflow.");
                var candidate=new MultiParameterAlternative(values,evidence,Array.AsReadOnly(scores));
                if(!front.Any(x=>Dominates(x.Scores,candidate.Scores)))
                {front.RemoveAll(x=>Dominates(candidate.Scores,x.Scores));front.Add(candidate);}
            }
            catch(DomainValidationException ex){diagnostics.Add("Sample "+evaluations+" refused: "+ex.Message);}
            var axis=indices.Length-1;
            while(axis>=0&&++indices[axis]>=request.Axes[axis].Samples.Count){indices[axis]=0;axis--;}
            if(axis<0)break;
        }
        token.ThrowIfCancellationRequested();
        front.Sort((a,b)=>{for(var i=0;i<a.Scores.Count;i++){var c=a.Scores[i].CompareTo(b.Scores[i]);if(c!=0)return c;}foreach(var axis in request.Axes){var c=a.Values[axis.Name].CompareTo(b.Values[axis.Name]);if(c!=0)return c;}return 0;});
        diagnostics.Add("Pareto front of explicit grid only. Envelope change is not visual equivalence. Measured wall/clearance requires evaluator evidence; missing evidence fails closed. No strength/security/manufacturing certification or mutation authority.");
        return new(Array.AsReadOnly(front.ToArray()),Array.AsReadOnly(diagnostics.ToArray()),evaluations);
    }
    private static bool Dominates(IReadOnlyList<double> a,IReadOnlyList<double> b)=>a.Zip(b,(x,y)=>x<=y).All(x=>x)&&a.Zip(b,(x,y)=>x<y).Any(x=>x);
    private static void CheckMeasured(double? measured,double? minimum,string kind)
    {
        if(measured.HasValue&&(!Guard.IsFiniteValue(measured.Value)||measured.Value<0))throw new DomainValidationException("Invalid measured "+kind+" evidence.");
        if(minimum.HasValue&&(!measured.HasValue||measured.Value<minimum.Value))throw new DomainValidationException("Missing or failing measured "+kind+" evidence; nominal recipe values are not a substitute.");
    }
}
