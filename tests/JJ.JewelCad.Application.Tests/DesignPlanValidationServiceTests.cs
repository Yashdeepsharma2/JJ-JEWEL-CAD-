using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

public sealed class DesignPlanValidationServiceTests
{
    private readonly DesignPlanValidationService _validation = new();

    [Fact]
    public void GetExecutionOrder_PlacesDependenciesBeforeTheirDependents()
    {
        var first = new DesignPlanStep("first", GeometryOperation.CreatePoint(0, 0, 0));
        var second = new DesignPlanStep("second", GeometryOperation.CreatePoint(1, 0, 0), new[] { "first" });
        var third = new DesignPlanStep("third", GeometryOperation.CreatePoint(2, 0, 0), new[] { "second" });

        var ordered = _validation.GetExecutionOrder(new[] { third, first, second });

        Assert.Equal(new[] { "first", "second", "third" }, ordered.Select(step => step.StepId));
    }

    [Fact]
    public void GetExecutionOrder_RejectsCycles()
    {
        var first = new DesignPlanStep("first", GeometryOperation.CreatePoint(0, 0, 0), new[] { "second" });
        var second = new DesignPlanStep("second", GeometryOperation.CreatePoint(1, 0, 0), new[] { "first" });

        Assert.Throws<DomainValidationException>(() => _validation.GetExecutionOrder(new[] { first, second }));
    }

    [Fact]
    public void GetExecutionOrder_RejectsUnknownDependencies()
    {
        var step = new DesignPlanStep("first", GeometryOperation.CreatePoint(0, 0, 0), new[] { "missing" });

        Assert.Throws<DomainValidationException>(() => _validation.GetExecutionOrder(new[] { step }));
    }
}
