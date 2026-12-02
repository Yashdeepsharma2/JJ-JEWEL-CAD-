using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

public sealed class DesignPlanServiceTests
{
    [Fact]
    public async Task ExecuteApprovedAsync_RejectsAStaleDocumentBeforeCallingRhino()
    {
        var geometry = new RecordingGeometryService();
        var audit = new RecordingAuditLog();
        var service = new DesignPlanService(geometry, new DesignPlanValidationService(), audit);
        var plan = CreatePlan();

        var result = await service.ExecuteApprovedAsync(plan, "approval-id", "revision-2", CancellationToken.None);

        Assert.Single(result);
        Assert.False(result[0].IsSuccess);
        Assert.Equal("document.revision_changed", result[0].Error?.Code);
        Assert.Empty(geometry.ApprovalIds);
        Assert.Empty(audit.Events);
    }

    [Fact]
    public async Task ExecuteApprovedAsync_UsesChainedRevisionsAndUniqueOneTimeApprovalIds()
    {
        var geometry = new RecordingGeometryService();
        var audit = new RecordingAuditLog();
        var service = new DesignPlanService(geometry, new DesignPlanValidationService(), audit);
        var plan = CreatePlan();

        var result = await service.ExecuteApprovedAsync(plan, "approval-id", "revision-1", CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.All(result, item => Assert.True(item.IsSuccess));
        Assert.Equal(new[] { "document-1", "document-1" }, geometry.ExpectedDocumentIds);
        Assert.Equal(new[] { "revision-1", "revision-2" }, geometry.ExpectedRevisions);
        Assert.Equal(2, geometry.ApprovalIds.Distinct(StringComparer.Ordinal).Count());
        Assert.All(geometry.ApprovalIds, id => Assert.Matches("^[0-9a-f]{64}$", id));
        Assert.Contains(audit.Events, item => item.Action == "design.plan.approved");
        Assert.Contains(audit.Events, item => item.Action == "design.plan.execution.completed");
    }

    private static DesignPlan CreatePlan() => new(
        "plan-1",
        "document-1",
        "revision-1",
        "user-1",
        new[]
        {
            new DesignPlanStep("point", GeometryOperation.CreatePoint(0, 0, 0)),
            new DesignPlanStep("sphere", GeometryOperation.CreateSphere(1, 0, 0, 0.5), new[] { "point" })
        });

    private sealed class RecordingGeometryService : IGeometryOperationService
    {
        public List<string> ExpectedDocumentIds { get; } = new();
        public List<string> ExpectedRevisions { get; } = new();
        public List<string> ApprovalIds { get; } = new();

        public Task<ServiceResult<string>> ExecuteAsync(GeometryOperation operation, string expectedDocumentId, string expectedDocumentRevision, string approvalId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ExpectedDocumentIds.Add(expectedDocumentId);
            ExpectedRevisions.Add(expectedDocumentRevision);
            ApprovalIds.Add(approvalId);
            return Task.FromResult(ServiceResult<string>.Success($"revision-{ExpectedRevisions.Count + 1}"));
        }
    }

    private sealed class RecordingAuditLog : IAuditLog
    {
        public List<AuditEvent> Events { get; } = new();

        public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Events.Add(auditEvent);
            return Task.CompletedTask;
        }
    }
}
