#!/usr/bin/env python3
"""Source contracts, not native command or geometry runtime tests."""
from pathlib import Path
r = Path(__file__).resolve().parents[1]
registry = (r/'src/Core/JJ.JewelCad.Contracts/Cad/NativeRingCommandRegistry.cs').read_text()
ui = (r/'src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/NativeRingTool.cs').read_text()
plugin = (r/'src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs').read_text()
service = (r/'src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoJewelleryCommandService.cs').read_text()
commands = (r/'src/Rhino/JJ.JewelCad.RhinoPlugin/Commands/JJRingCommands.cs').read_text()
ai = (r/'src/AI/JJ.JewelCad.AI/JewelleryShankCommandCompiler.cs').read_text()
assert registry.count('new NativeRingCommandDefinition(') == 4
assert 'Unsupported native ring command.' in registry and 'request.Validate()' in registry
assert 'NativeRingCommandRegistry.Compile' in ui and 'NativeRingCommandRegistry.Compile' in ai
assert 'CompileShankOnly' in ai and 'ExecuteNativeRing' not in ai
assert ui.index('review.ShowModal') < ui.index('RandomNumberGenerator.GetBytes') < ui.index('plugin.ExecuteNativeRing')
assert 'WorkspaceRevision(document) != revision' in ui and 'RhinoDoc.ActiveDoc?.RuntimeSerialNumber' in ui
assert 'No values were clamped' in ui
assert 'TryReadNativeRing' in ui and 'GeometryBase.GeometryEquals' in service
assert 'request.Payload.ValidateForOperation(request.Operation)' in plugin
assert 'cancellationToken.ThrowIfCancellationRequested()' in plugin
assert 'BeginUndoRecord' in service and 'EndUndoRecord' in service
for name in ('JJFLATSHANK', 'JJROUNDEDSHANK', 'JJTAPEREDPROFILE', 'JJEDITRING'):
    assert name in commands
assert 'RunScript' not in ui and 'Brep.Create' not in ui  # existing engines only
print('PASS: Phase29 source contracts: 4 registered native ring routes, typed compiler shared by manual/AI shank adapter, explicit review, stale guard, managed recipe guard, cancellation entry and existing undo reuse.')
print('NOT VERIFIED: C# compile/tests, dialogs, actual host execution, undo/rollback, AI approval bridge or geometry.')
