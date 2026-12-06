#!/usr/bin/env python3
"""Source guards only, NOT compilation, live AI, geometry or recovery acceptance."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def require(path,tokens):
    text=(r/path).read_text()
    for token in tokens:assert token in text,f'{path}: missing {token}'
require('src/Core/JJ.JewelCad.Domain/Editing/JewelleryDesignModificationPlan.cs',[
    'SchemaVersion=1','ReadOnlyDictionary','ExpectedAffected','ExpectedUnaffected','ValidateContext',
    'Stale revision','unauthorized target identity','Baseline, unaffected boundary or dependencies changed',
    'Dependent component edits require an assembly planner','Resolve unknowns','RegenerateSelectedManagedComponent'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/ScopedDesignEditingHost.cs',[
    'selected.Length!=1','target.IsLocked','Missing/ambiguous stable component identity',
    'Conflicting generator metadata','ProviderContext',
    'No IDs, document data, geometry or unrelated components supplied',
    'plan.ValidateContext','ValidateGeometryRecipe','SmartComponentHost.Execute','OriginalMotifHost.Review',
    'review.ShowModal','Baseline recipe changed during review'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/ScopedDesignEditingControls.cs',[
    '_consent.Checked!=true','_includeImages.Checked==true','ParameterEdit is authorized',
    'actual.Context.Revision!=capture.Context.Revision','analysis.Questions.Length>0',
    'plan.ValidateContext','HostReportedSuccess','Rejected','_request?.Cancel()',
    'Session edit journal','No geometry executed'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/NativeToolProposalExecutor.cs',[
    'ParameterEdit requires a locally captured scoped modification plan'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/ScopedEditReceipts.cs',[
    'receipt.Length>6000','history.Count>8','50000','draft.SmartMetadata[Key]'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs',[
    'new ScopedDesignEditingControls','_scopedEditing?.Dispose()'])
print('PASS: Phase34 local scoped context, data-only one-field proposal, immutable plan/authorization, reviewed host adapters and bounded receipt/session-history source guards.')
print('NOT VERIFIED: .NET build/tests, AI/reference matching, genuine Rhino edit/unaffected geometry, history/undo/recovery or full phase acceptance.')
