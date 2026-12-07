using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Rendering;

/// <summary>Where a queued render is.</summary>
public enum RenderQueueItemState
{
    /// <summary>Waiting its turn. Nothing has been attempted.</summary>
    Pending = 0,

    /// <summary>Being rendered now. At most one item is in this state at a time.</summary>
    Running = 1,

    /// <summary>Finished, with a file that exists.</summary>
    Completed = 2,

    /// <summary>Stopped by the user. Files already written are kept.</summary>
    Cancelled = 3,

    /// <summary>Failed, with the reason recorded.</summary>
    Failed = 4,

    /// <summary>The output directory or a required file was not usable, so it never started.</summary>
    Rejected = 5
}

/// <summary>
/// One render in the queue: what to render, where it goes, and what happened.
///
/// <para><b>Why a job records the scene version.</b> A queue holds several scenes and a user may edit one while the queue runs. Recording
/// the version at the moment the item was queued means the file produced can be traced to the specification that produced it, even if the
/// scene has since moved on. Without it, a render and its scene disagree and nobody can tell which one changed.</para>
/// </summary>
public sealed record RenderQueueItem
{
    private RenderQueueItem(
        string id,
        string sceneId,
        int sceneVersion,
        string sceneName,
        RenderOutput output,
        RenderQueueItemState state,
        double progressFraction,
        string? filePath,
        string? error,
        DateTimeOffset queuedAt,
        DateTimeOffset? startedAt,
        DateTimeOffset? finishedAt)
    {
        Id = id;
        SceneId = sceneId;
        SceneVersion = sceneVersion;
        SceneName = sceneName;
        Output = output;
        State = state;
        ProgressFraction = progressFraction;
        FilePath = filePath;
        Error = error;
        QueuedAt = queuedAt;
        StartedAt = startedAt;
        FinishedAt = finishedAt;
    }

    public string Id { get; private init; }
    public string SceneId { get; private init; }
    public int SceneVersion { get; private init; }
    public string SceneName { get; private init; }
    public RenderOutput Output { get; private init; }
    public RenderQueueItemState State { get; private init; }

    /// <summary>0 to 1. Only meaningful while the item is running; a completed item reports 1.</summary>
    public double ProgressFraction { get; private init; }

    /// <summary>The file written, set only when the state is <see cref="RenderQueueItemState.Completed"/>.</summary>
    public string? FilePath { get; private init; }

    /// <summary>Why the item failed, set only when the state is <see cref="RenderQueueItemState.Failed"/> or Rejected.</summary>
    public string? Error { get; private init; }

    public DateTimeOffset QueuedAt { get; private init; }
    public DateTimeOffset? StartedAt { get; private init; }
    public DateTimeOffset? FinishedAt { get; private init; }

    public bool IsFinished =>
        State is RenderQueueItemState.Completed or RenderQueueItemState.Cancelled
              or RenderQueueItemState.Failed or RenderQueueItemState.Rejected;

    /// <summary>How long it took, when it finished.</summary>
    public TimeSpan? Duration => StartedAt is { } start && FinishedAt is { } end ? end - start : null;

    public int ProgressPercent =>
        (int)Math.Round(ClampUnit(ProgressFraction) * 100d, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Clamps a fraction into [0, 1].
    ///
    /// A local helper rather than the framework's clamp, which the Domain's netstandard2.0 target does not have. Written out rather
    /// than referenced so the whole project compiles against the one framework it declares.
    /// </summary>
    private static double ClampUnit(double value) =>
        double.IsNaN(value) ? 0d : (value < 0d ? 0d : (value > 1d ? 1d : value));

    public RenderQueueItem WithProgress(double progress)
    {
        if (State != RenderQueueItemState.Running)
            throw new DomainValidationException("Progress can only be reported on a running render.", nameof(progress));

        return this with { ProgressFraction = ClampUnit(progress) };
    }

    internal RenderQueueItem Started(DateTimeOffset at) =>
        this with { State = RenderQueueItemState.Running, StartedAt = at, ProgressFraction = 0d };

    /// <summary>
    /// Finishes the item.
    ///
    /// A completed item must name a file. The check is here rather than at the call site because "completed with no file" is exactly the
    /// fabricated success this project must never produce, and a state machine that cannot represent it cannot be misused.
    /// </summary>
    internal RenderQueueItem Finished(RenderQueueItemState state, string? filePath, string? error, DateTimeOffset at)
    {
        if (state == RenderQueueItemState.Completed && (filePath is null || string.IsNullOrWhiteSpace(filePath)))
            throw new DomainValidationException(
                "A completed render must name the file it wrote. A render reported as complete with no file is a success message " +
                "with nothing behind it.",
                nameof(filePath));

        if (state is RenderQueueItemState.Failed or RenderQueueItemState.Rejected && (error is null || string.IsNullOrWhiteSpace(error)))
            throw new DomainValidationException(
                "A failed render must record why. A failure with no reason cannot be acted on.",
                nameof(error));

        return this with
        {
            State = state,
            FilePath = state == RenderQueueItemState.Completed ? filePath : FilePath,
            Error = error,
            FinishedAt = at,
            ProgressFraction = state == RenderQueueItemState.Completed ? 1d : ProgressFraction
        };
    }

    public static RenderQueueItem Create(
        string id,
        RenderScene scene,
        RenderOutput output,
        string? validationProblem = null)
    {
        if (scene is null) throw new ArgumentNullException(nameof(scene));
        if (output is null) throw new ArgumentNullException(nameof(output));

        var problems = new List<string>();
        if (!(validationProblem is null || string.IsNullOrWhiteSpace(validationProblem))) problems.Add(validationProblem);
        problems.AddRange(scene.ReadinessProblems());

        if ((output.OutputDirectory is null || string.IsNullOrWhiteSpace(output.OutputDirectory)))
            problems.Add("No output directory was chosen, so there is nowhere to write the file.");

        if (output.TransparentBackground && !scene.Backdrop.IsTransparent)
            problems.Add(
                $"A transparent background was requested but the scene's backdrop is {scene.Backdrop.Kind}. The alpha channel would " +
                "contain the backdrop composited behind the piece, so the export would not be transparent. Clear the backdrop first.");

        if (scene.Backdrop.NeedsImageFile && !System.IO.File.Exists(scene.Backdrop.ImagePath))
            problems.Add(
                $"The scene's backdrop image '{scene.Backdrop.ImagePath}' does not exist, so the background would be blank.");

        var rejected = problems.Count > 0;

        return new RenderQueueItem(
            ValidationFinding.Require(id, nameof(id), 120),
            scene.Id,
            scene.Version,
            scene.Name,
            output,
            rejected ? RenderQueueItemState.Rejected : RenderQueueItemState.Pending,
            rejected ? 0d : 0d,
            null,
            rejected ? string.Join(" ", problems) : null,
            DateTimeOffset.UtcNow,
            null,
            rejected ? DateTimeOffset.UtcNow : null);
    }
}

/// <summary>
/// A queue of renders.
///
/// <para><b>What the queue guarantees.</b> At most one item runs at a time, so two renders never compete for the same viewport and a
/// capture is never taken while another renderer is drawing. Items are processed in the order they were added. A finished item's state
/// cannot be changed back, and a completed item must name its file.</para>
///
/// <para><b>What it deliberately does not do.</b> It does not render. This type is a state machine and an ordering; the host performs the
/// capture and reports back. That keeps the queue testable without a document and keeps the scheduling policy in one place.
/// </para>
/// </summary>
public sealed class RenderQueue
{
    public const int MaximumItems = 500;

    private readonly List<RenderQueueItem> _items = new();

    public IReadOnlyList<RenderQueueItem> Items => _items.AsReadOnly();

    public int Count => _items.Count;

    public int PendingCount => _items.Count(item => item.State == RenderQueueItemState.Pending);

    public int CompletedCount => _items.Count(item => item.State == RenderQueueItemState.Completed);

    public int FailedCount => _items.Count(item =>
        item.State is RenderQueueItemState.Failed or RenderQueueItemState.Rejected);

    public RenderQueueItem? Running => _items.FirstOrDefault(item => item.State == RenderQueueItemState.Running);

    public bool IsIdle => Running is null && PendingCount == 0;

    /// <summary>Overall progress across the queue, counting finished items as complete.</summary>
    public double OverallProgress => _items.Count == 0
        ? 0d
        : _items.Sum(item => item.IsFinished ? 1d : item.ProgressFraction) / _items.Count;

    /// <summary>
    /// Adds a render.
    ///
    /// An item whose scene is not ready is still added, in the Rejected state, with the reason. Dropping it silently would leave a user
    /// with a queue that quietly did less than they asked for.
    /// </summary>
    public RenderQueueItem Add(RenderQueueItem item)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));

        if (_items.Count >= MaximumItems)
            throw new DomainValidationException($"A render queue holds at most {MaximumItems} items.", nameof(item));

        if (_items.Any(existing => string.Equals(existing.Id, item.Id, StringComparison.Ordinal)))
            throw new DomainValidationException($"An item with the id '{item.Id}' is already queued.", nameof(item));

        // Two items writing the same file means whichever finished last wins and the other's work is lost without a word.
        var clash = _items.FirstOrDefault(existing =>
            !existing.IsFinished &&
            string.Equals(existing.Output.FilePath, item.Output.FilePath, StringComparison.OrdinalIgnoreCase));

        if (clash is not null)
            throw new DomainValidationException(
                $"'{item.Output.FilePath}' is already the output of the queued item '{clash.SceneName}'. Two renders writing one file " +
                "would mean one of them silently overwrote the other.",
                nameof(item));

        _items.Add(item);
        return item;
    }

    /// <summary>The next item to render, and marks it running.</summary>
    public RenderQueueItem? StartNext()
    {
        if (Running is not null) return Running;

        var next = _items.FirstOrDefault(item => item.State == RenderQueueItemState.Pending);
        if (next is null) return null;

        var started = next.Started(DateTimeOffset.UtcNow);
        Replace(started);
        return started;
    }

    public RenderQueueItem? ReportProgress(string itemId, double progress)
    {
        var item = Find(itemId);
        if (item is null || item.State != RenderQueueItemState.Running) return item;

        var updated = item.WithProgress(progress);
        Replace(updated);
        return updated;
    }

    public RenderQueueItem? Complete(string itemId, string filePath)
    {
        var item = Find(itemId);
        if (item is null || item.State != RenderQueueItemState.Running) return item;

        var updated = item.Finished(RenderQueueItemState.Completed, filePath, null, DateTimeOffset.UtcNow);
        Replace(updated);
        return updated;
    }

    public RenderQueueItem? Fail(string itemId, string reason)
    {
        var item = Find(itemId);
        if (item is null || item.State != RenderQueueItemState.Running) return item;

        var updated = item.Finished(RenderQueueItemState.Failed, null, reason, DateTimeOffset.UtcNow);
        Replace(updated);
        return updated;
    }

    /// <summary>
    /// Cancels an item.
    ///
    /// A running item is left to the caller to stop — this only records the intention, because the render loop owns the cancellation token
    /// and a state machine cannot stop a capture that is already in flight.
    /// </summary>
    public RenderQueueItem? Cancel(string itemId, string? reason = null)
    {
        var item = Find(itemId);
        if (item is null || item.IsFinished) return item;

        var updated = item.Finished(
            RenderQueueItemState.Cancelled,
            item.FilePath,
            reason ?? "Cancelled by the user.",
            DateTimeOffset.UtcNow);

        Replace(updated);
        return updated;
    }

    /// <summary>Cancels everything not yet finished, for a window closing.</summary>
    public int CancelAll()
    {
        var cancelled = 0;
        foreach (var item in _items.Where(item => !item.IsFinished).ToArray())
        {
            Cancel(item.Id);
            cancelled++;
        }

        return cancelled;
    }

    /// <summary>Removes finished items, keeping anything still pending so a user does not lose work by clearing history.</summary>
    public int ClearFinished()
    {
        var removed = _items.RemoveAll(item => item.IsFinished);
        return removed;
    }

    public RenderQueueItem? Find(string itemId) =>
        _items.FirstOrDefault(item => string.Equals(item.Id, itemId, StringComparison.Ordinal));

    private void Replace(RenderQueueItem item)
    {
        var index = _items.FindIndex(existing => string.Equals(existing.Id, item.Id, StringComparison.Ordinal));
        if (index >= 0) _items[index] = item;
    }
}
