using Rhino;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;
using JJ.JewelCad.Domain;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal sealed record EngineeringProbeResult(double? SampledWallMm,double? SampledClearanceMm,int WallSamples,int ClearanceSamples,string Limitations);
/// <summary>Read-only bounded actual-Brep diagnostics, NOT a global minimum certificate. Never substitutes sampled values for required global constraints.</summary>
internal static class RhinoEngineeringProbes
{
    internal static EngineeringProbeResult Analyze(RhinoDoc document,Brep metal,Brep stone,CancellationToken token)
    {
        if(document.ModelUnitSystem!=UnitSystem.Millimeters||!metal.IsValid||!metal.IsSolid||!stone.IsValid||!stone.IsSolid)
            throw new DomainValidationException("Engineering probes require valid closed Breps and explicit mm units.");
        var tolerance=document.ModelAbsoluteTolerance;
        if(double.IsNaN(tolerance)||double.IsInfinity(tolerance)||tolerance<=0)throw new DomainValidationException("Finite positive model tolerance required.");
        var length=metal.GetBoundingBox(true).Diagonal.Length*2;
        if(double.IsNaN(length)||double.IsInfinity(length)||length<=tolerance*8)throw new DomainValidationException("Solid too small for bounded thickness probes.");
        double? wall=null,clearance=null;var wallSamples=0;var clearanceSamples=0;var processed=0;
        foreach(var face in metal.Faces)
        {
            token.ThrowIfCancellationRequested();if(processed++>=64)break;
            var u=face.Domain(0);var v=face.Domain(1);
            // Fixed, reproducible face-interior sampling. Narrow features may be entirely missed.
            for(var i=1;i<=3;i++)for(var j=1;j<=3;j++)
            {
                token.ThrowIfCancellationRequested();var x=u.ParameterAt(i/4d);var y=v.ParameterAt(j/4d);
                if(face.IsPointOnFace(x,y)==PointFaceRelation.Exterior)continue;
                var point=face.PointAt(x,y);var normal=face.NormalAt(x,y);if(!point.IsValid||!normal.Unitize())continue;
                var nearest=stone.ClosestPoint(point);
                if(nearest.IsValid){var distance=point.DistanceTo(nearest);if(!double.IsNaN(distance)&&!double.IsInfinity(distance)){clearance=clearance.HasValue?Math.Min(clearance.Value,distance):distance;clearanceSamples++;}}
                foreach(var sign in new[]{-1d,1d})
                {
                    var start=point+normal*(sign*tolerance*4);
                    if(!metal.IsPointInside(start,tolerance,true))continue;
                    using var ray=new LineCurve(start,start+normal*(sign*length));
                    Curve[] overlaps;Point3d[] hits;
                    var intersected=Intersection.CurveBrep(ray,metal,tolerance,out overlaps,out hits);
                    try
                    {
                        if(!intersected||hits is null||overlaps is null)continue;
                        if(overlaps.Length!=0)continue; // ambiguous/tangential intersection: no measurement
                        var distances=hits.Select(p=>point.DistanceTo(p)).Where(d=>d>tolerance*8&&!double.IsInfinity(d)&&!double.IsNaN(d)).ToArray();
                        if(distances.Length==0)continue;var distance=distances.Min();
                        wall=wall.HasValue?Math.Min(wall.Value,distance):distance;wallSamples++;
                    }
                    finally{foreach(var overlap in overlaps??Array.Empty<Curve>())overlap.Dispose();}
                }
            }
        }
        return new(wall,clearance,wallSamples,clearanceSamples,
            "SAMPLED actual Brep diagnostics only: up to 64 faces, 3x3 interior UV probes per face. Normal chords are not a global/local-feature thickness proof; point-to-stone distances may miss minimum separation, contacts and penetrations. No signed clearance, strength or stone-security certification. Missing/trimmed/ambiguous probes are unevaluated. Required global wall/clearance constraints remain NOT EVALUATED and fail closed.");
    }
}
