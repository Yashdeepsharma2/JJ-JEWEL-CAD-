#!/usr/bin/env python3
"""Source-only modelling safety checks, NOT geometry/runtime acceptance."""
from pathlib import Path
import xml.etree.ElementTree as E
r=Path(__file__).resolve().parents[1];h=r/'src/Rhino/JJ.JewelCad.RhinoPlugin'
def require(path,terms):
 text=path.read_text()
 for term in terms:assert term in text,(path,term)
require(r/'src/Core/JJ.JewelCad.Domain/Organic/SurfaceWorkshopPlan.cs',['class SurfaceWorkshopPlan','ParsePoints','Wrong ordered target count','Split fraction must be strictly inside'])
require(h/'Workspace/SurfaceWorkshopSession.cs',['RhinoAdvancedGeometryEngine.ToNurbsCurve','SubdPrimitives.Build','SubD.CreateFromMesh','refined.Subdivide(1)','Brep.CreateFromSweep','Brep.CreateFromLoft','RevSurface.Create','Curve.JoinCurves','CurveAt(0).Split','CurveAt(0).Trim','GeometryBase.GeometryEquals','_applied=true','BeginUndoRecord','EndUndoRecord','PARTIAL/UNCERTAIN','NOT evaluated'])
require(h/'Workspace/SurfaceWorkshopPanel.cs',['_approve.Checked==true','_preview.Show()','Invalidate()','REVIEW/REORDER','_applying||_session is null'])
require(h/'RhinoSurfaceCommandService.cs',['Surface continuity NOT EVALUATED','do NOT establish'])
require(h/'RhinoAdvancedGeometryEngine.cs',['curve.Knots[i] = knots[i + 1]'])
require(h/'Workspace/NativeGeometryPreview.cs',['DrawSubDWires'])
assert '! _JJSURFACEWORKSHOP' in [n.text for n in E.parse(h/'Resources/JJ-JEWEL-CAD.rui').findall('.//script')]
print('PASS: Phase41 bounded typed plans, existing NURBS/quad-cage reuse, detached native operations, actual SubD refinement/conversion, approval/staleness/rollback guards and honest continuity refusal source checks.')
print('NOT VERIFIED: C# compilation/tests, Rhino API resolution/geometry/UI/editability/undo, full SubD editing, organic assemblies, seam continuity or natural-language AI modelling. Full Phase41 acceptance NOT achieved.')
