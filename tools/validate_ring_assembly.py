#!/usr/bin/env python3
"""Connected assembly/scoped/native family SOURCE gates, not a compiled or live geometry test."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def read(p): return (r/p).read_text()
h='src/Rhino/JJ.JewelCad.RhinoPlugin/'
g=read(h+'RhinoRingAssemblyGeometry.cs');s=read(h+'RhinoRingAssemblyService.cs');ui=read(h+'Workspace/NativeRingAssemblyTool.cs')
assert 'RhinoRingBandGeometryEngine.Create' in g and 'RhinoGemstoneGeometryEngine.Create' in g and 'RhinoSettingGeometryEngine.TryBuildBrepParts' in g
assert 'union.Length != 1' in g and 'Brep.CreateBooleanUnion(parts, tolerance)' in g
assert 'parts.Add(stone)' not in g and 'Brep.CreateBooleanIntersection(metal, stone, tolerance)' in g
assert 'double.IsFinite(overlap)' in g and 'piece.IsSolid' in g and 'using var volume' in g
assert 'support.Validate()' in g and 'support.RadiusMm' in g and 'ToBrep(true, true)' in g
for token in ['request.DocumentId !=', 'request.Revision !=', 'request.Deadline <=', '_usedApprovals.Add', 'existing.Length != 0',
              'LogicalNodes', 'node does not resolve uniquely', 'priorSupports.SequenceEqual(request.Supports)', 'priorLayout != request.Layout', 'GeometryBase.GeometryEquals',
              'BeginUndoRecord', 'EndUndoRecord', 'document.Objects.Replace(prior.Id, prior.Geometry, false)',
              'document.Objects.ModifyAttributes(prior.Id, prior.Attributes, true)', 'GeometryChanged', 'RollbackFailed',
              'Assembly post-condition/identity verification failed', 'request.EditTarget == JewelleryEditTarget.Material']:
    assert token in s,token
assert s.index('_usedApprovals.Add') < s.index('RhinoRingAssemblyGeometry.Build') < s.index('BeginUndoRecord')
assert 'public RhinoRingAssemblyService' in s  # Microsoft DI requires a public constructor
assert ui.index('review.ShowModal') < ui.index('RandomNumberGenerator.GetBytes') < ui.index('ExecuteNativeAssembly')
assert 'WorkspaceRevision(document) != revision' in ui and 'AssemblySupportJson.Parse' in ui
ai=read(h+'Workspace/AiWorkshopPanel.cs')
for token in ['_scopedConsent.Checked == true', 'JewelleryScopedEdit.Plan(baseline, proposal', 'AssemblySupportJson.Serialize(baselineSupports)',
              'NativeRingAssemblyTool.Run', '_proposal = null; // consume before modal']:
    assert token in ai,token
assert 'RunScript' not in ai and 'RunScript' not in ui and 'RunScript' not in s
ornament=read(h+'RhinoOrnamentCommandService.cs')
for token in ['approval.document.mismatch','ornament.already_exists','ornament.missing','Own(parts)','item.Mesh.Dispose()', 'cancellationToken.ThrowIfCancellationRequested()']:
    assert token in ornament,token
wrist=read(h+'RhinoWristwearCommandService.cs')
assert 'copy.Transform(transform)' in wrist and 'ReferenceEqualityComparer.Instance' in wrist
assert 'ownedBreps.Add' in wrist and 'foreach (var brep in ownedBreps) brep.Dispose()' in wrist
for family in ['NativeOrnamentTool.cs','NativeBraceletTool.cs']:
    source=read(h+'Workspace/'+family)
    assert source.index('review.ShowModal') < source.index('RandomNumberGenerator.GetBytes')
    assert 'WorkspaceRevision(document) != revision' in source and 'UnitSystem.Millimeters' in source
print('PASS: source guards for separate connected-metal/stone builds, explicit supports, scoped identity/revision, approval/replay, checked rollback/postconditions, consent-bound AI review, native ornament/bracelet adapters and real instance transforms.')
print('NOT VERIFIED: .NET builds/tests, geometry feasibility/Boolean success, actual rollback/undo, Eto/Rhino APIs, provider responses, material physics or manufacturing fit.')
