#!/usr/bin/env python3
"""Partial Phase50 SOURCE guards only. No provider/Rhino/runtime acceptance."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def has(path,*terms):
 s=(r/path).read_text()
 for t in terms:assert t in s,(path,t)
has('src/AI/JJ.JewelCad.AI/JewelleryOperationPlanner.cs','operations.Count>32','!capability.HostAvailable','NativeToolProposal.Parse','Unreviewed design assumptions','Cyclic or unresolved','ThrowIfCancellationRequested','Multi-step execution/rollback is not implemented')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/NativeToolProposalExecutor.cs','new JewelleryOperationPlanner','!route.CanEnterLocalReview','ContextValid()','assumptions.Checked == true')
has('src/AI/JJ.JewelCad.AI/NativeToolProposal.cs','ValidatePattern(proposal.Read<NativePatternParameters>())','parameters.Validate(); return parameters;')
has('tests/JJ.JewelCad.Customer.Tests/JewelleryOperationPlannerTests.cs','TopologicalOrder','UnknownsBlock','UnavailableEngineRefused','CancellationObserved','BadTypedParametersRefused')
print('PASS: Phase50 partial capability routing/dependency source guards. NOT VERIFIED: compilation/tests, providers, AI-to-Rhino, durable memory, full orchestration or geometry correctness.')
