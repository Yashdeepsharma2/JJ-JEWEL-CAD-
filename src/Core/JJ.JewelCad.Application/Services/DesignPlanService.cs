using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Execution;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

public sealed class DesignPlanService : IDesignPlanService
{
    private readonly IGeometryOperationService _geometry;
    private readonly DesignPlanValidationService _validation;
    private readonly IAuditLog _auditLog;
    private readonly IPlanExecutionGuard _executionGuard;

    public DesignPlanService(IGeometryOperationService geometry, DesignPlanValidationService validation, IAuditLog auditLog, IPlanExecutionGuard executionGuard)
    {
        _executionGuard = executionGuard ?? throw new ArgumentNullException(nameof(executionGuard));
        _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
        _validation = validation ?? throw new ArgumentNullException(nameof(validation));
        _auditLog = auditLog ?? throw new ArgumentNullException(nameof(auditLog));
    }

    public async Task<DesignPlan> CreateAsync(
        string documentId,
        string documentRevision,
        string actorId,
        IEnumerable<DesignPlanStep> steps,
        CancellationToken cancellationToken, PlanAuthoringEvidence? authoring = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var materialized = steps?.Take(501).ToList() ?? throw new ArgumentNullException(nameof(steps));
        _validation.GetExecutionOrder(materialized);
        var plan = new DesignPlan(Guid.NewGuid().ToString("N"), documentId, documentRevision, actorId, materialized, authoring);
        await _auditLog.WriteAsync(
            new AuditEvent(Guid.NewGuid().ToString("N"), actorId, "design.plan.created", "DesignPlan", plan.PlanId, plan.PlanId, DateTimeOffset.UtcNow),
            cancellationToken).ConfigureAwait(false);
        return plan;
    }

    public async Task<IReadOnlyList<ServiceResult<string>>> ExecuteApprovedAsync(
        DesignPlan plan,
        string approvalId,
        string currentDocumentRevision,
        CancellationToken cancellationToken,
        IProgress<PlanExecutionProgress>? progress = null,
        PlanExecutionControl? control = null)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));
        if ((approvalId is null || string.IsNullOrWhiteSpace(approvalId)) || approvalId.Length > 160 || approvalId.Any(char.IsControl))
            throw new ArgumentException("A bounded user approval ID is required.", nameof(approvalId));
        if (!string.Equals(plan.DocumentRevision, currentDocumentRevision, StringComparison.Ordinal))
        {
            return new[] { ServiceResult<string>.Failure(new ServiceError("document.revision_changed", "The active document changed after the plan was created.")) };
        }

        cancellationToken.ThrowIfCancellationRequested();
        var order = _validation.GetExecutionOrder(plan.Steps); // Validate all before consuming an attempt/dispatching anything.
        foreach (var step in order) _ = JJ.JewelCad.Application.Planning.TypedPlanToolCatalogue.Require(step.Operation, 1, false);
        using var lease = _executionGuard.Acquire(plan, approvalId);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lifetime.CancelAfter(TimeSpan.FromMinutes(10));
        var token = lifetime.Token;
        var results = new List<ServiceResult<string>>();
        var revision = currentDocumentRevision;
        var dispatched = false;
        string? currentStep = null;
        void Report(PlanExecutionState state, string notice)
        {
            var snapshot = new PlanExecutionProgress(1, plan.PlanId, state, currentStep, results.Count(r => r.IsSuccess), order.Count, revision, DateTimeOffset.UtcNow, notice);
            lease.Record(snapshot); // Durable BEFORE mutation; journal failure must stop scheduling.
            try { progress?.Report(snapshot); } catch { /* Display callback cannot authorize, retry or change execution. */ }
        }
        try
        {
            Report(PlanExecutionState.Ready, "Approved immutable plan reserved. No automatic retry; per-document lock held.");
            await _auditLog.WriteAsync(new AuditEvent(Guid.NewGuid().ToString("N"), plan.CreatedBy, "design.plan.approved", "DesignPlan", plan.PlanId, approvalId, DateTimeOffset.UtcNow), token).ConfigureAwait(false);
            foreach (var step in order)
            {
                currentStep = step.StepId;
                token.ThrowIfCancellationRequested();
                if (control?.PauseRequested == true)
                {
                    Report(PlanExecutionState.Paused, "Paused between steps only; prior geometry not rolled back. Resume retains expected revision; host must reject external document edits.");
                    await control.WaitIfPausedAsync(token).ConfigureAwait(false);
                }
                Report(PlanExecutionState.Running, "Typed step about to dispatch; mutation outcome may become uncertain on transport failure/cancellation.");
                dispatched = true;
                var result = await _geometry.ExecuteAsync(step.Operation, plan.DocumentId, revision, CreateStepApprovalId(approvalId, plan.PlanId, step.StepId), token).ConfigureAwait(false);
                dispatched = false;
                if (!result.IsSuccess)
                {
                    results.Add(result);
                    Report(PlanExecutionState.Failed, "Step failed. Dependents not scheduled; inspect host outcome before any new plan. No automatic retry or rollback claim.");
                    break;
                }
                if (string.IsNullOrWhiteSpace(result.Value) || result.Value!.Length > 120 || result.Value!.Any(char.IsControl) || result.Value == revision)
                {
                    Report(PlanExecutionState.OutcomeUnknown, "Mutation response lacked a distinct bounded revision. Stop and reconcile; do not retry.");
                    throw new InvalidOperationException("Host mutation result cannot establish the next document revision.");
                }
                results.Add(result);
                revision = result.Value!;
                Report(PlanExecutionState.Ready, "Step acknowledged with a new document revision; this is not geometry/manufacturing validation or rollback evidence.");
            }
            var failed = results.Any(r => !r.IsSuccess);
            Report(failed ? PlanExecutionState.Failed : PlanExecutionState.Succeeded, failed ? "Execution stopped at failure; earlier successful steps may remain." : "All typed dispatches acknowledged. Inspect geometry; no automatic rollback/manufacturing certificate.");
            await _auditLog.WriteAsync(new AuditEvent(Guid.NewGuid().ToString("N"), plan.CreatedBy, failed ? "design.plan.execution.partial" : "design.plan.execution.completed", "DesignPlan", plan.PlanId, approvalId, DateTimeOffset.UtcNow), token).ConfigureAwait(false);
            return results.AsReadOnly();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            try { Report(dispatched ? PlanExecutionState.OutcomeUnknown : PlanExecutionState.Cancelled, "Scheduling stopped. Prior geometry may remain; an in-flight mutation cannot be assumed canceled or rolled back. Reconcile before any new plan."); } catch { }
            await WriteOutcomeBestEffortAsync(plan, approvalId, "design.plan.execution.canceled").ConfigureAwait(false);
            throw;
        }
        catch
        {
            try { Report(PlanExecutionState.OutcomeUnknown, "Execution/journal failure; stop and inspect host plus retained attempt marker. Never auto-resume/retry."); } catch { }
            await WriteOutcomeBestEffortAsync(plan, approvalId, "design.plan.execution.failed").ConfigureAwait(false);
            throw;
        }
    }

    private async Task WriteOutcomeBestEffortAsync(DesignPlan plan, string approvalId, string action)
    {
        try
        {
            await _auditLog.WriteAsync(
                new AuditEvent(Guid.NewGuid().ToString("N"), plan.CreatedBy, action, "DesignPlan", plan.PlanId, approvalId, DateTimeOffset.UtcNow),
                CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            // Preserve the original cancellation or operation failure; the approval event was already persisted.
        }
    }

    private static string CreateStepApprovalId(string approvalId, string planId, string stepId)
    {
        var material = Encoding.UTF8.GetBytes($"JJ-JEWEL-CAD|approval|{approvalId}|{planId}|{stepId}");
        byte[]? digest = null;
        try
        {
            using (var sha = SHA256.Create()) digest = sha.ComputeHash(material);
            return BitConverter.ToString(digest).Replace("-", string.Empty).ToLowerInvariant();
        }
        finally
        {
            Array.Clear(material, 0, material.Length);
            if (digest is not null) Array.Clear(digest, 0, digest.Length);
        }
    }
}
