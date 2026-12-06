using JJ.JewelCad.Contracts;
using JJ.JewelCad.Contracts.Cad;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

public sealed class NativeRingCommandTests
{
    private const string Design = "3e06ed1b-7c72-4f3a-a309-151d84299400";
    private const string Component = "6c20c349-8d6c-49f1-aa63-c91da610dfbf";
    private static RhinoRingBandParameters Parameters(double width = 2.5, RhinoJewelleryProfileKind profile = RhinoJewelleryProfileKind.Flat) =>
        new(18, width, 1.8, RhinoLengthUnit.Millimeters, profile, "native-test", "Test shank", 1);
    private static RhinoJewelleryRequest Compile(NativeRingCommandId id, RhinoRingBandParameters? parameters = null, string? approval = null) =>
        NativeRingCommandRegistry.Compile(id, "123", Design, Component, approval ?? new string('a', 64), parameters ?? Parameters());

    [Fact] public void RegistryIdsAreUniqueAndDiscoverable()
    {
        Assert.Equal(4, NativeRingCommandRegistry.Commands.Count);
        Assert.Equal(4, NativeRingCommandRegistry.Commands.Select(c => c.Id).Distinct().Count());
        Assert.All(NativeRingCommandRegistry.Commands, c => Assert.Same(c, NativeRingCommandRegistry.Get(c.Id)));
    }
    [Fact] public void UnknownCommandFailsClosed() => Assert.Throws<ArgumentException>(() => NativeRingCommandRegistry.Get((NativeRingCommandId)999));
    [Fact] public void CreatesTypedRingOperationNotScript()
    {
        var request = Compile(NativeRingCommandId.CreateFlatShank);
        Assert.Equal(RhinoJewelleryOperationKind.CreateRingBand, request.Operation);
        Assert.Null(RhinoToolRequest.ForJewellery(request).ValidateForOperation(RhinoIpcOperations.JewelleryOperationExecute));
        Assert.Equal(Component, request.ComponentId);
    }
    [Fact] public void EditRetainsProvidedComponentIdentity()
    {
        var request = Compile(NativeRingCommandId.EditRingDimensions);
        Assert.Equal(RhinoJewelleryOperationKind.RegenerateRingBand, request.Operation);
        Assert.Equal(Design, request.DesignId); Assert.Equal(Component, request.ComponentId);
    }
    [Theory] [InlineData(-1)] [InlineData(0)] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)] [InlineData(1000)]
    public void InvalidDimensionsFail(double width) => Assert.Throws<ArgumentException>(() => Compile(NativeRingCommandId.CreateFlatShank, Parameters(width)));
    [Fact] public void UnsupportedProfileFails() => Assert.Throws<ArgumentException>(() => Compile(NativeRingCommandId.CreateRoundedShank));
    [Fact] public void MissingApprovalFails() => Assert.Throws<ArgumentException>(() => Compile(NativeRingCommandId.CreateFlatShank, approval: ""));
}
