#!/usr/bin/env python3
"""Phase37 source guard only. NOT compilation, Rhino API type validation, renderer integration or pixel evidence."""
from pathlib import Path
import xml.etree.ElementTree as E
r=Path(__file__).resolve().parents[1]
def require(path,tokens):
    text=(r/path).read_text()
    for token in tokens:assert token in text,f'{path}: missing {token}'
h='src/Rhino/JJ.JewelCad.RhinoPlugin/'
require(h+'Workspace/JewelleryRenderingPanel.cs',[
    'VisualizationConfiguration.Limitations','RefreshDocument','MaterialAppearance.Create("jj.user.appearance.',
    'NativeMaterialTool.Run','NativeVisualization.ApplyScene','NativeVisualization.ResetEnvironment',
    'CameraFraming.Resolve','ChangeToPerspectiveProjection','SetCameraLocations','PushViewProjection',
    'VIEWPORT CAPTURE','NativeVisualization.CaptureAndWrite','Task.Yield','_active?.Cancel()',
    'WorkspaceRevision(doc)==revision','SequenceEqual(ids)','_records.Count>20',
    'AI SUGGESTION loaded into controls only'])
require(h+'Workspace/VisualizationWorkshopControls.cs',[
    '_consent.Checked!=true','ProposeVisualizationAsync','current.Endpoint!=provider.Endpoint',
    '_prompt()!=prompt','SequenceEqual(selected)','PresentProposal','_request?.Cancel()'])
require('src/AI/JJ.JewelCad.AI/VisualizationProposal.cs',[
    'fields.Count!=5','Unknown/duplicate visualization field','unsupported.GetArrayLength()!=0',
    'new VisualizationConfiguration','TryGetInt32'])
require('src/Core/JJ.JewelCad.Domain/Rendering/VisualizationConfiguration.cs',[
    'EveryVersion().Any','StudioPresets.RigById','CameraCompositions.ById','Viewport capture is not final rendering'])
require(h+'Workspace/NativeMaterialTool.cs',['JJ.JewelCad.Shader.v1','LegacyApproximation','ObjectMaterialSource.MaterialFromObject','BeginUndoRecord'])
require(h+'RhinoRenderSceneService.cs',[
    '_sceneDocument.Value != document.RuntimeSerialNumber','Cannot open scene undo record',
    '_previousSkylight','retained for explicit retry','_createdLightIds.Remove(id)'])
require(h+'Rendering/RenderImageWriter.cs',[
    'File.Exists(output.FilePath)','output.WidthPixels, output.HeightPixels',
    'File.Move(temporary,output.FilePath,false)','JPEG encoder unavailable','Image.FromFile(path)'])
require(h+'JJJewelCadPlugin.cs',['typeof(JewelleryRenderingPanel)','NativeVisualization'])
require(h+'Commands/JJWorkspaceCommands.cs',['EnglishName => "JJRENDERING"'])
rui=E.parse(r/h/'Resources/JJ-JEWEL-CAD.rui').getroot()
assert '! _JJRENDERING' in [e.text for e in rui.findall('.//script')]
print('PASS: Phase37 material/studio/camera/viewport-capture panel, strict consented AI suggestions, reviewed real-document adapters, scene ownership and safe image-writing source guards.')
print('NOT VERIFIED: .NET type/API compatibility, C# tests, Eto docking, installed render engines/licensing, materials/save-reopen, lighting, cameras, viewport pixels, live provider or actual final rendering. Phase37 final acceptance NOT achieved.')
