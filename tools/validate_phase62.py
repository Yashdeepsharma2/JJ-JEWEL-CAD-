#!/usr/bin/env python3
"""Bounded active-document search SOURCE checks, never Rhino/runtime acceptance."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def has(path,*tokens):
    text=(root/path).read_text()
    for token in tokens:assert token in text,(path,token)
has('src/Core/JJ.JewelCad.Domain/Search/DocumentObjectSearch.cs','Take(2001)','Wrong/stale document index','ThrowIfCancellationRequested','Unsupported or ambiguous search','No jewellery shape/material/physical-fit inference','no ignored query text')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/DocumentObjectSearchPanel.cs','Take(2001)','SmartComponentHost.Read','_index.Find','_key!=Key(doc)','o.Select(true)','ZoomBoundingBox','Deleted result','protected; no selection changed','STALE')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs','typeof(DocumentObjectSearchPanel)')
has('tests/JJ.JewelCad.Domain.Tests/DocumentObjectSearchTests.cs','UnsupportedShapeIntentRefused','StaleRevisionRefused','LayerMatchIsExact','UnvalidatedCategoryRefused','CancellationRefused')
print('PASS: Phase62 bounded local search/index/navigation SOURCE guards. NOT Rhino runtime or complete semantic search acceptance.')
