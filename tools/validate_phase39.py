#!/usr/bin/env python3
"""Source-only guards: not compilation, geometry evaluation or runtime evidence."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def require(path,terms):
    text=(r/path).read_text()
    for term in terms: assert term in text,(path,term)
h='src/Rhino/JJ.JewelCad.RhinoPlugin/'
require('src/Core/JJ.JewelCad.Application/Cad/VerifiedStlExport.cs',['FileMode.CreateNew','File.Move(temporary,path)','validateSource();','BinaryStlCodec.Verify','finally'])
require('src/Core/JJ.JewelCad.Application/Cad/BinaryStlCodec.cs',['250000','84L+50L*count','reader.ReadUInt16()!=0','token.ThrowIfCancellationRequested()','STL itself is unitless'])
require(h+'Workspace/ManufacturingPreparationSession.cs',['GeometryBase.GeometryEquals','WorkspaceRevision(Document)!=Revision','mesh.IsManifold(true','SolidOrientation()==1','RhinoManufacturingInspector.InspectObject','RhinoMeshPreparationService','NotEvaluated','f.Severity!=GeometryValidationSeverity.Error'])
require(h+'Workspace/JewelleryManufacturingPanel.cs',['_approval.Checked!=true','VerifiedStlExport.Export','_session.Check()','ManufacturingPreparationSession.Build','No automatic repairs','NOT manufacturing certification'])
s=(r/h/'Workspace/ManufacturingPreparationSession.cs').read_text()
for term in ['.Objects.Add','.Objects.Replace','.Objects.Delete','.Objects.Transform']:assert term not in s
require(h+'JJJewelCadPlugin.cs',['typeof(JewelleryManufacturingPanel)'])
require(h+'Commands/JJWorkspaceCommands.cs',['"JJMANUFACTURING"'])
print('PASS: Phase39 source guards for explicit process limits, detached preparation, stale-source rejection, bounded STL codec/reparse, approval and no-overwrite publication.')
print('NOT VERIFIED: compilation/tests, Rhino mesh APIs/UI, actual topology/wall evidence, exported/reopened Rhino jewellery, cancellation UI, AI correction plans, 3MF or printability/castability. Full acceptance NOT achieved.')
