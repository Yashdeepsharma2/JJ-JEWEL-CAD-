#!/usr/bin/env python3
"""Phase57 SOURCE guards only, not executed CAD or workflow acceptance."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def has(path,*tokens):
    text=(root/path).read_text()
    for token in tokens:assert token in text,(path,token)
has('src/AI/JJ.JewelCad.AI/CadWorkflowDefinition.cs','CheckDuplicates','d.Nodes.Length>8','new JewelleryOperationPlanner','Enabled node requires disabled dependency','SHA256.HashData','MatchesApproval','token.ThrowIfCancellationRequested')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/CadWorkflowReviewControls.cs','CadWorkflowDefinitions.MatchesApproval','ReviewProposals(doc,proposals,revision)','No per-node completion','while(events.Count>128)','Fresh validation required','File.WriteAllText')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Commands/JJMultiEnginePlanCommand.cs','internal static Result ReviewProposals','operationIds[i-1]','NativeFinishingReview.ReviewAndCommit')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs','CadWorkflowReviewControls.Show(workflowDoc)')
has('src/AI/JJ.JewelCad.AI.RhinoBridge/JJ.JewelCad.AI.RhinoBridge.csproj','Shared/CadWorkflowDefinition.cs')
has('tests/JJ.JewelCad.Customer.Tests/CadWorkflowDefinitionTests.cs','CycleRefused','DisabledRequiredInputRefused','ChangedRevisionRefusesApproval','OrderingReusesPlanner','DuplicatePropertyRefused')
print('PASS: Phase57 bounded definition/dependency/editor source guards. NOT runtime execution or visual workflow acceptance.')
