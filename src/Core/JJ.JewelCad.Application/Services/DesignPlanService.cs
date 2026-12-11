using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

public sealed class DesignPlanService : IDesignPlanService
{
    private readonly IGeometryOperationService _geometry;
    private readonly DesignPlanValidationService _validation;
    private readonly IAuditLog _auditLog;

    public DesignPlanService(IGeometryOperationService geometry, DesignPlanValidationService validation, IAuditLog auditLog)
    {
        _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
        _validation = validation ?? throw new ArgumentNullException(nameof(validation));
        _auditLog = auditLog ?? throw new ArgumentNullException(nameof(auditLog));
    }

    public async Task<DesignPlan> CreateAsync(
        string documentId,
        string documentRevision,
        string actorId,
        IEnumerable<DesignPlanStep> steps,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var materialized = steps?.Take(501).ToList() ?? throw new ArgumentNullException(nameof(steps));
        _validation.GetExecutionOrder(materialized);
        var plan = new DesignPlan(Guid.NewGuid().ToString("N"), documentId, documentRevision, actorId, materialized);
        await _auditLog.WriteAsync(
            new AuditEvent(Guid.NewGuid().ToString("N"), actorId, "design.plan.created", "DesignPlan", plan.PlanId, plan.PlanId, DateTimeOffset.UtcNow),
            cancellationToken).ConfigureAwait(false);
        return plan;
    }

    public async Task<IReadOnlyList<ServiceResult<string>>> ExecuteApprovedAsync(
        DesignPlan plan,
        string approvalId,
        string currentDocumentRevision,
        CancellationToken cancellationToken)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));
        if ((approvalId is null || string.IsNullOrWhiteSpace(approvalId)) || approvalId.Length > 200)
            throw new ArgumentException("A bounded user approval ID is required.", nameof(approvalId));
        if (!string.Equals(plan.DocumentRevision, currentDocumentRevision, StringComparison.Ordinal))
        {
            return new[] { ServiceResult<string>.Failure(new ServiceError("document.revision_changed", "The active document changed after the plan was created.")) };
        }

        await _auditLog.WriteAsync(
            new AuditEvent(Guid.NewGuid().ToString("N"), plan.CreatedBy, "design.plan.approved", "DesignPlan", plan.PlanId, approvalId, DateTimeOffset.UtcNow),
            cancellationToken).ConfigureAwait(false);

        var results = new List<ServiceResult<string>>();
        var revision = currentDocumentRevision;
        try
        {
            foreach (var step in _validation.GetExecutionOrder(plan.Steps))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var stepApprovalId = CreateStepApprovalId(approvalId, plan.PlanId, step.StepId);
                var result = await _geometry.ExecuteAsync(step.Operation, plan.DocumentId, revision, stepApprovalId, cancellationToken).ConfigureAwait(false);
                results.Add(result);
                if (!result.IsSuccess) break;
                revision = result.Value ?? revision;
            }

            var action = results.Any(result => !result.IsSuccess) ? "design.plan.execution.partial" : "design.plan.execution.completed";
            await _auditLog.WriteAsync(
                new AuditEvent(Guid.NewGuid().ToString("N"), plan.CreatedBy, action, "DesignPlan", plan.PlanId, approvalId, DateTimeOffset.UtcNow),
                cancellationToken).ConfigureAwait(false);
            return results.AsReadOnly();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await WriteOutcomeBestEffortAsync(plan, approvalId, "design.plan.execution.canceled").ConfigureAwait(false);
            throw;
        }
        catch
        {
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
