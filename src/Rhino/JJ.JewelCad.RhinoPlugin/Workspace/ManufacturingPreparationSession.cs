using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Export;
using JJ.JewelCad.Application.Cad;
using Microsoft.Extensions.Logging.Abstractions;
using Rhino;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Owns detached meshes and baseline copies. Never writes meshes back into the document.</summary>
internal sealed class ManufacturingPreparationSession : IDisposable
{
    private readonly Dictionary<Guid,GeometryBase> _originals=new();
    private readonly List<(string Name,Mesh Mesh)> _meshes=new();private bool _disposed;
    private ManufacturingPreparationSession(RhinoDoc doc,JewelleryManufacturingProfile profile)
    {Document=doc;Profile=profile;Revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new DomainValidationException("Revision service unavailable.");}
    internal RhinoDoc Document{get;}internal string Revision{get;}internal JewelleryManufacturingProfile Profile{get;}
    internal IReadOnlyList<(string Name,Mesh Mesh)> Meshes=>_meshes;
    internal List<JewelleryInspectionFinding> Findings{get;}=new();
    internal bool TopologyPermitsExport{get;private set;}
    internal static ManufacturingPreparationSession Build(RhinoDoc doc,JewelleryManufacturingProfile profile,CancellationToken token)
    {
        if(doc.ModelUnitSystem!=UnitSystem.Millimeters)throw new DomainValidationException("Manufacturing preparation requires explicit mm document units; no geometry scaling or unit assumptions.");
        var selected=doc.Objects.GetSelectedObjects(false,false).Take(17).ToArray();
        if(selected.Length is <1 or >16||selected.Any(o=>o.IsHidden||o.IsLocked||o.IsReference))throw new DomainValidationException("Select 1–16 editable actual geometry objects.");
        var session=new ManufacturingPreparationSession(doc,profile);
        try
        {
            foreach(var obj in selected)session._originals.Add(obj.Id,obj.Geometry.Duplicate());
            token.ThrowIfCancellationRequested();var snapshot=JewelleryGeometryInspector.Inspect(doc,selected.Select(o=>o.Id).ToArray());session.Findings.AddRange(snapshot.Findings);
            var service=new RhinoMeshPreparationService(NullLogger<RhinoMeshPreparationService>.Instance);
            foreach(var obj in selected)
            {
                token.ThrowIfCancellationRequested();
                var result=service.BuildMeshes(doc,new[]{obj},profile.Profile.MeshSettings);
                session._meshes.AddRange(result.Meshes);
                foreach(var warning in result.Warnings)session.Add(obj.Id,"mesh.generation.warning",GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.Measurement,warning,"Existing RhinoMeshPreparationService; detached output only");
                if(result.Meshes.Count!=1)throw new DomainValidationException("A source object failed meshing; partial exports are refused.");
                var mesh=result.Meshes[0].Mesh;
                if(mesh.Faces.Count>BinaryStlCodec.MaximumTriangles)throw new DomainValidationException("Mesh exceeds bounded export face budget.");
                if(!mesh.Faces.ConvertQuadsToTriangles()&&mesh.Faces.Any(f=>!f.IsTriangle))throw new DomainValidationException("Detached quad triangulation failed.");
                var manifold=mesh.IsManifold(true,out var oriented,out var boundary);
                var topology=mesh.IsValid&&mesh.IsClosed&&manifold&&oriented&&!boundary&&mesh.SolidOrientation()==1;
                session.Add(obj.Id,"mesh.topology",topology?GeometryValidationSeverity.Information:GeometryValidationSeverity.Error,JewelleryInspectionEvidence.GeometryCheck,
                    "Detached mesh: valid="+mesh.IsValid+"; closed="+mesh.IsClosed+"; manifold="+manifold+"; consistent orientation="+oriented+"; boundary="+boundary+"; outward solid orientation="+mesh.SolidOrientation()+". This is not self-intersection/wall/production validation.","Mesh.IsValid/IsClosed/IsManifold(true,out,out)/SolidOrientation");
                if(!topology)session.TopologyPermitsExport=false;
                if(profile.Profile.MinimumWallThicknessMm is double minimum)
                {
                    token.ThrowIfCancellationRequested();var subject=RhinoManufacturingInspector.InspectObject(doc,obj,minimum,out var evidence);
                    if(subject.Value("wall.minimumMillimeters") is double sampled)
                        session.Add(obj.Id,"wall.sampled.minimum",sampled<minimum?GeometryValidationSeverity.Error:GeometryValidationSeverity.Information,JewelleryInspectionEvidence.Measurement,"Sampled normal-ray wall minimum="+sampled.ToString("G9",System.Globalization.CultureInfo.InvariantCulture)+" mm versus YOUR process limit="+minimum+" mm. A sample above the limit does not establish a global wall minimum.","Existing WallThicknessAnalyser; triangulated/sampled normal-ray coverage only");
                    else session.Add(obj.Id,"wall.not_evaluated",GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.NotEvaluated,"Configured wall limit could not be reliably evaluated for this object; no safe-thickness result.","RhinoManufacturingInspector coverage unavailable");
                    foreach(var finding in evidence)session.Add(obj.Id,"manufacturing."+finding.RuleId,
                        finding.Severity==JJ.JewelCad.Domain.Manufacturing.ValidationSeverity.Error?GeometryValidationSeverity.Error:finding.Severity==JJ.JewelCad.Domain.Manufacturing.ValidationSeverity.Warning?GeometryValidationSeverity.Warning:GeometryValidationSeverity.Information,
                        finding.Category==JJ.JewelCad.Domain.Manufacturing.ValidationCategory.AnalysisCoverage?JewelleryInspectionEvidence.NotEvaluated:finding.Measurement is not null?JewelleryInspectionEvidence.Measurement:JewelleryInspectionEvidence.GeometryCheck,
                        finding.Title+": "+finding.Message,"Existing manufacturing inspector; sampled/remeshed evidence, not a global thickness certificate");
                }
                else session.Add(obj.Id,"wall.no_limit",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,"No process wall limit supplied. No default/universal limit inferred.","Explicit nullable profile minimum");
                session.Add(obj.Id,"process.coverage",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,"Global wall, minimum feature, hole/narrow-gap, clearance, self-intersection/internal-surface, connection strength and stone-seat/prong security are not established by this adapter. Limits: feature="+profile.Profile.MinimumFeatureSizeMm+", clearance="+profile.Profile.MinimumClearanceMm+" mm. No readiness verdict.","Explicit unsupported/unevaluated coverage");
            }
            var report=service.Validate(session._meshes);
            foreach(var issue in report.Issues)
                session.Findings.Add(new JewelleryInspectionFinding("mesh.validation",issue.Severity==MeshIssueSeverity.Blocking?GeometryValidationSeverity.Error:GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.GeometryCheck,selected.Select(o=>o.Id),issue.Description,"Existing mesh validator; pair overlap is only a bounding-box heuristic, not duplicate proof"));
            session.TopologyPermitsExport=session.Findings.All(f=>f.Severity!=GeometryValidationSeverity.Error)&&!snapshot.HasGeometryErrors&&!report.Issues.Any(i=>i.Severity==MeshIssueSeverity.Blocking);
            if(session._meshes.Sum(p=>(long)p.Mesh.Faces.Count)>BinaryStlCodec.MaximumTriangles)throw new DomainValidationException("Combined STL exceeds 250000-triangle budget.");
            session.Check();token.ThrowIfCancellationRequested();return session;
        }
        catch{session.Dispose();throw;}
    }
    private void Add(Guid id,string code,GeometryValidationSeverity severity,JewelleryInspectionEvidence evidence,string text,string method)=>Findings.Add(new(code,severity,evidence,new[]{id},text,method));
    internal void Check()
    {
        if(_disposed||RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=Document.RuntimeSerialNumber||JJJewelCadPlugin.Instance?.WorkspaceRevision(Document)!=Revision||Document.ModelUnitSystem!=UnitSystem.Millimeters)throw new DomainValidationException("Preparation context stale/disconnected; rerun checks.");
        foreach(var source in _originals){var obj=Document.Objects.FindId(source.Key);if(obj is null||obj.IsHidden||obj.IsLocked||obj.IsReference||!GeometryBase.GeometryEquals(obj.Geometry,source.Value))throw new DomainValidationException("Original editable source changed; no stale mesh exported.");}
    }
    internal IReadOnlyList<ManufacturingTriangle> Triangles()
    {
        Check();if(!TopologyPermitsExport)throw new DomainValidationException("Blocking solid/mesh topology findings; export refused.");var triangles=new List<ManufacturingTriangle>();
        foreach(var entry in _meshes)foreach(var face in entry.Mesh.Faces){if(!face.IsTriangle)throw new DomainValidationException("Nontriangle detached face.");var a=entry.Mesh.Vertices[face.A];var b=entry.Mesh.Vertices[face.B];var c=entry.Mesh.Vertices[face.C];triangles.Add(new(new[]{(double)a.X,a.Y,a.Z,b.X,b.Y,b.Z,c.X,c.Y,c.Z}));}
        return triangles.AsReadOnly();
    }
    public void Dispose(){if(_disposed)return;_disposed=true;foreach(var source in _originals.Values)source.Dispose();foreach(var mesh in _meshes)mesh.Mesh.Dispose();}
}
