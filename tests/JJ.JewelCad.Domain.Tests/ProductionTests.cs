using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Inventory;
using JJ.JewelCad.Domain.Production;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class ProductionTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void WorkflowRefusesDownstreamWorkUntilCurrentStageCompletes()
    {
        var first = new ProductionStageDefinition(Guid.NewGuid(), "TEST CAD", "Check file", false);
        var second = new ProductionStageDefinition(Guid.NewGuid(), "TEST QC", "Inspect", true);
        var workflow = new ProductionWorkflow(Guid.NewGuid(), new[] { first, second });
        Assert.Throws<DomainValidationException>(() => workflow.Transition(second.Id, Guid.NewGuid(),
            ProductionStageStatus.InProgress, At, "worker", "Skip"));
        workflow = workflow.Transition(first.Id, Guid.NewGuid(), ProductionStageStatus.InProgress, At, "worker", "Start");
        workflow = workflow.Transition(first.Id, Guid.NewGuid(), ProductionStageStatus.Completed, At.AddHours(1), "worker", "Done");
        Assert.Equal(second.Id, workflow.Current!.Definition.Id);
        Assert.False(workflow.AllRecordedStagesCompleted);
    }

    [Fact]
    public void ApprovalCannotBeSkippedOrSelfApproved()
    {
        var stage = new ProductionStage(new ProductionStageDefinition(Guid.NewGuid(), "TEST inspection", "TEST criteria", true));
        Assert.Throws<DomainValidationException>(() => stage.Transition(Guid.NewGuid(), ProductionStageStatus.Completed, At, "worker", "Skip"));
        stage = stage.Transition(Guid.NewGuid(), ProductionStageStatus.InProgress, At, "worker", "Start");
        stage = stage.Transition(Guid.NewGuid(), ProductionStageStatus.AwaitingApproval, At.AddHours(1), "worker", "Submit");
        Assert.Throws<DomainValidationException>(() => stage.Transition(Guid.NewGuid(), ProductionStageStatus.Completed,
            At.AddHours(2), "worker", "Self approve"));
        stage = stage.Transition(Guid.NewGuid(), ProductionStageStatus.Rejected, At.AddHours(2), "reviewer", "Defect");
        stage = stage.Transition(Guid.NewGuid(), ProductionStageStatus.Rework, At.AddHours(3), "supervisor", "Rework");
        Assert.Equal(4, stage.History.Count);
        Assert.Equal(ProductionStageStatus.Rework, stage.Status);
    }

    [Fact]
    public void WorkerCannotBeDoubleBookedButAdjacentBookingsFit()
    {
        var org = Guid.NewGuid(); var job = Guid.NewGuid();
        var resource = new WorkshopResource(Guid.NewGuid(), org, "TEST worker", WorkshopResourceKind.Worker, 1);
        var existing = new ProductionBooking(Guid.NewGuid(), org, job, resource.Id, At, At.AddHours(1));
        Assert.False(ProductionSchedule.Fits(resource,
            new ProductionBooking(Guid.NewGuid(), org, job, resource.Id, At.AddMinutes(30), At.AddHours(2)), new[] { existing }));
        Assert.True(ProductionSchedule.Fits(resource,
            new ProductionBooking(Guid.NewGuid(), org, job, resource.Id, At.AddHours(1), At.AddHours(2)), new[] { existing }));
    }

    [Fact]
    public void CapacityIsPeakConcurrentNotSumOfAllOverlappingBookings()
    {
        var org = Guid.NewGuid(); var job = Guid.NewGuid();
        var resource = new WorkshopResource(Guid.NewGuid(), org, "TEST station", WorkshopResourceKind.Workstation, 2);
        var existing = new[]
        {
            new ProductionBooking(Guid.NewGuid(), org, job, resource.Id, At, At.AddHours(1)),
            new ProductionBooking(Guid.NewGuid(), org, job, resource.Id, At.AddHours(1), At.AddHours(2))
        };
        Assert.True(ProductionSchedule.Fits(resource,
            new ProductionBooking(Guid.NewGuid(), org, job, resource.Id, At, At.AddHours(2)), existing));
    }

    [Fact]
    public void ReconciliationDoesNotTreatEstimateAsIssued()
    {
        var item = new StockItem(Guid.NewGuid(), Guid.NewGuid(), "TEST metal", StockCategory.Metal,
            StockUnit.Gram, 3, "TEST safe", At);
        var result = new MaterialReconciliation(Guid.NewGuid(), item, 12m, 10m, 1m, 8m, 0.5m, 0.5m);
        Assert.True(result.IsBalanced);
        Assert.Equal(12m, result.EstimatedRequirement);
        Assert.Equal(10m, result.Issued);
        Assert.Throws<DomainValidationException>(() => new MaterialReconciliation(Guid.NewGuid(), item, 12m, 10m, 1m, 10m, 0m, 0m));
    }

    [Fact]
    public void TimeCostUsesDecimalHoursAndRequiresCorrectionReason()
    {
        var entry = new ProductionTimeEntry(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), At, At.AddMinutes(90),
            100m, "INR", "TEST costing rate", At.AddDays(-1), "TEST recorder");
        Assert.Equal(1.5m, entry.Hours); Assert.Equal(150m, entry.UnroundedCost);
        Assert.Throws<DomainValidationException>(() => new ProductionTimeEntry(Guid.NewGuid(), entry.JobId,
            entry.WorkerId, At, At.AddHours(1), 100m, "INR", "TEST rate", At.AddDays(-1), "TEST recorder", entry.Id));
    }
}
