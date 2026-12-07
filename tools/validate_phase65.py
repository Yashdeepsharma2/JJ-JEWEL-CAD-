#!/usr/bin/env python3
"""Analytic circle-evaluation source guards; NOT a complete solver or runtime acceptance."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def has(path,*tokens):
    s=(root/path).read_text()
    for token in tokens:assert token in s,(path,token)
has('src/Core/JJ.JewelCad.Domain/Constraints/CircleConstraintEvaluation.cs','constraints.Count>64','Math.Atan2','lower>upper','CircleConstraintStatus.Conflicting','token.ThrowIfCancellationRequested','first.ObjectId==second.ObjectId','read-only predicate')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/CircleConstraintControls.cs','TryGetCircle(out var circle,doc.ModelAbsoluteTolerance)','ModelAngleToleranceRadians','WorkspaceRevision(doc)!=revision','No solved-state or geometry update claim','historical measurement only')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/MasterDesignStudioPanel.cs','WithDocument(CircleConstraintControls.Show)')
has('tests/JJ.JewelCad.Domain.Tests/CircleConstraintEvaluationTests.cs','ConflictingTargetsNotSolved','PerpendicularCirclesNotConcentric','OppositeNormalsSameAxis','CancellationStopsEvaluation')
print('PASS: Phase65 bounded analytic circle constraints SOURCE guards. NOT geometry maintenance/solver or genuine Rhino verification.')
