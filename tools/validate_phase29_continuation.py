#!/usr/bin/env python3
"""Source regression gate only: no compilation, executed C# tests or host evidence."""
from pathlib import Path
import re
import xml.etree.ElementTree as E
r = Path(__file__).resolve().parents[1]
def read(p): return (r/p).read_text()
host = 'src/Rhino/JJ.JewelCad.RhinoPlugin/'
app = 'src/Core/JJ.JewelCad.Application/Cad/'
catalog = read(app+'NativeCadCommandCatalog.cs')
dispatch = read(host+'Workspace/NativeCadCommandDispatcher.cs')
ids = re.findall(r'new NativeCadCommandDefinition\(NativeCadCommandId\.(\w+)', catalog)
handlers = re.findall(r'\[NativeCadCommandId\.(\w+)\] =', dispatch)
assert len(ids) == len(set(ids)) == 28 and sorted(ids) == sorted(handlers)
ui = read(host+'Workspace/NativeWristwearTool.cs')
assert ui.index('review.ShowModal') < ui.index('RandomNumberGenerator.GetBytes') < ui.index('ExecuteNativeWristwear')
for token in ['UnitSystem.Millimeters', 'WorkspaceRevision(document) != revision', 'Guid.NewGuid()', 'Compile(new string', 'AbortButton']:
    assert token in ui
assert 'RunScript' not in ui and 'Brep.Create' not in ui
service = read(host+'RhinoWristwearCommandService.cs')
for token in ['approval.document.mismatch', 'wristwear.design.exists', 'wristwear.component.missing', 'BeginUndoRecord', 'RollBackStaged']:
    assert token in service
layout = read('src/Core/JJ.JewelCad.Domain/Settings/ProngLayoutResolver.cs')
assert 'ProngLayout.SixSidePairs' in layout and 'configuration.Validate()' in layout
assert '(RhinoProngLayout)value.Layout' in read(app+'SettingContractMapper.cs')
assert '(ProngLayout)wire.Layout' in read(host+'RhinoSettingGeometryEngine.cs')
persist = read('src/Core/JJ.JewelCad.Domain/Settings/SettingPersistence.cs')
assert 'jjjcad-setting/2' in persist and 'config.layout' in persist and 'ProngLayout.Uniform' in persist
scope = read('src/Core/JJ.JewelCad.Domain/AiDesign/JewelleryScopedEdit.cs')
for token in ['AffectedComponentIds', 'PreservedComponentIds', 'ChangedFields', 'ValidateScope(before', 'no dimensional or material change']:
    assert token in scope
rui = E.parse(r/host/'Resources/JJ-JEWEL-CAD.rui').getroot()
scripts = {e.text for e in rui.findall('.//script')}
loader = read(host+'Commands/JJLoadToolsCommand.cs')
allowed = set(re.findall(r'"(! _JJ[A-Z]+)"', loader))
assert scripts == allowed and len(scripts) == 32
print('PASS: 28 catalog/dispatcher handlers; 32 fixed allowlisted RUI routes; reviewed mm-only wristwear adapters; explicit side-prong layout mapping/persistence; scoped dependency plan source guards.')
print('NOT VERIFIED: C# compilation/tests, real geometry, UI/undo/rollback, connected ring, scoped AI execution or manufacturing readiness.')
