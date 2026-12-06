#!/usr/bin/env python3
"""Inspector source guards, not a .NET/Rhino/provider runtime test."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def require(path,tokens):
    s=(r/path).read_text()
    for t in tokens:assert t in s,f'{path}: missing {t}'
require('src/Core/JJ.JewelCad.Domain/Inspection/JewelleryInspection.cs',[
    'NotEvaluated','UserPreference','Finding lies outside inspection boundary','not a manufacturing defect',
    'ResolvedByRepeatedCheck','NoLongerReportedUnconfirmed','same document/object boundary'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/JewelleryGeometryInspector.cs',[
    'targets.Count is <1 or >64','GeometryBase.GeometryEquals','Intersection.BrepBrep',
    'CountNakedEdges(brep)','CountNonManifoldEdges(brep)','VolumeMassProperties.Compute',
    'Curve.GetLength()','RhinoMeshPreparationService','"inspected mesh"',
    'checks>256','coverage.jewellery','WorkspaceRevision(doc)!=revision'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/JewelleryInspectorControls.cs',[
    'UnselectAll','ZoomBoundingBox','Explicit finding-only consent required',
    'UNVERIFIED AI COMMENTARY','ScopedDesignEditingHost.Review','if(result==Rhino.Commands.Result.Success)Inspect(true)',
    'JewelleryInspectionComparison.Compare','No parameter/value is inferred from an AI opinion'])
require('src/AI/JJ.JewelCad.AI/InspectionExplanation.cs',[
    'v.Any(char.IsDigit)','Duplicate/unknown explanation field'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoValidationCommandService.cs',[
    'Component validation requires explicit target IDs','No geometry was inspected','scopedObjects'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs',[
    'new JewelleryInspectorControls','_inspector?.Dispose()'])
print('PASS: Phase35 deterministic read-only health/measurement/pair source probes, preference separation, local viewport navigation, consented commentary, scoped review and honest reinspection comparison wiring.')
print('NOT VERIFIED: .NET builds/tests, real Rhino diagnostics/measurement accuracy/inspection scenarios, provider commentary, geometry correction/undo/recovery or full jewellery/manufacturing coverage.')
