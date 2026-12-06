#!/usr/bin/env python3
"""Optimization source guard only; no C# builds/tests, real metrics or manufacturing acceptance."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def require(path,tokens):
    s=(r/path).read_text()
    for t in tokens:assert t in s,f'{path}: missing {t}'
require('src/Core/JJ.JewelCad.Domain/Optimization/ParametricOptimization.cs',[
    'WeightEstimator.EstimateComponent','FromDocumentUnits','volume*s*s*s','area*s*s',
    'samples is <2 or >17','fixedNames.Contains(parameter)',
    'fraction>request.MaximumReductionFraction','cancellationToken.ThrowIfCancellationRequested()',
    'OrderBy(a=>a.Metrics.VolumeMm3)','OptimizationEnvelopeConstraints','request.Envelope.Allows(candidate)','no global optimum','explicitly configured density/material'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/RhinoOptimizationMetrics.cs',[
    '!solid.IsValid','!solid.IsSolid','BrepSolidOrientation.Outward','RhinoMath.UnitScale',
    'VolumeMassProperties.Compute','AreaMassProperties.Compute','Unsupported/custom/unknown'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/JewelleryOptimizerControls.cs',[
    'GeometryBase.GeometryEquals','spec.Envelope.Allows(metrics)','_confirmed.CheckedChanged','_aiConsent.CheckedChanged','MaterialValueConfidence.UserProvidedUnverified','Protected(string name)',
    'No physical material inferred','AsyncInvoke','token.Register','PrepareOptimizationGeometry',
    'ScalarJewelleryOptimizer.SearchAsync','ScopedDesignEditingHost.Review','POST-COMMIT ACTUAL REINSPECTION',
    'Geometry committed, but post-commit','Propose original scalar restore','saved.AfterRevision',
    'No object IDs, geometry, recipe or material source text sent'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs',[
    'new JewelleryOptimizerControls','_optimizer?.Dispose()'])
require('src/Core/JJ.JewelCad.Domain/Manufacturing/JewelleryMaterial.cs',[
    'UserProvidedUnverified = 3','not a supplier certificate'])
require('src/Core/JJ.JewelCad.Domain/Optimization/MultiParameterOptimization.cs',[
    'evaluationBudget is <1 or >256','Complete Cartesian grid exceeds budget','Dominates',
    'CheckMeasured(evidence.MeasuredMinimumWallMm','CheckMeasured(evidence.MeasuredMinimumClearanceMm',
    'nominal recipe values are not a substitute','token.ThrowIfCancellationRequested()'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AssemblyOptimizerControls.cs',[
    'GeometryBase.GeometryEquals(actualMetal','GeometryBase.GeometryEquals(actualStone',
    'MultiParameterJewelleryOptimizer.SearchAsync','NativeRingAssemblyTool.Run',
    'WorkspaceRevision(doc)!=_revision','_consent.Checked!=true','minimumMeasuredWallMm:Optional'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/RhinoAssemblyOptimization.cs',[
    'RhinoRingAssemblyGeometry.Build','Measure(document,geometry.Metal)','metal,null,null'])
require('src/Core/JJ.JewelCad.Domain/AiDesign/JewelleryScopedEdit.cs',[
    'ShankAndSetting => new[] { "shank", "setting" }',
    'ShankAndSetting => new[] { "ShankWidthMm", "ShankThicknessMm", "TaperRatio", "ProngDiameterMm"'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/RhinoEngineeringProbes.cs',[
    'CancellationToken token','IsPointOnFace','stone.ClosestPoint','Intersection.CurveBrep',
    'IsPointInside','processed++>=64','NOT EVALUATED and fail closed'])
require('src/Core/JJ.JewelCad.Domain/Optimization/SettingFamilyOptimization.cs',[
    'case BezelSettingConfiguration','case ChannelSettingConfiguration','case PaveSettingConfiguration',
    'configuration.Validate()','original.WithConfiguration','no fallback family'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/SettingOptimizationHost.cs',[
    'SHA256.HashData','ParameterFingerprint','GeometryBase.GeometryEquals',
    'indexes.Add(index)','SettingDefinition.Restore','finally{foreach(var part in parts)',
    'Sum-of-parts, not union volume'])
require('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/SettingOptimizerControls.cs',[
    'OptimizationAxisInput.Parse','SettingFamilyOptimization.Apply','Current(capture)',
    'NativeHostPreviewApproval.Review','RhinoSettingOperationKind.RegenerateSetting',
    'ExecuteNativeSetting','ACTUAL POST-COMMIT INSPECTION','metrics!=alternative.Evidence.Metrics'])
require('src/Core/JJ.JewelCad.Domain/Optimization/OptimizationAxisInput.cs',[
    'text.Length>4096','lines.Length is <1 or >6','samples.Length is <1 or >17',
    'InvariantCulture','Duplicate search axis'])
print('PASS: Phase36 bounded scalar/Pareto-search, combined-scope, setting-family and bounded non-global engineering-probe source, actual-Rhino metric adapters, explicit unverified density reuse, detached comparisons, consented commentary and reviewed apply/restore/reinspection wiring.')
print('NOT VERIFIED: .NET builds/tests, measured Rhino metrics, optimizer on real rings/settings, viewport/approval/restore/undo, live AI or manufacturing/structural/visual suitability.')
