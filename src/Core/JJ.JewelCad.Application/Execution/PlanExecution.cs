using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Execution;

public enum PlanExecutionState { Queued, Ready, Running, AwaitingApproval, Paused, Succeeded, Failed, Cancelled, OutcomeUnknown }
public sealed record PlanExecutionProgress(int SchemaVersion, string PlanId, PlanExecutionState State, string? StepId,
    int CompletedSteps, int TotalSteps, string DocumentRevision, DateTimeOffset ObservedAt, string Notice);
public interface IPlanExecutionLease : IDisposable
{
    public void Record(PlanExecutionProgress progress);
}
public interface IPlanExecutionGuard
{
    /// <summary>Zero queue; reserve attempt durably before any mutation. Refusal must not be retried as a mutation.</summary>
    public IPlanExecutionLease Acquire(DesignPlan plan, string approvalId);
}

/// <summary>Pause only at step boundaries. Resume never changes approval, expected revision, or retries an operation.</summary>
public sealed class PlanExecutionControl
{
    private readonly object _gate = new();
    private readonly SemaphoreSlim _signal = new(0, 1);
    private bool _paused;
    public bool PauseRequested { get { lock (_gate) return _paused; } }
    public void RequestPause() { lock (_gate) _paused = true; }
    public void Resume()
    {
        lock (_gate) { _paused = false; if (_signal.CurrentCount == 0) _signal.Release(); }
    }
    public async Task WaitIfPausedAsync(CancellationToken token)
    {
        while (PauseRequested) await _signal.WaitAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
    }
}
