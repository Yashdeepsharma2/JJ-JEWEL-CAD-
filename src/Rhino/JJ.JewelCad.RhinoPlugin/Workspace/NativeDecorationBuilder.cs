using System.Text.Json;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Detached curve-based tools reuse the established finishing review/transaction. No texture substitutes.</summary>
internal static class NativeDecorationBuilder
{
    internal static NativePreparedGeometry Build(RhinoDoc doc,Guid pathId,Guid? hostId,JewelleryDecorationDefinition definition,CancellationToken token)
    {
        if(doc.ModelUnitSystem!=UnitSystem.Millimeters||!double.IsFinite(doc.ModelAbsoluteTolerance)||doc.ModelAbsoluteTolerance<=0)throw new DomainValidationException("Explicit mm and valid document tolerance required.");
        var pathObject=doc.Objects.FindId(pathId);
        if(pathObject is null||pathObject.IsLocked||pathObject.IsHidden||pathObject.IsReference||pathObject.Geometry is not Curve path||!path.IsValid||path.SpanCount>512)throw new DomainValidationException("Select an editable valid source curve within 512-span budget.");
        var tolerance=doc.ModelAbsoluteTolerance;
        if(definition.WidthMm<=2*tolerance||definition.DepthMm<=2*tolerance)throw new DomainValidationException("Feature dimensions must exceed twice document tolerance; refine explicit tolerance/dimensions, no automatic changes.");
        token.ThrowIfCancellationRequested();
        using var intersections=Intersection.CurveSelf(path,tolerance);
        if(intersections is null||intersections.Count>0)throw new DomainValidationException("Self-intersecting or unevaluated source path refused.");
        var independent=definition.Operation==JewelleryDecorationOperation.IndependentMilgrain;
        var hostObject=hostId.HasValue?doc.Objects.FindId(hostId.Value):null;
        if(independent&&hostId.HasValue)throw new DomainValidationException("Independent milgrain does not alter a host; clear host ID.");
        if(!independent&&(hostObject is null||hostObject.IsLocked||hostObject.IsHidden||hostObject.IsReference||hostObject.Geometry is not Brep{IsSolid:true,IsValid:true}||hostObject.Id==pathId))throw new DomainValidationException("An editable closed solid Brep host is required.");
        var draft=new NativePreparedGeometry{Recipe=JsonSerializer.Serialize(new{schemaVersion=1,definition,pathId,hostId,semantics=independent?"independent bead solids, no attachment claim":"approved host Boolean replacement; no wall/strength certification"}),AppearanceTemplate=(hostObject??pathObject).Attributes.Duplicate()};
        var tools=new List<Brep>();
        try
        {
            if(definition.Milgrain)
            {
                var centres=new List<Point3d>();
                foreach(var fraction in JewelleryDecorationDefinition.MilgrainFractions(definition.Count,path.IsClosed))
                {
                    token.ThrowIfCancellationRequested();if(!path.NormalizedLengthParameter(fraction,out var t))throw new DomainValidationException("Arc-length bead placement failed.");var centre=path.PointAt(t);
                    if(centres.Any(other=>JewelleryDecorationDefinition.SpheresOverlap(centre.DistanceTo(other),definition.WidthMm,tolerance)))throw new DomainValidationException("Spherical beads overlap beyond document tolerance. Reduce count/diameter or revise the curve. No auto-adjustment.");
                    centres.Add(centre);tools.Add(new Sphere(centre,definition.WidthMm/2).ToBrep());
                }
            }
            else if(definition.Operation is JewelleryDecorationOperation.RoundGroove or JewelleryDecorationOperation.RaisedRoundPath)
            {
                // The path is the pipe centreline. Width is full diameter, NOT an independently controlled cutting depth.
                var pieces=Brep.CreatePipe(path,definition.WidthMm/2,false,PipeCapMode.Round,true,tolerance,doc.ModelAngleToleranceRadians);
                if(pieces is null||pieces.Length!=1){if(pieces is not null)foreach(var piece in pieces)piece.Dispose();throw new DomainValidationException("Pipe tool failed or produced multiple disconnected pieces.");}tools.AddRange(pieces);
            }
            else
            {
                if(!path.IsClosed||!path.TryGetPlane(out var plane,tolerance))throw new DomainValidationException("Relief needs one closed planar simple boundary; holes/multiple regions unsupported.");
                var direction=plane.Normal*(definition.Recessed?-definition.DepthMm:definition.DepthMm);
                using var surface=Surface.CreateExtrusion(path,direction)??throw new DomainValidationException("Relief extrusion failed.");using var open=surface.ToBrep();var capped=open.CapPlanarHoles(tolerance)??throw new DomainValidationException("Relief capping failed.");tools.Add(capped);
            }
            if(tools.Count==0||tools.Any(tool=>!NativeFinishingReview.Valid(tool)))throw new DomainValidationException("Decoration tool is not a valid outward closed solid.");
            if(independent)
            {
                if(doc.Objects.GetObjectList(Rhino.DocObjects.ObjectType.AnyObject).Any(o=>o.Attributes.GetUserString("JJ.JewelCad.Finishing.Recipe.v1")==draft.Recipe))throw new DomainValidationException("Identical independent decoration recipe already exists; repeated insertion refused.");
                draft.Parts.AddRange(tools);tools.Clear();return draft;
            }
            if(tools.Count>32)throw new DomainValidationException("Joined milgrain limited to 32 Boolean tools per review; reduce explicit count.");
            draft.ReplacementId=hostObject!.Id;draft.Original=((Brep)hostObject.Geometry).DuplicateBrep();var working=draft.Original.DuplicateBrep();
            try
            {
                foreach(var tool in tools)
                {
                    token.ThrowIfCancellationRequested();using var before=VolumeMassProperties.Compute(working);
                    var results=definition.Recessed?Brep.CreateBooleanDifference(working,tool,tolerance):Brep.CreateBooleanUnion(new[]{working,tool},tolerance);
                    if(results is null||results.Length!=1){if(results is not null)foreach(var result in results)result.Dispose();throw new DomainValidationException("Boolean failed or disconnected/split the host. Reposition path; nothing committed.");}
                    var next=results[0];using var after=VolumeMassProperties.Compute(next);
                    if(!NativeFinishingReview.Valid(next)||before is null||after is null||(definition.Recessed?after.Volume>=before.Volume-Math.Pow(tolerance,3):after.Volume<=before.Volume+Math.Pow(tolerance,3)))
                    {next.Dispose();throw new DomainValidationException("Every tool must change host volume in the requested direction. No-op or invalid decoration refused.");}
                    working.Dispose();working=next;
                }
                draft.Parts.Add(working);working=null!;
            }
            finally{working?.Dispose();}
            return draft;
        }
        catch{draft.Dispose();throw;}
        finally{foreach(var tool in tools)tool.Dispose();}
    }
}
