#!/usr/bin/env python3
"""Selected-stone setting SOURCE checks only; no C# / Rhino execution."""
from pathlib import Path
r = Path(__file__).resolve().parents[1]
app = r/'src/Core/JJ.JewelCad.Application/Cad'
host = r/'src/Rhino/JJ.JewelCad.RhinoPlugin'
prong = (app/'NativeProngCommandCompiler.cs').read_text()
bezel = (app/'NativeBezelCommandCompiler.cs').read_text()
mapper = (app/'SettingContractMapper.cs').read_text()
client = (r/'src/Infrastructure/JJ.JewelCad.Infrastructure/Http/NamedPipeRhinoClient.Setting.cs').read_text()
ui = (host/'Workspace/NativeProngTool.cs').read_text()
stone = (host/'RhinoGemstoneCommandService.cs').read_text()
build = (host/'RhinoGemstoneGeometryEngine.cs').read_text()
for source in (prong, bezel):
    assert 'stone.Validate()' in source and 'SettingStoneReference.FromGemstone(stone)' in source
    assert 'payload.Validate()' in source and 'SettingContractMapper.ToContract' in source
assert 'new RhinoSettingParameters(' in mapper and 'new RhinoSettingParameters(' not in client
assert 'SettingContractMapper.ToContract(definition)' in client
assert 'UnitSystem.Millimeters' in ui and 'selected.Length != 1' in ui
assert ui.index('review.ShowModal') < ui.index('RandomNumberGenerator.GetBytes') < ui.index('plugin.ExecuteNativeSetting')
assert 'WorkspaceRevision(document) != revision' in ui
assert 'GeometryBase.GeometryEquals' in stone and 'TryReadParameters(item' in stone
assert 'GemstoneBuildResult : IDisposable' in build and 'Dispose() => Brep.Dispose()' in build
assert 'RunScript' not in ui and 'Brep.Create' not in ui
assert 'count is not (4 or 6 or 8)' in prong
assert 'BezelStyle.Full' in bezel
catalog = (app/'NativeCadCommandCatalog.cs').read_text()
dispatcher = (host/'Workspace/NativeCadCommandDispatcher.cs').read_text()
import re
ids = re.findall(r'new NativeCadCommandDefinition\(NativeCadCommandId\.(\w+)', catalog)
handlers = re.findall(r'\[NativeCadCommandId\.(\w+)\] =', dispatcher)
assert len(ids) == 28 and len(set(ids)) == 28 and sorted(ids) == sorted(handlers)
assert 'UnavailableReason' in dispatcher and 'NativeCadCommandDispatcher.Run' in (host/'Workspace/WorkspacePanels.cs').read_text()
print('PASS: selected-stone native prong/bezel source contracts, verified recipe guard, mm gating, shared mapper, explicit approval/stale checks and owned Brep disposal.')
print('NOT VERIFIED: C# compile/tests, UI, Rhino output/clearance, transforms, undo, cancellation or connected ring assembly.')
