using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
public sealed class NativeFinishingParametersTests
{
    [Theory] [InlineData(1)] [InlineData(200)]
    public void BoundedPatternAccepted(int count) => new NativePatternParameters(NativePatternKind.Linear, count, 4, 0, 0, 0, 0).Validate();
    [Theory] [InlineData(0)] [InlineData(201)]
    public void PatternBudgetRejected(int count) => Assert.Throws<DomainValidationException>(() => new NativePatternParameters(NativePatternKind.Linear, count, 4, 0, 0, 0, 0).Validate());
    [Theory] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)] [InlineData(0)] [InlineData(501)]
    public void BadPitchRejected(double pitch) => Assert.Throws<DomainValidationException>(() => new NativePatternParameters(NativePatternKind.Circular, 5, pitch, 0, 0, 0, 0).Validate());
    [Fact] public void LinearCannotSilentlyIgnoreCircleParameters() => Assert.Throws<DomainValidationException>(() =>
        new NativePatternParameters(NativePatternKind.Linear, 5, 3, 2, 0, 0, 20).Validate());
    [Fact] public void UnknownPatternRejected() => Assert.Throws<DomainValidationException>(() => new NativePatternParameters((NativePatternKind)99, 5, 3, 0, 0, 0, 0).Validate());
    [Fact] public void ApprovalRequiresShortLivedCompleteIdentity()
    {
        Assert.Throws<DomainValidationException>(() => new NativeMutationApproval("doc", "rev", "x", DateTimeOffset.UtcNow.AddMinutes(1)));
        Assert.Throws<DomainValidationException>(() => new NativeMutationApproval("doc", "rev", new string('a', 64), DateTimeOffset.UtcNow.AddMinutes(-1)));
        Assert.Throws<DomainValidationException>(() => new NativeMutationApproval("doc", "rev", new string('a', 64), DateTimeOffset.UtcNow.AddMinutes(6)));
        Assert.Equal("rev", new NativeMutationApproval("doc", "rev", new string('a', 64), DateTimeOffset.UtcNow.AddMinutes(1)).Revision);
    }
}
