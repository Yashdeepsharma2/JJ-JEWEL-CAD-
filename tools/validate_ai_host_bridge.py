#!/usr/bin/env python3
"""Native AI bridge source/dependency checks. NOT a provider, C# or Rhino runtime test."""
from pathlib import Path
import xml.etree.ElementTree as E
root=Path(__file__).resolve().parents[1]
bridge=root/'src/AI/JJ.JewelCad.AI.RhinoBridge/JJ.JewelCad.AI.RhinoBridge.csproj'
project=E.parse(bridge).getroot()
assert project.findtext('.//TargetFramework')=='net8.0'
linked=project.findall('.//Compile')
assert len(linked)==13
assert any("VisualizationProposal.cs" in e.attrib["Include"] for e in linked)
assert any("InspectionExplanation.cs" in e.attrib["Include"] for e in linked)
assert any("JewelleryVision.cs" in e.attrib["Include"] for e in linked)
assert any("NativeToolProposal.cs" in e.attrib["Include"] for e in linked)
for entry in linked: assert (bridge.parent/entry.attrib['Include']).resolve().is_file()
assert any('JewelleryProposalService.cs' in e.attrib['Include'] for e in linked)
assert any('WindowsDpapiSecretStore.cs' in e.attrib['Include'] for e in linked)
for path in root.glob('**/*.csproj'):
 if any(p in path.parts for p in ('node_modules','obj','bin','.git')): continue
 seen=set()
 def visit(p):
  p=p.resolve()
  if p in seen:return
  seen.add(p)
  for ref in E.parse(p).findall('.//ProjectReference'):visit(p.parent/ref.attrib['Include'].replace('\\','/'))
 visit(path)
 if bridge.resolve() in seen:
  assert not any(p.name in ('JJ.JewelCad.AI.csproj','JJ.JewelCad.Infrastructure.csproj','JJ.JewelCad.Security.Windows.csproj') for p in seen),str(path)
plugin=root/'src/Rhino/JJ.JewelCad.RhinoPlugin'
ui=(plugin/'Workspace/AiWorkshopPanel.cs').read_text()
client=(bridge.parent/'RhinoAiBridge.cs').read_text()
assert '_consent.Checked != true' in ui and 'selected.Endpoint' in ui
assert '_request?.Cancel()' in ui and 'AsyncInvoke' in ui
assert 'JewellerySpecificationJson.Serialize' in ui and 'JewelleryShankCommandCompiler.CompileShankOnly' in ui
assert 'SHANK ONLY' in ui and 'This is NOT a completed ring.' in ui
assert 'NativeRingAssemblyTool.Run' in ui and '_scopedConsent.Checked == true' in ui
assert 'JewelleryScopedEdit.Plan(baseline, proposal' in ui and 'VisionWorkshopControls(layout' in ui
assert ui.index('review.ShowModal') < ui.index('RandomNumberGenerator.GetBytes') < ui.index('ExecuteNativeRing')
assert '_proposal = null; // Consume local proposal' in ui
assert 'plugin.WorkspaceRevision(doc) != _revision' in ui
assert 'AllowAutoRedirect = false' in client and 'UseCookies = false' in client
assert 'maximum = 256_000' in client and 'TimeSpan.FromSeconds(45)' in client
assert 'p.Endpoint == expectedEndpoint' in client and 'Guid.NewGuid().ToString("N")' in client
assert 'old provider credential will not be reused across endpoints' in client
assert 'CryptographicOperations.ZeroMemory(bytes)' in client
assert 'File.Move(temporary, _path, true)' in client
assert 'RunScript' not in ui and 'RunScript' not in client
assert 'EnableDynamicLoading' in (plugin/'JJ.JewelCad.RhinoPlugin.csproj').read_text()
print('PASS: net8 source-sharing AI bridge, disjoint companion/host type graphs, consent/cancel/endpoint binding, DPAPI reference isolation, bounded no-redirect transport and shared reviewed assembly/scoped plus explicit shank-only paths.')
print('NOT VERIFIED: .NET compilation, DPAPI/config writes, provider auth/network, Eto UI, Rhino geometry, connected assembly or scoped AI edits.')
