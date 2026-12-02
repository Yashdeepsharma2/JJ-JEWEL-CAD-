using JJ.JewelCad.Contracts;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

/// <summary>
/// Protocol-level tests for the Phase 08 setting operation (minor 5). They prove the typed union, the version gate and
/// the approval rules before any Rhino host is involved. Authored but not executed here (no .NET SDK in this sandbox).
/// </summary>
public sealed class RhinoSettingProtocolTests
{
    private static readonly string DesignId = Guid.NewGuid().ToString("D");
    private static readonly string ComponentId = Guid.NewGuid().ToString("D");
    private static readonly string SettingId = Guid.NewGuid().ToString("N");
    private static readonly string Approval = new string('a', 64);

    [Fact]
    public void MinorVersion_IsFiveAndTheSettingOperationIsRegistered()
    {
        // The operation keeps its own minimum; the envelope advances per phase, so it is only required to be at least
        // that minimum. Pinning the envelope to 5 broke the moment Phase 09 bumped it to 6.
        Assert.Equal(5, RhinoIpcOperations.SettingOperationsMinimumMinorVersion);
        Assert.True(IpcEnvelope<RhinoToolRequest>.CurrentMinorVersion >=
                    RhinoIpcOperations.SettingOperationsMinimumMinorVersion);
        Assert.Equal("setting.operation.execute", RhinoIpcOperations.SettingOperationExecute);
    }

    [Fact]
    public void SettingInspection_NeedsNoApproval_AndValidatesAgainstTheSettingCaseOnly()
    {
        var inspect = new RhinoSettingRequest(RhinoSettingOperationKind.InspectSetting, "doc-1", DesignId, ComponentId, SettingId, null);
        var payload = RhinoToolRequest.ForSetting(inspect);

        Assert.Null(payload.ValidateForOperation(RhinoIpcOperations.SettingOperationExecute));
        Assert.Equal("ipc.payload.shape", payload.ValidateForOperation(RhinoIpcOperations.GemstoneOperationExecute)?.Code);
        Assert.Equal("ipc.payload.shape", payload.ValidateForOperation(RhinoIpcOperations.DocumentSnapshotGet)?.Code);
        Assert.Equal("ipc.payload.shape", payload.ValidateForOperation(RhinoIpcOperations.RingDesignOperationExecute)?.Code);
    }

    [Fact]
    public void SettingPayload_IsNeverAcceptedOnGemstoneOrRingDesignOperations_AndViceVersa()
    {
        var setting = new RhinoSettingRequest(RhinoSettingOperationKind.InspectSetting, "doc-1", DesignId, ComponentId, SettingId, null);
        var gemstone = new RhinoGemstoneRequest(RhinoGemstoneOperationKind.InspectGemstone, "doc-1", DesignId, ComponentId, null);

        var mixed = new RhinoToolRequest(gemstone: gemstone, setting: setting);
        Assert.Equal("ipc.payload.shape", mixed.ValidateForOperation(RhinoIpcOperations.SettingOperationExecute)?.Code);
        Assert.Equal("ipc.payload.shape", mixed.ValidateForOperation(RhinoIpcOperations.GemstoneOperationExecute)?.Code);
    }

    [Fact]
    public void SettingMutation_WithoutApproval_IsRejected()
    {
        var mutation = new RhinoSettingRequest(RhinoSettingOperationKind.CreateSetting, "doc-1", DesignId, ComponentId,
            SettingId, approvalId: null, settingParameters: CreateProngSetting());
        Assert.NotNull(mutation.Validate());
        Assert.Equal("setting.request.invalid",
            RhinoToolRequest.ForSetting(mutation).ValidateForOperation(RhinoIpcOperations.SettingOperationExecute)?.Code);
    }

    [Fact]
    public void SettingMutation_WithApprovalAndValidPayload_Passes()
    {
        var mutation = new RhinoSettingRequest(RhinoSettingOperationKind.CreateSetting, "doc-1", DesignId, ComponentId,
            SettingId, Approval, CreateProngSetting());
        Assert.Null(mutation.Validate());
        Assert.Null(RhinoToolRequest.ForSetting(mutation).ValidateForOperation(RhinoIpcOperations.SettingOperationExecute));
    }

    [Fact]
    public void SettingPayload_RejectsATwoBlockFamilyUnion()
    {
        var parameters = new RhinoSettingParameters(
            RhinoSettingCategory.Prong, CreateStone(), 0.6d, 0.3d, 0.05d, RhinoSettingSeatMode.GirdleBearings,
            0.9d, 3.2d, 0.05d, 0.02d, 1.0d,
            prong: CreateProngParameters(),
            bezel: new RhinoBezelSettingParameters(RhinoSettingBezelStyle.Full, 0.85d, 2.4d, 0.4d, 0.7d, 0.05d, 360d, false, false));
        Assert.Contains("exactly one family", parameters.Validate());
    }

    [Fact]
    public void SettingPayload_RejectsAPayloadWhoseCategoryDoesNotMatchItsBlock()
    {
        var parameters = new RhinoSettingParameters(
            RhinoSettingCategory.Bezel, CreateStone(), 0.6d, 0.3d, 0.05d, RhinoSettingSeatMode.GirdleBearings,
            0.9d, 3.2d, 0.05d, 0.02d, 1.0d,
            prong: CreateProngParameters());
        Assert.Contains("bezel parameters", parameters.Validate());
    }

    [Fact]
    public void SettingPayload_RejectsAnUnsupportedProngCountAndAnOutOfRangeDimension()
    {
        var badCount = new RhinoProngSettingParameters(RhinoSettingProngStyle.Round, 9, 0.8d, 1.1d, 2.4d, 12d, 0.45d,
            RhinoSettingProngTip.Rounded, 0.25d, true, false);
        Assert.NotNull(badCount.Validate());

        var badDiameter = new RhinoProngSettingParameters(RhinoSettingProngStyle.Round, 4, 0.01d, 1.1d, 2.4d, 12d, 0.45d,
            RhinoSettingProngTip.Rounded, 0.25d, true, false);
        Assert.NotNull(badDiameter.Validate());
    }

    [Fact]
    public void SettingStoneSnapshot_RejectsMismatchedOrTooFewOutlinePoints()
    {
        var tooFew = new RhinoSettingStoneSnapshot("gem-1", "Stone", 6.5d, 6.5d, 3.95d, 0.98d, 2.97d,
            new[] { 1d, 2d }, new[] { 1d, 2d }, "sig");
        Assert.Contains("8", tooFew.Validate());

        var mismatched = new RhinoSettingStoneSnapshot("gem-1", "Stone", 6.5d, 6.5d, 3.95d, 0.98d, 2.97d,
            Enumerable.Repeat(1d, 16).ToArray(), Enumerable.Repeat(1d, 15).ToArray(), "sig");
        Assert.Contains("matching", mismatched.Validate());
    }

    [Fact]
    public void TensionResult_WithoutAStructuralNotice_IsRejectedByTheClientSideValidator()
    {
        var result = new RhinoSettingResult(true, SettingId, 1, null,
            Array.Empty<RhinoSettingPartSummary>(), Array.Empty<string>(), Array.Empty<string>(),
            Array.Empty<string>(), 0.2d, 12.5d, isTensionModel: true, "rhino-setting/1.0.0");
        Assert.Contains("structural", result.Validate());
    }

    [Fact]
    public void SettingResult_RejectsSuccessWithErrors_AndFailureWithoutACode()
    {
        var successWithErrors = new RhinoSettingResult(true, SettingId, 1, null,
            Array.Empty<RhinoSettingPartSummary>(), new[] { "boom" }, Array.Empty<string>(), Array.Empty<string>(),
            0.1d, 1d, false, "v");
        Assert.NotNull(successWithErrors.Validate());

        var failureWithoutCode = new RhinoSettingResult(false, SettingId, 1, null,
            Array.Empty<RhinoSettingPartSummary>(), new[] { "boom" }, Array.Empty<string>(), Array.Empty<string>(),
            0d, 0d, false, "v");
        Assert.NotNull(failureWithoutCode.Validate());
    }

    [Fact]
    public void PreMinorFiveRange_DoesNotContainTheSettingMinimum()
    {
        Assert.False(new IpcProtocolVersionRange(1, 1, 0, 4).Contains(1, RhinoIpcOperations.SettingOperationsMinimumMinorVersion));
        Assert.True(new IpcProtocolVersionRange(1, 1, 0, 5).Contains(1, RhinoIpcOperations.SettingOperationsMinimumMinorVersion));
    }

    [Fact]
    public void RemoveSetting_DoesNotAcceptAParameterPayload()
    {
        var remove = new RhinoSettingRequest(RhinoSettingOperationKind.RemoveSetting, "doc-1", DesignId, ComponentId,
            SettingId, Approval, CreateProngSetting());
        Assert.Contains("does not accept", remove.Validate());
    }

    private static RhinoProngSettingParameters CreateProngParameters() => new(
        RhinoSettingProngStyle.Round, 4, 0.8d, 1.1d, 2.4d, 12d, 0.45d, RhinoSettingProngTip.Rounded, 0.25d, true, false);

    private static RhinoSettingStoneSnapshot CreateStone()
    {
        var points = 24;
        var x = new double[points];
        var y = new double[points];
        for (var index = 0; index < points; index++)
        {
            var angle = Math.PI * 2d * index / points;
            x[index] = 3.25d * Math.Cos(angle);
            y[index] = 3.25d * Math.Sin(angle);
        }
        return new RhinoSettingStoneSnapshot("gem-1", "Test diamond", 6.5d, 6.5d, 3.95d, 0.98d, 2.97d, x, y, "signature");
    }

    private static RhinoSettingParameters CreateProngSetting() => new(
        RhinoSettingCategory.Prong, CreateStone(), 0.6d, 0.3d, 0.05d, RhinoSettingSeatMode.GirdleBearings,
        0.9d, 3.2d, 0.05d, 0.02d, 1.0d, prong: CreateProngParameters());
}
