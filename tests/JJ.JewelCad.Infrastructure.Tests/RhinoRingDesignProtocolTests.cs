using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Contracts;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

public sealed class RhinoRingDesignProtocolTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        MaxDepth = 32,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private static RhinoRingDesignParameters CreateSolitaireParameters() =>
        new(
            RhinoRingStyleKind.Solitaire,
            17.0d,
            RhinoLengthUnit.Millimeters,
            new RhinoRingShankParameters(RhinoRingShankKind.Straight, 3.6d, 1.8d, RhinoLengthUnit.Millimeters),
            new RhinoRingShoulderParameters(RhinoRingShoulderKind.Plain, 6.0d, 1.6d, 1.4d, 2.0d, RhinoLengthUnit.Millimeters),
            new RhinoRingHeadParameters(RhinoRingHeadKind.Raised, 1.2d, RhinoLengthUnit.Millimeters),
            new RhinoStoneArrangementParameters(RhinoStoneArrangementKind.SingleCenter,
                centerStone: new RhinoGemstoneParameters(RhinoStoneCutKind.Round, 6.5d, 6.5d, 3.9d)),
            "18K yellow gold",
            "Test solitaire");

    private static RhinoRingDesignRequest CreateRequest(
        RhinoRingDesignOperationKind operation,
        RhinoRingDesignParameters? parameters = null,
        string? approvalId = null) =>
        new(operation,
            "42",
            Guid.NewGuid().ToString("D"),
            Guid.NewGuid().ToString("D"),
            operation == RhinoRingDesignOperationKind.InspectRingDesign ? null : approvalId ?? new string('a', 64),
            parameters);

    [Fact]
    public void CreateRingDesign_RequiresOneTimeApprovalAndParameters()
    {
        var parameters = CreateSolitaireParameters();

        var missingApproval = CreateRequest(RhinoRingDesignOperationKind.CreateRingDesign, parameters, approvalId: null);
        Assert.NotNull(missingApproval.Validate());

        var missingParameters = CreateRequest(RhinoRingDesignOperationKind.CreateRingDesign);
        Assert.NotNull(missingParameters.Validate());

        var valid = CreateRequest(RhinoRingDesignOperationKind.CreateRingDesign, parameters);
        Assert.Null(valid.Validate());
    }

    [Fact]
    public void InspectRingDesign_RejectsApprovalAndPayload()
    {
        var withApproval = new RhinoRingDesignRequest(
            RhinoRingDesignOperationKind.InspectRingDesign,
            "42",
            Guid.NewGuid().ToString("D"),
            Guid.NewGuid().ToString("D"),
            new string('a', 64),
            null);
        Assert.NotNull(withApproval.Validate());

        var withPayload = new RhinoRingDesignRequest(
            RhinoRingDesignOperationKind.InspectRingDesign,
            "42",
            Guid.NewGuid().ToString("D"),
            Guid.NewGuid().ToString("D"),
            null,
            CreateSolitaireParameters());
        Assert.NotNull(withPayload.Validate());

        var valid = new RhinoRingDesignRequest(
            RhinoRingDesignOperationKind.InspectRingDesign,
            "42",
            Guid.NewGuid().ToString("D"),
            Guid.NewGuid().ToString("D"),
            null,
            null);
        Assert.Null(valid.Validate());
    }

    [Fact]
    public void StyleArrangementMismatch_IsRejectedOnTheWire()
    {
        var parameters = new RhinoRingDesignParameters(
            RhinoRingStyleKind.Halo,
            17.0d,
            RhinoLengthUnit.Millimeters,
            new RhinoRingShankParameters(RhinoRingShankKind.Straight, 3.6d, 1.8d, RhinoLengthUnit.Millimeters),
            new RhinoRingShoulderParameters(RhinoRingShoulderKind.Plain, 6.0d, 1.6d, 1.4d, 2.0d, RhinoLengthUnit.Millimeters),
            new RhinoRingHeadParameters(RhinoRingHeadKind.Raised, 1.2d, RhinoLengthUnit.Millimeters),
            new RhinoStoneArrangementParameters(RhinoStoneArrangementKind.SingleCenter,
                centerStone: new RhinoGemstoneParameters(RhinoStoneCutKind.Round, 6.5d, 6.5d, 3.9d)),
            "18K yellow gold",
            "Mismatched");

        var error = parameters.Validate();

        Assert.NotNull(error);
        Assert.Contains("expects", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CentreArrangementWithHeadNone_IsRejectedOnTheWire()
    {
        var parameters = new RhinoRingDesignParameters(
            RhinoRingStyleKind.Solitaire,
            17.0d,
            RhinoLengthUnit.Millimeters,
            new RhinoRingShankParameters(RhinoRingShankKind.Straight, 3.6d, 1.8d, RhinoLengthUnit.Millimeters),
            new RhinoRingShoulderParameters(RhinoRingShoulderKind.Plain, 6.0d, 1.6d, 1.4d, 2.0d, RhinoLengthUnit.Millimeters),
            new RhinoRingHeadParameters(RhinoRingHeadKind.None, 0d, RhinoLengthUnit.Millimeters),
            new RhinoStoneArrangementParameters(RhinoStoneArrangementKind.SingleCenter,
                centerStone: new RhinoGemstoneParameters(RhinoStoneCutKind.Round, 6.5d, 6.5d, 3.9d)),
            "18K yellow gold",
            "Missing head");

        Assert.NotNull(parameters.Validate());
    }

    [Fact]
    public void WeddingBandWithoutStonesOrHead_IsAcceptedOnTheWire()
    {
        var parameters = new RhinoRingDesignParameters(
            RhinoRingStyleKind.WeddingBand,
            17.0d,
            RhinoLengthUnit.Millimeters,
            new RhinoRingShankParameters(RhinoRingShankKind.KnifeEdge, 3.2d, 1.6d, RhinoLengthUnit.Millimeters),
            new RhinoRingShoulderParameters(RhinoRingShoulderKind.Plain, 5.0d, 1.5d, 1.3d, 0d, RhinoLengthUnit.Millimeters),
            new RhinoRingHeadParameters(RhinoRingHeadKind.None, 0d, RhinoLengthUnit.Millimeters),
            new RhinoStoneArrangementParameters(RhinoStoneArrangementKind.None),
            "Platinum",
            "Comfort wedding");

        Assert.Null(parameters.Validate());
    }

    [Fact]
    public void CustomHeadIsRejectedOnTheWire()
    {
        var parameters = new RhinoRingDesignParameters(
            RhinoRingStyleKind.Solitaire,
            17.0d,
            RhinoLengthUnit.Millimeters,
            new RhinoRingShankParameters(RhinoRingShankKind.Straight, 3.6d, 1.8d, RhinoLengthUnit.Millimeters),
            new RhinoRingShoulderParameters(RhinoRingShoulderKind.Plain, 6.0d, 1.6d, 1.4d, 2.0d, RhinoLengthUnit.Millimeters),
            new RhinoRingHeadParameters(RhinoRingHeadKind.Custom, 1.2d, RhinoLengthUnit.Millimeters),
            new RhinoStoneArrangementParameters(RhinoStoneArrangementKind.SingleCenter,
                centerStone: new RhinoGemstoneParameters(RhinoStoneCutKind.Round, 6.5d, 6.5d, 3.9d)),
            "18K yellow gold",
            "Custom head");

        Assert.NotNull(parameters.Validate());
    }

    [Fact]
    public void RingDesignPayload_SerializesWithoutScriptMembers()
    {
        var request = CreateRequest(RhinoRingDesignOperationKind.CreateRingDesign, CreateSolitaireParameters());
        var envelope = new IpcEnvelope<RhinoToolRequest>(
            IpcEnvelope<RhinoToolRequest>.CurrentMajorVersion,
            IpcEnvelope<RhinoToolRequest>.CurrentMinorVersion,
            "request-1",
            "correlation-1",
            RhinoIpcOperations.RingDesignOperationExecute,
            "0000002a-0000000000000001",
            DateTimeOffset.UtcNow.AddSeconds(3),
            "session-1",
            RhinoToolRequest.ForRingDesign(request));

        var json = JsonSerializer.Serialize(envelope, JsonOptions);

        Assert.Contains("ringdesign.operation.execute", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"script\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"commandText\"", json, StringComparison.OrdinalIgnoreCase);

        var roundTrip = JsonSerializer.Deserialize<IpcEnvelope<RhinoToolRequest>>(json, JsonOptions);
        Assert.NotNull(roundTrip);
        Assert.Null(roundTrip!.Payload.ValidateForOperation(RhinoIpcOperations.RingDesignOperationExecute));
        Assert.Equal(RhinoRingDesignOperationKind.CreateRingDesign, roundTrip.Payload.RingDesign?.Operation);
    }

    [Fact]
    public void RingDesignResult_SuccessInvariantsAreEnforced()
    {
        var missingRevision = new RhinoRingDesignResult(
            true,
            "operation-1",
            null,
            true,
            new[] { new RhinoGeometryReferenceDto(Guid.NewGuid().ToString("D"), "Solid", RhinoLengthUnit.Millimeters, "layer") },
            Array.Empty<RhinoValidationIssueDto>(),
            null,
            null,
            "created");
        Assert.NotNull(missingRevision.Validate());

        var valid = new RhinoRingDesignResult(
            true,
            "operation-1",
            "rev-2",
            true,
            new[] { new RhinoGeometryReferenceDto(Guid.NewGuid().ToString("D"), "Solid", RhinoLengthUnit.Millimeters, "layer") },
            Array.Empty<RhinoValidationIssueDto>(),
            null,
            null,
            "created");
        Assert.Null(valid.Validate());
    }
}
