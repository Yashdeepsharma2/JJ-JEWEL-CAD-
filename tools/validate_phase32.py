#!/usr/bin/env python3
"""Source-presence guards; never a compiler, runtime or mesh-operation test."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def check(path,tokens):
    source=(root/path).read_text()
    for t in tokens:
        assert t in source, f'{path}: missing {t}'
check('src/Core/JJ.JewelCad.Domain/OriginalDesign/RadialMotifDesign.cs',[
    'SchemaVersion!=1','p.Validate()','IsClosedManifold()','SignedVolumeCubicMillimeters()<=0',
    'HasNoDegenerateTriangles()','Samples%Lobes','inner radius>=1','VaryAmplitude','WaveAmplitudeMm=a'])
check('src/Core/JJ.JewelCad.Application/Cad/OriginalDesignCompiler.cs',[
    'RadialMotifDesign.Generate','SamplePolarBoundary','BuildAnnularExtrusion','ValidateClosedOutwardMesh','No bail'])
check('src/AI/JJ.JewelCad.AI/NativeToolProposal.cs',[
    'OriginalMotif => ValidateMotif','OriginalDesignCompiler.Compile','WithOriginalMotif','Unsupported requests must remain in unknowns'])
check('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/OriginalMotifHost.cs',[
    'UnitSystem.Millimeters','RhinoTextGeometryEngine.ToSolidBrep','NativeFinishingReview.ReviewAndCommit',
    'WorkspaceRevision(doc)!=revision','proposal.Unknowns.Length!=0','GeometryBase.GeometryEquals',
    'targets.Length!=1','Stored generator mismatch','target.IsLocked','multi-object design identity',
    'draft.ReplacementId=target.Id','draft.Original='])
check('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs',[
    'ReviewMotifVariations','PROPOSAL ONLY','VaryAmplitude','No geometry generated in Rhino',
    'Requires new geometry approval'])
print('PASS: Phase32 original motif typed generator/compiler, closed proposal boundary, reviewed native host and constrained variation source wiring.')
print('NOT VERIFIED: C# compilation/tests, actual mesh/Brep output, Rhino preview/insert/edit/undo/reopen, provider request/response or full text-to-jewellery acceptance.')
