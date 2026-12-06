#!/usr/bin/env python3
"""Source guards only: do not execute C# or prove Rhino operations."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def check(path,tokens):
    s=(root/path).read_text()
    for token in tokens:assert token in s, f'{path}: missing {token}'
check('src/Core/JJ.JewelCad.Domain/OriginalDesign/RadialMotifEdit.cs',[
    'TimeSpan.FromMilliseconds(100)','text.Length>500','Clarification required',
    'baseline.Validate()','proposed.Validate()','No effective parameter change','change.Mode!=MotifEditMode.Set',
    'baseline with{ThicknessMm=value}','mm (kam|zyada) karo'])
check('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs',[
    'ProposeLocalMotifEdit(bool restore)','_toolProposal=null;_proposal=null;',
    'OriginalMotifHost.ProposeLocalEdit','_document=doc.RuntimeSerialNumber;_revision=revision;',
    'LOCAL SCOPED PROPOSAL ONLY','Previous full recipe proposed'])
check('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/OriginalMotifHost.cs',[
    'selected.Length!=1','RadialMotifEdit.Apply','Final host baseline/editability/revision checks remain mandatory',
    'No previous motif recipe is stored','current.WithOriginalMotif(parameters)'])
check('src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs',[
    ': null); // Exact recorded version only; never silently regenerate using a newer definition.'])
check('src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoComponentCommandService.cs',[
    'substitution refused','raw != Math.Truncate(raw)','Unknown component wire parameter',
    'Boolean wire parameter must be exactly 0 or 1'])
print('PASS: local scoped motif/previous-recipe proposal, failed-proposal invalidation and exact legacy resolver/wire validation source guards.')
print('NOT VERIFIED: C# compilation/tests, genuine Rhino edits/restore/identity/undo/recovery or provider runtime.')
