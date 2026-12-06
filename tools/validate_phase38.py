#!/usr/bin/env python3
"""Phase38 source checks only; NOT .NET compilation, executed tests, Rhino playback or image/video evidence."""
from pathlib import Path
import xml.etree.ElementTree as E
r=Path(__file__).resolve().parents[1]
def require(path,tokens):
    s=(r/path).read_text()
    for token in tokens:assert token in s,f'{path}: missing {token}'
h='src/Rhino/JJ.JewelCad.RhinoPlugin/'
require('src/Core/JJ.JewelCad.Domain/Animation/JewelleryAnimationProject.cs',[
    'SchemaVersion=>1','documentId','revision','ids.Distinct()',
    'timeline.Time.TotalFrames is <2 or >1800','AnimationTrackTarget.Camera',
    'CameraPose.Orbiting','360d*frame/Timeline.Time.TotalFrames','WithTimeline',
    'for(var frame=0;frame<timeline.Time.TotalFrames;frame++)'])
require('src/Core/JJ.JewelCad.Domain/Animation/ViewportSequenceOutput.cs',[
    'frameCount is <2 or >600','200_000_000','token.ThrowIfCancellationRequested()','D6'])
require('src/AI/JJ.JewelCad.AI/JewelleryAnimationJson.cs',[
    'Fields(root','Unknown/duplicate animation field','schemaVersion','Named allowlisted enum',
    'new JewelleryAnimationProject','ParseSuggestion','Unsupported animation/unknown timing'])
require(h+'Workspace/AnimationPreviewSession.cs',[
    'new ViewportInfo(viewport)','GeometryBase.GeometryEquals','CheckContext()',
    'SetCameraLocations','CameraUp=up','SetViewProjection(_projection,false)',
    'Project.Revision','SequenceEqual(Project.ObjectIds','Manual/changed viewport retained'])
s=(r/h/'Workspace/AnimationPreviewSession.cs').read_text()
for mutation in ['.Objects.Transform(','.Objects.Replace(','.Objects.Hide(','.Objects.Delete(']:assert mutation not in s
require(h+'Workspace/JewelleryAnimationPanel.cs',[
    'AnimationPlayback.Play','AnimationPlayback.Pause','AnimationPlayback.Stop','AnimationPlayback.Advance',
    'AddKey','DeleteKey','WithKeyframe','WithoutKeyframeAt','JewelleryAnimationJson.Parse',
    'File.Move(temp,_projectPath.Text,false)','new AnimationPreviewSession',
    'new ViewportSequenceOutput','plan.Frames(cts.Token)','NativeVisualization.CaptureAndWrite',
    'Sequence NOT COMPLETE','cancelExport.Click','session.Restore()'])
require(h+'Workspace/AnimationWorkshopControls.cs',[
    '_consent.Checked!=true','ProposeAnimationAsync','current.Endpoint!=provider.Endpoint',
    '_prompt()!=prompt','PresentSuggestion','_request?.Cancel()'])
require(h+'JJJewelCadPlugin.cs',['typeof(JewelleryAnimationPanel)'])
require(h+'Workspace/AiWorkshopPanel.cs',['new AnimationWorkshopControls','_animation?.Dispose()'])
rui=E.parse(r/h/'Resources/JJ-JEWEL-CAD.rui').getroot()
assert '! _JJANIMATION' in [e.text for e in rui.findall('.//script')]
print('PASS: Phase38 bounded camera project/schema/orbit, reused timeline/keyframe/playback, no-object-mutation session, explicit approvals, strict AI suggestions and cancellable viewport PNG-sequence source wiring.')
print('NOT VERIFIED: .NET builds/tests, Rhino API type resolution/UI/preview/restoration, actual exported frames, original-geometry runtime comparison, live AI, final render-engine animation or video. Phase38 final acceptance NOT achieved.')
