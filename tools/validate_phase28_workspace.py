#!/usr/bin/env python3
"""Source contract checks only: not a compiler, Eto UI test or Rhino runtime verification."""
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
plugin = ROOT / 'src/Rhino/JJ.JewelCad.RhinoPlugin'
panels = (plugin / 'Workspace/WorkspacePanels.cs').read_text()
ai_panel = (plugin / 'Workspace/AiWorkshopPanel.cs').read_text()
catalog = (plugin / 'Workspace/WorkspaceCommandCatalog.cs').read_text()
lifecycle = (plugin / 'JJJewelCadPlugin.cs').read_text()
commands = (plugin / 'Commands/JJWorkspaceCommands.cs').read_text()
assert 'Panels.RegisterPanel(this, typeof(AiWorkshopPanel)' in lifecycle
assert 'Panels.RegisterPanel(this, typeof(JewelleryPropertiesPanel)' in lifecycle
assert 'RhinoDoc.ActiveDoc' in panels and 'WorkspaceRevision(document)' in panels
assert 'GetSelectedObjects(false, false)' in panels
assert 'Properties cleared.' in panels
assert 'PanelHidden' in panels and '_refresh.Stop()' in panels and '_refresh.Dispose()' in panels
# Phase33 superseded the original unavailable-image placeholder with a guarded reference workflow.
assert 'Enabled = false' in ai_panel and 'new VisionWorkshopControls' in ai_panel
vision = (plugin / 'Workspace/VisionWorkshopControls.cs').read_text()
assert 'consent' in vision.lower() and 'capabilit' in vision.lower()
assert '_consent.Checked != true' in ai_panel and 'ApproveShankOnly' in ai_panel
assert 'Enabled = _hasDocument && entry.Action is not null' in panels
assert 'RunScript' not in panels and 'Macro' not in catalog
assert 'new Guid' not in panels  # no fabricated object IDs in selection display
for name in ('JJWORKSPACE', 'JJAIWORKSHOP', 'JJPROPERTIES'):
    assert name in commands
for category in ('File and Project', 'Ring Design', 'Shank Design', 'Gemstone', 'Gemstone Setting',
                 'Prongs and Bezels', 'Earrings', 'Pendants', 'Necklace and Bracelet',
                 'Surface and Solid Modelling', 'Text and Engraving', 'Pattern and Repetition',
                 'Materials and Rendering', 'Measurements and Manufacturing', 'CAD Export'):
    assert f'"{category}"' in catalog
project = ET.parse(plugin / 'JJ.JewelCad.RhinoPlugin.csproj')
for assembly in ('Eto', 'RhinoCommon', 'System.Drawing.Common'):
    assert project.find(f".//Reference[@Include='{assembly}']/Private").text == 'false'
for path in ROOT.glob('src/Desktop/**/*.xaml'):
    root = ET.parse(path).getroot()
    for node in root.iter():
        if node.tag.endswith('}Border'):
            assert sum('.' not in child.tag.rsplit('}', 1)[-1] for child in node) <= 1, str(path)
print('PASS: Phase 28 source contracts: host panel registration/lifecycle, live selection, typed actions, disabled unfinished routes, 15 command categories, host-only assembly references, WPF Border structure.')
print('NOT VERIFIED: C# compilation, docking, UI bindings, provider/approval calls, geometry, layout persistence, WPF/Rhino runtime.')
