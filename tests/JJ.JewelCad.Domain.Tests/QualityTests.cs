using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Business;
using JJ.JewelCad.Domain.Production;
using JJ.JewelCad.Domain.Projects;
using JJ.JewelCad.Domain.Quality;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class QualityTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private static ProductionJob Job()
    {
        var project = new CadProject(Guid.NewGuid(), "TEST owner", "TEST ring", "ring.3dm", At.AddDays(-2), At.AddDays(-1), JewelleryCategory.Rings);
        var customer = new CustomerRecord(Guid.NewGuid(), Guid.NewGuid(), "TEST customer", At.AddDays(-2), At, projectIds: new[] { project.Id });
        var order = new JewelleryOrder(Guid.NewGuid(), customer, "TEST order", JewelleryCategory.Rings, "TEST only", 1, At.AddDays(-1), At, project: project);
        var design = new ApprovedDesignReference(project.Id, Guid.NewGuid(), new string('A', 64), "TEST approver", At.AddHours(-1), "TEST evidence only");
        return new ProductionJob(Guid.NewGuid(), "TEST job", order, project, design, 1, ProductionPriority.Normal, At, At, At.AddDays(1), "TEST instructions", "TEST quality criteria");
    }
    private static InspectionChecklist Checklist(InspectionScope scope, bool allowNa = false) => new(Guid.NewGuid(), 1,
        "TEST ring checklist", JewelleryCategory.Rings, scope,
        new[] { new InspectionChecklistItem(Guid.NewGuid(), "TEST finish", QualityArea.Surface, "TEST documented criterion", true, allowNa) });

    [Fact]
    public void DispatchPreflightRemainsBlockedWithoutAuthoritativeServices()
    {
        var reasons = JJ.JewelCad.Domain.Packaging.DispatchReadiness.BlockingReasons(Job(), null, null, null, null);
        Assert.NotEmpty(reasons);
        Assert.Contains(reasons, reason => reason.Contains("authoritative"));
    }

    [Fact]
    public void ProductionRejectsOrderAndProjectCategoryMismatch()
    {
        var project = new CadProject(Guid.NewGuid(), "TEST", "TEST pendant", "pendant.3dm", At.AddDays(-2), At.AddDays(-1), JewelleryCategory.Pendants);
        var customer = new CustomerRecord(Guid.NewGuid(), Guid.NewGuid(), "TEST", At.AddDays(-2), At, projectIds: new[] { project.Id });
        var order = new JewelleryOrder(Guid.NewGuid(), customer, "TEST ring order", JewelleryCategory.Rings, "TEST", 1, At.AddDays(-1), At, project: project);
        var design = new ApprovedDesignReference(project.Id, Guid.NewGuid(), new string('A', 64), "TEST", At.AddHours(-1), "TEST");
        Assert.Throws<DomainValidationException>(() => new ProductionJob(Guid.NewGuid(), "TEST", order, project, design, 1,
            ProductionPriority.Normal, At, At, At.AddDays(1), "TEST", "TEST"));
    }

    [Fact]
    public void MissingOrEntirelyNotApplicableInspectionCannotPass()
    {
        var job = Job(); var list = Checklist(InspectionScope.PhysicalProduct, true);
        Assert.Throws<DomainValidationException>(() => new InspectionRecord(Guid.NewGuid(), job, list, "inspector", At, At.AddHours(1), Array.Empty<InspectionAnswer>()));
        Assert.Throws<DomainValidationException>(() => new InspectionRecord(Guid.NewGuid(), job, list, "inspector", At, At.AddHours(1),
            new[] { new InspectionAnswer(list.Items[0].Id, InspectionItemResult.NotApplicable, "TEST observation", "Not used") }));
    }

    [Fact]
    public void ReinspectionRetainsOriginalFailureAndNeedsSeparateFinalReviewer()
    {
        var job = Job(); var list = Checklist(InspectionScope.PhysicalProduct);
        var failed = new InspectionRecord(Guid.NewGuid(), job, list, "inspector", At, At.AddHours(1),
            new[] { new InspectionAnswer(list.Items[0].Id, InspectionItemResult.Fail, "TEST manual observation", "TEST scratch") });
        var assignment = new ReworkAssignment(Guid.NewGuid(), failed, Guid.NewGuid(), Guid.NewGuid(), "supervisor",
            At.AddHours(1), At.AddHours(4), "TEST correct finish");
        var passed = new InspectionRecord(Guid.NewGuid(), job, list, "inspector", At.AddHours(3), At.AddHours(4),
            new[] { new InspectionAnswer(list.Items[0].Id, InspectionItemResult.Pass, "TEST reinspection") }, failed);
        Assert.Equal(InspectionOutcome.Failed, failed.Outcome);
        Assert.Equal(failed.Id, passed.ReinspectsId); Assert.Equal(failed.Id, assignment.InspectionId);
        Assert.Throws<DomainValidationException>(() => new FinalInspectionApproval(Guid.NewGuid(), passed, "inspector", At.AddHours(5), "TEST evidence"));
        Assert.Equal(passed.Id, new FinalInspectionApproval(Guid.NewGuid(), passed, "supervisor", At.AddHours(5), "TEST evidence").InspectionId);
    }

    [Fact]
    public void CadPassCannotAuthorizePhysicalQuality()
    {
        var list = Checklist(InspectionScope.CadGeometry);
        var record = new InspectionRecord(Guid.NewGuid(), Job(), list, "inspector", At, At.AddHours(1),
            new[] { new InspectionAnswer(list.Items[0].Id, InspectionItemResult.Pass, "TEST supplied CAD measurement") });
        Assert.Throws<DomainValidationException>(() => new FinalInspectionApproval(Guid.NewGuid(), record, "supervisor", At.AddHours(2), "TEST evidence"));
    }

    [Fact]
    public void UnitsAndToleranceAreExplicit()
    {
        var measurement = new DimensionalCheck("TEST width", 10, 0.1, 0.1, LengthUnit.Millimeters,
            1, LengthUnit.Centimeters, InspectionScope.CadGeometry, "TEST supplied measurement, not Rhino output");
        Assert.True(measurement.WithinTolerance);
        Assert.False(new DimensionalCheck("TEST width", 10, 0.1, 0.1, LengthUnit.Millimeters,
            10.2, LengthUnit.Millimeters, InspectionScope.PhysicalProduct, "TEST supplied measurement").WithinTolerance);
        Assert.Throws<DomainValidationException>(() => new DimensionalCheck("TEST", 10, 0, 0, LengthUnit.Millimeters,
            double.NaN, LengthUnit.Millimeters, InspectionScope.CadGeometry, "TEST"));
    }

    [Fact]
    public void AiSuspicionDoesNotBecomeAConfirmedDefect()
    {
        var defect = new DefectRecord(Guid.NewGuid(), Guid.NewGuid(), QualityArea.Prongs, DefectSeverity.Major,
            "TEST location", "TEST suspicion, not a model output", "TEST source", At,
            DefectEvidenceKind.AiSuspicion, "TEST image reference", 0.7);
        var review = new DefectReview(Guid.NewGuid(), defect, "TEST inspector", At.AddHours(1), false, "TEST false positive");
        Assert.True(defect.RequiresHumanConfirmation); Assert.False(review.Confirmed);
    }
}
