#!/usr/bin/env python3
"""Phase52 partial source guards; no provider/C#/Rhino runtime proof."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def has(path,*terms):
 t=(r/path).read_text()
 for term in terms:assert term in t,(path,term)
has('src/Core/JJ.JewelCad.Domain/DesignExploration/MotifDesignExploration.cs','DesignStyleDescriptor.Unclassified','preserveSilhouette','explicitValues.Count>5','Guid.NewGuid()','RadialMotifEdit.Apply','ThrowIfCancellationRequested')
p=r/'src/Rhino/JJ.JewelCad.RhinoPlugin/Commands/JJDesignExplorationCommand.cs'
t=p.read_text()
for term in ['GeometryBase.GeometryEquals','live.IsLocked','NativeFinishingReview.ReviewAndCommit','Smart.DesignExploration.v1','Original preserved','JJDESIGNEXPLORATION']:assert term in t,term
for term in ['draft.ReplacementId','Objects.Replace','Objects.Delete']:assert term not in t,term
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs','Selected-source exploration MUST create a separate design','JJDesignExplorationCommand.Explore')
has('tests/JJ.JewelCad.Domain.Tests/MotifDesignExplorationTests.cs','OriginalPreservedAndIdentitiesDistinct','ProtectedSilhouetteRefusesAmplitudeChange','NoOpRefused','SameRecipeRebuildsValidMesh')
print('PASS: Phase52 partial motif exploration/preservation SOURCE guards. NOT VERIFIED: C# tests/build, AI style reasoning, Rhino commit/edit/undo/save/reopen, full style studio.')
