#!/usr/bin/env python3
"""Source checks only. Does not compile C# or run the Rhino geometry kernel."""
from pathlib import Path
r = Path(__file__).resolve().parents[1]
compiler = (r/'src/Core/JJ.JewelCad.Application/Cad/NativeGemstoneCommandCompiler.cs').read_text()
tool = (r/'src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/NativeGemstoneTool.cs').read_text()
plugin = (r/'src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs').read_text()
command = (r/'src/Rhino/JJ.JewelCad.RhinoPlugin/Commands/JJGemstoneCommand.cs').read_text()
panel = (r/'src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/WorkspacePanels.cs').read_text()
assert 'jj.gemstone.create.v1' in compiler and 'GemstoneDefinition.Create' in compiler
assert 'Enum.Parse(typeof(GemstoneShape), shape.ToString())' in compiler  # enum ordinals differ
assert 's != RhinoGemstoneShapeKind.Custom' in compiler
assert 'definition.Validate()' in compiler and 'wire.Validate()' in compiler
assert 'height' in compiler and 'proportions.TotalDepthPercentage' in compiler
assert tool.index('review.ShowModal') < tool.index('RandomNumberGenerator.GetBytes') < tool.index('plugin.ExecuteNativeGemstone')
assert 'WorkspaceRevision(document) != revision' in tool
assert 'RhinoDoc.ActiveDoc?.RuntimeSerialNumber' in tool
assert 'AbortButton = reject' in tool and 'DefaultButton = approve' not in tool
assert 'request.Payload.ValidateForOperation(request.Operation)' in plugin
assert 'GetRequiredService<RhinoGemstoneCommandService>().Execute' in plugin
dispatcher = (r/'src/Rhino/JJ.JewelCad.RhinoPlugin')/'Workspace/NativeCadCommandDispatcher.cs'
assert 'JJGEMSTONE' in command and 'NativeCadCommandDispatcher.Run' in panel
assert 'NativeGemstoneTool.Run(doc)' in dispatcher.read_text()
assert 'result.ComponentId' not in tool  # gemstone result does not expose this ring-result property
assert 'RunScript' not in tool and 'Brep.Create' not in tool
print('PASS: native gemstone source routes, shape-name mapping, existing domain/host validation, derived height, approval order and stale guard.')
print('NOT VERIFIED: C# compiler, shape/cut topology, modal UI, real Rhino geometry, cancellation/undo, provider integration.')
