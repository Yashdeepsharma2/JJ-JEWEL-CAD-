#!/usr/bin/env python3
"""Partial Phase47 source guards only, not runtime acceptance."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def has(path,*terms):
 s=(r/path).read_text()
 for t in terms:assert t in s,(path,t)
has('src/Core/JJ.JewelCad.Domain/Ornaments/OrnamentConfigurations.cs','ornament.necklace.nonfinite','ornament.necklace.count_limit','no silent chain truncation')
has('src/Core/JJ.JewelCad.Domain/Ornaments/NecklaceGenerator.cs','ornament.necklace.clasp_placement_unimplemented','no repeated clasps generated')
has('src/Core/JJ.JewelCad.Domain/NecklaceStudio/NecklaceSpecification.cs','Chain.WithConfiguration','Stale necklace revision','new NecklaceGenerator().GenerateInstanced')
has('tests/JJ.JewelCad.Domain.Tests/NecklaceStudioTests.cs','NonfiniteLengthRefused','OverBudgetChainNotSilentlyShortened')
print('PASS: Phase47 partial source guards. NOT VERIFIED: compilation/tests, geometry fit/interlocking, persistence, UI, AI or Rhino execution. Phase47 incomplete.')
