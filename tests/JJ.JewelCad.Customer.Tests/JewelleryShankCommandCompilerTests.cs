using JJ.JewelCad.AI;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.AiDesign;
using Xunit;

namespace JJ.JewelCad.Customer.Tests;

public sealed class JewelleryShankCommandCompilerTests
{
    internal static JewelleryDesignSpecification Spec(IReadOnlyList<string>? unknowns = null) => new(
        1, Guid.Parse("e6f7528c-702d-4dbe-b9dc-40f98e45c221"), JewelleryDesignCategory.Ring,
        "Oval test ring", DesignMetal.YellowGold, 0.75, 18, JewelleryProfileKind.Flat, 2, 1.8, 0,
        8, 6, 4.2, 0, 0, 0, 12, 6, 0.8, 1.1, 2.4, 0.45, 0.25, 0.6, 0.3, 0.05,
        Array.Empty<string>(), unknowns ?? Array.Empty<string>(), 0.8);
    [Fact]
    public void CompilesExplicitShankSubsetToExistingTypedOperation()
    {
        var request = JewelleryShankCommandCompiler.CompileShankOnly(Spec(), "123",
            "bd3be726-2c1b-4738-a95d-7d58273a9620", new string('a', 64), false);
        Assert.Equal(RhinoJewelleryOperationKind.CreateRingBand, request.Operation);
        Assert.Equal(2, request.RingBandParameters!.BandWidth);
        Assert.Equal(RhinoLengthUnit.Millimeters, request.RingBandParameters.Unit);
        Assert.Null(request.Validate());
    }
    [Fact]
    public void UnknownCriticalDimensionsRejectShankCompilation() => Assert.Throws<DomainValidationException>(() =>
        JewelleryShankCommandCompiler.CompileShankOnly(Spec(new[] { "Confirm ring diameter" }), "123",
            "bd3be726-2c1b-4738-a95d-7d58273a9620", new string('a', 64), true));
}
