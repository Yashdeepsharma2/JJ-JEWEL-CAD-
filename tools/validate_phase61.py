#!/usr/bin/env python3
"""Bounded dashboard SOURCE checks only; no live analytics/runtime evidence."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def has(path,*tokens):
    s=(root/path).read_text()
    for t in tokens:assert t in s,(path,t)
has('src/Core/JJ.JewelCad.Domain/Inspection/DesignAnalyticsSummary.cs','Take(1001)','UnknownComponentObjects','RegisteredObjectCategories','InvalidObjectCount','Truncated')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/DesignIntelligencePanel.cs','DesignIntelligencePanel:LiveWorkspacePanel','if(!_force&&key==_key)return','Take(1001)','NOT CHECKED','STALE','JewelleryGeometryInspector.Inspect','SmartComponentHost.Read','PARTIAL','No clean-result claim','Key(document)!=key','No complete-result claim')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs','typeof(DesignIntelligencePanel)')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/MasterDesignStudioPanel.cs','typeof(DesignIntelligencePanel)')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs','typeof(DesignIntelligencePanel)')
has('tests/JJ.JewelCad.Domain.Tests/DesignAnalyticsSummaryTests.cs','UnknownsStayUnknown','PartialScopePreserved','DuplicateObjectIdsRefused','CountsObservedTypes')
print('PASS: Phase61 bounded read-only metrics/reused inspection source guards. NOT runtime dashboard, component fit or AI evidence.')
