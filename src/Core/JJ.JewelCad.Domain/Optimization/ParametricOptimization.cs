using JJ.JewelCad.Domain.Manufacturing;
namespace JJ.JewelCad.Domain;

public sealed record SolidGeometryMetrics
{
    public SolidGeometryMetrics(double volumeMm3,double areaMm2,double xMm,double yMm,double zMm)
    {
        if(new[]{volumeMm3,areaMm2,xMm,yMm,zMm}.Any(v=>!Guard.IsFiniteValue(v)||v<=0))throw new DomainValidationException("Metrics require positive finite measured closed-solid volume, area and extents.");
        VolumeMm3=volumeMm3;AreaMm2=areaMm2;Xmm=xMm;Ymm=yMm;Zmm=zMm;
    }
    public double VolumeMm3{get;}public double AreaMm2{get;}public double Xmm{get;}public double Ymm{get;}public double Zmm{get;}
    public static SolidGeometryMetrics FromDocumentUnits(double volume,double area,double x,double y,double z,double millimetersPerUnit)
    {
        if(!Guard.IsFiniteValue(millimetersPerUnit)||millimetersPerUnit<=0||millimetersPerUnit>1_000_000)throw new DomainValidationException("Explicit known unit scale required.");
        var s=millimetersPerUnit;return new(volume*s*s*s,area*s*s,x*s,y*s,z*s);
    }
    public MassEstimate EstimateMass(JewelleryMaterial material)=>WeightEstimator.EstimateComponent("selected optimization component",VolumeMm3,material,new[]{"Density explicitly selected by user; geometry volume is not finished jewellery weight. No casting/polishing allowances or alloy inference."});
}
public enum JewelleryOptimizationObjective { ReduceVolume, ReduceEstimatedMass }
/// <summary>Explicit world-axis envelope limits in mm, not wall thickness, stone clearance or ring size.</summary>
public sealed class OptimizationEnvelopeConstraints
{
    public OptimizationEnvelopeConstraints(double minimumX,double maximumX,double minimumY,double maximumY,double minimumZ,double maximumZ)
    {
        var values=new[]{minimumX,maximumX,minimumY,maximumY,minimumZ,maximumZ};
        if(values.Any(v=>!Guard.IsFiniteValue(v)||v<=0)||minimumX>maximumX||minimumY>maximumY||minimumZ>maximumZ)
            throw new DomainValidationException("Envelope limits must be explicit positive finite mm values, minimum <= maximum on each axis.");
        MinimumX=minimumX;MaximumX=maximumX;MinimumY=minimumY;MaximumY=maximumY;MinimumZ=minimumZ;MaximumZ=maximumZ;
    }
    public double MinimumX{get;} public double MaximumX{get;} public double MinimumY{get;} public double MaximumY{get;} public double MinimumZ{get;} public double MaximumZ{get;}
    public bool Allows(SolidGeometryMetrics metrics)=>metrics is not null &&
        metrics.Xmm>=MinimumX&&metrics.Xmm<=MaximumX&&metrics.Ymm>=MinimumY&&metrics.Ymm<=MaximumY&&metrics.Zmm>=MinimumZ&&metrics.Zmm<=MaximumZ;
}
public sealed class ScalarOptimizationRequest
{
    public ScalarOptimizationRequest(string parameter,double baseline,double minimum,double maximum,int samples,double maximumReductionFraction,
        JewelleryOptimizationObjective objective,IEnumerable<string> fixedParameters,OptimizationEnvelopeConstraints? envelope=null)
    {
        Parameter=Guard.Required(parameter,nameof(parameter),80);
        if(new[]{baseline,minimum,maximum,maximumReductionFraction}.Any(v=>!Guard.IsFiniteValue(v))||new[]{baseline,minimum,maximum}.Any(v=>Math.Abs(v)>1_000_000)||minimum>baseline||maximum<baseline||minimum>=maximum||samples is <2 or >17||maximumReductionFraction<0||maximumReductionFraction>0.95||!Enum.IsDefined(typeof(JewelleryOptimizationObjective),objective))throw new DomainValidationException("Explicit finite bounds must include baseline;2–17 samples; maximum permitted reduction0–95%.");
        var fixedNames=fixedParameters?.Take(33).ToArray()??throw new DomainValidationException("Explicit fixed-feature list required.");
        if(fixedNames.Length>32||fixedNames.Any(string.IsNullOrWhiteSpace)||fixedNames.Contains(parameter))throw new DomainValidationException("Chosen search parameter is fixed or fixed-feature list invalid.");
        Envelope=envelope;Baseline=baseline;Minimum=minimum;Maximum=maximum;Samples=samples;MaximumReductionFraction=maximumReductionFraction;Objective=objective;FixedParameters=Array.AsReadOnly(fixedNames);
    }
    public OptimizationEnvelopeConstraints? Envelope{get;}
    public string Parameter{get;}public double Baseline{get;}public double Minimum{get;}public double Maximum{get;}public int Samples{get;}public double MaximumReductionFraction{get;}public JewelleryOptimizationObjective Objective{get;}public IReadOnlyList<string> FixedParameters{get;}
    public IReadOnlyList<double> SampleValues()=>Array.AsReadOnly(Enumerable.Range(0,Samples).Select(i=>i==0?Minimum:i==Samples-1?Maximum:Math.Max(Minimum,Math.Min(Maximum,Minimum+(Maximum-Minimum)*(i/(Samples-1d))))).Where(v=>v!=Baseline).Distinct().ToArray());
}
public sealed record ScalarOptimizationAlternative(double Value,SolidGeometryMetrics Metrics,double VolumeReductionFraction);
public sealed record ScalarOptimizationResult(IReadOnlyList<ScalarOptimizationAlternative> Alternatives,IReadOnlyList<string> Diagnostics,int Evaluations);
/// <summary>One bounded scalar, all other fields frozen by host; no design mutation or approval authority.</summary>
public static class ScalarJewelleryOptimizer
{
    public static ScalarOptimizationResult Search(ScalarOptimizationRequest request,SolidGeometryMetrics baseline,Func<double,SolidGeometryMetrics> evaluate,JewelleryMaterial? material,CancellationToken cancellationToken)
    {
        if(evaluate is null)throw new DomainValidationException("A bounded evaluator is required.");
        return SearchAsync(request,baseline,(v,token)=>System.Threading.Tasks.Task.FromResult(evaluate(v)),material,cancellationToken).GetAwaiter().GetResult();
    }
    public static async System.Threading.Tasks.Task<ScalarOptimizationResult> SearchAsync(ScalarOptimizationRequest request,SolidGeometryMetrics baseline,Func<double,CancellationToken,System.Threading.Tasks.Task<SolidGeometryMetrics>> evaluate,JewelleryMaterial? material,CancellationToken cancellationToken)
    {
        if(request is null||baseline is null||evaluate is null)throw new DomainValidationException("Request, actual baseline metrics and bounded evaluator required.");
        cancellationToken.ThrowIfCancellationRequested();
        if(request.Objective==JewelleryOptimizationObjective.ReduceEstimatedMass&&material is null)throw new DomainValidationException("Estimated-weight objective requires an explicitly configured density/material.");
        if(material is not null)_=baseline.EstimateMass(material);
        var alternatives=new List<ScalarOptimizationAlternative>();var diagnostics=new List<string>();var evaluations=0;
        foreach(var value in request.SampleValues())
        {
            cancellationToken.ThrowIfCancellationRequested();evaluations++;
            try
            {
                var candidate=await evaluate(value,cancellationToken);cancellationToken.ThrowIfCancellationRequested();
                if(candidate is null)throw new DomainValidationException("Evaluator returned no geometry metrics.");
                if(material is not null)_=candidate.EstimateMass(material);
                if(request.Envelope is not null&&!request.Envelope.Allows(candidate)){diagnostics.Add("Sample "+evaluations+": violates explicit world-envelope dimension constraints.");continue;}
                var fraction=(baseline.VolumeMm3-candidate.VolumeMm3)/baseline.VolumeMm3;
                if(fraction<=1e-10){diagnostics.Add("Sample "+evaluations+": no material reduction.");continue;}
                if(fraction>request.MaximumReductionFraction){diagnostics.Add("Sample "+evaluations+": exceeds user's maximum reduction.");continue;}
                alternatives.Add(new(value,candidate,fraction));
            }
            catch(DomainValidationException){diagnostics.Add("Sample "+evaluations+": failed typed geometry or metric/constraint validation.");}
        }
        cancellationToken.ThrowIfCancellationRequested();
        diagnostics.Add("Only the stated scalar grid was searched; no global optimum, strength, setting-security, visual-equivalence or manufacturing claim. Fixed density makes estimated-mass and volume rankings identical.");
        var ranked=alternatives.OrderBy(a=>a.Metrics.VolumeMm3).ThenBy(a=>Math.Abs(a.Value-request.Baseline)).ThenBy(a=>a.Value).ToArray();
        return new(Array.AsReadOnly(ranked),Array.AsReadOnly(diagnostics.ToArray()),evaluations);
    }
}
