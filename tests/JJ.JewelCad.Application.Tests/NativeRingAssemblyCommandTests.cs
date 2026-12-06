using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.AiDesign;
using Xunit;
namespace JJ.JewelCad.Application.Tests;

/// <summary>Pure request-boundary tests. No Rhino, Boolean, document transaction or live provider is exercised.</summary>
public sealed class NativeRingAssemblyCommandTests
{
    private static JewelleryDesignSpecification Spec(IReadOnlyList<string>? unknowns = null, IReadOnlyList<string>? assumptions = null) => new(
        1, Guid.Parse("e6f7528c-702d-4dbe-b9dc-40f98e45c221"), JewelleryDesignCategory.Ring, "Test oval assembly",
        DesignMetal.YellowGold, 0.75, 18, JewelleryProfileKind.Flat, 2, 1.8, 0, 8, 6, 4.2, 0, 0, 0, 12,
        6, 0.8, 1.1, 2.4, 0.45, 0.25, 0.6, 0.3, 0.05,
        assumptions ?? Array.Empty<string>(), unknowns ?? Array.Empty<string>(), 0.8);
    private static NativeRingAssemblyCommand Command(JewelleryDesignSpecification? spec = null, string approval = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
        ProngLayout layout = ProngLayout.Uniform, bool reviewed = false, DateTimeOffset? deadline = null,
        IReadOnlyList<NativeAssemblySupport>? supports = null, JewelleryEditTarget? target = null) => new("doc", "doc-revision",
            approval, deadline ?? DateTimeOffset.UtcNow.AddMinutes(1), spec ?? Spec(), layout, reviewed, target, supports);
    [Fact] public void TypedCommandRetainsScopeAndExplicitLayoutWithoutExecution()
    {
        var command = Command(layout: ProngLayout.SixSidePairs, target: JewelleryEditTarget.Setting);
        Assert.Equal(JewelleryEditTarget.Setting, command.EditTarget); Assert.Equal(ProngLayout.SixSidePairs, command.Layout);
        Assert.Empty(command.Supports); Assert.Equal("doc-revision", command.Revision);
    }
    [Fact] public void MissingApprovalRejects() => Assert.Throws<DomainValidationException>(() => Command(approval: ""));
    [Fact] public void ExpiredApprovalRejects() => Assert.Throws<DomainValidationException>(() => Command(deadline: DateTimeOffset.UtcNow.AddMinutes(-1)));
    [Fact] public void ExcessiveApprovalWindowRejects() => Assert.Throws<DomainValidationException>(() => Command(deadline: DateTimeOffset.UtcNow.AddHours(1)));
    [Fact] public void UnknownDimensionsReject() => Assert.Throws<DomainValidationException>(() => Command(Spec(unknowns: new[] { "Confirm clearance" })));
    [Fact] public void UnreviewedAssumptionsReject() => Assert.Throws<DomainValidationException>(() => Command(Spec(assumptions: new[] { "Estimated placement" })));
    [Fact] public void ReviewedAssumptionIsRetained() => Assert.Single(Command(Spec(assumptions: new[] { "Test assumption" }), reviewed: true).Specification.Assumptions);
    [Fact] public void InvalidLayoutRejects() => Assert.Throws<DomainValidationException>(() => Command(layout: (ProngLayout)999));
    [Fact] public void InvalidTargetRejects() => Assert.Throws<DomainValidationException>(() => Command(target: (JewelleryEditTarget)999));
    [Fact] public void SupportsAreCopiedAndNeverInferred()
    {
        var supplied = new[] { new NativeAssemblySupport(0, 0, 1, 0, 0, 3, 0.5) };
        var command = Command(supports: supplied); supplied[0] = new NativeAssemblySupport(0, 0, 4, 0, 0, 8, 1);
        Assert.Equal(1, command.Supports[0].BaseZmm); Assert.Equal(3, command.Supports[0].TopZmm);
    }
    [Fact] public void SupportBudgetRejects() => Assert.Throws<DomainValidationException>(() => Command(supports:
        Enumerable.Repeat(new NativeAssemblySupport(0, 0, 0, 0, 0, 3, 0.5), 9).ToArray()));
    [Theory] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)] [InlineData(101)]
    public void InvalidSupportCoordinateRejects(double x) => Assert.Throws<DomainValidationException>(() => Command(supports:
        new[] { new NativeAssemblySupport(x, 0, 0, 0, 0, 3, 0.5) }));
    [Theory] [InlineData(0)] [InlineData(-1)] [InlineData(4)] [InlineData(double.NaN)]
    public void InvalidSupportRadiusRejects(double radius) => Assert.Throws<DomainValidationException>(() => Command(supports:
        new[] { new NativeAssemblySupport(0, 0, 0, 0, 0, 3, radius) }));
    [Fact] public void ZeroLengthSupportRejects() => Assert.Throws<DomainValidationException>(() => Command(supports:
        new[] { new NativeAssemblySupport(1, 2, 3, 1, 2, 3, 0.5) }));
}
