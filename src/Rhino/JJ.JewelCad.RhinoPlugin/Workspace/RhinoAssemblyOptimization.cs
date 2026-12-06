using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.AiDesign;
using Rhino;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Detached connected-metal evaluator. Must be invoked on Rhino's UI thread; never owns document mutation/approval.</summary>
internal static class RhinoAssemblyOptimization
{
    internal static OptimizationGeometryEvidence Evaluate(RhinoDoc document,JewelleryDesignSpecification original,
        IReadOnlyDictionary<string,double> values,ProngLayout layout,IReadOnlyList<NativeAssemblySupport> supports,CancellationToken token,bool runDiagnosticProbes=false)
    {
        if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=document.RuntimeSerialNumber||document.ModelUnitSystem!=UnitSystem.Millimeters)
            throw new DomainValidationException("Active millimetre document required; no inferred assembly units.");
        token.ThrowIfCancellationRequested();
        var candidate=AssemblyOptimizationRecipe.Apply(original,values);
        using var geometry=RhinoRingAssemblyGeometry.Build(candidate,layout,document.ModelAbsoluteTolerance,token,supports);
        token.ThrowIfCancellationRequested();
        var metal=RhinoOptimizationMetrics.Measure(document,geometry.Metal);
        // Build checks connectivity/intersection, not a certified global wall-thickness or closest-distance field.
        // Unknown stays null: a request requiring measured engineering minima MUST therefore fail closed.
        var probes=runDiagnosticProbes?RhinoEngineeringProbes.Analyze(document,geometry.Metal,geometry.Stone,token):null;
        return new OptimizationGeometryEvidence(metal,null,null){DiagnosticNote=probes is null?null:
            "Sampled wall chord mm="+probes.SampledWallMm+" ("+probes.WallSamples+" probes); sampled stone surface distance mm="+probes.SampledClearanceMm+" ("+probes.ClearanceSamples+" probes). "+probes.Limitations};
    }
}
