using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.AiDesign;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class JewellerySpecificationTests
{
    private static readonly Guid Design = Guid.Parse("e6f7528c-702d-4dbe-b9dc-40f98e45c221");
    private static JewelleryDesignSpecification Spec(double width = 2, double confidence = 0.8,
        IReadOnlyList<string>? assumptions = null, IReadOnlyList<string>? unknowns = null) => new(
        1, Design, JewelleryDesignCategory.Ring, "Oval test ring", DesignMetal.YellowGold, 0.75, 18,
        JewelleryProfileKind.Flat, width, 1.8, 0, 8, 6, 4.2, 0, 0, 0, 12,
        6, 0.8, 1.1, 2.4, 0.45, 0.25, 0.6, 0.3, 0.05,
        assumptions ?? Array.Empty<string>(), unknowns ?? Array.Empty<string>(), confidence);

    [Fact] public void NonFiniteAndUnboundedDimensionsAreRejected()
    {
        Assert.Throws<DomainValidationException>(() => Spec(double.NaN));
        Assert.Throws<DomainValidationException>(() => Spec(100));
        Assert.Throws<DomainValidationException>(() => Spec(confidence: double.PositiveInfinity));
    }
    [Fact] public void UnknownDimensionsCannotCompile() => Assert.Throws<DomainValidationException>(() =>
        JewellerySpecificationCompiler.Compile(Spec(unknowns: new[] { "Confirm ring diameter" }), true));
    [Fact] public void AssumptionsRequireApproval() => Assert.Throws<DomainValidationException>(() =>
        JewellerySpecificationCompiler.Compile(Spec(assumptions: new[] { "Estimated prong height" }), false));
    [Fact] public void StaleScopedEditIsRejected() => Assert.Throws<DomainValidationException>(() =>
        JewelleryScopedEdit.ValidateProposal(Spec(), Spec(3), JewelleryEditTarget.Shank, 1, 2, true));
    [Fact] public void UnrelatedScopedChangeIsRejected() => Assert.Throws<DomainValidationException>(() =>
        JewelleryScopedEdit.ValidateProposal(Spec(), Spec(3), JewelleryEditTarget.Material, 2, 2, true));
    [Fact] public void ScopedShankPlanIncludesDependentSettingButPreservesStone()
    {
        var plan = JewelleryScopedEdit.Plan(Spec(), Spec(3), JewelleryEditTarget.Shank, 2, 2, true);
        Assert.Equal(new[] { "ShankWidthMm" }, plan.ChangedFields);
        Assert.Equal(new[] { Design.ToString("N") + "/shank", Design.ToString("N") + "/setting" }, plan.AffectedComponentIds);
        Assert.Equal(new[] { Design.ToString("N") + "/centre" }, plan.PreservedComponentIds);
        Assert.NotEmpty(plan.Compilation.ExecutionBlockers);
    }
    [Fact] public void NoOpEditCannotObtainAPlan() => Assert.Throws<DomainValidationException>(() =>
        JewelleryScopedEdit.Plan(Spec(), Spec(), JewelleryEditTarget.Shank, 2, 2, true));
    [Fact] public void HostRevisionPreservesDocumentIdentityInScopedPlan()
    {
        var plan = JewelleryScopedEdit.Plan(Spec(), Spec(3), JewelleryEditTarget.Shank, "doc-a-42", "doc-a-42", true);
        Assert.Equal("doc-a-42", plan.ExpectedRevision);
        Assert.Throws<DomainValidationException>(() => JewelleryScopedEdit.Plan(Spec(), Spec(3), JewelleryEditTarget.Shank, "doc-a-42", "doc-b-42", true));
        Assert.Throws<DomainValidationException>(() => JewelleryScopedEdit.Plan(Spec(), Spec(3), JewelleryEditTarget.Shank, "", "", true));
    }
    [Fact] public void CompilerKeepsDependenciesAndNeverClaimsExecution()
    {
        var result = JewellerySpecificationCompiler.Compile(Spec(), false);
        Assert.Equal(3, result.Components.Count);
        Assert.Equal(2, result.Components[2].DependsOn.Count);
        Assert.NotEmpty(result.ExecutionBlockers);
        Assert.Equal(6, ((ProngSettingConfiguration)result.Setting.Configuration).ProngCount);
        Assert.InRange(Math.Abs(result.Stone.DerivedHeightMillimeters - 4.2), 0, 0.00001);
    }
}
