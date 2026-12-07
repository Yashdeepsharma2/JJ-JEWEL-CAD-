#!/usr/bin/env python3
"""Knowledge graph source guards, not runtime or full relationship acceptance."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def has(path,*tokens):
    s=(root/path).read_text()
    for token in tokens:assert token in s,(path,token)
has('src/Core/JJ.JewelCad.Domain/Knowledge/DesignKnowledgeGraph.cs','Take(1001)','Missing or ambiguous','Duplicate instance identity','KnowledgeEvidence.RhinoLayerReference','Wrong/stale graph','ThrowIfCancellationRequested','depth>32')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/DesignKnowledgePanel.cs','SmartComponentHost.Read','layer.Id','obj.Select(true)','Key(doc)!=key','STALE','_graph!.Traverse','invalid Smart records')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs','typeof(DesignKnowledgePanel)')
has('tests/JJ.JewelCad.Domain.Tests/DesignKnowledgeGraphTests.cs','DuplicateInstanceNotResolved','MissingInstanceNotFabricated','CyclesTerminateWithoutClaimingValidAssembly','TraversalDirection')
print('PASS: Phase63 bounded evidence graph/query/native-reference SOURCE guards. NOT real Rhino or full knowledge engine verification.')
