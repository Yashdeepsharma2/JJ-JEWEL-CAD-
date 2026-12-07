#!/usr/bin/env python3
"""Saved-file comparison source guards, no executed geometry/version acceptance."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def has(path,*tokens):
    s=(root/path).read_text()
    for token in tokens:assert token in s,(path,token)
has('src/Core/JJ.JewelCad.Domain/Revisions/VersionObjectComparison.cs','Take(1001)','common.SetEquals','no guessed correspondence','ThrowIfCancellationRequested','GeometryRepresentationChanged')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/NativeVersionComparison.cs','File3dm.Read','GeometryBase.GeometryEquals','FileShare.Read','SHA256.HashData','Hash(beforeStream)!=beforeHash','ModelUnitSystem!=','delta>tolerance','significance within document tolerance is UNRESOLVED','NOT compared')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/VersionComparisonControls.cs','OpenFileDialog','NativeVersionComparison.Compare','No complete-result or restore claim')
has('tests/JJ.JewelCad.Domain.Tests/VersionObjectComparisonTests.cs','AddedRemovedStableIds','MissingEvidenceRefused','RepresentationChangeNotToleranceClaim','CancellationStopsClassification')
print('PASS: Phase66 stable-ID/saved-native-archive comparison SOURCE guards; NOT genuine geometry comparison/runtime/restore evidence.')
