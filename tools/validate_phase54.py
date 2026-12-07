#!/usr/bin/env python3
"""Partial Phase54 dimensional source guards, not solved geometry or runtime proof."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def has(path,*terms):
 t=(r/path).read_text()
 for term in terms:assert term in t,(path,term)
has('src/Core/JJ.JewelCad.Domain/Constraints/DimensionalConstraintReview.cs','DimensionRuleStatus.Unresolved','DimensionRuleStatus.Conflicting','precision.Tolerance.Millimeters','ParametricDesignModel.Restore','source.Revision!=expectedRevision','candidate.TrySetValue','Nothing' if False else 'nothing was relaxed')
has('src/Core/JJ.JewelCad.Domain/ParametricDesignModel.cs','ParameterFormulaKind.RadiusFromDiameter => 0.5d','Length.Multiply(source, factor)')
has('src/Core/JJ.JewelCad.Domain/ParametricParameterDefinition.cs','ParameterFormulaKind.RadiusFromDiameter or ParameterFormulaKind.DiameterFromRadius')
has('tests/JJ.JewelCad.Domain.Tests/DimensionalConstraintReviewTests.cs','EquivalentUnits','ContradictoryFixedValues','MissingDimensionsNotInvented','DerivationUsesExistingGraph','ProtectedConstraintViolatesWithoutChangingOriginal')
print('PASS: Phase54 partial scalar-rule/dependency source guards. NOT VERIFIED: C# tests/build, Rhino geometry constraints, collisions, live updates, AI or persistence. Not a general geometric solver.')
