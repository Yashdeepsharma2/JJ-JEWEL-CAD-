#!/usr/bin/env python3
"""Bounded source and generated RUI checks; NOT Rhino runtime acceptance."""
from pathlib import Path
import xml.etree.ElementTree as E
import re
r=Path(__file__).resolve().parents[1]; host=r/'src/Rhino/JJ.JewelCad.RhinoPlugin'
rui=E.parse(host/'Resources/JJ-JEWEL-CAD.rui').getroot()
commands=set(re.findall(r'EnglishName => "([A-Z]+)"', '\n'.join(p.read_text() for p in (host/'Commands').glob('*.cs'))))
scripts=[e.text for e in rui.findall('.//script')]
assert len(scripts)==40 and len(set(scripts))==40
assert all(s.startswith('! _JJ') and s[3:] in commands for s in scripts)
macros={e.attrib['guid'] for e in rui.findall('./macros/macro_item')}
for element in rui.findall('.//macro_id')+rui.findall('.//left_macro_id'): assert element.text in macros
assert len(rui.findall('./menus/menu/menu'))==19
assert len(rui.findall('./tool_bars/tool_bar/tool_bar_item'))==40
pose=(host/'Workspace/ManagedGemstonePose.cs').read_text()
edit=(host/'Workspace/NativeGemstoneEditTool.cs').read_text()
service=(host/'RhinoGemstoneCommandService.cs').read_text()
assert 'HasSettingDependencies' in edit and 'HasSettingDependencies' in service
assert 'WorkspaceRevision(document) != revision' in edit and 'PARTIAL FAILURE' in edit
assert 'Replace(objectId, priorGeometry, false)' in edit
assert 'BeginUndoRecord' in edit and 'EndUndoRecord' in edit
assert 'GemstonePose.v1' in pose and 'pose.Validate()' in pose
assert 'preserved = existing[0].Attributes.Duplicate()' in service
assert 'ManagedGemstonePose.Apply(build.Brep, document, pose)' in service
assert 'RunScript' not in edit
loader=(host/'Commands/JJLoadToolsCommand.cs').read_text()
assert 'DtdProcessing.Prohibit' in loader and 'allowed.Contains(s.Value)' in loader and 'ToolbarFiles.Open(path)' in loader
print('PASS: 40 original RUI menu/toolbar routes resolve to native commands; bounded gemstone edit/pose and rollback/dependency/source guards present.')
print('NOT VERIFIED: RUI appearance/docking, C# compilation, Rhino edits/rollback, AI execution or connected assembly.')
