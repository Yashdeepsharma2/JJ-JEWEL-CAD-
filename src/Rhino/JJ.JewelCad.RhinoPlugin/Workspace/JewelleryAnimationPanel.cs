using System.Globalization;
using Eto.Forms;
using JJ.JewelCad.AI;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Animation;
using JJ.JewelCad.Domain.Rendering;
using Rhino;
using Rhino.Geometry;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

[System.Runtime.InteropServices.Guid("D49DB8C2-2533-4B97-861A-41B4527E2D71")]
public sealed class JewelleryAnimationPanel : LiveWorkspacePanel
{
    private static (uint Document,string Revision,Guid[] Selected,AnimationStudioSuggestion Suggestion)? _pending;
    internal static void PresentSuggestion(RhinoDoc doc,string revision,Guid[] selected,AnimationStudioSuggestion suggestion)
    {_pending=(doc.RuntimeSerialNumber,revision,selected,suggestion);Panels.OpenPanel(typeof(JewelleryAnimationPanel).GUID);}
    private readonly NumericStepper _duration=NativePatternConnectorTools.Field(0.1,60,4),_fps=NativePatternConnectorTools.Field(1,60,24),_frame=NativePatternConnectorTools.Field(0,1799,0),_lens=NativePatternConnectorTools.Field(8,300,50),_elevation=NativePatternConnectorTools.Field(-84,84,20);
    private readonly NumericStepper _width=NativePatternConnectorTools.Field(64,2048,640),_height=NativePatternConnectorTools.Field(64,2048,480);
    private readonly DropDown _kind=new(),_axis=new();private readonly CheckBox _loop=new(){Text="Loop camera playback"},_orthographic=new(){Text="Orthographic camera (lens zoom unavailable)"};
    private readonly TextBox _folder=new(),_projectPath=new();private readonly ListBox _keys=new(){Height=100};
    private readonly TextArea _status=new(){ReadOnly=true,Height=120,Wrap=true};private readonly Label _ruler=new(){Text="No timeline. Create from actual selected jewellery."};
    private readonly UITimer _timer=new();private JewelleryAnimationProject? _project;private AnimationPreviewSession? _session;private CancellationTokenSource? _export;private bool _disposed,_updatingPlayhead;
    public JewelleryAnimationPanel(uint documentSerialNumber)
    {
        var layout=NativePatternConnectorTools.Layout();layout.AddRow(new Label{Text="JJ Jewellery Animation Studio — camera-only non-destructive presentation"});layout.AddRow(DocumentStatus);
        layout.AddRow(new Label{Text="Camera orbit moves the view, NOT the jewellery. Preview frames/image sequences are viewport captures, NOT final renders/video. Object movement, exploded dependencies, visibility/material animation and physical assembly sequences unavailable in this bounded adapter."});
        _kind.Items.Add("360-degree camera orbit around selection");_kind.Items.Add("Camera walkaround");_kind.Items.Add("Close-up of EXACT selected stone/component");_kind.SelectedIndex=0;
        foreach(var axis in Enum.GetNames(typeof(JewelleryOrbitAxis)))_axis.Items.Add(axis);_axis.SelectedIndex=2;
        layout.AddRow(_kind);layout.AddRow(new Label{Text="Duration seconds / FPS"},_duration,_fps);layout.AddRow(new Label{Text="Orbit axis / lens mm / elevation degrees"},_axis,_lens,_elevation);layout.AddRow(_loop,_orthographic);
        Add(layout,"Review & create/rebuild camera animation project",Create);
        layout.AddRow(new Label{Text="Functional timeline (dock panel at bottom using Rhino docking if desired)"});layout.AddRow(_ruler);layout.AddRow(new Label{Text="Playhead / frame index"},_frame);
        _frame.ValueChanged+=(_,_)=>{if(_updatingPlayhead||_project is null||_export is not null)return;try{Seek(Integer(_frame.Value));}catch(Exception ex){Stop();_status.Text="Seek refused: "+ex.Message;}};
        Add(layout,"Play / resume approved camera preview",Play);Add(layout,"Pause",()=>{_timer.Stop();if(_project is not null)_project=_project.WithTimeline(AnimationPlayback.Pause(_project.Timeline));});Add(layout,"Stop & restore captured camera",Stop);
        layout.AddRow(new Label{Text="Camera track keys (camera position + target; fixed lens). Key edits switch exact orbit to keyframed interpolation."});layout.AddRow(_keys);
        Add(layout,"Add/replace key at playhead using CURRENT Rhino camera",AddKey);Add(layout,"Delete selected key (minimum two remain)",DeleteKey);
        layout.AddRow(new Label{Text="Project JSON path — data only, no geometry. Reload requires same document/revision/targets."});layout.AddRow(_projectPath);Add(layout,"Save new project file (no overwrite)",Save);Add(layout,"Review & load validated project JSON",Load);
        layout.AddRow(new Label{Text="Image sequence output folder / PNG width,height. At most 600 frames and 200M total pixels."});layout.AddRow(_folder);Add(layout,"Choose existing output folder",()=>{using var dialog=new SelectFolderDialog();if(dialog.ShowDialog(this)==DialogResult.Ok)_folder.Text=dialog.Directory;});layout.AddRow(_width,_height);
        var export=new Button{Text="Review & export VIEWPORT PNG sequence (not video)"};export.Click+=async(_,_)=>await Export();layout.AddRow(export);var cancelExport=new Button{Text="Cancel export (between synchronous captures)"};cancelExport.Click+=(_,_)=>_export?.Cancel();layout.AddRow(cancelExport);layout.AddRow(_status);
        _timer.Elapsed+=(_,_)=>Tick();Disposed+=(_,_)=>{_disposed=true;_timer.Stop();_timer.Dispose();_export?.Cancel();_session?.Dispose();};Content=new Scrollable{Content=layout};
    }
    private void Add(DynamicLayout layout,string text,Action action){var button=new Button{Text=text};button.Click+=(_,_)=>{if(_export is not null){_status.Text="Export pending; cancel/wait before editing.";return;}try{action();}catch(Exception ex){_status.Text="Animation refused: "+ex.Message;}};layout.AddRow(button);}
    protected override void RefreshDocument(RhinoDoc? document)
    {
        if(_pending is { } pending&&_export is null)
        {
            _pending=null;
            if(document is not null&&document.RuntimeSerialNumber==pending.Document&&JJJewelCadPlugin.Instance?.WorkspaceRevision(document)==pending.Revision&&document.Objects.GetSelectedObjects(false,false).Select(o=>o.Id).OrderBy(x=>x).SequenceEqual(pending.Selected.OrderBy(x=>x)))
            {Stop();_kind.SelectedIndex=pending.Suggestion.Kind=="Orbit"?0:pending.Suggestion.Kind=="Walkaround"?1:2;_fps.Value=pending.Suggestion.FramesPerSecond;_duration.Value=pending.Suggestion.DurationSeconds;_status.Text="AI suggestion loaded into controls ONLY. Review/create project using current selection; then separately approve preview/export. No document or project data changed by AI.";}
            else _status.Text="Stale AI animation suggestion discarded.";
        }
        if(_session is null||_export is not null)return;try{_session.CheckContext();}catch(Exception ex){Stop();_status.Text="Playback stopped: "+ex.Message;}}
    private static bool Approve(string text)
    {
        using var dialog=new Dialog<bool>{Title="JJ — animation approval"};var layout=NativePatternConnectorTools.Layout();layout.AddRow(new Label{Text=text});var yes=new Button{Text="Approve bounded camera operation"};var no=new Button{Text="Cancel"};yes.Click+=(_,_)=>dialog.Close(true);no.Click+=(_,_)=>dialog.Close(false);dialog.AbortButton=no;layout.AddRow(no,yes);dialog.Content=layout;return dialog.ShowModal(RhinoEtoApp.MainWindow);
    }
    private void Create()
    {
        Stop();var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No document.");if(doc.ModelUnitSystem!=UnitSystem.Millimeters)throw new DomainValidationException("Explicit mm document required.");
        var revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new DomainValidationException("No revision service.");var selected=doc.Objects.GetSelectedObjects(false,false).Take(201).ToArray();if(selected.Length is <1 or >200||selected.Any(o=>o.IsHidden||o.IsLocked||o.IsReference))throw new DomainValidationException("Select 1–200 editable actual jewellery objects.");
        if(_kind.SelectedIndex==2&&selected.Length!=1)throw new DomainValidationException("Close-up requires exactly one explicitly selected stone/component; no centre-stone inference.");
        var box=BoundingBox.Empty;foreach(var obj in selected)box.Union(obj.Geometry.GetBoundingBox(true));var centre=new AnimationVector(box.Center.X,box.Center.Y,box.Center.Z);var radius=box.Diagonal.Length/2;
        var time=AnimationTime.Create(Integer(_fps.Value),_duration.Value);var timeline=_kind.SelectedIndex switch{
            1=>CameraAnimation.BuildWalkaround(centre,radius,time,"studio","Walkaround",_lens.Value),
            2=>CameraAnimation.BuildGemstoneCloseUp(centre,radius,time,"studio","Selected component close-up",_lens.Value),
            _=>CameraAnimation.BuildTurntable(centre,radius,time,"studio","Camera orbit",_elevation.Value,_lens.Value)};
        var project=new JewelleryAnimationProject(Guid.NewGuid(),doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture),revision,selected.Select(o=>o.Id),timeline.WithLoop(_loop.Checked==true),_kind.SelectedIndex==0?JewelleryCameraMotion.Orbit:JewelleryCameraMotion.Keyframed,centre,radius,_lens.Value,_elevation.Value,(JewelleryOrbitAxis)_axis.SelectedIndex,_orthographic.Checked==true);
        if(!Approve("Create project with "+time.TotalFrames+" camera frames around current selection; no original geometry changes, object separation, render-engine job or video. Axis applies to exact orbit only; walkaround/close-up use their documented camera paths."))return;
        using(var check=new AnimationPreviewSession(doc,project)){check.CheckContext();}
        _project=project;RefreshKeys();_status.Text="Camera project created as data only. Play/scrub requires separate camera preview approval.";
    }
    private static int Integer(double value)=>value==Math.Truncate(value)?checked((int)value):throw new DomainValidationException("Integer frames/FPS/dimensions required.");
    private void EnsureSession()
    {
        if(_project is null)throw new DomainValidationException("Create/load a validated project.");if(_session is not null)return;
        if(!Approve("Preview changes only the active Rhino camera. Stop restores captured projection when no manual navigation intervenes. Selection/revision changes stop playback. No geometry transforms or object visibility changes."))throw new OperationCanceledException("Preview not approved.");
        _session=new AnimationPreviewSession(RhinoDoc.ActiveDoc??throw new DomainValidationException("No active document."),_project);
    }
    private void Seek(int frame)
    {
        if(_project is null)return;if(!_project.Timeline.Time.Contains(frame))throw new DomainValidationException("Playhead outside timeline.");EnsureSession();_session!.Project=_project;_session.Apply(frame);_project=_project.WithTimeline(_project.Timeline.Seek(frame));_ruler.Text="0 | frame "+frame+" / "+_project.Timeline.Time.LastFrame+" | "+_project.Timeline.Time.TimeOfFrame(frame).ToString("F3",CultureInfo.InvariantCulture)+" s";
    }
    private void Play(){EnsureSession();Seek(_project!.Timeline.CurrentFrame);_project=_project!.WithTimeline(AnimationPlayback.Play(_project.Timeline));_timer.Interval=1d/_project.Timeline.Time.FramesPerSecond;_timer.Start();}
    private void Tick()
    {
        if(_project is null||_export is not null)return;
        try{var next=AnimationPlayback.Advance(_project.Timeline,1);_project=_project.WithTimeline(next);_frame.Value=next.CurrentFrame;if(next.State==AnimationPlaybackState.Completed)_timer.Stop();}
        catch(Exception ex){Stop();_status.Text="Playback stopped/refused: "+ex.Message;}
    }
    private void Stop(){_timer.Stop();if(_session is not null){_status.Text=_session.Restore();_session.Dispose();_session=null;}if(_project is not null){_project=_project.WithTimeline(AnimationPlayback.Stop(_project.Timeline));_updatingPlayhead=true;try{_frame.Value=_project.Timeline.CurrentFrame;}finally{_updatingPlayhead=false;}}}
    private void RefreshKeys(){_keys.Items.Clear();if(_project is null)return;foreach(var key in _project.Timeline.Tracks[0].Keyframes)_keys.Items.Add("Frame "+key.Frame+" "+key.Interpolation+" eye="+key.Position+" target="+key.RotationDegrees);_ruler.Text="Frames 0–"+_project.Timeline.Time.LastFrame+" @ "+_project.Timeline.Time.FramesPerSecond+" fps. Camera only.";}
    private void AddKey()
    {
        if(_project is null)return;var frame=Integer(_frame.Value);var v=RhinoDoc.ActiveDoc?.Views.ActiveView?.ActiveViewport??throw new DomainValidationException("No current camera.");var p=v.CameraLocation;var t=v.CameraTarget;Stop();
        var key=AnimationKeyframe.Create(frame,AnimationInterpolation.Smooth,new AnimationVector(p.X,p.Y,p.Z),new AnimationVector(t.X,t.Y,t.Z));var timeline=_project.Timeline.WithTrack(_project.Timeline.Tracks[0].WithKeyframe(key));
        var updated=_project.WithTimeline(timeline,JewelleryCameraMotion.Keyframed);if(!Approve("Replace/add camera key at frame "+frame+"; switch to keyframed camera interpolation. Original geometry unchanged."))return;_project=updated;RefreshKeys();
    }
    private void DeleteKey()
    {
        if(_project is null||_keys.SelectedIndex<0)return;Stop();var track=_project.Timeline.Tracks[0];if(track.Keyframes.Count<=2)throw new DomainValidationException("At least two camera keys must remain.");var frame=track.Keyframes[_keys.SelectedIndex].Frame;var updated=_project.WithTimeline(_project.Timeline.WithTrack(track.WithoutKeyframeAt(frame)),JewelleryCameraMotion.Keyframed);if(!Approve("Delete camera key "+frame+" and switch to keyframed interpolation?"))return;_project=updated;RefreshKeys();
    }
    private void Save(){if(_project is null)throw new DomainValidationException("No project.");if(!Path.IsPathRooted(_projectPath.Text))throw new DomainValidationException("Enter an absolute new JSON filename.");var json=JewelleryAnimationJson.Serialize(_project);var temp=_projectPath.Text+".tmp-"+Guid.NewGuid().ToString("N");try{File.WriteAllText(temp,json);File.Move(temp,_projectPath.Text,false);}finally{if(File.Exists(temp))File.Delete(temp);}_status.Text="Project JSON saved, not frame/video output.";}
    private void Load(){Stop();if(!File.Exists(_projectPath.Text)||new FileInfo(_projectPath.Text).Length>524288)throw new DomainValidationException("Bounded existing project file required.");var project=JewelleryAnimationJson.Parse(File.ReadAllText(_projectPath.Text));if(!Approve("Load camera-only project "+project.Id+"; original document/revision/object bindings must still resolve. No automatic retargeting."))return;using(var check=new AnimationPreviewSession(RhinoDoc.ActiveDoc??throw new DomainValidationException("No document."),project)){check.CheckContext();}_project=project;RefreshKeys();}
    private async Task Export()
    {
        if(_export is not null||_project is null)return;Stop();using var cts=new CancellationTokenSource();_export=cts;string? outputFolder=null;var completed=0;
        try
        {
            var project=_project;var width=Integer(_width.Value);var height=Integer(_height.Value);var count=project.Timeline.Time.TotalFrames;
            var plan=new ViewportSequenceOutput(width,height,count);
            if(!Path.IsPathRooted(_folder.Text)||!Directory.Exists(_folder.Text))throw new DomainValidationException("Choose an existing absolute output folder.");
            if(!Approve("Export "+count+" actual viewport PNG captures at "+width+"x"+height+" to a new unique subfolder. Not rendered animation or video. Partial files retained on cancellation, no complete-sequence claim. Synchronous Rhino capture cannot be interrupted mid-frame."))return;
            var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No document.");using var session=new AnimationPreviewSession(doc,project);
            outputFolder=Path.Combine(_folder.Text,"jj-viewport-sequence-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(outputFolder);
            foreach(var frame in plan.Frames(cts.Token))
            {
                cts.Token.ThrowIfCancellationRequested();if(_disposed)throw new OperationCanceledException(cts.Token);session.Apply(frame);
                var output=RenderOutput.Create(width,height,RenderOutputFormat.Png,RenderTier.Standard,outputDirectory:outputFolder,fileBaseName:plan.FileBaseName(frame));
                var captured=JJJewelCadPlugin.Instance!.NativeVisualization.CaptureAndWrite(doc,output,cts.Token);if(captured.FilePath is null)throw new InvalidOperationException(captured.Error??"Frame capture failed.");session.CheckContext();completed++;_status.Text="VIEWPORT PNG frames verified by writer: "+completed+" / "+count+". Not final render/video.";await Task.Yield();
            }
            cts.Token.ThrowIfCancellationRequested();session.CheckContext();_status.Text="VIEWPORT IMAGE SEQUENCE: "+completed+" PNG files written/reopened by writer in "+outputFolder+". No video or final-render output. "+session.Restore();
        }
        catch(Exception ex){if(!_disposed)_status.Text="Sequence NOT COMPLETE: "+completed+" partial frames in "+outputFolder+". "+ex.Message;}
        finally{_export=null;}
    }
}
