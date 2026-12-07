namespace JJ.JewelCad.Domain.Animation;

public enum JewelleryCameraMotion { Orbit, Keyframed }
public enum JewelleryOrbitAxis { X, Y, Z }
/// <summary>Versioned camera-only presentation binding over existing timeline/keyframe models. No mutation authority or geometry copies.</summary>
public sealed class JewelleryAnimationProject
{
    public JewelleryAnimationProject(Guid id,string documentId,string revision,IEnumerable<Guid> objectIds,AnimationTimeline timeline,
        JewelleryCameraMotion motion,AnimationVector centre,double radiusMm,double lensMm,double elevationDegrees,
        JewelleryOrbitAxis axis=JewelleryOrbitAxis.Z,bool orthographic=false)
    {
        if(id==Guid.Empty||(documentId is null || string.IsNullOrWhiteSpace(documentId))||documentId.Length>120||(revision is null || string.IsNullOrWhiteSpace(revision))||revision.Length>256)throw new DomainValidationException("Animation needs identity and explicit document/revision binding.");
        var ids=objectIds?.Take(201).ToArray()??throw new DomainValidationException("Actual object identities required.");
        if(ids.Length is <1 or >200||ids.Any(i=>i==Guid.Empty)||ids.Distinct().Count()!=ids.Length)throw new DomainValidationException("Select 1–200 unique actual object identities.");
        if(timeline is null||timeline.Time.TotalFrames is <2 or >1800||timeline.Tracks.Count!=1||timeline.Tracks[0].Target!=AnimationTrackTarget.Camera||!timeline.Tracks[0].Enabled||timeline.Tracks[0].Keyframes.Count<2||timeline.Tracks[0].Keyframes.Any(k=>!timeline.Time.Contains(k.Frame)||k.Position is null||k.RotationDegrees is null||k.Scale is not null||k.Visible.HasValue||k.JointAngleDegrees.HasValue))throw new DomainValidationException("Supported studio projects require one enabled camera track, 2+ complete camera keys and 2–1800 frames. Object/visibility/material/joint tracks unavailable here.");
        if(!Enum.IsDefined(typeof(JewelleryCameraMotion),motion)||!Enum.IsDefined(typeof(JewelleryOrbitAxis),axis)||centre is null||!Guard.IsFiniteValue(radiusMm)||radiusMm<=0||radiusMm>10000||!Guard.IsFiniteValue(lensMm)||lensMm<8||lensMm>300||!Guard.IsFiniteValue(elevationDegrees)||elevationDegrees<=-85||elevationDegrees>=85)throw new DomainValidationException("Invalid explicit camera/orbit geometry or lens/elevation.");
        Id=id;DocumentId=documentId;Revision=revision;ObjectIds=Array.AsReadOnly(ids);Timeline=timeline;Motion=motion;Centre=centre;RadiusMm=radiusMm;LensMm=lensMm;ElevationDegrees=elevationDegrees;Axis=axis;Orthographic=orthographic;
        // Validate every bounded frame: interpolation through the target must not create an undefined camera.
        for(var frame=0;frame<timeline.Time.TotalFrames;frame++)_ = Pose(frame);
    }
    public int SchemaVersion=>1;
    public Guid Id{get;}public string DocumentId{get;}public string Revision{get;}public IReadOnlyList<Guid> ObjectIds{get;}
    public AnimationTimeline Timeline{get;}public JewelleryCameraMotion Motion{get;}public AnimationVector Centre{get;}
    public double RadiusMm{get;}public double LensMm{get;}public double ElevationDegrees{get;}public JewelleryOrbitAxis Axis{get;}public bool Orthographic{get;}
    public CameraPose Pose(int frame)
    {
        if(!Timeline.Time.Contains(frame))throw new DomainValidationException("Frame outside project time range.");
        if(Motion==JewelleryCameraMotion.Keyframed)
        {
            var sample=Timeline.Tracks[0].Evaluate(frame)??throw new DomainValidationException("Camera track cannot evaluate.");
            return CameraPose.Create("studio","Camera keyframes",sample.Position!,sample.RotationDegrees!,LensMm);
        }
        // Half-open cycle: frame N is not exported; frame N-1 does not duplicate frame zero.
        var pose=CameraPose.Orbiting("studio","Exact camera orbit",Centre,CameraAnimation.FramingDistance(RadiusMm,LensMm),360d*frame/Timeline.Time.TotalFrames,ElevationDegrees,LensMm);
        var p=pose.Location-Centre;
        var relative=Axis switch {JewelleryOrbitAxis.X=>new AnimationVector(p.Z,p.X,p.Y),JewelleryOrbitAxis.Y=>new AnimationVector(p.Y,p.Z,p.X),_=>p};
        return CameraPose.Create("studio","Exact camera orbit",Centre+relative,Centre,LensMm);
    }
    public JewelleryAnimationProject WithTimeline(AnimationTimeline timeline,JewelleryCameraMotion? motion=null)=>new(Id,DocumentId,Revision,ObjectIds,timeline,motion??Motion,Centre,RadiusMm,LensMm,ElevationDegrees,Axis,Orthographic);
}
