#!/usr/bin/env python3
"""Source checks only; no geometric, provider, manufacturing or runtime acceptance."""
from pathlib import Path
import xml.etree.ElementTree as E
r=Path(__file__).resolve().parents[1];h=r/'src/Rhino/JJ.JewelCad.RhinoPlugin'
def require(path,terms):
 text=path.read_text()
 for term in terms:assert term in text,(path,term)
require(r/'src/Core/JJ.JewelCad.Domain/SettingAutomation/SettingAutomationAnalysis.cs',['SchemaVersion=>1','SettingStoneReference.FromGemstone','not independent physical measurements','Explicit count','Explicit wall'])
require(h/'Workspace/IntelligentSettingSession.cs',['TryReadNativeStone','ManagedGemstonePose.TryRead','GeometryBase.GeometryEquals','WorkspaceRevision(_doc)!=_revision','ModelAbsoluteTolerance!=_tolerance','SettingOptimizationHost.Prepare','parameters.Stone.GemstoneId!=Analysis.Stone.Id','Duplicate creation refused','RandomNumberGenerator.GetBytes(32)','ExecuteNativeSetting'])
require(h/'Workspace/IntelligentSettingPanel.cs',['new BezelParameterDialog','new ProngParameterDialog','_approve.Checked==true','_preview.Show()','NOT established','typeof(PatternDesignerPanel)','typeof(DecorationDesignerPanel)'])
require(h/'RhinoSettingCommandService.cs',['using var ownedParts','part.Mesh.Dispose(); part.Brep.Dispose();'])
require(h/'Workspace/AiWorkshopPanel.cs',['Advanced AI setting planning is not connected'])
require(h/'JJJewelCadPlugin.cs',['typeof(IntelligentSettingPanel)'])
assert '! _JJINTELLIGENTSETTING' in [e.text for e in E.parse(h/'Resources/JJ-JEWEL-CAD.rui').findall('.//script')]
require(h/'Workspace/NativeSettingEditTool.cs',['SettingParameterEdit.Apply','SettingOptimizationHost.Capture','NativeHostPreviewApproval.Review','RegenerateSetting'])
require(h/'Workspace/SettingOptimizationHost.cs',['TryReadNativeStone','DiffersFrom(SettingStoneReference.FromGemstone','Explicit recreation/migration review required'])
require(r/'src/Core/JJ.JewelCad.Domain/Settings/SettingStoneReference.cs',['PavilionDepthPercentage + definition.CutParameters.GirdleThicknessPercentage / 2d','PavilionDepthMillimeters != other.PavilionDepthMillimeters'])
require(r/'src/Core/JJ.JewelCad.Domain/Settings/ChannelSettingGenerator.cs',['configuration.StoneCount','Positions are layout proposals'])
assert 'var available = 12d' not in (r/'src/Core/JJ.JewelCad.Domain/Settings/ChannelSettingGenerator.cs').read_text()
require(r/'src/Core/JJ.JewelCad.Domain/Settings/SettingPersistence.cs',['config.stoneCount','ParseInt'])
require(r/'src/Core/JJ.JewelCad.Application/Cad/SettingContractMapper.cs',['value.DecorativeRim, value.StoneCount'])
require(r/'src/Infrastructure/JJ.JewelCad.Infrastructure/Http/NamedPipeRhinoClient.cs',['setting.channel.capability_unverified','No mutation was sent','SupportsExplicitChannelCount(welcome)'])
require(h/'RhinoIpcServer.cs',['SupportsExplicitChannelCount(helloResponse)','No geometry operation dispatched'])
print('PASS: Phase44 managed recipe analysis, reused prong/bezel editors/factory, detached preview, source/revision/tolerance and duplicate guards, existing approved setting executor/relationship persistence, resource ownership and navigation source checks.')
print('NOT VERIFIED: builds/executed C# tests, actual stone/setting fit/collision/contact, prong/bezel/channel/pave/advanced geometry, Smart dependencies, editing/undo/reopen, provider execution or complete historical audit. Final acceptance NOT achieved.')
