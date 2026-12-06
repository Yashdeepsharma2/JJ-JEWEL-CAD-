using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
public sealed class NativeWristwearCommandTests
{
    private static RhinoWristwearRequest Compile(bool kada = false, double diameter = 65, double ratio = 1,
        string approval = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa") =>
        NativeWristwearCommandCompiler.Compile(kada, diameter, 8, 2, ratio, "doc",
            "e6f7528c-702d-4dbe-b9dc-40f98e45c221", "e6f7528c-702d-4dbe-b9dc-40f98e45c222", approval);
    [Theory] [InlineData(false)] [InlineData(true)] public void BoundedBandsUseExistingTypedContract(bool kada)
    {
        var request = Compile(kada);
        Assert.Null(request.Validate()); Assert.Equal(RhinoWristwearOperationKind.CreateWristwear, request.Operation);
        Assert.Equal(kada ? RhinoBandKind.Kada : RhinoBandKind.Bangle, request.Parameters!.Kind);
        Assert.Equal("Rectangular", request.Parameters.Profile);
        Assert.False(request.Parameters.HasHinge); Assert.False(request.Parameters.HasClasp); Assert.Equal(0, request.Parameters.StoneCount);
    }
    [Fact] public void OvalBangleIsExplicit() => Assert.Equal("Oval", Compile(ratio: 0.8).Parameters!.Style);
    [Fact] public void NonFiniteRejected() => Assert.Throws<DomainValidationException>(() => Compile(diameter: double.NaN));
    [Fact] public void NoApprovalRejected() => Assert.Throws<DomainValidationException>(() => Compile(approval: ""));
    [Theory] [InlineData(NativeCadCommandId.CreateBangle)] [InlineData(NativeCadCommandId.CreateSolidKada)]
    public void NativeBandsRequireMillimetres(NativeCadCommandId id)
    {
        Assert.NotNull(NativeCadCommandCatalog.UnavailableReason(id, true, null, false));
        Assert.Null(NativeCadCommandCatalog.UnavailableReason(id, true, null, true));
    }
}
