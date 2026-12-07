using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Animation;

/// <summary>
/// A saved animation project: one or more sequences, the design they belong to, and the metadata needed to reproduce them.
///
/// <para><b>What makes a project reopenable.</b> Every sequence is stored as data — times, tracks, keyframes, joint angles, camera
/// poses — with no reference to a live object. The only link to the document is the design id and the component ids inside the
/// tracks. Reopening therefore needs the design, not the objects that happened to exist when it was saved, which is what lets an
/// animation outlive a Rhino session.</para>
///
/// <para><b>What is deliberately not stored.</b> No geometry, no transforms applied to a document, no cached render. A project is a
/// description of motion; applying it is a separate, explicit act that the host performs and can refuse.</para>
/// </summary>
public sealed record AnimationProject
{
    public const int MaximumSequences = 64;
    public const int MaximumNameLength = 120;

    private readonly IReadOnlyList<AnimationTimeline> _sequences;

    private AnimationProject(
        string id,
        string name,
        string designId,
        string? designVersion,
        IReadOnlyList<AnimationTimeline> sequences,
        string? activeSequenceId,
        DateTimeOffset savedAt,
        string? savedBy,
        string? notes)
    {
        Id = id;
        Name = name;
        DesignId = designId;
        DesignVersion = designVersion;
        _sequences = sequences;
        ActiveSequenceId = activeSequenceId;
        SavedAt = savedAt;
        SavedBy = savedBy;
        Notes = notes;
    }

    public string Id { get; }
    public string Name { get; }

    /// <summary>The design this animation belongs to. The link that has to resolve for a project to be useful.</summary>
    public string DesignId { get; }

    /// <summary>
    /// The design version the animation was authored against, or null.
    ///
    /// Recorded because a sequence that animated a three-stone ring will not line up with a later two-stone version of the same
    /// design: the component ids it targets would be missing. Reopening against a different version is allowed but reported.
    /// </summary>
    public string? DesignVersion { get; }

    public IReadOnlyList<AnimationTimeline> Sequences => _sequences;

    /// <summary>Which sequence the editor should open on, or null.</summary>
    public string? ActiveSequenceId { get; }

    public DateTimeOffset SavedAt { get; }
    public string? SavedBy { get; }
    public string? Notes { get; }

    public AnimationTimeline? ActiveSequence =>
        ActiveSequenceId is null
            ? _sequences.FirstOrDefault()
            : _sequences.FirstOrDefault(sequence =>
                string.Equals(sequence.Id, ActiveSequenceId, StringComparison.Ordinal));

    /// <summary>Every component id any sequence in this project targets, so a host can check them against the document at once.</summary>
    public IReadOnlyList<string> ReferencedTargetIds =>
        Array.AsReadOnly(_sequences
            .SelectMany(sequence => sequence.Tracks
                .Where(track => track.Target == AnimationTrackTarget.Component || track.Target == AnimationTrackTarget.Joint)
                .Select(track => track.TargetId))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToArray());

    public AnimationTimeline? Sequence(string sequenceId) =>
        _sequences.FirstOrDefault(sequence => string.Equals(sequence.Id, sequenceId, StringComparison.Ordinal));

    public AnimationProject WithSequence(AnimationTimeline sequence)
    {
        if (sequence is null) throw new ArgumentNullException(nameof(sequence));

        var index = _sequences.ToList().FindIndex(item => string.Equals(item.Id, sequence.Id, StringComparison.Ordinal));
        var next = _sequences.ToList();

        if (index < 0)
        {
            if (next.Count >= MaximumSequences)
                throw new DomainValidationException($"A project holds at most {MaximumSequences} sequences.", nameof(sequence));

            next.Add(sequence);
        }
        else
        {
            next[index] = sequence;
        }

        return Copy(sequences: next.ToArray(), activeSequenceId: ActiveSequenceId ?? sequence.Id);
    }

    public AnimationProject WithoutSequence(string sequenceId)
    {
        var next = _sequences.Where(item => !string.Equals(item.Id, sequenceId, StringComparison.Ordinal)).ToArray();

        return Copy(
            sequences: next,
            activeSequenceId: string.Equals(ActiveSequenceId, sequenceId, StringComparison.Ordinal)
                ? next.FirstOrDefault()?.Id
                : ActiveSequenceId,
            clearActive: string.Equals(ActiveSequenceId, sequenceId, StringComparison.Ordinal) && next.Length == 0);
    }

    public AnimationProject WithActiveSequence(string? sequenceId) =>
        Copy(activeSequenceId: sequenceId, clearActive: sequenceId is null);

    public AnimationProject Renamed(string name) =>
        Copy(name: ValidationFinding.Require(name, nameof(name), MaximumNameLength));

    /// <summary>
    /// The component ids a sequence targets that a given set of available ids does not contain.
    ///
    /// This is the check that turns "the animation did not play" into "the animation targets a component that is no longer in this
    /// design", which is the difference between a mystery and a fix.
    /// </summary>
    public IReadOnlyList<string> FindMissingTargets(IEnumerable<string> availableComponentIds)
    {
        if (availableComponentIds is null) throw new ArgumentNullException(nameof(availableComponentIds));

        var available = new HashSet<string>(availableComponentIds, StringComparer.OrdinalIgnoreCase);
        return Array.AsReadOnly(ReferencedTargetIds.Where(id => !available.Contains(id)).ToArray());
    }

    private AnimationProject Copy(
        string? id = null,
        string? name = null,
        string? designId = null,
        string? designVersion = null,
        AnimationTimeline[]? sequences = null,
        string? activeSequenceId = null,
        bool clearActive = false,
        string? notes = null,
        bool clearNotes = false) =>
        new(
            id ?? Id,
            name ?? Name,
            designId ?? DesignId,
            designVersion ?? DesignVersion,
            sequences ?? _sequences.ToArray(),
            clearActive ? null : activeSequenceId ?? ActiveSequenceId,
            SavedAt,
            SavedBy,
            clearNotes ? null : notes ?? Notes);

    public static AnimationProject Create(
        string id,
        string name,
        string designId,
        IEnumerable<AnimationTimeline>? sequences = null,
        string? designVersion = null,
        string? activeSequenceId = null,
        DateTimeOffset? savedAt = null,
        string? savedBy = null,
        string? notes = null)
    {
        var clean = (sequences ?? Array.Empty<AnimationTimeline>()).Where(item => item is not null).ToArray();

        if (clean.Length > MaximumSequences)
            throw new DomainValidationException($"A project holds at most {MaximumSequences} sequences.", nameof(sequences));

        var duplicate = clean.GroupBy(item => item.Id, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new DomainValidationException(
                $"Two sequences share the id '{duplicate.Key}'. A project would reopen one of them at random.",
                nameof(sequences));

        if (activeSequenceId is not null &&
            !clean.Any(item => string.Equals(item.Id, activeSequenceId, StringComparison.Ordinal)))
            throw new DomainValidationException(
                $"The active sequence '{activeSequenceId}' is not one of the project's sequences.",
                nameof(activeSequenceId));

        return new AnimationProject(
            ValidationFinding.Require(id, nameof(id), 120),
            ValidationFinding.Require(name, nameof(name), MaximumNameLength),
            ValidationFinding.Require(designId, nameof(designId), 120),
            ValidationFinding.Optional(designVersion, 80, nameof(designVersion)),
            Array.AsReadOnly(clean),
            activeSequenceId ?? clean.FirstOrDefault()?.Id,
            savedAt ?? DateTimeOffset.UtcNow,
            ValidationFinding.Optional(savedBy, 120, nameof(savedBy)),
            ValidationFinding.Optional(notes, 2000, nameof(notes)));
    }
}
