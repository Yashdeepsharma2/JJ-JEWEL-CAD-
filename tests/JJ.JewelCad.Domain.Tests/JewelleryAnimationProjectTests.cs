using JJ.JewelCad.Domain.Animation;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class JewelleryAnimationProjectTests
{
    private static AnimationTimeline Timeline(int fps=24,double duration=4)=>AnimationTimeline.Create("s","Studio",AnimationTime.Create(fps,duration),new[]{AnimationTrack.Create("camera","Camera",AnimationTrackTarget.Camera,"active",new[]{AnimationKeyframe.Create(0,position:new AnimationVector(20,0,10),rotationDegrees:AnimationVector.Zero),AnimationKeyframe.Create(AnimationTime.Create(fps,duration).LastFrame,position:new AnimationVector(0,20,10),rotationDegrees:AnimationVector.Zero)})});
    private static JewelleryAnimationProject Project(JewelleryCameraMotion motion=JewelleryCameraMotion.Orbit,JewelleryOrbitAxis axis=JewelleryOrbitAxis.Z)=>new(Guid.NewGuid(),"42","42:1",new[]{Guid.NewGuid()},Timeline(),motion,AnimationVector.Zero,10,50,20,axis);
    [Fact]public void FrameCountUsesExistingTimeBase(){var p=Project();Assert.Equal(96,p.Timeline.Time.TotalFrames);Assert.Equal(95,p.Timeline.Time.LastFrame);}
    [Fact]public void OrbitHasConstantRadius(){var p=Project();var expected=(p.Pose(0).Location-p.Centre).Length;for(var f=0;f<96;f++)Assert.Equal(expected,(p.Pose(f).Location-p.Centre).Length,8);}
    [Fact]public void LoopExportDoesNotDuplicateEndpoint(){var p=Project();Assert.True((p.Pose(0).Location-p.Pose(95).Location).Length>0.01);}
    [Theory][InlineData(JewelleryOrbitAxis.X)][InlineData(JewelleryOrbitAxis.Y)][InlineData(JewelleryOrbitAxis.Z)]public void EveryAxisPreservesOrbitRadius(JewelleryOrbitAxis axis){var p=Project(axis:axis);Assert.Equal((p.Pose(0).Location-p.Centre).Length,(p.Pose(20).Location-p.Centre).Length,8);}
    [Fact]public void KeyframedPathUsesExistingInterpolation(){var p=Project(JewelleryCameraMotion.Keyframed);Assert.Equal(20,p.Pose(0).Location.X);Assert.Equal(20,p.Pose(95).Location.Y);}
    [Fact]public void OutsideFramesRefused(){var p=Project();Assert.Throws<DomainValidationException>(()=>p.Pose(-1));Assert.Throws<DomainValidationException>(()=>p.Pose(96));}
    [Fact]public void MissingObjectIdentityRefused()=>Assert.Throws<DomainValidationException>(()=>new JewelleryAnimationProject(Guid.NewGuid(),"42","42:1",Array.Empty<Guid>(),Timeline(),JewelleryCameraMotion.Orbit,AnimationVector.Zero,10,50,20));
    [Fact]public void DuplicateIdentityRefused(){var id=Guid.NewGuid();Assert.Throws<DomainValidationException>(()=>new JewelleryAnimationProject(Guid.NewGuid(),"42","42:1",new[]{id,id},Timeline(),JewelleryCameraMotion.Orbit,AnimationVector.Zero,10,50,20));}
    [Fact]public void EmptyProjectIdentityRefused()=>Assert.Throws<DomainValidationException>(()=>new JewelleryAnimationProject(Guid.Empty,"42","42:1",new[]{Guid.NewGuid()},Timeline(),JewelleryCameraMotion.Orbit,AnimationVector.Zero,10,50,20));
    [Fact]public void OverBudgetTimeRefused()=>Assert.Throws<DomainValidationException>(()=>new JewelleryAnimationProject(Guid.NewGuid(),"42","42:1",new[]{Guid.NewGuid()},Timeline(60,60),JewelleryCameraMotion.Orbit,AnimationVector.Zero,10,50,20));
    [Fact]public void ObjectTracksCannotSlipIntoCameraProject()
    {
        var track=AnimationTrack.Create("object","Object",AnimationTrackTarget.Component,"id",Timeline().Tracks[0].Keyframes);
        var timeline=AnimationTimeline.Create("s","Studio",AnimationTime.Create(24,4),new[]{track});
        Assert.Throws<DomainValidationException>(()=>new JewelleryAnimationProject(Guid.NewGuid(),"42","42:1",new[]{Guid.NewGuid()},timeline,JewelleryCameraMotion.Orbit,AnimationVector.Zero,10,50,20));
    }
    [Fact]public void CoincidentKeyframeCameraTargetRefused(){var p=Project();var bad=p.Timeline.WithTrack(p.Timeline.Tracks[0].WithKeyframe(AnimationKeyframe.Create(0,position:AnimationVector.Zero,rotationDegrees:AnimationVector.Zero)));Assert.Throws<DomainValidationException>(()=>p.WithTimeline(bad,JewelleryCameraMotion.Keyframed));}
    [Fact]public void PlaybackPauseStopReuseExistingStateMachine(){var p=Project();var playing=AnimationPlayback.Play(p.Timeline);var advanced=AnimationPlayback.Advance(playing,5);Assert.Equal(5,advanced.CurrentFrame);Assert.Equal(AnimationPlaybackState.Paused,AnimationPlayback.Pause(advanced).State);Assert.Equal(0,AnimationPlayback.Stop(advanced).CurrentFrame);}
    [Fact]public void KeysAreOrderedAndCanBeDeleted(){var track=Timeline().Tracks[0].WithKeyframe(AnimationKeyframe.Create(40,position:new AnimationVector(10,10,10),rotationDegrees:AnimationVector.Zero));Assert.Equal(new[]{0,40,95},track.Keyframes.Select(k=>k.Frame));Assert.Equal(2,track.WithoutKeyframeAt(40).Keyframes.Count);}
    [Fact]public void FrameSequenceUsesUniqueOrderedNames(){var output=new ViewportSequenceOutput(640,480,96);var frames=output.Frames(CancellationToken.None).ToArray();Assert.Equal(Enumerable.Range(0,96),frames);Assert.Equal(96,frames.Select(output.FileBaseName).Distinct().Count());Assert.Equal("frame-000095",output.FileBaseName(95));}
    [Fact]public void CancelledSequenceDoesNotContinue(){using var cts=new CancellationTokenSource();var output=new ViewportSequenceOutput(640,480,96);using var frames=output.Frames(cts.Token).GetEnumerator();Assert.True(frames.MoveNext());cts.Cancel();Assert.Throws<OperationCanceledException>(()=>frames.MoveNext());}
    [Fact]public void ExportBudgetIsHardLimit()=>Assert.Throws<DomainValidationException>(()=>new ViewportSequenceOutput(2048,2048,600));
    [Fact]public void FrameFilenameCannotEscapeRange()=>Assert.Throws<DomainValidationException>(()=>new ViewportSequenceOutput(640,480,96).FileBaseName(96));
}
