using JJ.JewelCad.Domain;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Detached native operations. Source objects are never replaced or removed.</summary>
internal sealed class SurfaceWorkshopSession : IDisposable
{
    private readonly RhinoDoc _doc;private readonly string _revision;private readonly double _tolerance;private readonly Dictionary<Guid,GeometryBase> _sources=new();
    internal List<GeometryBase> Output{get;}=new();internal string Diagnostics{get;private set;}="";private bool _disposed,_applied;
    private SurfaceWorkshopSession(RhinoDoc doc){_doc=doc;_tolerance=doc.ModelAbsoluteTolerance;_revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new DomainValidationException("No revision service.");}
    internal static SurfaceWorkshopSession Build(RhinoDoc doc,SurfaceWorkshopPlan plan,CancellationToken token)
    {
        if(doc.ModelUnitSystem!=UnitSystem.Millimeters||doc.ModelAbsoluteTolerance<=0||!double.IsFinite(doc.ModelAbsoluteTolerance))throw new DomainValidationException("Explicit mm document and valid document tolerance required.");
        var s=new SurfaceWorkshopSession(doc);
        try
        {
            foreach(var id in plan.OrderedTargets){var obj=doc.Objects.FindId(id);if(obj is null||obj.IsHidden||obj.IsLocked||obj.IsReference||!obj.Geometry.IsValid)throw new DomainValidationException("Target missing/noneditable/invalid.");s._sources.Add(id,obj.Geometry.Duplicate());}
            var inputs=plan.OrderedTargets.Select(id=>s._sources[id]).ToArray();
            Curve CurveAt(int i)=>inputs[i] as Curve??throw new DomainValidationException("Ordered target must be a curve.");
            var points=plan.Points.Select(p=>new Point3d(p.X,p.Y,p.Z)).ToArray();var tolerance=doc.ModelAbsoluteTolerance;
            void One(GeometryBase? g){if(g is null)throw new DomainValidationException("Rhino operation returned no geometry.");s.Output.Add(g);}
            void Many(IEnumerable<GeometryBase>? items){if(items is null)throw new DomainValidationException("Rhino operation failed.");s.Output.AddRange(items);}
            token.ThrowIfCancellationRequested();
            switch(plan.Operation)
            {
                case SurfaceWorkshopOperation.Polyline:One(new PolylineCurve(points));break;
                case SurfaceWorkshopOperation.ControlPointCurve:One(RhinoAdvancedGeometryEngine.ToNurbsCurve(new NurbsCurve3(plan.Points,plan.Degree)));break;
                case SurfaceWorkshopOperation.InterpolatedCurve:One(Curve.CreateInterpolatedCurve(points,plan.Degree));break;
                case SurfaceWorkshopOperation.JoinCurves:Many(Curve.JoinCurves(inputs.Select((_,i)=>CurveAt(i)),tolerance,true));if(s.Output.Count!=1)throw new DomainValidationException("Join did not produce one connected curve; sources unchanged.");break;
                case SurfaceWorkshopOperation.SplitCurve:Many(CurveAt(0).Split(CurveAt(0).Domain.ParameterAt(plan.Start)));break;
                case SurfaceWorkshopOperation.TrimCurve:One(CurveAt(0).Trim(CurveAt(0).Domain.ParameterAt(plan.Start),CurveAt(0).Domain.ParameterAt(plan.End)));break;
                case SurfaceWorkshopOperation.Loft:Many(Brep.CreateFromLoft(inputs.Select((_,i)=>CurveAt(i)),Point3d.Unset,Point3d.Unset,LoftType.Normal,false));break;
                case SurfaceWorkshopOperation.SweepOneRail:Many(Brep.CreateFromSweep(CurveAt(0),CurveAt(1),false,tolerance));break;
                case SurfaceWorkshopOperation.SweepTwoRails:Many(Brep.CreateFromSweep(CurveAt(0),CurveAt(1),CurveAt(2),false,tolerance));break;
                case SurfaceWorkshopOperation.EdgeSurface:One(Brep.CreateEdgeSurface(inputs.Select((_,i)=>CurveAt(i))));break;
                case SurfaceWorkshopOperation.Extrude:
                    using(var surface=Surface.CreateExtrusion(CurveAt(0),new Vector3d(0,0,plan.Amount)))One(surface?.ToBrep());break;
                case SurfaceWorkshopOperation.Revolve:
                    using(var revolved=RevSurface.Create(CurveAt(0),new Line(Point3d.Origin,new Point3d(0,0,1)),0,2*Math.PI))One(revolved?.ToBrep());break;
                case SurfaceWorkshopOperation.LeafOutline:
                    // Original symmetric cubic control-point leaf silhouette, not a solid pendant or secure holder.
                    var length=plan.Amount;
                    using(var left=NurbsCurve.Create(false,3,new[]{new Point3d(0,0,0),new Point3d(-length*.3,length*.25,0),new Point3d(-length*.3,length*.75,0),new Point3d(0,length,0)}))
                    using(var right=NurbsCurve.Create(false,3,new[]{new Point3d(0,length,0),new Point3d(length*.3,length*.75,0),new Point3d(length*.3,length*.25,0),new Point3d(0,0,0)}))
                    Many(Curve.JoinCurves(new[]{left,right},tolerance,true));break;
                case SurfaceWorkshopOperation.SubdBox:
                    var cage=SubdPrimitives.Build(new SubdConfiguration(SubdPrimitive.Box,plan.Amount));
                    using(var mesh=new Mesh())
                    {foreach(var v in cage.Vertices)mesh.Vertices.Add(v.Position.X,v.Position.Y,v.Position.Z);foreach(var f in cage.Faces)mesh.Faces.AddFace(f.A,f.B,f.C,f.D);One(SubD.CreateFromMesh(mesh));}break;
                case SurfaceWorkshopOperation.RefineSubd:
                    if(inputs[0] is not SubD subd)throw new DomainValidationException("Actual SubD target required, not a mesh.");
                    var refined=(SubD)subd.Duplicate();One(refined);if(subd.Faces.Count>4096||!refined.Subdivide(1))throw new DomainValidationException("SubD refinement failed/exceeds budget.");break;
                case SurfaceWorkshopOperation.SubdToNurbs:
                    if(inputs[0] is not SubD source)throw new DomainValidationException("Actual SubD target required.");if(source.Faces.Count>4096)throw new DomainValidationException("SubD conversion exceeds budget.");One(source.ToBrep());break;
                default:throw new DomainValidationException("Operation not implemented; no fallback.");
            }
            token.ThrowIfCancellationRequested();
            if(s.Output.Count is <1 or >64||s.Output.Any(g=>!g.IsValid||!g.GetBoundingBox(true).IsValid))throw new DomainValidationException("Empty/invalid/unbounded output rejected.");
            s.Diagnostics="Actual detached Rhino geometry: "+string.Join("; ",s.Output.Select(g=>g is Brep b?$"Brep faces={b.Faces.Count}, solid={b.IsSolid}, naked edges={b.Edges.Count(e=>e.Valence==EdgeAdjacency.Naked)}, orientation={b.SolidOrientation}":g is Curve c?$"Curve degree={c.Degree}, closed={c.IsClosed}, length={c.GetLength():G9} mm":g is SubD d?$"Actual SubD faces={d.Faces.Count}; native cage editing retained":"Geometry valid"))+". G0/G1/G2 surface continuity, self-intersection, global curvature, degeneracy and production wall/fit NOT evaluated. Open outputs are not solids. All sources retained; joins/splits/conversions produce NEW objects.";
            s.Check();return s;
        }
        catch{s.Dispose();throw;}
    }
    /// <summary>Shared native projection/review path for decoration curves; never changes source/target.</summary>
    internal static SurfaceWorkshopSession ProjectDecoration(RhinoDoc doc,Guid pathId,Guid surfaceId,Vector3d direction,CancellationToken token)
    {
        if(doc.ModelUnitSystem!=UnitSystem.Millimeters||pathId==surfaceId||!direction.IsValid||!direction.Unitize())throw new DomainValidationException("Explicit mm, distinct path/target and nonzero direction required.");
        var session=new SurfaceWorkshopSession(doc);
        try
        {
            foreach(var id in new[]{pathId,surfaceId}){var obj=doc.Objects.FindId(id);if(obj is null||obj.IsHidden||obj.IsLocked||obj.IsReference||!obj.Geometry.IsValid)throw new DomainValidationException("Projection target missing/noneditable/invalid.");session._sources.Add(id,obj.Geometry.Duplicate());}
            if(session._sources[pathId] is not Curve path||path.SpanCount>512||session._sources[surfaceId] is not Brep brep||brep.Faces.Count>64)throw new DomainValidationException("Projection needs a bounded actual curve and Brep (≤64 faces).");
            token.ThrowIfCancellationRequested();var result=Curve.ProjectToBrep(path,brep,direction,doc.ModelAbsoluteTolerance);
            if(result is not null)session.Output.AddRange(result);
            if(session.Output.Count is <1 or >64||session.Output.Any(g=>!g.IsValid))throw new DomainValidationException("Empty/invalid/excessive projection result.");
            session.Diagnostics="Directional Rhino projection onto actual Brep, using document tolerance. Multiple segments/faces may result; all returned curves are retained. Projection completeness, seam continuity, footprint clearance, wall thickness and suitability for cutting NOT established. Source path and target unchanged.";
            token.ThrowIfCancellationRequested();session.Check();return session;
        }
        catch{session.Dispose();throw;}
    }
    internal void Check()
    {
        if(_disposed||_applied||RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=_doc.RuntimeSerialNumber||_doc.ModelUnitSystem!=UnitSystem.Millimeters||_doc.ModelAbsoluteTolerance!=_tolerance||JJJewelCadPlugin.Instance?.WorkspaceRevision(_doc)!=_revision)throw new DomainValidationException("Stale/consumed surface preview; rebuild.");
        foreach(var source in _sources){var obj=_doc.Objects.FindId(source.Key);if(obj is null||obj.IsHidden||obj.IsLocked||obj.IsReference||!GeometryBase.GeometryEquals(obj.Geometry,source.Value))throw new DomainValidationException("Source changed; preview refused.");}
    }
    internal void Apply(bool approved,CancellationToken token)
    {
        Check();if(!approved)throw new DomainValidationException("Explicit preview approval required.");token.ThrowIfCancellationRequested();_applied=true;
        var undo=_doc.BeginUndoRecord("JJ approved surface modelling");if(undo==0)throw new DomainValidationException("Undo record unavailable.");var created=new List<Guid>();
        try
        {
            foreach(var geometry in Output)
            {
                token.ThrowIfCancellationRequested();using var attrs=new ObjectAttributes{Name="JJ Surface Workshop"};attrs.SetUserString("JJ.JewelCad.SurfaceWorkshop","1; independent derived geometry; no parametric history guarantee");attrs.SetUserString("JJ.JewelCad.SourceIds",string.Join(",",_sources.Keys));
                var id=geometry switch{Brep b=>_doc.Objects.AddBrep(b,attrs),Curve c=>_doc.Objects.AddCurve(c,attrs),SubD d=>_doc.Objects.AddSubD(d,attrs),_=>throw new DomainValidationException("Unsupported native output.")};
                if(id==Guid.Empty)throw new DomainValidationException("Native insertion refused.");created.Add(id);var current=_doc.Objects.FindId(id);if(current is null||!current.Geometry.IsValid||!GeometryBase.GeometryEquals(geometry,current.Geometry))throw new DomainValidationException("Native insertion postcondition failed.");
            }
        }
        catch(Exception ex){var failed=false;foreach(var id in created.AsEnumerable().Reverse())try{if(!_doc.Objects.Delete(id,true))failed=true;}catch{failed=true;}throw new DomainValidationException(failed?"PARTIAL/UNCERTAIN insertion rollback. Inspect Rhino and recover.":"Insertion failed; new objects rolled back: "+ex.Message);}
        finally{if(!_doc.EndUndoRecord(undo))RhinoApp.WriteLine("UNCERTAIN undo finalization; inspect geometry before further work.");_doc.Views.Redraw();}
    }
    public void Dispose(){if(_disposed)return;_disposed=true;foreach(var source in _sources.Values)source.Dispose();foreach(var output in Output)output.Dispose();}
}
