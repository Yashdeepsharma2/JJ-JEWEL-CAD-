#!/usr/bin/env python3
"""Structural guard for native file command wiring, not Windows/Rhino execution evidence."""
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
CUSTOMER = ROOT / 'src/Desktop/JJ.JewelCad.Customer'
HOST = ROOT / 'src/Desktop/JJ.JewelCad.RhinoInside.Windows'
W = '{http://schemas.microsoft.com/winfx/2006/xaml/presentation}'


def main():
    tree = ET.parse(CUSTOMER / 'MainWindow.xaml')
    for command, key, modifiers in [('Open', 'O', 'Control'), ('Save', 'S', 'Control'), ('SaveAs', 'S', 'Control+Shift')]:
        value = '{x:Static ApplicationCommands.' + command + '}'
        bindings = [e for e in tree.iter(W + 'CommandBinding') if e.get('Command') == value]
        assert len(bindings) == 1 and bindings[0].get('CanExecute') == 'NativeFile_CanExecute'
        assert bindings[0].get('Executed') == 'NativeFile_Executed'
        assert any(e.get('Command') == value for e in tree.iter(W + 'MenuItem'))
        keys = [e for e in tree.iter(W + 'KeyBinding') if e.get('Key') == key and e.get('Modifiers') == modifiers]
        assert len(keys) == 1 and keys[0].get('Command') == value
    for item in tree.iter(W + 'MenuItem'):
        if item.get('Command') == '{Binding SaveSettingsCommand}':
            assert item.get('InputGestureText') != 'Ctrl+S', 'CAD Save must not masquerade as preferences'
    native = (HOST / 'EmbeddedRhinoView.cs').read_text()
    assert 'public void SaveDocument(bool saveAs)' in native
    assert 'Show(_coordinator.Save(saveAs));' in native
    assert 'else Show(_coordinator.Open(dialog.FileName));' in native
    assert 'public bool CanSaveDocument => CanOpenDocument && RhinoDoc.ActiveDoc is not null;' in native
    shell = (CUSTOMER / 'MainWindow.xaml.cs').read_text()
    assert 'Process.Start(' not in shell and 'LaunchRhinoAsync' not in shell, 'No automatic separate-process fallback'
    guard = shell[shell.index('private void NativeFile_CanExecute'):shell.index('private void NativeFile_Executed')]
    assert 'e.CanExecute = false;' in guard and '#if EXPERIMENTAL_RHINO_INSIDE' in guard
    assert '!_allowClose && !_closeSaveInProgress' in guard
    assert '_embeddedRhino.SaveDocument(e.Command == ApplicationCommands.SaveAs);' in shell
    plugin = ROOT / 'src/Rhino/JJ.JewelCad.RhinoPlugin'
    catalog = (plugin / 'Workspace/WorkspaceCommandCatalog.cs').read_text()
    dispatcher = (plugin / 'Workspace/WorkspacePanels.cs').read_text()
    registration = (plugin / 'JJJewelCadPlugin.cs').read_text()
    import re
    routes = re.findall(r'case WorkspaceAction\.(Open\w+): Panels.OpenPanel\(typeof\((\w+)\).GUID\); break;', dispatcher)
    assert len(routes) == 10 and len({action for action, _ in routes}) == 10
    for action, panel in routes:
        assert 'WorkspaceAction.' + action in catalog
        assert 'typeof(' + panel + ')' in registration, 'Panel must be registered, not an invented target'
        assert (plugin / 'Workspace' / (panel + '.cs')).exists() or panel in (plugin / 'Workspace/WorkspacePanels.cs').read_text()
    ai_panel = (plugin / 'Workspace/AiWorkshopPanel.cs').read_text()
    for protocol in ['OpenAIChatCompletions', 'GeminiGenerateContent', 'AnthropicMessages', 'DeepSeekChat', 'XaiChat', 'OpenRouterChat', 'CloudflareWorkersAi']:
        assert '"' + protocol + '"' in ai_panel, 'Each supported protocol must be explicitly selectable'
    assert 'wireProtocol, account, upstream, outputTokens' in ai_panel
    bridge = ROOT / 'src/AI/JJ.JewelCad.AI.RhinoBridge'
    linked = ET.parse(bridge / 'JJ.JewelCad.AI.RhinoBridge.csproj')
    includes = [e.get('Include', '') for e in linked.iter('Compile')]
    for name in ['AiProviderWireProtocol.cs', 'AiProviderWireProtocol.Hosted.cs']:
        assert any(p.endswith('/' + name) and (bridge / p).is_file() for p in includes), 'Native bridge must compile the actual protocol sources'
    source = (bridge / 'RhinoAiBridge.cs').read_text()
    assert 'AiProviderWireProtocol.ValidateEndpoint(p)' in source
    print('PASS: native file/menu shortcuts, 10 registered panel routes and explicit native-provider configuration/source links. Structural evidence only.')


if __name__ == '__main__':
    main()
