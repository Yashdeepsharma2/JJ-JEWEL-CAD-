using System.Runtime.InteropServices;
using System.Globalization;
using Eto.Forms;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Materials;
using JJ.JewelCad.Domain.Rendering;
using Rhino;
using Rhino.Geometry;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

[Guid("E836AC6E-356A-447B-89EE-124CA97206A9")]
public sealed class JewelleryRenderingPanel : LiveWorkspacePanel
{
    private static (uint Document,string Revision,Guid[] Selected,VisualizationConfiguration Proposal)? _pending;
    internal static void PresentProposal(RhinoDoc document,string revision,Guid[] selected,VisualizationConfiguration proposal)
    {
        _pending=(document.RuntimeSerialNumber,revision,selected,proposal);
        Panels.OpenPanel(typeof(JewelleryRenderingPanel).GUID);
    }
    private readonly MaterialAppearance[] _library=MaterialAppearanceCatalogue.CreateDefault().Latest.ToArray();
    private readonly DropDown _materials=new(),_rigs=new(),_camera=new(),_format=new();
    private readonly NumericStepper _roughness=NativePatternConnectorTools.Field(0,1,0.2),_reflection=NativePatternConnectorTools.Field(0,1,0.5),_transparency=NativePatternConnectorTools.Field(0,1,0),_ior=NativePatternConnectorTools.Field(1,4,1.5);
    private readonly NumericStepper _width=NativePatternConnectorTools.Field(64,8192,1600),_height=NativePatternConnectorTools.Field(64,8192,1200);
    private readonly TextBox _directory=new(),_filename=new(){Text="jewellery-viewport"};
    private readonly CheckBox _alpha=new(){Text="Transparent viewport capture (PNG only)"};
    private readonly TextArea _status=new(){ReadOnly=true,Height=150,Wrap=true},_history=new(){ReadOnly=true,Height=100,Wrap=true};
    private readonly Queue<string> _records=new();private CancellationTokenSource? _active;private bool _disposed;
    public JewelleryRenderingPanel(uint documentSerialNumber)
    {
        var layout=NativePatternConnectorTools.Layout();layout.AddRow(new Label{Text="JJ Rendering & Visualization — same active Rhino document"});layout.AddRow(DocumentStatus);
        layout.AddRow(new Label{Text=VisualizationConfiguration.Limitations+"\nEngine identity, installed-engine licences and final-render lifecycle are UNVERIFIED. No final render button is enabled. HDR/DOF/dispersion/sample-count controls unavailable."});
        foreach(var appearance in _library)_materials.Items.Add(appearance.Category+" / "+appearance.Name+" v"+appearance.Version);_materials.SelectedIndex=-1;
        foreach(var rig in StudioPresets.AllRigs)_rigs.Items.Add(rig.Name);_rigs.SelectedIndex=-1;
        foreach(var camera in CameraCompositions.All)_camera.Items.Add(camera.Name);_camera.SelectedIndex=-1;
        _format.Items.Add("PNG viewport capture");_format.Items.Add("JPEG viewport capture");_format.SelectedIndex=0;
        _materials.SelectedIndexChanged+=(_,_)=>{if(_materials.SelectedIndex<0)return;var shader=_library[_materials.SelectedIndex].Shader;_roughness.Value=shader.Roughness;_reflection.Value=shader.Reflectivity;_transparency.Value=shader.Transparency;_ior.Value=shader.IndexOfRefraction;};
        layout.AddRow(new Label{Text="Material library (artistic legacy shader approximations; no density inference)"});layout.AddRow(_materials);
        layout.AddRow(new Label{Text="Roughness / reflectivity"},_roughness,_reflection);layout.AddRow(new Label{Text="Transparency / IOR hint"},_transparency,_ior);
        Add(layout,"Review preset assignment",()=>Assign(false));Add(layout,"Review edited material as isolated new assignment",()=>Assign(true));
        layout.AddRow(new Label{Text="Studio lighting preset (actual light objects; engine-dependent appearance)"});layout.AddRow(_rigs);Add(layout,"Review & apply studio rig",ApplyRig);Add(layout,"Review & reset owned studio scene",ResetRig);
        layout.AddRow(new Label{Text="Perspective camera preset — frames current selection; does not change selection"});layout.AddRow(_camera);Add(layout,"Review & frame selected jewellery",Frame);
        layout.AddRow(new Label{Text="VIEWPORT CAPTURE ONLY — not final/ray-traced rendering; active display mode is retained"});layout.AddRow(_width,_height);layout.AddRow(_format);layout.AddRow(_alpha);
        layout.AddRow(new Label{Text="Output folder / new base filename (existing files are not overwritten)"});layout.AddRow(_directory);layout.AddRow(_filename);
        Add(layout,"Choose output folder",()=>{using var dialog=new SelectFolderDialog();if(dialog.ShowDialog(this)==DialogResult.Ok)_directory.Text=dialog.Directory;});
        var capture=new Button{Text="Review & capture actual viewport"};capture.Click+=async(_,_)=>await Capture();layout.AddRow(capture);
        Add(layout,"Cancel pending capture (cannot preempt synchronous Rhino capture)",()=>_active?.Cancel());
        layout.AddRow(_status);layout.AddRow(new Label{Text="Session capture history (not durable; no final-render records)"});layout.AddRow(_history);
        Content=new Scrollable{Content=layout};Disposed+=(_,_)=>{_disposed=true;_active?.Cancel();};
    }
    private static void Add(DynamicLayout layout,string title,Action action){var button=new Button{Text=title};button.Click+=(_,_)=>{try{action();}catch(Exception ex){RhinoApp.WriteLine("Visualization refused: "+ex.Message);}};layout.AddRow(button);}
    protected override void RefreshDocument(RhinoDoc? document)
    {
        if(_pending is not { } pending)return;_pending=null;
        if(document is null||document.RuntimeSerialNumber!=pending.Document||JJJewelCadPlugin.Instance?.WorkspaceRevision(document)!=pending.Revision||!document.Objects.GetSelectedObjects(false,false).Select(o=>o.Id).OrderBy(id=>id).SequenceEqual(pending.Selected.OrderBy(id=>id)))
        {_status.Text="Visualization suggestion stale; no configuration adopted and no document changed.";return;}
        var p=pending.Proposal;
        _materials.SelectedIndex=p.AppearanceId is null?-1:Array.FindIndex(_library,a=>a.Id==p.AppearanceId&&a.Version==p.AppearanceVersion);
        _rigs.SelectedIndex=p.RigId is null?-1:StudioPresets.AllRigs.ToList().FindIndex(r=>r.Id==p.RigId);
        _camera.SelectedIndex=p.CameraId is null?-1:CameraCompositions.All.ToList().FindIndex(c=>c.Id==p.CameraId);
        _status.Text="AI SUGGESTION loaded into controls only. NO materials, lights or camera changed. Review each selected operation separately before applying. No render produced.";
    }
    private (RhinoDoc Doc,string Revision,Guid[] Selected,BoundingBox Box) Context()
    {
        var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No active Rhino document.");
        if(doc.ModelUnitSystem!=UnitSystem.Millimeters)throw new DomainValidationException("Native studio/camera workflow currently requires explicit mm document units; no units changed.");
        var targets=doc.Objects.GetSelectedObjects(false,false).Take(201).ToArray();
        if(targets.Length is <1 or >200||targets.Any(o=>o.IsHidden||o.IsLocked||o.IsReference))throw new DomainValidationException("Select 1–200 editable actual jewellery objects.");
        var box=BoundingBox.Empty;foreach(var target in targets)box.Union(target.Geometry.GetBoundingBox(true));
        if(!box.IsValid||box.Diagonal.Length<=doc.ModelAbsoluteTolerance)throw new DomainValidationException("Selection has no usable geometric extent.");
        return (doc,JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new DomainValidationException("Revision service unavailable."),targets.Select(t=>t.Id).OrderBy(id=>id).ToArray(),box);
    }
    private static bool Review(RhinoDoc doc,string revision,Guid[] ids,string details)
    {
        using var dialog=new Dialog<bool>{Title="JJ — approve visualization configuration"};var layout=NativePatternConnectorTools.Layout();layout.AddRow(new Label{Text=details+"\nThis is not a completed final render."});
        var yes=new Button{Text="Approve this change"};var no=new Button{Text="Cancel"};yes.Click+=(_,_)=>dialog.Close(true);no.Click+=(_,_)=>dialog.Close(false);dialog.AbortButton=no;layout.AddRow(no,yes);dialog.Content=layout;
        return dialog.ShowModal(RhinoEtoApp.MainWindow)&&RhinoDoc.ActiveDoc?.RuntimeSerialNumber==doc.RuntimeSerialNumber&&JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)==revision&&doc.Objects.GetSelectedObjects(false,false).Select(o=>o.Id).OrderBy(id=>id).SequenceEqual(ids);
    }
    private void Assign(bool edit)
    {
        if(_materials.SelectedIndex<0)throw new DomainValidationException("Choose an exact material preset first.");var selected=_library[_materials.SelectedIndex];var context=Context();
        MaterialAppearance? edited=null;
        if(edit){var s=selected.Shader;var shader=ShaderParameters.Create(s.Diffuse,_reflection.Value,_roughness.Value,_transparency.Value,_ior.Value,s.TransmissionRefraction,s.FresnelReflections,s.Metallic,s.Specular);
            _=selected.WithShader(shader); // preserve category/transmission validation, then give edited appearance a NEW identity
            edited=MaterialAppearance.Create("jj.user.appearance."+Guid.NewGuid().ToString("N"),selected.Name.Length>65?selected.Name.Substring(0,65)+" edit":selected.Name+" edit",selected.Category,shader,selected.Finish,selected.PhysicalMaterialId,selected.PhysicalMaterialVersion,selected.Transmission,texture:null,notes:"User-authored legacy shader approximation, derived from "+selected.Id+" v"+selected.Version+". Not measured physical properties.");}
        _status.Text="Material host result: "+NativeMaterialTool.Run(context.Doc,edit?null:new JJ.JewelCad.Application.Cad.NativeMaterialProposal(selected.Id,selected.Version),edited)+". Shaded overlay is not final rendering. Textures/metallic/advanced optics are not mapped.";
    }
    private void ApplyRig()
    {
        if(_rigs.SelectedIndex<0)throw new DomainValidationException("Choose an explicit studio rig.");var c=Context();var rig=StudioPresets.AllRigs[_rigs.SelectedIndex];
        if(!Review(c.Doc,c.Revision,c.Selected,"Apply "+rig.Name+" light objects, ground plane and skylight around selected geometry. Existing JJ-owned rig is replaced; user lights remain. Changes may be partial on host error; inspect warnings. HDR/background surfaces/rotation/intensity are not implemented by this legacy host."))return;
        var scene=StudioPresets.BuildScene("jj.native.studio","Native studio",rig.Category);var result=JJJewelCadPlugin.Instance!.NativeVisualization.ApplyScene(c.Doc,scene,c.Box.Diagonal.Length/2,(c.Box.Center.X,c.Box.Center.Y,c.Box.Center.Z),CancellationToken.None);
        _status.Text="Studio host result: "+(result.Error??"scene apply returned")+". "+string.Join("; ",result.Warnings)+"\nNo renderer-output evidence produced.";
    }
    private void ResetRig()
    {
        var c=Context();if(!Review(c.Doc,c.Revision,c.Selected,"Reset only studio state owned by this scene service; restore saved ground-plane/skylight state. Not a general document undo."))return;
        var result=JJJewelCadPlugin.Instance!.NativeVisualization.ResetEnvironment(c.Doc);_status.Text="Owned lights removed="+result.LightsRemoved+"; "+result.Error;
    }
    private void Frame()
    {
        if(_camera.SelectedIndex<0)throw new DomainValidationException("Choose explicit camera.");var c=Context();var composition=CameraCompositions.All[_camera.SelectedIndex];
        var resolved=CameraFraming.Resolve(composition,(c.Box.Min.X,c.Box.Min.Y,c.Box.Min.Z),(c.Box.Max.X,c.Box.Max.Y,c.Box.Max.Z),out var refusal)??throw new DomainValidationException(refusal??"Camera cannot resolve this selection.");
        if(!Review(c.Doc,c.Revision,c.Selected,"Change active viewport camera to "+composition.Name+" using selection extents; perspective, lens="+resolved.LensMillimeters+" mm. No depth-of-field or final-render effect is implied."))return;
        var view=c.Doc.Views.ActiveView??throw new DomainValidationException("No active viewport.");var viewport=view.ActiveViewport;viewport.PushViewProjection();
        if(!viewport.ChangeToPerspectiveProjection(true,resolved.LensMillimeters))throw new DomainValidationException("Perspective projection refused; previous view was pushed to Rhino view history.");
        viewport.SetCameraLocations(new Point3d(resolved.TargetX,resolved.TargetY,resolved.TargetZ),new Point3d(resolved.CameraX,resolved.CameraY,resolved.CameraZ));view.Redraw();_status.Text="Camera command applied to genuine active viewport; use Rhino previous-view history to restore. No final render produced.";
    }
    private async Task Capture()
    {
        if(_active is not null)return;using var cts=new CancellationTokenSource();_active=cts;
        try
        {
            var c=Context();if(_width.Value!=Math.Truncate(_width.Value)||_height.Value!=Math.Truncate(_height.Value))throw new DomainValidationException("Integer image dimensions required.");
            if(string.IsNullOrWhiteSpace(_directory.Text)||!Path.IsPathRooted(_directory.Text)||!Directory.Exists(_directory.Text))throw new DomainValidationException("Choose an existing absolute local output folder.");
            var output=RenderOutput.Create((int)_width.Value,(int)_height.Value,_format.SelectedIndex==0?RenderOutputFormat.Png:RenderOutputFormat.Jpeg,RenderTier.Standard,transparentBackground:_alpha.Checked==true,outputDirectory:_directory.Text,fileBaseName:_filename.Text);
            var view=c.Doc.Views.ActiveView??throw new DomainValidationException("No viewport to approve.");var viewport=view.ActiveViewport;
            var viewId=viewport.Id;var location=viewport.CameraLocation;var target=viewport.CameraTarget;var lens=viewport.Camera35mmLensLength;var up=viewport.CameraUp;var perspective=viewport.IsPerspectiveProjection;var mode=viewport.DisplayMode?.Id;
            if(!Review(c.Doc,c.Revision,c.Selected,"Capture active viewport at "+output.WidthPixels+" x "+output.HeightPixels+". This retains the current display mode: wireframe/shaded capture is not a photorealistic render. Output folder: "+_directory.Text))return;
            _status.Text="Viewport capture queued; no engine progress/sample count available.";await Task.Yield();cts.Token.ThrowIfCancellationRequested();if(_disposed)return;
            if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=c.Doc.RuntimeSerialNumber||JJJewelCadPlugin.Instance?.WorkspaceRevision(c.Doc)!=c.Revision)throw new DomainValidationException("Document changed before capture.");
            var currentView=c.Doc.Views.ActiveView?.ActiveViewport;
            if(currentView is null||currentView.Id!=viewId||currentView.CameraLocation!=location||currentView.CameraTarget!=target||currentView.Camera35mmLensLength!=lens||currentView.CameraUp!=up||currentView.IsPerspectiveProjection!=perspective||currentView.DisplayMode?.Id!=mode||!c.Doc.Objects.GetSelectedObjects(false,false).Select(o=>o.Id).OrderBy(id=>id).SequenceEqual(c.Selected))throw new DomainValidationException("Viewport camera or selection changed after capture approval; reapprove.");
            var result=JJJewelCadPlugin.Instance!.NativeVisualization.CaptureAndWrite(c.Doc,output,cts.Token);
            _status.Text=result.FilePath is null?"Capture failed/unconfirmed: "+result.Error:"VIEWPORT CAPTURE written/reopened by writer: "+result.FilePath+". Not final renderer output.";
            if(result.FilePath is not null){_records.Enqueue(DateTimeOffset.UtcNow.ToString("u",CultureInfo.InvariantCulture)+" VIEWPORT CAPTURE "+result.FilePath);while(_records.Count>20)_records.Dequeue();_history.Text=string.Join("\n",_records);}
        }
        catch(Exception ex){if(!_disposed)_status.Text=ex is OperationCanceledException?"Capture cancelled; no final renderer job existed.":"Capture refused/unconfirmed: "+ex.Message;}
        finally{_active=null;}
    }
}
