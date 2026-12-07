#!/usr/bin/env python3
"""Source guards only: no C# execution, Rhino or provider evidence."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def has(file,*tokens):
    text=(root/file).read_text()
    for token in tokens:
        assert token in text, f'{file}: missing {token}'
has('src/AI/JJ.JewelCad.AI/IntelligentCadCommandReview.cs','ValidateContext','Selection.Length>64','targetConfirmed','parsed.Unknowns.Length>0','ThrowIfCancellationRequested','Document revision/units/tolerance changed')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/IntelligentCommandContext.cs','Take(65)','RhinoDoc.ActiveDoc','WorkspaceRevision','IntelligentCadCommandReview.ValidateContext')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/NativeToolProposalExecutor.cs','IntelligentCommandContext.Capture','targetsConfirmed.Checked == true','freshReview.CanReview','LOCAL CONTEXT ONLY')
has('src/AI/JJ.JewelCad.AI.RhinoBridge/JJ.JewelCad.AI.RhinoBridge.csproj','Shared/IntelligentCadCommandReview.cs','Shared/JewelleryOperationPlanner.cs','Shared/CadExecutionReceipt.cs','Shared/DesignPreferenceStore.cs')
has('tests/JJ.JewelCad.Customer.Tests/IntelligentCadCommandReviewTests.cs','AmbiguousSelectionRefused','StaleRevisionRefused','WrongDocumentRefused','MissingInputsBlock','CancellationStopsReview','LockedTargetRefused')
print('PASS: Phase56 bounded local command preflight source guards; NOT build/test/runtime acceptance.')
