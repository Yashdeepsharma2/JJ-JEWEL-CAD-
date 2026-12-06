using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Animation;
using Rhino;
using Rhino.DocObjects;
using Rhino.Display;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Camera-only session. Never calls document object transform/replace/hide; restores its captured viewport projection.</summary>
internal sealed class AnimationPreviewSession : IDisposable
{
    private readonly RhinoDoc _document;private readonly RhinoView _view;private readonly ViewportInfo _projection;
    private readonly Dictionary<Guid,GeometryBase> _geometry=new();private readonly Point3d _originalTarget;
    private Point3d _lastLocation,_lastTarget;private Vector3d _lastUp;private double _lastLens;private bool _lastPerspective;private readonly Guid _viewport;private readonly Guid? _displayMode;private bool _disposed,_applied;
    internal AnimationPreviewSession(RhinoDoc document,JewelleryAnimationProject project)
    {
        _document=document;Project=project;_view=document.Views.ActiveView??throw new DomainValidationException("No active Rhino viewport.");
        var viewport=_view.ActiveViewport;_viewport=viewport.Id;_displayMode=viewport.DisplayMode?.Id;_projection=new ViewportInfo(viewport);_originalTarget=viewport.CameraTarget;_lastLocation=viewport.CameraLocation;_lastTarget=viewport.CameraTarget;_lastUp=viewport.CameraUp;_lastLens=viewport.Camera35mmLensLength;_lastPerspective=viewport.IsPerspectiveProjection;
        try{CheckContext();foreach(var id in project.ObjectIds)_geometry.Add(id,document.Objects.FindId(id)!.Geometry.Duplicate());}
        catch{foreach(var g in _geometry.Values)g.Dispose();_projection.Dispose();throw;}
    }
    internal JewelleryAnimationProject Project{get;set;}
    internal void CheckContext()
    {
        if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=_document.RuntimeSerialNumber||_document.RuntimeSerialNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)!=Project.DocumentId||_document.ModelUnitSystem!=UnitSystem.Millimeters||JJJewelCadPlugin.Instance?.WorkspaceRevision(_document)!=Project.Revision||_document.Views.ActiveView?.ActiveViewport.Id!=_viewport||_view.ActiveViewport.DisplayMode?.Id!=_displayMode)throw new DomainValidationException("Animation document/revision/units/viewport changed; stop and recapture.");
        if(!_document.Objects.GetSelectedObjects(false,false).Select(o=>o.Id).OrderBy(x=>x).SequenceEqual(Project.ObjectIds.OrderBy(x=>x)))throw new DomainValidationException("Animation selection changed; no targets retargeted.");
        foreach(var id in Project.ObjectIds)
        {
            var obj=_document.Objects.FindId(id);if(obj is null||obj.IsHidden||obj.IsLocked||obj.IsReference||(_geometry.TryGetValue(id,out var baseline)&&!GeometryBase.GeometryEquals(obj.Geometry,baseline)))throw new DomainValidationException("Original jewellery changed/disappeared; animation refuses stale targets.");
        }
    }
    internal void Apply(int frame)
    {
        CheckContext();var viewport=_view.ActiveViewport;
        if(viewport.CameraLocation!=_lastLocation||viewport.CameraTarget!=_lastTarget||viewport.CameraUp!=_lastUp||viewport.Camera35mmLensLength!=_lastLens||viewport.IsPerspectiveProjection!=_lastPerspective)throw new DomainValidationException("Camera was manually moved; stop/reapprove rather than overwrite navigation.");
        var pose=Project.Pose(frame);
        _applied=true;
        var accepted=Project.Orthographic?viewport.ChangeToParallelProjection(true):viewport.ChangeToPerspectiveProjection(true,pose.LensMillimeters);
        if(!accepted)throw new DomainValidationException("Rhino refused requested camera projection.");
        viewport.SetCameraLocations(new Point3d(pose.Target.X,pose.Target.Y,pose.Target.Z),new Point3d(pose.Location.X,pose.Location.Y,pose.Location.Z));
        var up=Project.Motion==JewelleryCameraMotion.Orbit?Project.Axis switch{JewelleryOrbitAxis.X=>Vector3d.XAxis,JewelleryOrbitAxis.Y=>Vector3d.YAxis,_=>Vector3d.ZAxis}:Vector3d.ZAxis;
        var direction=viewport.CameraTarget-viewport.CameraLocation;direction.Unitize();if(Math.Abs(direction*up)>0.99)up=Vector3d.YAxis;viewport.CameraUp=up;
        _lastLocation=viewport.CameraLocation;_lastTarget=viewport.CameraTarget;_lastUp=viewport.CameraUp;_lastLens=viewport.Camera35mmLensLength;_lastPerspective=viewport.IsPerspectiveProjection;_view.Redraw();
    }
    internal string Restore()
    {
        if(_disposed)return "Session already closed.";
        if(!_applied)return "No camera preview was applied; original view retained.";
        try
        {
            var viewport=_view.ActiveViewport;
            if(viewport.Id!=_viewport||viewport.CameraLocation!=_lastLocation||viewport.CameraTarget!=_lastTarget||viewport.CameraUp!=_lastUp||viewport.Camera35mmLensLength!=_lastLens||viewport.IsPerspectiveProjection!=_lastPerspective)return "Manual/changed viewport retained; saved camera not overwritten. Original object geometry was never animated.";
            if(!viewport.SetViewProjection(_projection,false))return "Rhino refused camera restore; use previous view/manual recovery. No object geometry was animated.";
            viewport.SetCameraTarget(_originalTarget,false);_view.Redraw();_applied=false;return "Saved camera projection/target restored; no geometry mutation was requested.";
        }
        catch(Exception ex){return "Camera restore unconfirmed: "+ex.Message+". No object mutation was requested.";}
    }
    public void Dispose(){if(_disposed)return;Restore();_disposed=true;foreach(var geometry in _geometry.Values)geometry.Dispose();_projection.Dispose();}
}
