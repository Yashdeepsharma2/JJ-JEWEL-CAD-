#!/usr/bin/env python3
"""Source safeguards only, not geometry or host acceptance."""
from pathlib import Path
import xml.etree.ElementTree as E
r=Path(__file__).resolve().parents[1];h=r/'src/Rhino/JJ.JewelCad.RhinoPlugin'
def require(path,terms):
 text=path.read_text()
 for term in terms:assert term in text,(path,term)
require(r/'src/Core/JJ.JewelCad.Domain/Decoration/JewelleryDecorationDefinition.cs',['SchemaVersion=>1','JewelleryPatternEngine.Fraction','SpheresOverlap','independently controlled groove depth is unsupported'])
require(h/'Workspace/NativeDecorationBuilder.cs',['Intersection.CurveSelf','NormalizedLengthParameter','new Sphere','Brep.CreatePipe','Surface.CreateExtrusion','CapPlanarHoles','NativeFinishingReview.Valid','CreateBooleanDifference','CreateBooleanUnion','VolumeMassProperties.Compute','repeated insertion refused','draft.ReplacementId','token.ThrowIfCancellationRequested()'])
require(h/'Workspace/SurfaceWorkshopSession.cs',['ProjectDecoration','Curve.ProjectToBrep','Projection completeness','_sources.Add'])
require(h/'Workspace/DecorationDesignerPanel.cs',['NativeFinishingReview.ReviewAndCommit','NativeTextTool.Run','typeof(PatternDesignerPanel)','_approve.Checked!=true','_applying||_doc is null','NOT evaluated'])
require(h/'Workspace/AiWorkshopPanel.cs',['Advanced AI decoration generation/history is not connected'])
require(h/'JJJewelCadPlugin.cs',['typeof(DecorationDesignerPanel)'])
assert '! _JJDECORATION' in [e.text for e in E.parse(h/'Resources/JJ-JEWEL-CAD.rui').findall('.//script')]
print('PASS: Phase43 local typed recipe, reused finishing/text/pattern/surface paths, native curve/sphere/pipe/relief/projection source guards, volume-changing Boolean checks, preview/approval and honest limitations.')
print('NOT VERIFIED: compilation/executed C# tests, actual engraving/text/milgrain/projection/relief, wall/clearance, attachment, undo/reopen, AI or full Phase01–43 audit. Final acceptance NOT achieved.')
