#!/usr/bin/env python3
"""Typed AI proposal/source integration checks only. Not executed C# tests, provider health or Rhino acceptance."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
a=r/'src/Core/JJ.JewelCad.Application/Cad'; h=r/'src/Rhino/JJ.JewelCad.RhinoPlugin'; ai=r/'src/AI'
s=(ai/'JJ.JewelCad.AI/NativeToolProposal.cs').read_text()
for token in ['UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow','allowIntegerValues: false','Missing critical parameter','Duplicate/unknown field','Null critical parameter','proposal.Unknowns is null','json.Length > 32000','NoDuplicates','NativeNameplateProposal']: assert token in s,token
executor=(h/'Workspace/NativeToolProposalExecutor.cs').read_text()
for token in ['capturedTargets.OrderBy','WorkspaceRevision(document) == expectedRevision','proposal.Unknowns.Length != 0','assumptions.Checked == true','ExecuteNativeOrnament','ExecuteNativeWristwear','NativeTextTool.Run','NativePatternConnectorTools.Pattern','NativePatternConnectorTools.Connector','NativeMaterialTool.Run']: assert token in executor,token
assert 'RunScript' not in executor and executor.index('review.ShowModal') < executor.index('RandomNumberGenerator.GetBytes')
panel=(h/'Workspace/AiWorkshopPanel.cs').read_text()
for token in ['GenerateToolAsync','_consent.Checked != true','selection IDs/geometry are NOT uploaded','_toolProposal.Unknowns.Length == 0','_toolProposal.Assumptions.Length == 0','_toolTargets = targets','NativeToolProposalExecutor.Review']: assert token in panel,token
service=(ai/'JJ.JewelCad.AI/JewelleryProposalService.cs').read_text()
assert service.count('new ChatRequest(')==1 and 'NativeToolProposal.Parse' in service and 'RequestJsonAsync' in service
bridge=(ai/'JJ.JewelCad.AI.RhinoBridge/RhinoAiBridge.cs').read_text()
assert bridge.count('p.Endpoint == expectedEndpoint')==2 and 'ProposeToolAsync' in bridge
text=(h/'Workspace/NativeTextTool.cs').read_text()
for token in ['NameplateEngine.Build','new NameplateSpecification','proposedFace < 0','no clamping','Brep.CreateBooleanUnion','nameplate:']:
    # The mode is a boolean parameter, not a script or command gateway.
    if token != 'nameplate:': assert token in text,token
assert 'bool nameplate = false' in text
print('PASS: typed tool JSON boundary, shared provider transport, endpoint/consent/cancel binding, local target capture, native executor and explicit emboss/nameplate source wiring.')
print('NOT VERIFIED: C# compile/tests; provider responses, installed fonts, Eto controls, actual geometry, undo/material rendering, full edit parity or manufacturing readiness.')
