#!/usr/bin/env python3
"""Phase55 bounded source guards; no runtime geometry or structural certification."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def has(path,*terms):
 t=(r/path).read_text()
 for term in terms:assert term in t,(path,term)
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/JewelleryGeometryInspector.cs','Intersection.CurveSelf','using var self','curve.SpanCount<=4096','brep.SolidOrientation','x.Max.X+tolerance<y.Min.X','ThrowIfCancellationRequested','coverage.tolerances','ModelAngleToleranceRadians')
has('src/Core/JJ.JewelCad.Domain/Inspection/JewelleryInspection.cs','p.Method==f.Method','Except(incomplete)')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Commands/JJGeometryInspectionCommand.cs','JewelleryGeometryInspector.Inspect','not comprehensive','Read-only inspection')
has('tests/JJ.JewelCad.Domain.Tests/InspectionEvidenceRegressionTests.cs','ChangedMethodCannotProveRepair','MixedCompletedAndFailedNotCleared')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/NativeOrientationRepair.cs','brep.SolidOrientation!=BrepSolidOrientation.Inward','StartsWith("JJ.JewelCad."','ReplacementId=objectId','Original=brep.DuplicateBrep()','output.Flip()','output.SolidOrientation!=BrepSolidOrientation.Outward','NativeFinishingReview.ReviewAndCommit')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/JewelleryInspectorControls.cs','finding.Code!="brep.orientation"','NativeOrientationRepair.Review','if(repaired)Inspect(true)')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/JewelleryGeometryInspector.cs','GetNextDiscontinuity(Continuity.G1_continuous','discontinuities>=128','separation.envelope_lower_bound','NOT exact surface clearance')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/NativePreparedGeometry.cs','void WriteReceipt(Guid objectId)','Smart.ExecutionHistory.v1','WriteReceipt(target.Id)','WriteReceipt(id)','NOT whole-transaction/undo completion')
has('src/AI/JJ.JewelCad.AI/CadExecutionReceipt.cs','while(history.Count>8)','text.Length>32000','!r.GeometryMatchesPrepared')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/NativeOrientationRepair.cs','ReviewPlanarCap','CapPlanarHoles(doc.ModelAbsoluteTolerance)','CountNonManifoldEdges(capped)!=0','ALL eligible openings')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/JewelleryGeometryInspector.cs','TryGetSphere(out var sphereA','SphericalSolidClearance.Evaluate','clearance.spherical_solids')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Commands/JJMultiEnginePlanCommand.cs','JJMULTIENGINEPLAN','NativeProposalTool.OriginalMotif,NativeProposalTool.Connector','!route.CanEnterLocalReview','NativeFinishingReview.ReviewAndCommit','Duplicate output geometry')
has('tests/JJ.JewelCad.Domain.Tests/SphericalSolidClearanceTests.cs','ContainmentIsZeroSolidSeparation','ConcentricBallsOverlap','TangencyWithinTolerance')
print('PASS: Phase55 partial read-only inspection/evidence SOURCE guards. NOT VERIFIED: Rhino API runtime, C# tests/build, repairs, continuity/collision completeness, diagnosis overlays or structural integrity.')
