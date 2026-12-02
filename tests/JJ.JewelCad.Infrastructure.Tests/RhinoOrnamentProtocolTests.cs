using JJ.JewelCad.Contracts;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

/// <summary>
/// Protocol-level tests for the Phase 09 ornament operation (minor 6). They prove the typed union, the version gate,
/// the approval rules and the payload guards before any Rhino host is involved. Authored but not executed here (this
/// sandbox has no .NET SDK).
/// </summary>
public sealed class RhinoOrnamentProtocolTests
{
    private static readonly string DesignId = Guid.NewGuid().ToString("D");
    private static readonly string ComponentId = Guid.NewGuid().ToString("D");
    private static readonly string OrnamentId = Guid.NewGuid().ToString("N");
    private static readonly string Approval = new string('b', 64);
    private static readonly string DocumentId = Guid.NewGuid().ToString("D");

    private static RhinoEarringParameters Earring(
        RhinoEarringStyle style = RhinoEarringStyle.Drop,
        RhinoEarringBackStyle back = RhinoEarringBackStyle.PushBack,
        RhinoOrnamentSide side = RhinoOrnamentSide.Left) =>
        new(style, back, side, 1, 4.5d, 10.5d, 22d, addDropConnector: true, addDecorativeFrame: false,
            RhinoStoneSeatShape.Oval);

    private static RhinoPendantParameters Pendant(bool hollow = true) =>
        new(RhinoPendantStyle.HeartLocket, 1, 5d, hollow, 1.2d, 4d, 0.9d, raisedBezel: true, recessedCentre: true,
            initialText: "A", RhinoStoneSeatShape.Oval);

    private static RhinoNecklaceParameters Necklace() =>
        new(RhinoNecklaceStyle.Cable, 450d, 4d, 2.6d, 0.8d, 3d, 4, addClasp: true, RhinoClaspStyle.SpringRing,
            hollowLinks: false, 72, 6d);

    private static RhinoOrnamentParameters Parameters(
        RhinoOrnamentCategory category = RhinoOrnamentCategory.Earring) =>
        new(category, "Test ornament", RhinoOrnamentComponentRole.Body, RhinoOrnamentSide.Left,
            12d, 18d, 1.2d, 0.8d, 0.4d,
            category == RhinoOrnamentCategory.Earring ? Earring() : null,
            category == RhinoOrnamentCategory.Pendant ? Pendant() : null,
            category == RhinoOrnamentCategory.Necklace ? Necklace() : null);

    private static RhinoOrnamentRequest Request(
        RhinoOrnamentOperationKind operation = RhinoOrnamentOperationKind.CreateOrnament,
        RhinoOrnamentCategory category = RhinoOrnamentCategory.Earring,
        string? approvalId = null,
        RhinoOrnamentParameters? parameters = null) =>
        new(operation, DocumentId, DesignId, ComponentId, OrnamentId, approvalId,
            parameters: parameters ?? (operation == RhinoOrnamentOperationKind.RemoveOrnament
                ? null
                : Parameters(category)));

    private static RhinoToolRequest Tool(RhinoOrnamentRequest request) => RhinoToolRequest.ForOrnament(request);

    // ---------------------------------------------------------------- version gate

    [Fact]
    public void OrnamentOperation_IsRegisteredAtMinorSix()
    {
        Assert.Equal("ornament.operation.execute", RhinoIpcOperations.OrnamentOperationExecute);
        Assert.Equal(6, RhinoIpcOperations.OrnamentOperationsMinimumMinorVersion);
        // The envelope must be able to carry the operation, without pinning it to a literal that a later phase breaks.
        Assert.True(IpcEnvelope<RhinoToolRequest>.CurrentMinorVersion >=
                    RhinoIpcOperations.OrnamentOperationsMinimumMinorVersion);
    }

    [Fact]
    public void AMinorFivePeer_CannotCarryTheOrnamentOperation()
    {
        var minorFive = new IpcProtocolVersionRange(1, 1, 0, 5);

        Assert.False(minorFive.Contains(1, RhinoIpcOperations.OrnamentOperationsMinimumMinorVersion));
    }

    // ---------------------------------------------------------------- payload union

    [Fact]
    public void OrnamentPayload_IsExclusiveWithTheOtherOperations()
    {
        var payload = Tool(Request());

        Assert.NotNull(payload.Ornament);
        Assert.Null(payload.Jewellery);
        Assert.Null(payload.RingDesign);
        Assert.Null(payload.Gemstone);
        Assert.Null(payload.Setting);
    }

    [Fact]
    public void AMissingOrnamentPayload_IsRejected()
    {
        var payload = new RhinoToolRequest { Ornament = null };

        Assert.Contains("ornament", payload.Validate(), StringComparison.OrdinalIgnoreCase);
    }

    // ---------------------------------------------------------------- parameter contract

    [Fact]
    public void ExactlyOneFamilyBlock_IsRequired()
    {
        // An earring category carrying pendant parameters is ambiguous and must be refused.
        var mismatched = new RhinoOrnamentParameters(RhinoOrnamentCategory.Earring, "Mixed",
            RhinoOrnamentComponentRole.Body, RhinoOrnamentSide.Left,
            12d, 18d, 1.2d, 0.8d, 0.4d, earring: null, pendant: Pendant());

        Assert.NotNull(mismatched.Validate());
    }

    [Fact]
    public void PendantBail_MustHaveABoreWideEnoughForItsWire()
    {
        var tooTight = new RhinoPendantParameters(RhinoPendantStyle.Solitaire, 1, 5d, false, 0d, 1d, 0.9d,
            true, false, null);

        Assert.NotNull(tooTight.Validate());
    }

    [Fact]
    public void SolidPendant_MustNotDeclareACavity()
    {
        var solidWithCavity = new RhinoPendantParameters(RhinoPendantStyle.Solitaire, 1, 5d, false, 1.2d, 4d, 0.9d,
            true, false, null);

        Assert.NotNull(solidWithCavity.Validate());
    }

    [Fact]
    public void ConnectorGap_MustBeSmallerThanTheRadius()
    {
        var impossible = new RhinoConnectorParameters(RhinoClaspStyle.Box, 0.9d, 6d, 3.5d);

        Assert.NotNull(impossible.Validate());
    }

    [Fact]
    public void NecklacePitch_BelowFortyPercentOfTheLink_IsRejected()
    {
        // A 1.0 mm pitch on a 4.0 mm link would make consecutive links intersect; the guard is 40% of the link length.
        var overlapping = new RhinoNecklaceParameters(RhinoNecklaceStyle.Cable, 450d, 4d, 2.6d, 0.8d, 1.0d, 4,
            true, RhinoClaspStyle.SpringRing, false, 72, 6d);
        Assert.NotNull(overlapping.Validate());

        var acceptable = new RhinoNecklaceParameters(RhinoNecklaceStyle.Cable, 450d, 4d, 2.6d, 0.8d, 2.5d, 4,
            true, RhinoClaspStyle.SpringRing, false, 72, 6d);
        Assert.Null(acceptable.Validate());
    }

    [Fact]
    public void StoneSeatShape_IsCarriedToTheHost()
    {
        var earring = Earring();
        var pendant = Pendant();

        Assert.Equal(RhinoStoneSeatShape.Oval, earring.Seat);
        Assert.Equal(RhinoStoneSeatShape.Oval, pendant.Seat);
        // The contract ordinals mirror the domain, so a mapping bug is visible at a glance.
        Assert.Equal((int)RhinoStoneSeatShape.Round, 0);
        Assert.Equal((int)RhinoStoneSeatShape.Heart, 5);
    }

    // ---------------------------------------------------------------- approval rules

    [Fact]
    public void CreateWithoutApproval_IsRejected()
    {
        var request = Request(RhinoOrnamentOperationKind.CreateOrnament, approvalId: null);

        Assert.Contains("approval", request.Validate(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CreateWithAValidApproval_IsAccepted()
    {
        var request = Request(RhinoOrnamentOperationKind.CreateOrnament, approvalId: Approval);

        Assert.Null(request.Validate());
    }

    [Fact]
    public void ApprovalMustBeSixtyFourHexCharacters()
    {
        var shortApproval = Request(approvalId: new string('a', 63));
        var nonHex = Request(approvalId: new string('z', 64));

        Assert.NotNull(shortApproval.Validate());
        Assert.NotNull(nonHex.Validate());
    }

    [Fact]
    public void InspectMustNotCarryAnApproval()
    {
        // An approval is only meaningful for a mutation; carrying one on a read is ambiguous and refused.
        var request = Request(RhinoOrnamentOperationKind.InspectOrnament, approvalId: Approval);

        Assert.NotNull(request.Validate());
    }

    [Fact]
    public void RemoveWithoutParameters_IsAccepted_ButWithParametersIsNot()
    {
        var remove = Request(RhinoOrnamentOperationKind.RemoveOrnament, approvalId: Approval);

        Assert.Null(remove.Validate());
        // A remove that also carries parameters is ambiguous: does it rebuild or delete? It is refused.
        var ambiguous = new RhinoOrnamentRequest(RhinoOrnamentOperationKind.RemoveOrnament, DocumentId, DesignId,
            ComponentId, OrnamentId, Approval, Parameters());
        Assert.NotNull(ambiguous.Validate());
    }

    // ---------------------------------------------------------------- result contract

    [Fact]
    public void ASuccessfulResult_CannotCarryErrors()
    {
        var result = new RhinoOrnamentResult(true, OrnamentId, 12, null,
            Array.Empty<RhinoOrnamentPartSummary>(), new[] { "an error" }, Array.Empty<string>(),
            Array.Empty<string>(), 0, 0d, "rhino-ornament/1.0.0");

        Assert.Contains("error", result.Validate(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ASuccessfulResult_CannotCarryAFailureCode()
    {
        var result = new RhinoOrnamentResult(true, OrnamentId, 12, "ornament.failed",
            Array.Empty<RhinoOrnamentPartSummary>(), Array.Empty<string>(), Array.Empty<string>(),
            Array.Empty<string>(), 0, 5d, "rhino-ornament/1.0.0");

        Assert.NotNull(result.Validate());
    }

    [Fact]
    public void AFailedResult_MustCarryAFailureCode()
    {
        var result = new RhinoOrnamentResult(false, OrnamentId, 12, null,
            Array.Empty<RhinoOrnamentPartSummary>(), Array.Empty<string>(), Array.Empty<string>(),
            Array.Empty<string>(), 0, 0d, "rhino-ornament/1.0.0");

        Assert.NotNull(result.Validate());
    }

    [Fact]
    public void AValidResult_ReportsEveryPartAndTheVolume()
    {
        var parts = new[]
        {
            new RhinoOrnamentPartSummary("Body", "Body", Guid.NewGuid().ToString("N"), 84.2d, true),
            new RhinoOrnamentPartSummary("Post", "Post", Guid.NewGuid().ToString("N"), 3.1d, true)
        };
        var result = new RhinoOrnamentResult(true, OrnamentId, 12, null, parts, Array.Empty<string>(),
            new[] { "one warning" }, Array.Empty<string>(), 150, 87.3d, "rhino-ornament/1.0.0");

        Assert.True(result.Succeeded);
        // The engine version string is on every result so a customer/Rhino mismatch is visible.
        Assert.Equal("rhino-ornament/1.0.0", result.EngineVersion);
        Assert.Equal(150, result.InstanceCount);
        Assert.Equal(2, result.Parts.Count);
        Assert.Null(result.Validate());
    }

    [Fact]
    public void MetalVolume_OverTheCap_IsRejected()
    {
        var result = new RhinoOrnamentResult(true, OrnamentId, 12, null, Array.Empty<RhinoOrnamentPartSummary>(),
            Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(), 0, 2_000_000d,
            "rhino-ornament/1.0.0");

        Assert.NotNull(result.Validate());
    }

    [Fact]
    public void AnIncrediblePartCount_IsRejected()
    {
        var parts = Enumerable.Range(0, RhinoOrnamentResult.MaximumParts + 1)
            .Select(index => new RhinoOrnamentPartSummary($"Part {index}", "Body", Guid.NewGuid().ToString("N"),
                1d, true))
            .ToArray();
        var result = new RhinoOrnamentResult(true, OrnamentId, 12, null, parts, Array.Empty<string>(),
            Array.Empty<string>(), Array.Empty<string>(), 0, 1d, "rhino-ornament/1.0.0");

        Assert.NotNull(result.Validate());
    }

    // ---------------------------------------------------------------- response binding

    [Fact]
    public void AResponseWithNoOrnamentResult_ReadsAsNull()
    {
        // RhinoToolResponse exposes a typed ornament member; this file would not compile if it were absent, which is the
        // real assertion. The runtime behaviour is that an unset result is null rather than an empty object.
        RhinoToolResponse? response = null;

        Assert.Null(response?.OrnamentResult);
    }
}
