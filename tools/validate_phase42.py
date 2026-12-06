#!/usr/bin/env python3
"""Source-only checks. No mathematical or static result is Rhino acceptance."""
from pathlib import Path
import xml.etree.ElementTree as E
r=Path(__file__).resolve().parents[1];h=r/'src/Rhino/JJ.JewelCad.RhinoPlugin'
def require(path,terms):
 text=path.read_text()
 for term in terms:assert term in text,(path,term)
require(r/'src/Core/JJ.JewelCad.Domain/Patterns/JewelleryPatternDefinition.cs',['class JewelleryPatternDefinition','SchemaVersion=>1','OrnamentRepetition.Linear','OrnamentRepetition.Circular','Excluded.Contains','Fraction(','Every instance scale'])
require(h/'Workspace/PatternDesignerSession.cs',['NormalizedLengthParameter','PerpendicularFrameAt','IsPointOnFace','PointFaceRelation.Interior','face.OrientationIsReversed','Transform.Mirror','Transform.PlaneToPlane','GeometryBase.GeometryEquals','exact collision NOT evaluated','footprint','Smart configuration','Pattern.InstanceId','Pattern.Recipe.v1','Repeated apply refused','BeginUndoRecord','EndUndoRecord','PARTIAL/UNCERTAIN','100000'])
require(h/'Workspace/PatternDesignerPanel.cs',['_approval.Checked==true','_preview.Show()','Invalidate()','not live','_applying||_session is null'])
require(h/'Workspace/AiWorkshopPanel.cs',['Natural-language advanced pattern schema/execution not connected yet'])
require(h/'JJJewelCadPlugin.cs',['typeof(PatternDesignerPanel)'])
require(h/'Commands/JJWorkspaceCommands.cs',['"JJPATTERNDESIGNER"'])
assert '! _JJPATTERNDESIGNER' in [e.text for e in E.parse(h/'Resources/JJ-JEWEL-CAD.rui').findall('.//script')]
print('PASS: Phase42 bounded definition/reused array math, detached native copies/guide frames/UV-anchor trim checks, approval/revision/rollback/identity/duplicate-apply source guards and workspace wiring.')
print('NOT VERIFIED: .NET builds/tests, Rhino placement/topology/trim boundaries/persistence/undo, Smart assemblies, settings, live regeneration, exact clearance/collision, AI or image-to-pattern. Full Phase42 acceptance NOT achieved.')
