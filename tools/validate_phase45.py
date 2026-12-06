#!/usr/bin/env python3
"""Phase45 partial source guard, not C#/Rhino acceptance."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def require(path,*terms):
 text=(r/path).read_text()
 for term in terms:assert term in text,(path,term)
require('src/Core/JJ.JewelCad.Domain/RingStudio/RingSpecification.cs','RingDesignParameters','expectedRevision!=Revision','ReadOnlyDictionary','AffectedComponents','Parameters.Validate(precision)')
require('src/Core/JJ.JewelCad.Domain/RingStudio/RingSizeStandard.cs','StringComparer.Ordinal','Size label absent','RingSize.InnerCircumference','Source=source')
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Commands/JJRingStudioCommand.cs','JJRINGSTUDIO','NativeRingAssemblyTool.Run','NativeRingTool.Run','RhinoDoc.ActiveDoc','NOT the complete Phase45')
require('tests/JJ.JewelCad.Domain.Tests/RingStudioTests.cs','StaleResizeRefused','RebuildClosure','SizeTablesAreNotInterchangeable','UnknownLabelNotInterpolated')
print('PASS: Phase45 PARTIAL source guards: existing parameter reuse, stable logical identities, stale resize refusal, bounded user standards, existing-tool launcher.')
print('NOT VERIFIED: C# build/tests, Rhino runtime, complete ring generation, persistence/undo, AI provider integration. Phase45 incomplete.')
