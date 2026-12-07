#!/usr/bin/env python3
"""Source guards only; no assembly regeneration or Rhino runtime evidence."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def has(path,*tokens):
    s=(root/path).read_text()
    for token in tokens:assert token in s,(path,token)
has('src/Core/JJ.JewelCad.Domain/SmartComponents/SmartParameterChangeImpact.cs','new SmartComponentDependencyIndex','index.Affected(sourceId)','new Dictionary<string,double>','parameter-level rule is UNKNOWN','affected.Length==1&&source.Dependencies.Length==0','candidate.Validate(catalogue)')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/SmartChangeImpactControls.cs','Take(2001)','SmartParameterChangeImpact.Preview','SmartComponentHost.Execute','WorkspaceRevision(doc)!=revision','BLOCKED','CanReviewIndependentUpdate','Invalidate()')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs','SmartChangeImpactControls.Show(impactDoc)')
has('tests/JJ.JewelCad.Domain.Tests/SmartParameterChangeImpactTests.cs','DependentsRequireManualRules','CycleRefusedBeforePreview','InvalidCandidateRefusedAndOriginalPreserved','CancellationStopsPreview')
print('PASS: Phase64 conservative impact/independent native review SOURCE guards; NOT dependent assembly updates or runtime acceptance.')
