using System.Text.Json;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Owns exact detached previews; additive independent instances, not linked component clones.</summary>
internal sealed class PatternDesignerSession : IDisposable
{
    private readonly RhinoDoc _doc;private readonly string _revision;private readonly Guid _sourceId;private readonly Guid? _guideId;
    private readonly GeometryBase _source;private readonly GeometryBase? _guide;private readonly ObjectAttributes _attributes;
    private readonly string _recipe;private bool _disposed,_consumed;
    internal List<GeometryBase> Output{get;}=new();internal List<int> Indices{get;}=new();internal List<string> Warnings{get;}=new();
    private PatternDesignerSession(RhinoDoc doc,RhinoObject source,RhinoObject? guide,JewelleryPatternDefinition definition)
    {
        _doc=doc;_revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new DomainValidationException("No revision service.");_sourceId=source.Id;_guideId=guide?.Id;
        _source=source.Geometry.Duplicate();_guide=guide?.Geometry.Duplicate();_attributes=source.Attributes.Duplicate();
        _recipe=JsonSerializer.Serialize(new{schemaVersion=1,sourceId=source.Id,guideId=guide?.Id,definition,semantics="independent derived copies; not live parametric/Smart instances"});
    }
    internal static PatternDesignerSession Build(RhinoDoc doc,Guid sourceId,Guid? guideId,JewelleryPatternDefinition d,Point3d origin,Vector3d direction,CancellationToken token)
    {
        if(doc.ModelUnitSystem!=UnitSystem.Millimeters||!origin.IsValid||!direction.IsValid||!direction.Unitize())throw new DomainValidationException("Explicit mm, finite origin and nonzero direction required.");
        var source=Editable(doc,sourceId);var guide=guideId.HasValue?Editable(doc,guideId.Value):null;
        if(source.Geometry is not (Brep or Curve or Mesh or SubD))throw new DomainValidationException("Source must be actual Brep/curve/mesh/SubD. Blocks and compound component assemblies unsupported here.");
        if(d.Kind is JewelleryPatternKind.CurveLength or JewelleryPatternKind.CurveParameter or JewelleryPatternKind.SurfaceUv){if(guide is null||guide.Id==source.Id)throw new DomainValidationException("Distinct actual guide required.");}
        else if(guide is not null)throw new DomainValidationException("This pattern does not consume a guide; clear guide ID.");
        var complexity=source.Geometry switch { Brep b=>b.Faces.Count, Mesh m=>m.Faces.Count, SubD subd=>subd.Faces.Count, Curve c=>c.SpanCount, _=>0 };
        if(complexity<1||(long)complexity*(d.Count-d.Excluded.Count)>100000)throw new DomainValidationException("Source × copy complexity exceeds 100000 face/span budget; reduce count or simplify explicitly.");
        var s=new PatternDesignerSession(doc,source,guide,d);
        try
        {
            var pivot=s._source.GetBoundingBox(true).Center;var sourcePlane=new Plane(pivot,Vector3d.XAxis,Vector3d.YAxis);
            var placements=d.Kind is JewelleryPatternKind.Linear or JewelleryPatternKind.Circular?JewelleryPatternEngine.Calculate(d):null;
            for(var i=0;i<d.Count;i++)
            {
                token.ThrowIfCancellationRequested();if(d.Excluded.Contains(i))continue;
                var scale=1+i*d.ScaleStep;var angle=i*d.RotationStepDegrees*Math.PI/180;var target=Plane.WorldXY;
                if(placements is not null)
                {
                    var p=placements.Single(p=>p.Index==i);angle=p.RotationRadians;scale=p.Scale;
                    target.Origin=d.Kind==JewelleryPatternKind.Linear?origin+direction*p.X:new Point3d(origin.X+p.X,origin.Y+p.Y,origin.Z);
                }
                else if(d.Kind is JewelleryPatternKind.CurveLength or JewelleryPatternKind.CurveParameter)
                {
                    if(s._guide is not Curve curve)throw new DomainValidationException("Guide must be a curve.");
                    var fraction=JewelleryPatternEngine.Fraction(i,d.Count,curve.IsClosed);double t;
                    if(d.Kind==JewelleryPatternKind.CurveLength){if(!curve.NormalizedLengthParameter(fraction,out t))throw new DomainValidationException("Arc-length parameter solve failed.");}else t=curve.Domain.ParameterAt(fraction);
                    if(!curve.PerpendicularFrameAt(t,out target))throw new DomainValidationException("Guide tangent frame undefined; no fallback orientation.");
                }
                else if(d.Kind==JewelleryPatternKind.SurfaceUv)
                {
                    if(s._guide is not Brep brep||brep.Faces.Count!=1)throw new DomainValidationException("Surface guide must be a single-face Brep, including its trims.");var face=brep.Faces[0];
                    var rows=(d.Count+d.Columns-1)/d.Columns;var u=face.Domain(0).ParameterAt((i%d.Columns+.5)/d.Columns);var v=face.Domain(1).ParameterAt((i/d.Columns+.5)/rows);
                    if(face.IsPointOnFace(u,v)!=PointFaceRelation.Interior)throw new DomainValidationException("Placement falls outside trimmed face interior; adjust grid or explicitly exclude index "+i+".");
                    if(!face.FrameAt(u,v,out target))throw new DomainValidationException("Surface frame undefined.");
                    if(face.OrientationIsReversed)target.Flip();
                }
                var copy=s._source.Duplicate();s.Output.Add(copy);s.Indices.Add(i);
                var transform=d.Kind==JewelleryPatternKind.MirrorYZ?Transform.Mirror(new Plane(origin,Vector3d.YAxis,Vector3d.ZAxis)):
                    Transform.Rotation(angle,target.ZAxis,target.Origin)*Transform.PlaneToPlane(sourcePlane,target)*Transform.Scale(pivot,scale);
                if(!copy.Transform(transform)||!copy.IsValid||!copy.GetBoundingBox(true).IsValid)throw new DomainValidationException("Invalid native pattern transform at index "+i);
                if(copy is Brep b&&b.IsSolid&&b.SolidOrientation==BrepSolidOrientation.Inward)b.Flip();
                if(GeometryBase.GeometryEquals(copy,s._source))throw new DomainValidationException("Instance "+i+" duplicates retained source exactly. Offset/exclude it.");
                for(var j=0;j<s.Output.Count-1;j++)if(GeometryBase.GeometryEquals(copy,s.Output[j]))throw new DomainValidationException("Unintended exact duplicate instances.");
            }
            // Bounding boxes are only conservative broad-phase evidence, never a proven collision/clearance test.
            var pairs=0;for(var i=0;i<s.Output.Count;i++)for(var j=i+1;j<s.Output.Count;j++)
            {token.ThrowIfCancellationRequested();if(Overlaps(s.Output[i].GetBoundingBox(true),s.Output[j].GetBoundingBox(true))){if(pairs++<20)s.Warnings.Add($"Potential bounding-box overlap: instance {s.Indices[i]} / {s.Indices[j]}; exact collision NOT evaluated.");}}
            s.Warnings.Add($"Broad-phase overlapping pairs={pairs}. Stone/prong clearance, surface penetration, component-footprint boundary distance, assembly connectivity and strength NOT evaluated. UV trim test checks placement anchor ONLY, not full footprint. No pavé/halo/secure-setting claim.");
            s.Warnings.Add("Copies preserve display layer/material/colour only; fresh JJ pattern identity and source ID are recorded. Smart configuration, assembly links and regeneration identities are NOT cloned. Originals unchanged; resulting instances are independent geometry, NOT live parametric patterns.");
            s.Check();return s;
        }
        catch{s.Dispose();throw;}
    }
    private static bool Overlaps(BoundingBox a,BoundingBox b)=>a.Min.X<=b.Max.X&&a.Max.X>=b.Min.X&&a.Min.Y<=b.Max.Y&&a.Max.Y>=b.Min.Y&&a.Min.Z<=b.Max.Z&&a.Max.Z>=b.Min.Z;
    private static RhinoObject Editable(RhinoDoc doc,Guid id){var o=doc.Objects.FindId(id);return o is null||o.IsLocked||o.IsHidden||o.IsReference||!o.Geometry.IsValid?throw new DomainValidationException("Missing/noneditable/invalid target."):o;}
    internal void Check()
    {
        if(_disposed||_consumed||RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=_doc.RuntimeSerialNumber||_doc.ModelUnitSystem!=UnitSystem.Millimeters||JJJewelCadPlugin.Instance?.WorkspaceRevision(_doc)!=_revision)throw new DomainValidationException("Stale/consumed pattern preview; rebuild.");
        if(!GeometryBase.GeometryEquals(Editable(_doc,_sourceId).Geometry,_source)||_guideId.HasValue&&!GeometryBase.GeometryEquals(Editable(_doc,_guideId.Value).Geometry,_guide!))throw new DomainValidationException("Source/guide changed.");
    }
    internal void Apply(bool approved,CancellationToken token)
    {
        Check();if(!approved)throw new DomainValidationException("Review preview/warnings and approve first.");
        // Reject reapplying the same persisted recipe while its derived instances remain.
        if(_doc.Objects.GetObjectList(ObjectType.AnyObject).Any(o=>o.Attributes.GetUserString("JJ.JewelCad.Pattern.Recipe.v1")==_recipe))throw new DomainValidationException("This recipe already has document instances. Repeated apply refused; this is not a linked regeneration engine.");
        token.ThrowIfCancellationRequested();_consumed=true;
        var undo=_doc.BeginUndoRecord("JJ approved independent pattern");if(undo==0)throw new DomainValidationException("Undo unavailable.");var added=new List<Guid>();var patternId=Guid.NewGuid().ToString("D");
        try
        {
            for(var i=0;i<Output.Count;i++)
            {
                token.ThrowIfCancellationRequested();using var a=new ObjectAttributes{Name="JJ Pattern "+Indices[i],LayerIndex=_attributes.LayerIndex,MaterialIndex=_attributes.MaterialIndex,MaterialSource=_attributes.MaterialSource,ObjectColor=_attributes.ObjectColor,ColorSource=_attributes.ColorSource};
                a.SetUserString("JJ.JewelCad.Pattern.Id",patternId);a.SetUserString("JJ.JewelCad.Pattern.InstanceId",Guid.NewGuid().ToString("D"));a.SetUserString("JJ.JewelCad.Pattern.Index",Indices[i].ToString(System.Globalization.CultureInfo.InvariantCulture));a.SetUserString("JJ.JewelCad.Pattern.Recipe.v1",_recipe);
                var g=Output[i];var id=g switch{Brep b=>_doc.Objects.AddBrep(b,a),Curve c=>_doc.Objects.AddCurve(c,a),Mesh m=>_doc.Objects.AddMesh(m,a),SubD d=>_doc.Objects.AddSubD(d,a),_=>Guid.Empty};
                if(id==Guid.Empty)throw new DomainValidationException("Native pattern insertion refused.");added.Add(id);var actual=_doc.Objects.FindId(id);if(actual is null||!GeometryBase.GeometryEquals(actual.Geometry,g))throw new DomainValidationException("Insertion postcondition failed.");
            }
        }
        catch(Exception ex){var rollbackFailed=false;foreach(var id in added.AsEnumerable().Reverse())try{if(!_doc.Objects.Delete(id,true))rollbackFailed=true;}catch{rollbackFailed=true;}throw new DomainValidationException(rollbackFailed?"PARTIAL/UNCERTAIN pattern rollback: inspect and recover.":"Pattern failed; inserted copies rolled back: "+ex.Message);}
        finally{if(!_doc.EndUndoRecord(undo))RhinoApp.WriteLine("UNCERTAIN undo finalization; inspect before continuing.");_doc.Views.Redraw();}
    }
    public void Dispose(){if(_disposed)return;_disposed=true;foreach(var g in Output)g.Dispose();_source.Dispose();_guide?.Dispose();_attributes.Dispose();}
}
