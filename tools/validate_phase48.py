#!/usr/bin/env python3
"""Partial Phase48 source checks. Not a C# build or Rhino runtime test."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def has(path,*terms):
 text=(r/path).read_text()
 for term in terms:assert term in text,(path,term)
has('src/Core/JJ.JewelCad.Domain/BraceletStudio/BraceletDesignSession.cs','WristwearPersistence.Serialize','WristwearPersistence.Deserialize','component.WithConfiguration','expected!=Revision','_undo.Count>32','CheckBaseline','Not Rhino undo')
has('src/Core/JJ.JewelCad.Domain/Wristwear/WristwearConfigurations.cs','wristwear.bracelet.nonfinite','wristwear.kada.nonfinite','Math.Floor(Sizing.LengthMillimeters / EffectivePitch) * RowsResolved > MaximumUnits')
has('src/Core/JJ.JewelCad.Domain/Wristwear/WristwearSizingValidator.cs','Guard.IsFiniteValue(hingeAlignmentToleranceMillimeters)','Guard.IsFiniteValue(claspAlignmentToleranceMillimeters)')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Commands/JJBraceletStudioCommand.cs','JJBRACELETSTUDIO','NativeWristwearTool.Run','NativeBraceletTool.Run','RuntimeSerialNumber')
has('tests/JJ.JewelCad.Domain.Tests/BraceletStudioTests.cs','EditUndoRedoPreserveIdentity','MultiRowCapCannotSilentlyTruncate','SourceChangeRefused')
print('PASS: Phase48 partial source guards; existing engines/persistence reused. NOT VERIFIED: compilation, C# tests, Rhino generation, relationships, AI, fit/mechanics. Phase48 incomplete.')
