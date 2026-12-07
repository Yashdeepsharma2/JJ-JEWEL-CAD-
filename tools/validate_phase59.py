#!/usr/bin/env python3
"""Source guards only, not component assembly runtime acceptance."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def has(path,*tokens):
    s=(root/path).read_text()
    for t in tokens:assert t in s,(path,t)
has('src/Core/JJ.JewelCad.Domain/SmartComponents/SmartComponentDependencyIndex.cs','Take(2001)','Missing instance dependency','Cyclic smart-instance','Affected(Guid changed)','Array.AsReadOnly','c.Validate(catalogue)')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/SmartComponentHost.cs','new SmartComponentDependencyIndex(states.Select','new SmartComponentDependencyIndex(proposedStates','Geometry differs from saved parametric baseline')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/ComponentDependencyControls.cs','SmartComponentHost.Read','Take(2001)','WorkspaceRevision(doc)!=revision','No regeneration performed','No geometry updated')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs','ComponentDependencyControls.Show(componentDoc)')
has('tests/JJ.JewelCad.Domain.Tests/SmartComponentDependencyIndexTests.cs','CycleRefused','DuplicateIdentityRefused','MissingReferenceRefused','AffectedExcludesUnrelated','DiamondHasNoDuplicateAffectedInstances')
print('PASS: Phase59 bounded instance-dependency source guards. NOT compatibility/assembly or Rhino runtime evidence.')
