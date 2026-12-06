#!/usr/bin/env python3
"""Partial Phase49 source guards only; no Rhino/.NET runtime acceptance."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def has(path,*terms):
 s=(r/path).read_text()
 for t in terms:assert t in s,(path,t)
has('src/Core/JJ.JewelCad.Domain/DesignWorkspace/JewellerySetSpecification.cs','members.Count>256','Cyclic set hierarchy','Missing hierarchy parent','CheckContext','MissingObjects','Descendants')
p='src/Rhino/JJ.JewelCad.RhinoPlugin/Commands/JJJewelleryWorkspaceCommand.cs'
has(p,'JJJEWELLERYWORKSPACE','RhinoDoc.ActiveDoc','spec.CheckContext','current.IsLocked','BeginUndoRecord','EndUndoRecord','doc.Groups.Add','doc.Groups.Delete','GroupMembers','SetEquals','Approve native design group')
s=(r/p).read_text()
for forbidden in ['Objects.Delete(', 'Objects.Replace(', 'Objects.Transform(', 'CreateBooleanUnion']:
 assert forbidden not in s,forbidden
has('tests/JJ.JewelCad.Domain.Tests/JewellerySetSpecificationTests.cs','DuplicateObjectRefused','CycleRefused','ContextMustMatch','ScopedHierarchyDoesNotAffectUnrelatedDesign')
print('PASS: Phase49 PARTIAL source guards; referenced objects/native group only. NOT VERIFIED: build/tests, native groups/undo/save/reopen, AI, shared parameters, regeneration or full studio.')
