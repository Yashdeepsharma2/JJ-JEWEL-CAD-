using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
/// <summary>Synthetic finding tests only, not Rhino geometry or repair fixtures.</summary>
public sealed class InspectionEvidenceRegressionTests
{
    private readonly Guid _id=Guid.NewGuid();
    private JewelleryInspectionFinding Finding(GeometryValidationSeverity severity,JewelleryInspectionEvidence evidence,string method)=>new("curve.self_intersection",severity,evidence,new[]{_id},"Synthetic fixture; not actual inspected geometry.",method);
    private JewelleryInspectionSnapshot Snapshot(params JewelleryInspectionFinding[] findings)=>new("doc","revision",new[]{_id},findings);
    [Fact]public void ChangedMethodCannotProveRepair()
    {
        var before=Snapshot(Finding(GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.GeometryCheck,"probe tolerance 0.01"));
        var after=Snapshot(Finding(GeometryValidationSeverity.Information,JewelleryInspectionEvidence.GeometryCheck,"probe tolerance 0.1"));
        var c=JewelleryInspectionComparison.Compare(before,after);Assert.Empty(c.ResolvedByRepeatedCheck);Assert.Single(c.NoLongerReportedUnconfirmed);
    }
    [Fact]public void UnavailableRepeatedProbeCannotClear()
    {
        var before=Snapshot(Finding(GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.GeometryCheck,"probe"));
        var after=Snapshot(Finding(GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,"probe"));
        Assert.Empty(JewelleryInspectionComparison.Compare(before,after).ResolvedByRepeatedCheck);
    }
    [Fact]public void SameProbeCanReportIssueNoLongerPresent()
    {
        var before=Snapshot(Finding(GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.GeometryCheck,"probe"));
        var after=Snapshot(Finding(GeometryValidationSeverity.Information,JewelleryInspectionEvidence.GeometryCheck,"probe"));
        Assert.Single(JewelleryInspectionComparison.Compare(before,after).ResolvedByRepeatedCheck);
    }
    [Fact]public void MixedCompletedAndFailedNotCleared()
    {
        var before=Snapshot(Finding(GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.GeometryCheck,"probe"));
        var after=Snapshot(Finding(GeometryValidationSeverity.Information,JewelleryInspectionEvidence.GeometryCheck,"probe"),Finding(GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,"probe"));
        Assert.Empty(JewelleryInspectionComparison.Compare(before,after).ResolvedByRepeatedCheck);
    }
    [Fact]public void DifferentObjectBoundaryRejected()
    {
        var before=Snapshot(Finding(GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.GeometryCheck,"probe"));
        var after=new JewelleryInspectionSnapshot("doc","revision",new[]{Guid.NewGuid()},Array.Empty<JewelleryInspectionFinding>());
        Assert.Throws<DomainValidationException>(()=>JewelleryInspectionComparison.Compare(before,after));
    }
    [Fact]public void OrientationRecheckNeedsActualRepeatedEvidence()
    {
        JewelleryInspectionFinding Row(GeometryValidationSeverity severity,JewelleryInspectionEvidence evidence)=>
            new("brep.orientation",severity,evidence,new[]{_id},"Synthetic orientation fixture, not Rhino execution.","Brep.SolidOrientation");
        var before=Snapshot(Row(GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.GeometryCheck));
        Assert.Single(JewelleryInspectionComparison.Compare(before,Snapshot(Row(GeometryValidationSeverity.Information,JewelleryInspectionEvidence.GeometryCheck))).ResolvedByRepeatedCheck);
        Assert.Empty(JewelleryInspectionComparison.Compare(before,Snapshot(Row(GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated))).ResolvedByRepeatedCheck);
    }
    [Fact]public void StillInwardFindingRemainsReported()
    {
        var finding=new JewelleryInspectionFinding("brep.orientation",GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.GeometryCheck,new[]{_id},"Synthetic inward fixture.","Brep.SolidOrientation");
        Assert.Single(JewelleryInspectionComparison.Compare(Snapshot(finding),Snapshot(finding)).StillReported);
    }
}
