using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Animation;

/// <summary>A named point on the timeline, for navigating a sequence and for describing what a section is for.</summary>
public sealed record AnimationMarker
{
    private AnimationMarker(int frame, string name, string? description)
    {
        Frame = frame;
        Name = name;
        Description = description;
    }

    public int Frame { get; }
    public string Name { get; }

    /// <summary>What happens at this marker, so a sequence reads as a story rather than a set of times.</summary>
    public string? Description { get; }

    public static AnimationMarker Create(int frame, string name, string? description = null)
    {
        if (frame < 0)
            throw new DomainValidationException("A marker cannot sit before the start of the timeline.", nameof(frame));

        return new AnimationMarker(
            frame,
            ValidationFinding.Require(name, nameof(name), 80),
            ValidationFinding.Optional(description, 300, nameof(description)));
    }
}

/// <summary>
/// The animation state machine.
///
/// <para>Four states, and the distinction that matters is <see cref="Completed"/> versus <see cref="Stopped"/>: after a completed
/// playback the playhead is at the end, after a stop it is at the start, and a UI that conflated them would offer the wrong
/// button.</para>
/// </summary>
public enum AnimationPlaybackState
{
    /// <summary>Not running. The playhead is wherever the user left it.</summary>
    Stopped = 0,

    /// <summary>Advancing.</summary>
    Playing = 1,

    /// <summary>Held at a frame. Resuming continues from there, unlike a stop.</summary>
    Paused = 2,

    /// <summary>Reached the last frame. Distinct from stopped so the UI can offer replay rather than play.</summary>
    Completed = 3
}

/// <summary>
/// A complete animation: a time base, the tracks that compose it, markers, and the playback state.
///
/// <para><b>What a timeline is not.</b> It holds no geometry and no Rhino object. It names component ids; the host adapter resolves
/// those against the live document at preview time. That separation is what lets a timeline be saved, reopened, reviewed and
/// thrown away with no possibility of touching a design.</para>
///
/// <para><b>Immutable.</b> Every edit returns a new timeline, so a caller always holds a value it can roll back to, and an export
/// evaluating a sequence cannot have it changed underneath by a concurrent edit.</para>
/// </summary>
public sealed class AnimationTimeline
{
    public const int MaximumTracks = 512;
    public const int MaximumMarkers = 256;

    private readonly AnimationTrack[] _tracks;
    private readonly AnimationMarker[] _markers;

    private AnimationTimeline(
        string id,
        string name,
        AnimationTime time,
        AnimationTrack[] tracks,
        AnimationMarker[] markers,
        AnimationPlaybackState state,
        int currentFrame,
        bool loop,
        bool reverse,
        double speed,
        string? notes)
    {
        Id = id;
        Name = name;
        Time = time;
        _tracks = tracks;
        _markers = markers;
        State = state;
        CurrentFrame = currentFrame;
        Loop = loop;
        Reverse = reverse;
        Speed = speed;
        Notes = notes;
    }

    public string Id { get; }
    public string Name { get; }
    public AnimationTime Time { get; }

    /// <summary>The tracks, in the order they were added so a UI list does not reshuffle.</summary>
    public IReadOnlyList<AnimationTrack> Tracks => Array.AsReadOnly(_tracks);

    public IReadOnlyList<AnimationMarker> Markers => Array.AsReadOnly(_markers);

    public AnimationPlaybackState State { get; }

    /// <summary>The playhead.</summary>
    public int CurrentFrame { get; }

    /// <summary>Whether playback returns to the start at the end.</summary>
    public bool Loop { get; }

    /// <summary>Whether playback runs backwards, which is how an exploded view is reassembled.</summary>
    public bool Reverse { get; }

    /// <summary>A speed multiplier. 1 is real time.</summary>
    public double Speed { get; }

    public string? Notes { get; }

    public bool IsPlaying => State == AnimationPlaybackState.Playing;
    public bool HasAnimation => _tracks.Any(track => !track.IsEmpty);

    /// <summary>The tracks that animate a particular target, which is what the editor shows in one row.</summary>
    public IReadOnlyList<AnimationTrack> TracksFor(string targetId) =>
        Array.AsReadOnly(_tracks
            .Where(track => string.Equals(track.TargetId, targetId, StringComparison.OrdinalIgnoreCase))
            .ToArray());

    /// <summary>Every distinct target this timeline touches, in a stable order.</summary>
    public IReadOnlyList<string> Targets =>
        Array.AsReadOnly(_tracks.Select(track => track.TargetId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToArray());

    /// <summary>
    /// Evaluates every track at a frame, keyed by track id.
    ///
    /// <para>The whole composition at one frame, in one pass, pure. This is the single entry point both the viewport preview and the
    /// image-sequence export use, so a preview and an exported frame cannot disagree.</para>
    /// </summary>
    public IReadOnlyDictionary<string, AnimationSample> Evaluate(int frame)
    {
        var result = new Dictionary<string, AnimationSample>(StringComparer.Ordinal);
        foreach (var track in _tracks)
        {
            if (track.Evaluate(frame) is { } sample) result[track.Id] = sample;
        }

        return result;
    }

    /// <summary>
    /// The composed sample for one target at a frame.
    ///
    /// A target may legitimately have several tracks — position and visibility, say — so this merges them in track order rather than
    /// letting the last one win outright. Returns null when nothing animates the target, which is different from "animated to
    /// zero" and must not snap a component to the origin.
    /// </summary>
    public AnimationSample? EvaluateTarget(string targetId, int frame)
    {
        AnimationVector? position = null;
        AnimationVector? rotation = null;
        AnimationVector? scale = null;
        bool? visible = null;
        double? jointAngle = null;
        var found = false;

        foreach (var track in _tracks.Where(track => string.Equals(track.TargetId, targetId, StringComparison.OrdinalIgnoreCase)))
        {
            if (track.Evaluate(frame) is not { } sample) continue;

            found = true;
            position = sample.AnimatedPosition ?? position;
            rotation = sample.RotationDegrees ?? rotation;
            scale = sample.Scale ?? scale;
            visible = sample.Visible ?? visible;
            jointAngle = sample.JointAngleDegrees ?? jointAngle;
        }

        return found ? AnimationSample.Compose(position, rotation, scale, visible, jointAngle) : null;
    }

    // ------------------------------------------------------------------ editing

    public AnimationTimeline WithTrack(AnimationTrack track)
    {
        if (track is null) throw new ArgumentNullException(nameof(track));

        var index = Array.FindIndex(_tracks, item => string.Equals(item.Id, track.Id, StringComparison.Ordinal));
        AnimationTrack[] next;

        if (index < 0)
        {
            if (_tracks.Length >= MaximumTracks)
                throw new DomainValidationException($"A timeline holds at most {MaximumTracks} tracks.", nameof(track));

            next = _tracks.Append(track).ToArray();
        }
        else
        {
            next = (AnimationTrack[])_tracks.Clone();
            next[index] = track;
        }

        return Copy(tracks: next);
    }

    public AnimationTimeline WithoutTrack(string trackId) =>
        Copy(tracks: _tracks.Where(item => !string.Equals(item.Id, trackId, StringComparison.Ordinal)).ToArray());

    public AnimationTrack? Track(string trackId) =>
        Array.Find(_tracks, item => string.Equals(item.Id, trackId, StringComparison.Ordinal));

    public AnimationTimeline WithMarker(AnimationMarker marker)
    {
        if (marker is null) throw new ArgumentNullException(nameof(marker));

        var next = _markers.Where(item => item.Frame != marker.Frame).Append(marker)
            .OrderBy(item => item.Frame).ToArray();

        if (next.Length > MaximumMarkers)
            throw new DomainValidationException($"A timeline holds at most {MaximumMarkers} markers.", nameof(marker));

        return Copy(markers: next);
    }

    public AnimationTimeline WithoutMarkerAt(int frame) =>
        Copy(markers: _markers.Where(item => item.Frame != frame).ToArray());

    /// <summary>Moves the playhead, clamped to the timeline.</summary>
    public AnimationTimeline Seek(int frame) => Copy(currentFrame: Time.Clamp(frame));

    public AnimationTimeline WithState(AnimationPlaybackState state) => Copy(state: state);

    public AnimationTimeline WithLoop(bool loop) => Copy(loop: loop);

    public AnimationTimeline WithReverse(bool reverse) => Copy(reverse: reverse);

    /// <summary>
    /// Sets the playback speed, bounded to [0.1, 8].
    ///
    /// At zero, playback would never advance and a loop would hang; above eight a preview stops being reviewable and the export
    /// frame budget becomes a surprise rather than a decision.
    /// </summary>
    public AnimationTimeline WithSpeed(double speed)
    {
        if (!Guard.IsFiniteValue(speed) || speed < 0.1d || speed > 8d)
            throw new DomainValidationException("Playback speed must be within [0.1, 8].", nameof(speed));

        return Copy(speed: speed);
    }

    public AnimationTimeline WithTime(AnimationTime time)
    {
        if (time is null) throw new ArgumentNullException(nameof(time));

        // Changing the duration can leave the playhead past the end, which would then evaluate to the last frame silently.
        return Copy(time: time, currentFrame: time.Clamp(CurrentFrame));
    }

    public AnimationTimeline Renamed(string name) =>
        Copy(name: ValidationFinding.Require(name, nameof(name), 120));

    public AnimationTimeline WithNotes(string? notes) =>
        Copy(notes: ValidationFinding.Optional(notes, 2000, nameof(notes)));

    /// <summary>
    /// A copy with a new id, for duplicating a sequence.
    ///
    /// Track ids are re-keyed with the new timeline's id so two copies never share one: a preview resolving a track id would
    /// otherwise find one of each.
    /// </summary>
    public AnimationTimeline Duplicated(string newId, string newName)
    {
        var cleanNewId = ValidationFinding.Require(newId, nameof(newId), 120);

        return new AnimationTimeline(
            cleanNewId,
            ValidationFinding.Require(newName, nameof(newName), 120),
            Time,
            _tracks.Select(track => AnimationTrack.Create(
                cleanNewId + "." + track.Id, track.Name, track.Target, track.TargetId, track.Keyframes, track.Enabled)).ToArray(),
            (AnimationMarker[])_markers.Clone(),
            AnimationPlaybackState.Stopped,
            0,
            Loop,
            Reverse,
            Speed,
            Notes);
    }

    /// <summary>
    /// The single constructor for every edited copy.
    ///
    /// Named arguments with `??` fallbacks, so adding a member later cannot silently reset it to a default in one path and not
    /// another — which is the class of bug that makes an immutable type drift out of sync with itself.
    /// </summary>
    private AnimationTimeline Copy(
        string? id = null,
        string? name = null,
        AnimationTime? time = null,
        AnimationTrack[]? tracks = null,
        AnimationMarker[]? markers = null,
        AnimationPlaybackState? state = null,
        int? currentFrame = null,
        bool? loop = null,
        bool? reverse = null,
        double? speed = null,
        string? notes = null,
        bool clearNotes = false) =>
        new(
            id ?? Id,
            name ?? Name,
            time ?? Time,
            tracks ?? _tracks,
            markers ?? _markers,
            state ?? State,
            currentFrame ?? CurrentFrame,
            loop ?? Loop,
            reverse ?? Reverse,
            speed ?? Speed,
            clearNotes ? null : notes ?? Notes);

    public static AnimationTimeline Create(
        string id,
        string name,
        AnimationTime time,
        IEnumerable<AnimationTrack>? tracks = null,
        IEnumerable<AnimationMarker>? markers = null,
        bool loop = false,
        bool reverse = false,
        double speed = 1d,
        string? notes = null)
    {
        if (time is null) throw new ArgumentNullException(nameof(time));

        var cleanTracks = (tracks ?? Array.Empty<AnimationTrack>()).Where(item => item is not null).ToArray();
        var cleanMarkers = (markers ?? Array.Empty<AnimationMarker>()).Where(item => item is not null)
            .OrderBy(item => item.Frame).ToArray();

        if (cleanTracks.Length > MaximumTracks)
            throw new DomainValidationException($"A timeline holds at most {MaximumTracks} tracks.", nameof(tracks));
        if (cleanMarkers.Length > MaximumMarkers)
            throw new DomainValidationException($"A timeline holds at most {MaximumMarkers} markers.", nameof(markers));

        var duplicate = cleanTracks.GroupBy(item => item.Id, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new DomainValidationException(
                $"Two tracks share the id '{duplicate.Key}'. A preview resolving that id would find one of them at random.",
                nameof(tracks));

        if (!Guard.IsFiniteValue(speed) || speed < 0.1d || speed > 8d)
            throw new DomainValidationException("Playback speed must be within [0.1, 8].", nameof(speed));

        return new AnimationTimeline(
            ValidationFinding.Require(id, nameof(id), 120),
            ValidationFinding.Require(name, nameof(name), 120),
            time,
            cleanTracks,
            cleanMarkers,
            AnimationPlaybackState.Stopped,
            0,
            loop,
            reverse,
            speed,
            ValidationFinding.Optional(notes, 2000, nameof(notes)));
    }
}
