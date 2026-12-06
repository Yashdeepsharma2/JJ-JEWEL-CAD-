#!/usr/bin/env python3
"""Image-to-CAD source guards, NOT executable C# or live provider/Rhino tests."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def require(path,tokens):
    s=(r/path).read_text()
    for token in tokens:assert token in s,f'{path}: missing {token}'
require('src/AI/JJ.JewelCad.AI/JewelleryVision.cs',[
    'normalizedPng.Length>2*1024*1024','4*1024*1024','images.Count is <1 or >3',
    'JewelleryReferenceView','Image exceeds4096','PNG signature mismatch',
    'Duplicate/unknown vision field','unverified estimates','BuildContent','WebP decoding is not enabled'])
require('src/AI/JJ.JewelCad.AI/JewelleryProposalService.cs',[
    'provider.VisionEnabled','provider.VisionDocumentationUrl','AnalyzeImagesAsync',
    'JewelleryVisionJson.BuildContent','Missing critical dimensions','JewelleryVisionJson.Parse'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/VisionWorkshopControls.cs',[
    'File.OpenRead(path)','JewelleryImageHeader.Inspect','new Bitmap(input)','decoded.Save(output,ImageFormat.Png)',
    '_preview.AllowDrop=true','u.IsFile&&!u.IsUnc','_request?.Cancel()',
    'No CAD created','candidate.UnsupportedFeatures.Length>0','candidate.Questions.Length>0',
    'doc.RuntimeSerialNumber!=_document','WorkspaceRevision(doc)!=_revision','_consent.Checked!=true',
    'Correct every critical dimension','Final native geometry review'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs',[
    'VisionWorkshopControls(layout','_vision?.Dispose()','AdoptVisionProposal',
    '_toolTargets=Array.Empty<Guid>()','NativeToolProposalExecutor.Review'])
print('PASS: Phase33 bounded decode/PNG references, explicit documented capability+consent, strict analysis/typed candidate, corrections and local approval/revision wiring source guards.')
print('NOT VERIFIED: C# builds/tests, native decoder/Eto/drag-drop, live vision provider, Rhino geometry/undo/reopen or complete image-to-jewellery reconstruction.')
