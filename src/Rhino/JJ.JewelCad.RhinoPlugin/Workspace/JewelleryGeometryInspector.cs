using System.Globalization;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Export;
using Microsoft.Extensions.Logging.Abstractions;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;
namespace JJ.JewelCad.RhinoPlugin.Workspace;
/// <summary>Read-only actual-document probes. No diagnosis from AI images or parameter metadata alone.</summary>
internal static class JewelleryGeometryInspector
{
    internal static JewelleryInspectionSnapshot Inspect(RhinoDoc doc,IReadOnlyList<Guid> targets,JewelleryProportionPreference? preference=null,CancellationToken cancellationToken=default,IProgress<int>? progress=null)
    {
        if(doc.ModelUnitSystem!=UnitSystem.Millimeters)throw new ArgumentException("Inspector measurements currently require a millimetre document; no silent unit reinterpretation.");
        if(!double.IsFinite(doc.ModelAbsoluteTolerance)||doc.ModelAbsoluteTolerance<=0)throw new ArgumentException("A positive finite document tolerance is required for boundary tests.");
        if(targets.Count is <1 or >64||targets.Distinct().Count()!=targets.Count)throw new ArgumentException("Inspect1–64 unique objects. Empty selection never expands to document scope.");
        var revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("No document revision.");
        var items=targets.Select(id=>doc.Objects.FindId(id)??throw new ArgumentException("An inspection target disappeared; no partial result returned.")).ToArray();
        var findings=new List<JewelleryInspectionFinding>();
        void Add(string code,GeometryValidationSeverity severity,JewelleryInspectionEvidence evidence,Guid[] ids,string message,string method)=>findings.Add(new(code,severity,evidence,ids,message,method));
        var processed=0;
        foreach(var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(100*processed++/items.Length);
            var id=new[]{item.Id};var g=item.Geometry;var measured=new Dictionary<string,double>(StringComparer.Ordinal);
            try
            {
                if(g is null){Add("geometry.missing",GeometryValidationSeverity.Error,JewelleryInspectionEvidence.GeometryCheck,id,"Object has no geometry.","RhinoObject.Geometry");continue;}
                Add("geometry.validity",g.IsValid?GeometryValidationSeverity.Information:GeometryValidationSeverity.Error,JewelleryInspectionEvidence.GeometryCheck,id,g.IsValid?"Rhino reports valid geometry; this is not a fit/manufacturing verdict.":"Rhino reports invalid geometry.","GeometryBase.IsValid");
                var box=g.GetBoundingBox(true);
                if(box.IsValid)
                {
                    measured["bbox.x.mm"]=box.Max.X-box.Min.X;measured["bbox.y.mm"]=box.Max.Y-box.Min.Y;measured["bbox.z.mm"]=box.Max.Z-box.Min.Z;
                    Add("measurement.bounds",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.Measurement,id,"World-axis extents mm: X="+measured["bbox.x.mm"].ToString("G6",CultureInfo.InvariantCulture)+", Y="+measured["bbox.y.mm"].ToString("G6",CultureInfo.InvariantCulture)+", Z="+measured["bbox.z.mm"].ToString("G6",CultureInfo.InvariantCulture)+". Bounding extents are NOT shank width, wall thickness or gemstone dimensions.","GeometryBase.GetBoundingBox(true), world-axis extents");
                }
                else Add("measurement.bounds.unavailable",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,id,"World bounding extent unavailable; no extent dimensions inferred.","GetBoundingBox(true).IsValid == false");
                if(g is Brep brep)
                {
                    Add("brep.closure",brep.IsSolid?GeometryValidationSeverity.Information:GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.GeometryCheck,id,brep.IsSolid?"Brep is a closed solid; setting security and clearances remain unverified.":"Brep is open/non-solid. This may be intentional surface geometry.","Brep.IsSolid");
                    Add("brep.orientation",brep.IsSolid&&brep.SolidOrientation==BrepSolidOrientation.Inward?GeometryValidationSeverity.Warning:GeometryValidationSeverity.Information,
                        JewelleryInspectionEvidence.GeometryCheck,id,"Rhino Brep solid orientation: "+brep.SolidOrientation+". Open/non-solid orientation is not a closed-volume orientation verdict; no flip performed.","Brep.SolidOrientation");
                    var naked=RhinoManufacturingInspector.CountNakedEdges(brep);var nonmanifold=RhinoManufacturingInspector.CountNonManifoldEdges(brep);
                    Add("brep.naked",naked>0?GeometryValidationSeverity.Warning:GeometryValidationSeverity.Information,JewelleryInspectionEvidence.GeometryCheck,id,"Naked Brep edges: "+naked+". Open edges may be intentional for a surface.","BrepEdge.Valence == EdgeAdjacency.Naked");
                    Add("brep.nonmanifold",nonmanifold>0?GeometryValidationSeverity.Error:GeometryValidationSeverity.Information,JewelleryInspectionEvidence.GeometryCheck,id,"Non-manifold Brep edges: "+nonmanifold,"BrepEdge.Valence == EdgeAdjacency.NonManifold");
                    if(g.IsValid&&brep.IsSolid)
                    {using var volume=VolumeMassProperties.Compute(brep);if(volume is not null&&double.IsFinite(volume.Volume))Add("measurement.volume",volume.Volume>0?GeometryValidationSeverity.Information:GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.Measurement,id,"Rhino computed volume mm³: "+volume.Volume.ToString("G8",CultureInfo.InvariantCulture)+". Not weight or alloy certification.","VolumeMassProperties.Compute(Brep)");else Add("measurement.volume.unavailable",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,id,"Volume computation unavailable; no volume/weight inferred.","VolumeMassProperties.Compute(Brep)");}
                }
                else if(g is Curve curve)
                {
                    if(curve.IsValid&&curve.SpanCount<=4096)
                    {
                        var domain=curve.Domain;var cursor=domain.T0;var discontinuities=0;var capped=false;
                        while(curve.GetNextDiscontinuity(Continuity.G1_continuous,cursor,domain.T1,out var next))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if(!double.IsFinite(next)||next<=cursor||next>=domain.T1||++discontinuities>=128){capped=true;break;}
                            cursor=next;
                        }
                        Add("curve.g1_discontinuities",capped?GeometryValidationSeverity.Information:discontinuities>0?GeometryValidationSeverity.Warning:GeometryValidationSeverity.Information,
                            capped?JewelleryInspectionEvidence.NotEvaluated:JewelleryInspectionEvidence.GeometryCheck,id,
                            capped?"Curve interior G1 scan incomplete/nonadvancing or reached 128-event budget; no complete continuity verdict.":
                                "Curve interior G1 discontinuity events: "+discontinuities+". Curve-domain interior only; not surface joins, G2, seam/end continuity or manufacturing continuity.",
                            "Curve.GetNextDiscontinuity(G1_continuous); Rhino API default angle/curvature criteria, NOT document angular tolerance");
                        using var self=Intersection.CurveSelf(curve,doc.ModelAbsoluteTolerance);
                        if(self is null)Add("curve.self_intersection",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,id,"Curve self-intersection probe returned no result; not cleared.","Intersection.CurveSelf");
                        else Add("curve.self_intersection",self.Count>0?GeometryValidationSeverity.Warning:GeometryValidationSeverity.Information,JewelleryInspectionEvidence.GeometryCheck,id,
                            "Curve self-intersection events: "+self.Count+" at document absolute tolerance. Events can be intentional; zero events is not a surface/solid or global continuity verdict.","Intersection.CurveSelf; absolute tolerance mm="+doc.ModelAbsoluteTolerance.ToString("G17",CultureInfo.InvariantCulture));
                    }
                    else Add("curve.self_intersection",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,id,"Curve invalid or exceeds 4096 spans; self-intersection not tested.","Bounded curve self-intersection coverage");
                    var length=curve.GetLength();Add("curve.closure",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.GeometryCheck,id,curve.IsClosed?"Curve is closed.":"Curve is open; not automatically a defect.","Curve.IsClosed");
                    if(double.IsFinite(length))Add("measurement.length",length<=doc.ModelAbsoluteTolerance?GeometryValidationSeverity.Warning:GeometryValidationSeverity.Information,JewelleryInspectionEvidence.Measurement,id,"Curve length mm="+length.ToString("G8",CultureInfo.InvariantCulture)+"; short-curve threshold is document absolute tolerance.","Curve.GetLength()");else Add("measurement.length.unavailable",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,id,"Curve length is nonfinite; no length inferred.","Curve.GetLength()");
                }
                else if(g is Mesh mesh)
                {
                    // Reuse the existing mesh validator rather than inventing a second topology rule implementation.
                    var validator=new RhinoMeshPreparationService(NullLogger<RhinoMeshPreparationService>.Instance);
                    var result=validator.Validate(new[]{("inspected mesh",mesh)});
                    foreach(var issue in result.Issues)Add("mesh."+issue.Kind,issue.Severity==MeshIssueSeverity.Blocking?(issue.Kind==MeshIssueKind.NakedEdges?GeometryValidationSeverity.Warning:GeometryValidationSeverity.Error):issue.Severity==MeshIssueSeverity.Warning?GeometryValidationSeverity.Warning:GeometryValidationSeverity.Information,issue.Severity==MeshIssueSeverity.NotEvaluated?JewelleryInspectionEvidence.NotEvaluated:JewelleryInspectionEvidence.GeometryCheck,id,"Solid-export mesh diagnostic (open meshes can be intentional): "+issue.Description,"Existing RhinoMeshPreparationService.Validate; "+issue.Kind);
                }
                else Add("geometry.unsupported",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,id,"Only base validity/extents inspected for this geometry type: "+g.GetType().Name,"Inspector supported types: Brep, Curve, Mesh");
                if(preference is not null)findings.Add(preference.Evaluate(item.Id,measured));
            }
            catch(Exception ex)when(ex is ArgumentException or InvalidOperationException)
            {Add("inspection.failed",GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.NotEvaluated,id,"A geometric probe failed; this object is NOT cleared: "+ex.GetType().Name,"RhinoCommon probe exception, no substitute result");}
        }
        foreach(var group in items.Where(o=>!string.IsNullOrWhiteSpace(o.Attributes.GetUserString("JJ.JewelCad.ComponentId"))).GroupBy(o=>o.Attributes.GetUserString("JJ.JewelCad.ComponentId")))
            if(group.Count()>1)Add("identity.duplicate",GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.Metadata,group.Select(o=>o.Id).ToArray(),"Duplicate managed component identity within inspected scope. This is a metadata ambiguity, not a geometric duplicate check.","Exact JJ.JewelCad.ComponentId grouping within authorized scope");
        var checks=0;var budget=false;
        for(var i=0;i<items.Length;i++)for(var j=i+1;j<items.Length;j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if(++checks>256){budget=true;continue;}
            var a=items[i].Geometry;var b=items[j].Geometry;var pair=new[]{items[i].Id,items[j].Id};
            try
            {
                if(a is null||b is null||!a.IsValid||!b.IsValid)continue;
                if(GeometryBase.GeometryEquals(a,b)){Add("geometry.duplicate",GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.GeometryCheck,pair,"Rhino GeometryEquals found identical geometry at the same placement. Separate objects may still be intentional.","GeometryBase.GeometryEquals");continue;}
                if(a is not Brep ba||b is not Brep bb)continue;
                if(ba.IsSolid&&bb.IsSolid&&ba.Faces.Count==1&&bb.Faces.Count==1&&
                    ba.Faces[0].UnderlyingSurface().TryGetSphere(out var sphereA,doc.ModelAbsoluteTolerance)&&
                    bb.Faces[0].UnderlyingSurface().TryGetSphere(out var sphereB,doc.ModelAbsoluteTolerance))
                {
                    var clearance=SphericalSolidClearance.Evaluate(Length.From(sphereA.Center.DistanceTo(sphereB.Center),LengthUnit.Millimeters),
                        Length.From(sphereA.Radius,LengthUnit.Millimeters),Length.From(sphereB.Radius,LengthUnit.Millimeters),Length.From(doc.ModelAbsoluteTolerance,LengthUnit.Millimeters));
                    Add("clearance.spherical_solids",clearance.Status==SphericalPairStatus.Separated?GeometryValidationSeverity.Information:GeometryValidationSeverity.Warning,
                        JewelleryInspectionEvidence.GeometryCheck,pair,
                        "Analytic recognized-sphere status: "+clearance.Status+"; minimum SOLID separation mm="+clearance.SolidSeparation.Millimeters.ToString("G17",CultureInfo.InvariantCulture)+". "+clearance.Limitation+
                        " Spherical surfaces recognized within document tolerance; intentional overlaps still require review.",
                        "Rhino single-face valid solid sphere recognition + analytic ball distance; absolute tolerance mm="+doc.ModelAbsoluteTolerance.ToString("G17",CultureInfo.InvariantCulture));
                }
                var x=a.GetBoundingBox(true);var y=b.GetBoundingBox(true);if(!x.IsValid||!y.IsValid)continue;
                var tolerance=doc.ModelAbsoluteTolerance;
                if(x.Max.X+tolerance<y.Min.X||y.Max.X+tolerance<x.Min.X||x.Max.Y+tolerance<y.Min.Y||y.Max.Y+tolerance<x.Min.Y||x.Max.Z+tolerance<y.Min.Z||y.Max.Z+tolerance<x.Min.Z)
                {
                    var dx=Math.Max(0,Math.Max(x.Min.X-y.Max.X,y.Min.X-x.Max.X));
                    var dy=Math.Max(0,Math.Max(x.Min.Y-y.Max.Y,y.Min.Y-x.Max.Y));
                    var dz=Math.Max(0,Math.Max(x.Min.Z-y.Max.Z,y.Min.Z-x.Max.Z));
                    var lowerBound=Math.Sqrt(dx*dx+dy*dy+dz*dz);
                    if(double.IsFinite(lowerBound))Add("separation.envelope_lower_bound",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.Measurement,pair,
                        "World bounding-box separation lower bound mm="+lowerBound.ToString("G17",CultureInfo.InvariantCulture)+
                        ". This is NOT exact surface clearance or a user-specified clearance pass; actual geometry cannot be closer than this bound. No contact/attachment inference.","Exact world AABB gap, lower bound only");
                    else Add("separation.unavailable",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,pair,"Envelope distance overflow; no separation inferred.","Finite distance required");
                    continue;
                }
                Curve[] curves=Array.Empty<Curve>();Point3d[] points=Array.Empty<Point3d>();
                try
                {
                    var completed=Intersection.BrepBrep(ba,bb,doc.ModelAbsoluteTolerance,out curves,out points);
                    if(!completed)Add("intersection.failed",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,pair,"Boundary intersection solver did not complete; no no-collision claim.","Intersection.BrepBrep");
                    else if((curves?.Length??0)>0||(points?.Length??0)>0)Add("intersection.boundary",GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.GeometryCheck,pair,"Actual Brep boundary intersection/contact detected. It may be an intended join; not automatically a volume collision, unexpected interference or secure attachment.","Intersection.BrepBrep at document absolute tolerance");
                }
                finally{if(curves is not null)foreach(var c in curves)c?.Dispose();}
            }
            catch(Exception ex)when(ex is ArgumentException or InvalidOperationException){Add("pair.failed",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,pair,"Pair probe failed; no conclusion about intersections or duplication.","RhinoCommon pair probe exception");}
        }
        if(budget)Add("coverage.pairs",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,targets.ToArray(),"Pair comparison budget256 reached; remaining duplicate/intersection pairs were NOT tested.","Bounded pair inspection");
        Add("coverage.tolerances",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.Measurement,targets.ToArray(),
            "Document units: "+doc.ModelUnitSystem+"; absolute tolerance mm="+doc.ModelAbsoluteTolerance.ToString("G17",CultureInfo.InvariantCulture)+
            "; angular tolerance radians="+doc.ModelAngleToleranceRadians.ToString("G17",CultureInfo.InvariantCulture)+
            ". Settings unchanged. No angular continuity or clearance standard inferred.","Actual Rhino document settings; read-only");
        cancellationToken.ThrowIfCancellationRequested();progress?.Report(100);
        Add("coverage.jewellery",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,targets.ToArray(),"Not evaluated: curve/mesh/surface pair intersections, all Brep face degeneracies, surface/solid/mesh self-intersections, solid containment, wall thickness, ring/head symmetry, shank profile dimensions, stone/prong contact/distribution, bezel coverage, stone-seat fit, clearances and physical setting security. Stored recipe dimensions are not substitutes for geometric measurement.","Explicit coverage boundary; no AI or bounding-box manufacturing inference");
        if(JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=revision||RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber)throw new ArgumentException("Document changed during inspection; discard results and rerun.");
        return new(doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture),revision,targets,findings);
    }
}
