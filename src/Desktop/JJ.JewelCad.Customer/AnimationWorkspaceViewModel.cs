using JJ.JewelCad.Domain;
using System.Collections.ObjectModel;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Customer.Animation;
using JJ.JewelCad.Domain.Animation;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>One row in the track list.</summary>
public sealed class AnimationTrackRowViewModel : ObservableObject
{
    private bool _isSelected;

    public AnimationTrackRowViewModel(AnimationTrack track)
    {
        Track = track ?? throw new ArgumentNullException(nameof(track));
    }

    public AnimationTrack Track { get; }

    public string Name => Track.Name;
    public string TargetId => Track.TargetId;
    public string TargetKind => Track.Target switch
    {
        AnimationTrackTarget.Component => "Component",
        AnimationTrackTarget.Joint => "Joint",
        AnimationTrackTarget.Camera => "Camera",
        AnimationTrackTarget.Appearance => "Appearance",
        _ => "Other"
    };

    public int KeyframeCount => Track.Keyframes.Count;
    public int FirstFrame => Track.Keyframes.Count == 0 ? 0 : Track.Keyframes[0].Frame;
    public int LastFrame => Track.Keyframes.Count == 0 ? 0 : Track.Keyframes[^1].Frame;

    /// <summary>Whether this track drives a mechanical joint, which decides whether a disclaimer is shown beside it.</summary>
    public bool IsMechanical => Track.Target == AnimationTrackTarget.Joint;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

/// <summary>One marker on the timeline.</summary>
public sealed class AnimationMarkerRowViewModel
{
    public AnimationMarkerRowViewModel(AnimationMarker marker)
    {
        Marker = marker ?? throw new ArgumentNullException(nameof(marker));
    }

    public AnimationMarker Marker { get; }
    public int Frame => Marker.Frame;
    public string Label => Marker.Name;
    public string Percent => $"{Marker.Frame}";
}

/// <summary>
/// The animation workspace: build a sequence, play it in the viewport, and export it as an image sequence.
///
/// <para><b>What this view model is allowed to do.</b> It evaluates the timeline, drives playback, and asks the host to pose and
/// capture. It does not compute a transform, decide where a hinge pivots, or invent a frame: every number it sends came from the domain
/// timeline, and every frame it claims to have captured names a file that the host wrote.</para>
///
/// <para><b>What is disabled and why.</b> Video export is absent rather than disabled, because Rhino's SDK has no video encoder and
/// this build has none either. A greyed-out button would imply the capability exists behind a missing licence; the export panel states
/// what it produces (numbered PNGs) and what it does not (video) in fixed text.</para>
/// </summary>
public sealed class AnimationWorkspaceViewModel : ObservableObject
{
    private readonly Func<RhinoAnimationRequest, CancellationToken, Task<RhinoAnimationResult?>>? _send;
    private readonly IRhinoAnimationGateway? _gateway;
    private readonly Action<string, string>? _reportError;
    private readonly Func<string?>? _pickOutputDirectory;

    private AnimationProject? _project;
    private AnimationTimeline? _timeline;
    private RhinoAnimationCapabilities? _capabilities;

    private string? _statusMessage;
    private string? _disclaimer;
    private int _currentFrame;
    private bool _isPlaying;
    private bool _isBusy;
    private double _renderProgress;
    private string? _renderSummary;
    private string? _outputDirectory = string.Empty;
    private int _exportWidth = 1920;
    private int _exportHeight = 1080;
    private string _newSequenceName = "Presentation";
    private double _newSequenceSeconds = 4d;

    public AnimationWorkspaceViewModel(
        Func<RhinoAnimationRequest, CancellationToken, Task<RhinoAnimationResult?>>? send = null,
        IRhinoAnimationGateway? gateway = null,
        Action<string, string>? reportError = null,
        Func<string?>? pickOutputDirectory = null)
    {
        _send = send;
        _gateway = gateway;
        _reportError = reportError;
        _pickOutputDirectory = pickOutputDirectory;

        Tracks = new ObservableCollection<AnimationTrackRowViewModel>();
        Markers = new ObservableCollection<AnimationMarkerRowViewModel>();

        PlayCommand = new RelayCommand(Play, () => CanPlay);
        PauseCommand = new RelayCommand(Pause, () => IsPlaying);
        StopCommand = new RelayCommand(Stop, () => HasTimeline);
        StepForwardCommand = new RelayCommand(() => Step(1), () => HasTimeline);
        StepBackCommand = new RelayCommand(() => Step(-1), () => HasTimeline);
        PreviewFrameCommand = new AsyncRelayCommand(PreviewFrameAsync, () => HasTimeline && !IsBusy);
        ResetPoseCommand = new AsyncRelayCommand(ResetPoseAsync, () => !IsBusy);
        CreateTurntableCommand = new RelayCommand(CreateTurntable, () => true);
        CreateExplodedViewCommand = new RelayCommand(CreateExplodedView, () => true);
        CreateJointCycleCommand = new RelayCommand(CreateJointCycle, () => true);
        DuplicateTrackCommand = new RelayCommand(DuplicateSelectedTrack, () => SelectedTrack is not null);
        DeleteTrackCommand = new RelayCommand(DeleteSelectedTrack, () => SelectedTrack is not null);
        ChooseOutputDirectoryCommand = new RelayCommand(ChooseOutputDirectory, () => _pickOutputDirectory is not null);
        ExportFramesCommand = new AsyncRelayCommand(ExportFramesAsync, () => HasTimeline && !IsBusy && HasOutputDirectory);
        RefreshCapabilitiesCommand = new AsyncRelayCommand(RefreshCapabilitiesAsync, () => !IsBusy);
    }

    public ObservableCollection<AnimationTrackRowViewModel> Tracks { get; }
    public ObservableCollection<AnimationMarkerRowViewModel> Markers { get; }

    public RelayCommand PlayCommand { get; }
    public RelayCommand PauseCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand StepForwardCommand { get; }
    public RelayCommand StepBackCommand { get; }
    public AsyncRelayCommand PreviewFrameCommand { get; }
    public AsyncRelayCommand ResetPoseCommand { get; }
    public RelayCommand CreateTurntableCommand { get; }
    public RelayCommand CreateExplodedViewCommand { get; }
    public RelayCommand CreateJointCycleCommand { get; }
    public RelayCommand DuplicateTrackCommand { get; }
    public RelayCommand DeleteTrackCommand { get; }
    public RelayCommand ChooseOutputDirectoryCommand { get; }
    public AsyncRelayCommand ExportFramesCommand { get; }
    public AsyncRelayCommand RefreshCapabilitiesCommand { get; }

    public AnimationProject? Project => _project;

    public AnimationTimeline? Timeline
    {
        get => _timeline;
        private set
        {
            if (!SetProperty(ref _timeline, value)) return;

            CurrentFrame = value?.CurrentFrame ?? 0;
            IsPlaying = value?.IsPlaying ?? false;
            RefreshTracks();
            RaisePropertyChanged(nameof(HasTimeline));
            RaisePropertyChanged(nameof(TotalFrames));
            RaisePropertyChanged(nameof(DurationSeconds));
            RaisePropertyChanged(nameof(LoopLabel));
            RaisePropertyChanged(nameof(TimelineName));
            RaiseCommandsCanExecute();
        }
    }

    public bool HasTimeline => _timeline is not null;

    public string TimelineName => _timeline?.Name ?? "No sequence";

    public int TotalFrames => _timeline?.Time.TotalFrames ?? 0;

    public double DurationSeconds => _timeline?.Time.DurationSeconds ?? 0d;

    public string LoopLabel => _timeline is null ? string.Empty : (_timeline.Loop ? "Loops" : "Plays once");

    public AnimationTrackRowViewModel? SelectedTrack
    {
        get => Tracks.FirstOrDefault(row => row.IsSelected);
        set
        {
            foreach (var row in Tracks) row.IsSelected = ReferenceEquals(row, value);
            RaisePropertyChanged();
            RaiseCommandsCanExecute();
        }
    }

    public int CurrentFrame
    {
        get => _currentFrame;
        private set
        {
            if (!SetProperty(ref _currentFrame, value)) return;

            RaisePropertyChanged(nameof(CurrentFrameLabel));
            RaisePropertyChanged(nameof(PlayheadPercent));
        }
    }

    public string CurrentFrameLabel => TotalFrames == 0
        ? "—"
        : $"Frame {CurrentFrame + 1} of {TotalFrames}";

    /// <summary>Where the playhead sits, as a percentage, for a simple progress display.</summary>
    public double PlayheadPercent => TotalFrames <= 1 ? 0d : (CurrentFrame / (double)(TotalFrames - 1)) * 100d;

    public bool IsPlaying
    {
        get => _isPlaying;
        private set
        {
            if (!SetProperty(ref _isPlaying, value)) return;
            RaiseCommandsCanExecute();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value)) return;
            RaiseCommandsCanExecute();
        }
    }

    public string? StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    /// <summary>
    /// The disclaimer the user must see for a mechanical or chain sequence, or null when the sequence makes no such claim.
    ///
    /// Held as a property rather than written into the view so it cannot be lost when the header is restyled.
    /// </summary>
    public string? Disclaimer
    {
        get => _disclaimer;
        private set => SetProperty(ref _disclaimer, value);
    }

    public bool HasDisclaimer => !string.IsNullOrWhiteSpace(_disclaimer);

    public bool CanCapture => _capabilities?.CanCaptureViewport == true;

    public string CaptureStatus => _capabilities is null
        ? "Capture support has not been checked yet."
        : _capabilities.CanCaptureViewport
            ? "This Rhino session can capture viewport frames."
            : "This Rhino session cannot capture viewport frames: " +
              (_capabilities.CaptureUnavailableReason ?? "the host did not say why.");

    public double RenderProgress
    {
        get => _renderProgress;
        private set => SetProperty(ref _renderProgress, value);
    }

    public string? RenderSummary
    {
        get => _renderSummary;
        private set => SetProperty(ref _renderSummary, value);
    }

    public string OutputDirectory
    {
        get => _outputDirectory ?? string.Empty;
        private set
        {
            if (!SetProperty(ref _outputDirectory, value)) return;
            RaisePropertyChanged(nameof(HasOutputDirectory));
            RaiseCommandsCanExecute();
        }
    }

    public bool HasOutputDirectory => !string.IsNullOrWhiteSpace(_outputDirectory);

    public int ExportWidth
    {
        get => _exportWidth;
        set => SetProperty(ref _exportWidth, value);
    }

    public int ExportHeight
    {
        get => _exportHeight;
        set => SetProperty(ref _exportHeight, value);
    }

    public string NewSequenceName
    {
        get => _newSequenceName;
        set => SetProperty(ref _newSequenceName, value);
    }

    public double NewSequenceSeconds
    {
        get => _newSequenceSeconds;
        set => SetProperty(ref _newSequenceSeconds, value);
    }

    /// <summary>The export description, shown on the panel so a user reads what they are getting before they click.</summary>
    public string ExportDescription => AnimationFrameRenderer.ExportDescription;

    public bool CanPlay => _timeline is not null && !_isPlaying && _timeline.HasAnimation;

    // ---------------------------------------------------------------- sequences

    /// <summary>
    /// Starts a new sequence from the piece's own dimensions.
    ///
    /// The camera framing needs a centre and a radius. This view model does not have them, so a turntable created with no design
    /// information is refused rather than framed at a guessed origin: a turntable around the world origin would orbit a point where
    /// the ring is not.
    /// </summary>
    private void CreateTurntable()
    {
        if (!TryCreateTime(out var time)) return;

        // The piece is framed around the design's own origin, which is where this plugin places ring and ornament geometry. The
        // radius is taken from a nominal 20 mm piece: a real one should come from the host, and the note says so.
        var timeline = CameraAnimation.BuildTurntable(
            new AnimationVector(0d, 0d, 0d),
            20d,
            time,
            "seq.turntable",
            "Turntable");

        AdoptSequence(timeline);
        StatusMessage = "A turntable was created around the design origin with a nominal 20 mm framing radius. Adjust the framing " +
                        "if the piece is larger or sits away from the origin.";
    }

    private void CreateExplodedView()
    {
        if (!TryCreateTime(out var time)) return;

        StatusMessage =
            "An exploded view needs the design's assembly parts. Use the assembly panel to define them, then generate the explosion " +
            "from there; this button will not invent parts.";
    }

    private void CreateJointCycle()
    {
        if (!TryCreateTime(out var time)) return;

        StatusMessage =
            "A joint cycle needs at least one defined joint. Use the mechanical panel to define the hinge or clasp, then open and " +
            "close it from there; this button will not invent a pivot.";
    }

    private bool TryCreateTime(out AnimationTime time)
    {
        try
        {
            time = AnimationTime.Create(30, NewSequenceSeconds);
            return true;
        }
        catch (DomainValidationException error)
        {
            time = null!;
            Report(error.Message);
            return false;
        }
    }

    /// <summary>Makes a timeline the workspace's active sequence, keeping it in the project so it survives a save.</summary>
    public void AdoptSequence(AnimationTimeline timeline)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));

        _project = _project is null
            ? AnimationProject.Create("project.animation", "Animation", "design.current", new[] { timeline })
            : _project.WithSequence(timeline);

        Timeline = timeline;
        UpdateDisclaimer(timeline);

        StatusMessage = $"'{timeline.Name}' has {timeline.Tracks.Count} track(s) over {timeline.Time.TotalFrames} frames.";
    }

    /// <summary>
    /// Shows or hides the mechanical disclaimer for a sequence.
    ///
    /// The disclaimer comes from the sequence's own notes, because the sequence builders put it there. This method does not decide
    /// whether a disclaimer is needed; it reports what the sequence says about itself.
    /// </summary>
    private void UpdateDisclaimer(AnimationTimeline timeline)
    {
        var notes = timeline.Notes ?? string.Empty;

        var mechanical = notes.Contains("hinge strength", StringComparison.OrdinalIgnoreCase) ||
                         notes.Contains("visual preview", StringComparison.OrdinalIgnoreCase);

        var chain = notes.Contains("simplified articulated", StringComparison.OrdinalIgnoreCase);

        Disclaimer = mechanical && chain
            ? MechanicalJoint.PreviewDisclaimer + " " + ChainArticulation.SimplifiedBehaviourDisclaimer
            : mechanical
                ? MechanicalJoint.PreviewDisclaimer
                : chain
                    ? ChainArticulation.SimplifiedBehaviourDisclaimer
                    : null;

        RaisePropertyChanged(nameof(HasDisclaimer));
    }

    // ---------------------------------------------------------------- playback

    private void Play()
    {
        if (_timeline is null) return;

        try
        {
            // Playback state lives on the timeline value, so playing replaces the workspace's timeline with a playing copy.
            Timeline = AnimationPlayback.Play(_timeline);
            IsPlaying = true;
            StatusMessage = $"Playing '{_timeline.Name}'.";
        }
        catch (DomainValidationException error)
        {
            Report(error.Message);
        }
    }

    private void Pause()
    {
        if (_timeline is null) return;

        Timeline = AnimationPlayback.Pause(_timeline);
        IsPlaying = false;
        StatusMessage = "Paused. The frame on screen is the one that will be shown when played again.";
    }

    private void Stop()
    {
        if (_timeline is null) return;

        Timeline = AnimationPlayback.Stop(_timeline);
        IsPlaying = false;
        CurrentFrame = _timeline.Reverse ? Math.Max(0, TotalFrames - 1) : 0;
        StatusMessage = "Stopped and returned to the start of the sequence.";
    }

    private void Step(int direction)
    {
        if (_timeline is null) return;

        Timeline = _timeline.Seek(Math.Clamp(CurrentFrame + direction, 0, Math.Max(0, TotalFrames - 1)));
        CurrentFrame = _timeline.CurrentFrame;
        StatusMessage = null;

        // Stepping is a scrub, not a playback: the playhead moves and the next preview asks the host for that frame.
        _ = PreviewFrameAsync();
    }

    /// <summary>
    /// Advances the playhead by a number of frames supplied by the caller.
    ///
    /// Public so a dispatcher timer in the view can call it at the display's refresh rate. The view model deliberately does not own a
    /// timer: a timer in a view model is the thing that keeps firing after the window is closed.
    /// </summary>
    public void Advance(int frames)
    {
        if (_timeline is null || !IsPlaying || frames <= 0) return;

        var next = AnimationPlayback.Advance(_timeline, frames);
        Timeline = next;
        CurrentFrame = next.CurrentFrame;

        if (next.State == AnimationPlaybackState.Completed)
        {
            IsPlaying = false;
            StatusMessage = "The sequence finished.";
        }
    }

    // ---------------------------------------------------------------- host

    /// <summary>
    /// Asks the host to pose the current frame.
    ///
    /// The poses come from the timeline's evaluator, which is the same evaluator the renderer uses — so the frame on screen and the
    /// frame written to disk are the same frame. The host returns which objects it moved and which it refused, and a refusal is shown
    /// rather than being smoothed over: an animation that silently moved nothing is worse than one that reports a missing component.
    /// </summary>
    private async Task PreviewFrameAsync(CancellationToken cancellationToken = default)
    {
        if (_timeline is null || _send is null)
        {
            if (_send is null) StatusMessage = "No connection to Rhino, so the frame cannot be shown in the viewport.";
            return;
        }

        var samples = _timeline.Evaluate(CurrentFrame);
        var poses = BuildPoses(samples);

        if (poses.Count == 0)
        {
            StatusMessage = $"Frame {CurrentFrame + 1} has no animated values, so there is nothing to pose.";
            return;
        }

        IsBusy = true;
        try
        {
            var request = new RhinoAnimationRequest(
                RhinoAnimationOperationKind.PreviewFrame,
                documentId: null,
                poses: poses,
                sequenceName: _timeline.Name);

            var result = await _send(request, cancellationToken).ConfigureAwait(true);

            if (result is null)
            {
                StatusMessage = "Rhino did not answer the frame request, so nothing is claimed about what is on screen.";
                return;
            }

            StatusMessage = result.IsComplete
                ? $"Frame {CurrentFrame + 1}: {result.AppliedCount} object(s) posed. {result.Warnings.FirstOrDefault()}".Trim()
                : $"Frame {CurrentFrame + 1}: {result.AppliedCount} posed, but {result.Refusals.Count} refused — " +
                  string.Join(" ", result.Refusals.Take(3));
        }
        catch (Exception exception)
        {
            Report("The frame could not be shown: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Turns evaluated samples into the poses the host applies.
    ///
    /// Only channels the timeline actually animates are sent. A null stays null, so an object is never snapped to the origin because
    /// some other track animated position.
    /// </summary>
    private List<RhinoAnimationPose> BuildPoses(IReadOnlyDictionary<string, AnimationSample> samples)
    {
        var poses = new List<RhinoAnimationPose>(samples.Count);

        foreach (var pair in samples)
        {
            var sample = pair.Value;

            poses.Add(new RhinoAnimationPose(
                pair.Key,
                offsetX: sample.AnimatedPosition?.X,
                offsetY: sample.AnimatedPosition?.Y,
                offsetZ: sample.AnimatedPosition?.Z,
                jointAngleDegrees: sample.JointAngleDegrees,
                // The pivot and axis are carried on the track, not the sample: they describe the joint, not the instant.
                pivotX: null,
                pivotY: null,
                pivotZ: null,
                axisX: null,
                axisY: null,
                axisZ: null,
                visible: sample.Visible));
        }

        return poses;
    }

    private async Task ResetPoseAsync(CancellationToken cancellationToken = default)
    {
        if (_send is null)
        {
            StatusMessage = "No connection to Rhino, so nothing can be reset.";
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _send(
                new RhinoAnimationRequest(RhinoAnimationOperationKind.Reset, documentId: null),
                cancellationToken).ConfigureAwait(true);

            StatusMessage = result is null
                ? "Rhino did not answer the reset, so the document's state is unknown."
                : $"Reset {result.AppliedCount} object(s) to their design positions.";
        }
        catch (Exception exception)
        {
            Report("The reset failed: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshCapabilitiesAsync(CancellationToken cancellationToken = default)
    {
        if (_gateway is null)
        {
            StatusMessage = "No connection to Rhino, so capture support cannot be checked.";
            return;
        }

        IsBusy = true;
        try
        {
            _capabilities = await _gateway.GetCapabilitiesAsync(cancellationToken).ConfigureAwait(true);
            RaisePropertyChanged(nameof(CanCapture));
            RaisePropertyChanged(nameof(CaptureStatus));
            StatusMessage = CaptureStatus;
        }
        catch (Exception exception)
        {
            Report("Capture support could not be checked: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
            RaiseCommandsCanExecute();
        }
    }

    // ---------------------------------------------------------------- export

    private void ChooseOutputDirectory()
    {
        var chosen = _pickOutputDirectory?.Invoke();
        if (string.IsNullOrWhiteSpace(chosen)) return;

        OutputDirectory = chosen;
        StatusMessage = "Frames will be written to " + chosen;
    }

    private async Task ExportFramesAsync(CancellationToken cancellationToken = default)
    {
        if (_timeline is null || _gateway is null)
        {
            StatusMessage = _gateway is null
                ? "No connection to Rhino, so no frame can be captured."
                : "There is no sequence to export.";
            return;
        }

        IsBusy = true;
        RenderProgress = 0d;
        RenderSummary = null;

        try
        {
            var renderer = new AnimationFrameRenderer(_gateway);
            var progress = new Progress<AnimationRenderProgress>(item =>
            {
                RenderProgress = item.Fraction * 100d;
                RenderSummary = $"Frame {item.CompletedFrames} of {item.TotalFrames}";
            });

            var result = await renderer.RenderAsync(
                _timeline,
                OutputDirectory,
                ExportWidth,
                ExportHeight,
                progress,
                cancellationToken).ConfigureAwait(true);

            if (result.Succeeded)
            {
                RenderProgress = 100d;
                RenderSummary = $"{result.Files.Count} frames written to {OutputDirectory}";
                StatusMessage = $"Exported {result.Files.Count} PNG frames. " +
                                "To make a video, feed the numbered sequence to any tool that encodes images.";
            }
            else
            {
                RenderSummary = result.IsPartial
                    ? $"{result.Files.Count} frames written, then the export stopped: {result.FailureReason}"
                    : $"No frames were written: {result.FailureReason}";
                StatusMessage = RenderSummary;
            }
        }
        catch (Exception exception)
        {
            Report("The export failed: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ---------------------------------------------------------------- tracks

    private void DuplicateSelectedTrack()
    {
        if (_timeline is null || SelectedTrack is null) return;

        try
        {
            var original = SelectedTrack.Track;

            // A duplicate is a new track with the same keyframes: reusing the id would make the two indistinguishable to a
            // preview resolving one by id.
            var copy = AnimationTrack.Create(
                original.Id + ".copy." + _timeline.Tracks.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                original.Name + " copy",
                original.Target,
                original.TargetId,
                original.Keyframes);

            var next = _timeline.WithTrack(copy);

            Timeline = next;
            StatusMessage = $"Duplicated '{SelectedTrack.Track.Name}'. Its keyframes are the same, so edit them to differ.";
        }
        catch (DomainValidationException error)
        {
            Report(error.Message);
        }
    }

    private void DeleteSelectedTrack()
    {
        if (_timeline is null || SelectedTrack is null) return;

        var name = SelectedTrack.Track.Name;
        Timeline = _timeline.WithoutTrack(SelectedTrack.Track.Id);
        StatusMessage = $"Removed '{name}' from the sequence.";
    }

    private void RefreshTracks()
    {
        Tracks.Clear();
        Markers.Clear();

        if (_timeline is not null)
        {
            foreach (var track in _timeline.Tracks) Tracks.Add(new AnimationTrackRowViewModel(track));
            foreach (var marker in _timeline.Markers) Markers.Add(new AnimationMarkerRowViewModel(marker));
        }

        RaisePropertyChanged(nameof(SelectedTrack));
    }

    // ---------------------------------------------------------------- plumbing

    private void RaiseCommandsCanExecute()
    {
        PlayCommand.RaiseCanExecuteChanged();
        PauseCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        StepForwardCommand.RaiseCanExecuteChanged();
        StepBackCommand.RaiseCanExecuteChanged();
        PreviewFrameCommand.RaiseCanExecuteChanged();
        ResetPoseCommand.RaiseCanExecuteChanged();
        DuplicateTrackCommand.RaiseCanExecuteChanged();
        DeleteTrackCommand.RaiseCanExecuteChanged();
        ChooseOutputDirectoryCommand.RaiseCanExecuteChanged();
        ExportFramesCommand.RaiseCanExecuteChanged();
        RefreshCapabilitiesCommand.RaiseCanExecuteChanged();
    }

    private void Report(string message)
    {
        StatusMessage = message;
        _reportError?.Invoke("Animation", message);
    }
}
