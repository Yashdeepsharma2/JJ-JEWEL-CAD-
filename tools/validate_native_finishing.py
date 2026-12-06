#!/usr/bin/env python3
"""Finishing SOURCE invariants only; cannot prove builds, geometry or transaction correctness."""
from pathlib import Path
import re
r=Path(__file__).resolve().parents[1]; h=r/'src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace'
p=(h/'NativeGeometryPreview.cs').read_text(); assert 'DisplayConduit' in p and 'DrawBrepWires' in p and 'IncludeBoundingBox' in p
assert 'RuntimeSerialNumber' in p and 'Enabled = false' in p and 'AddBrep' not in p and 'Delete(' not in p
c=(h/'NativePreparedGeometry.cs').read_text()
for token in ['WorkspaceRevision(document)', 'approval.Deadline', 'Used.ContainsKey', 'BeginUndoRecord', 'EndUndoRecord', 'GeometryBase.GeometryEquals', 'ReplacementId', 'PARTIAL/UNCERTAIN', 'priorAttributes']: assert token in c,token
assert c.index('review.ShowModal') < c.index('RandomNumberGenerator.GetBytes')
t=(h/'NativeTextTool.cs').read_text(); assert 'foreach (var cutter in cutters.Parts)' in t and 'after.Volume >= before.Volume' in t and 'results.Length != 1' in t and 'resolution.WasSubstituted' in t
m=(h/'NativeMaterialTool.cs').read_text()
for token in ['document.Materials.Add(material)', 'MaterialFromObject', 'ModifyAttributes', 'DeleteAt', 'WorkspaceRevision(document) != revision', 'originals', 'Binding postcondition']:assert token in m,token
assert 'CommitChanges' not in m
catalog=(r/'src/Core/JJ.JewelCad.Application/Cad/NativeCadCommandCatalog.cs').read_text()
a=re.findall(r'new NativeCadCommandDefinition\(NativeCadCommandId\.(\w+)',catalog)
b=re.findall(r'\[NativeCadCommandId\.(\w+)\] =',(h/'NativeCadCommandDispatcher.cs').read_text());assert len(a)==28 and sorted(a)==sorted(b)
print('PASS: 28 native handlers; finishing preview/approval/all-letter engraving/isolated actual material binding source guards.')
print('NOT VERIFIED: compilation, C# tests, Eto modal viewport rendering, font outlines, Rhino booleans/material rendering/undo/rollback or full AI parity.')
# Preview is at the shared host mutation boundary, not just a decorative native dialog.
host=h.parent
for name in ['RhinoJewelleryCommandService.cs','RhinoRingDesignCommandService.cs','RhinoGemstoneCommandService.cs',
             'RhinoSettingCommandService.cs','RhinoOrnamentCommandService.cs','RhinoWristwearCommandService.cs','RhinoRingAssemblyService.cs']:
    body=(host/name).read_text()
    assert body.index('NativeHostPreviewApproval.Review') < body.index('BeginUndoRecord'),name
review=(h/'NativeHostPreviewApproval.cs').read_text()
for token in ['deadline.Value > DateTimeOffset.UtcNow','WorkspaceRevision(document) == revision','cancellationToken.ThrowIfCancellationRequested','dialog.ShowModal','using var preview']:assert token in review,token
legacy=(host/'RhinoTextCommandService.cs').read_text()
assert 'unioned[0]' not in legacy and 'Objects.Delete(host.Value.Id' not in legacy
for token in ['foreach (var cutter in tools.Parts)','CommitTextMeshes','ReviewAndCommit','text.font.substitution_requires_choice']:assert token in legacy,token
materials=(host/'RhinoMaterialCommandService.cs').read_text()
assert 'FindOrCreateMaterial' not in materials and 'CommitChanges' not in materials
for token in ['targets.Count is < 1 or > 200','Binding postcondition failed','originals','DeleteAt(index)','review.ShowModal']:assert token in materials,token
swap=(h/'NativeComponentReplacement.cs').read_text()
assert 'Objects.Delete(stagedId' in swap and 'Objects.Delete(original' not in swap
for token in ['originals.Length != stagedIds.Count','PartIndex','PartLabel','GeometryBase.GeometryEquals','backup.Attributes']:assert token in swap,token
print('PASS: shared-service preview-before-mutation, expired/stale/cancel refusal, legacy all-letter text, isolated IPC materials and stable-ID component swap source guards.')
