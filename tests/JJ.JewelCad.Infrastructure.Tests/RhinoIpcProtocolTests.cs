using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Contracts;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

public sealed class RhinoIpcProtocolTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        MaxDepth = 32,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    [Fact]
    public void Negotiate_SelectsHighestCommonMinorVersion()
    {
        var request = new IpcHelloRequest(
            "hello-1",
            "corr-1",
            Convert.ToBase64String(new byte[32]),
            new IpcProtocolVersionRange(1, 1, 0, 2));

        var response = IpcProtocolNegotiator.Negotiate(request, 1, 1, "session-1", Convert.ToBase64String(new byte[32]));

        Assert.True(response.Succeeded);
        Assert.Equal(1, response.MajorVersion);
        Assert.Equal(1, response.MinorVersion);
        Assert.Null(response.Validate());
    }

    [Fact]
    public void Negotiate_SelectsNewJewelleryOperationVersionWhenBothEndpointsSupportIt()
    {
        var request = new IpcHelloRequest(
            "hello-v2",
            "corr-v2",
            Convert.ToBase64String(new byte[32]),
            new IpcProtocolVersionRange(1, 1, 0, IpcEnvelope<RhinoToolRequest>.CurrentMinorVersion));

        var response = IpcProtocolNegotiator.Negotiate(
            request,
            IpcEnvelope<RhinoToolRequest>.CurrentMajorVersion,
            IpcEnvelope<RhinoToolRequest>.CurrentMinorVersion,
            "session-v2",
            Convert.ToBase64String(new byte[32]));

        Assert.True(response.Succeeded);
        Assert.Equal(2, response.MinorVersion);
    }

    [Fact]
    public void ProtocolRange_RejectsSelectionOutsideAdvertisedRange()
    {
        var range = new IpcProtocolVersionRange(1, 1, 0, 1);

        Assert.True(range.Contains(1, 0));
        Assert.True(range.Contains(1, 1));
        Assert.False(range.Contains(1, 2));
        Assert.False(range.Contains(2, 0));
    }

    [Fact]
    public void Negotiate_RejectsAnUnsupportedMajorVersion()
    {
        var request = new IpcHelloRequest(
            "hello-1",
            "corr-1",
            Convert.ToBase64String(new byte[32]),
            new IpcProtocolVersionRange(2, 3, 0, 0));

        var response = IpcProtocolNegotiator.Negotiate(request, 1, 1, "session-1", Convert.ToBase64String(new byte[32]));

        Assert.False(response.Succeeded);
        Assert.Equal("ipc.version.unsupported", response.Error?.Code);
        Assert.Null(response.Validate());
    }

    [Fact]
    public void EnvelopeAndTypedGeometryPayload_RoundTripWithSessionBinding()
    {
        var payload = RhinoToolRequest.ForGeometry(new RhinoGeometryRequest(
            "42",
            new string('a', 64),
            RhinoGeometryKind.Line,
            0,
            0,
            0,
            endX: 1,
            endY: 2,
            endZ: 3));
        var envelope = new IpcEnvelope<RhinoToolRequest>(
            1,
            1,
            "request-1",
            "correlation-1",
            RhinoIpcOperations.GeometryOperationExecute,
            "0000002a-0000000000000001",
            DateTimeOffset.UtcNow.AddSeconds(3),
            "session-1",
            payload);

        var json = JsonSerializer.Serialize(envelope, JsonOptions);
        var roundTrip = JsonSerializer.Deserialize<IpcEnvelope<RhinoToolRequest>>(json, JsonOptions);

        Assert.NotNull(roundTrip);
        Assert.Null(roundTrip!.Validate());
        Assert.Null(roundTrip.Payload.ValidateForOperation(roundTrip.Operation));
        Assert.Equal("session-1", roundTrip.SessionId);
        Assert.Equal(RhinoGeometryKind.Line, roundTrip.Payload.Geometry?.GeometryKind);
        Assert.Equal(3d, roundTrip.Payload.Geometry?.EndZ);
    }

    [Fact]
    public void OptionalJewelleryVariant_IsOmittedFromLegacyRequestsAndRejectedWhenMixed()
    {
        var json = JsonSerializer.Serialize(RhinoToolRequest.ForDocumentSnapshot(), JsonOptions);
        Assert.False(json.Contains("\"jewellery\"", StringComparison.OrdinalIgnoreCase));

        var mixed = new RhinoToolRequest(
            document: new RhinoDocumentRequest(),
            jewellery: CreateJewelleryRequest(RhinoJewelleryOperationKind.InspectRingBand));
        Assert.Equal("ipc.payload.shape", mixed.ValidateForOperation(RhinoIpcOperations.JewelleryOperationExecute)?.Code);
    }

    [Fact]
    public void GemstoneOperations_RequireProtocolMinorVersionFourAndAClosedPayload()
    {
        Assert.Equal(4, RhinoIpcOperations.GemstoneOperationsMinimumMinorVersion);
        Assert.Equal("gemstone.operation.execute", RhinoIpcOperations.GemstoneOperationExecute);

        // An inspect request needs no approval and must validate against the gemstone case.
        var designId = Guid.NewGuid().ToString("D");
        var componentId = Guid.NewGuid().ToString("D");
        var inspect = new RhinoGemstoneRequest(
            RhinoGemstoneOperationKind.InspectGemstone, "doc-1", designId, componentId, approvalId: null);
        var payload = RhinoToolRequest.ForGemstone(inspect);
        Assert.Null(payload.ValidateForOperation(RhinoIpcOperations.GemstoneOperationExecute));

        // The same payload is a shape error on every other operation.
        Assert.Equal("ipc.payload.shape", payload.ValidateForOperation(RhinoIpcOperations.RingDesignOperationExecute)?.Code);
        Assert.Equal("ipc.payload.shape", payload.ValidateForOperation(RhinoIpcOperations.DocumentSnapshotGet)?.Code);

        // A mixed union (gemstone plus ring design) is never accepted.
        var mixed = new RhinoToolRequest(
            gemstone: inspect,
            ringDesign: new RhinoRingDesignRequest(
                RhinoRingDesignOperationKind.InspectRingDesign, "doc-1", designId, componentId, approvalId: null));
        Assert.Equal("ipc.payload.shape", mixed.ValidateForOperation(RhinoIpcOperations.GemstoneOperationExecute)?.Code);

        // A mutation without an approval identifier is rejected by the typed payload validation.
        var mutation = new RhinoGemstoneRequest(
            RhinoGemstoneOperationKind.CreateGemstone, "doc-1", designId, componentId, approvalId: null,
            gemstoneParameters: CreateGemstoneDefinition());
        Assert.NotNull(mutation.Validate());
        Assert.Equal("gemstone.request.invalid",
            RhinoToolRequest.ForGemstone(mutation).ValidateForOperation(RhinoIpcOperations.GemstoneOperationExecute)?.Code);

        // A pre-minor-4 range does not contain the gemstone operation's minimum version.
        Assert.False(new IpcProtocolVersionRange(1, 1, 0, 3).Contains(1, RhinoIpcOperations.GemstoneOperationsMinimumMinorVersion));
    }

    private static RhinoGemstoneDefinitionParameters CreateGemstoneDefinition()
    {
        var facets = new RhinoGemstoneFacetArrangement(8, 8, 8, 16, 16, 1);
        var cut = new RhinoGemstoneCutParameters(57d, 15d, 34.5d, 43d, 40.8d, 3d, 0d, facets);
        return new RhinoGemstoneDefinitionParameters(
            RhinoGemstoneCategoryKind.Diamond,
            RhinoGemstoneShapeKind.Round,
            RhinoGemstoneCutKind.RoundBrilliant,
            "Test brilliant",
            6.5d,
            6.5d,
            3.95d,
            cut,
            materialPresetId: null);
    }

    [Fact]
    public void JewelleryOperations_RequireProtocolMinorVersionTwo()
    {
        Assert.True(RhinoIpcOperations.JewelleryOperationsMinimumMinorVersion >= 2);
        Assert.Equal(3, RhinoIpcOperations.RingDesignOperationsMinimumMinorVersion);
        Assert.Equal(4, RhinoIpcOperations.GemstoneOperationsMinimumMinorVersion);
        // The envelope's current version advances with every phase. Pinning it here made this test stale twice;
        // assert the invariant instead - the envelope must be able to carry every registered operation.
        Assert.True(IpcEnvelope<RhinoToolRequest>.CurrentMinorVersion >=
                    RhinoIpcOperations.GemstoneOperationsMinimumMinorVersion);

        var legacyRange = new IpcProtocolVersionRange(1, 1, 0, 1);
        Assert.False(legacyRange.Contains(1, RhinoIpcOperations.JewelleryOperationsMinimumMinorVersion));

        var jewellery = CreateJewelleryRequest(RhinoJewelleryOperationKind.CreateRingBand);
        var payload = RhinoToolRequest.ForJewellery(jewellery);
        Assert.Null(payload.ValidateForOperation(RhinoIpcOperations.JewelleryOperationExecute));
    }

    [Fact]
    public void JewelleryRequest_RequiresTypedBoundedParametersAndOneTimeApproval()
    {
        var request = CreateJewelleryRequest(RhinoJewelleryOperationKind.CreateRingBand);
        var payload = RhinoToolRequest.ForJewellery(request);

        Assert.Null(request.Validate());
        Assert.Null(payload.ValidateForOperation(RhinoIpcOperations.JewelleryOperationExecute));

        var missingApproval = new RhinoJewelleryRequest(
            RhinoJewelleryOperationKind.CreateRingBand,
            "42",
            Guid.NewGuid().ToString("D"),
            Guid.NewGuid().ToString("D"),
            null,
            CreateRingParameters());
        Assert.NotNull(missingApproval.Validate());

        var scriptPayload = new RhinoToolRequest();
        Assert.Equal("ipc.payload.shape", scriptPayload.ValidateForOperation(RhinoIpcOperations.JewelleryOperationExecute)?.Code);
    }

    [Fact]
    public void CustomRingProfile_RejectsSelfIntersectionAndInvalidSafetyRanges()
    {
        var crossing = new RhinoRingBandParameters(
            18d, 2d, 1.2d, RhinoLengthUnit.Millimeters, RhinoJewelleryProfileKind.CustomClosed,
            "profile-cross", "Crossing", 1,
            customVertices: new[]
            {
                new RhinoProfileVertex(0.1d, -0.4d), new RhinoProfileVertex(0.9d, 0.4d),
                new RhinoProfileVertex(0.9d, -0.4d), new RhinoProfileVertex(0.1d, 0.4d)
            });
        var oversized = new RhinoRingBandParameters(
            1001d, 2d, 1d, RhinoLengthUnit.Millimeters, RhinoJewelleryProfileKind.Flat,
            "profile-flat", "Flat", 1);

        Assert.Contains("self-intersect", crossing.Validate());
        Assert.Contains("safety limits", oversized.Validate());
    }

    [Fact]
    public void TypedPayloadValidator_RejectsOperationDiscriminatorMismatch()
    {
        var payload = RhinoToolRequest.ForDocumentSnapshot();

        var error = payload.ValidateForOperation(RhinoIpcOperations.GeometryOperationExecute);

        Assert.Equal("ipc.payload.shape", error?.Code);
    }

    [Fact]
    public void JsonDeserializer_RejectsUnknownIpcPayloadMembers()
    {
        var envelope = new IpcEnvelope<RhinoToolRequest>(
            "request-1",
            "correlation-1",
            RhinoIpcOperations.DocumentSnapshotGet,
            "none",
            DateTimeOffset.UtcNow.AddSeconds(3),
            RhinoToolRequest.ForDocumentSnapshot());
        var json = JsonSerializer.Serialize(envelope, JsonOptions);
        Assert.Contains("\"payload\":{", json);
        json = json.Replace("\"payload\":{", "\"payload\":{\"unexpected\":true,", StringComparison.Ordinal);

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<IpcEnvelope<RhinoToolRequest>>(json, JsonOptions));
    }

    [Fact]
    public void ResponseRoundTrip_ValidatesCorrelationAndSession()
    {
        var snapshot = new RhinoDocumentSnapshot("42", "Untitled", "rev-1", null, "8.20.0", "Millimeters", 0.001, false, true);
        var payload = new RhinoToolResponse("42", "Untitled", "rev-1", null, null, rhinoVersion: "8.20.0", snapshot: snapshot);
        var response = new IpcResponse<RhinoToolResponse>(1, 1, "request-1", "correlation-1", true, payload, sessionId: "session-1");

        var json = JsonSerializer.Serialize(response, JsonOptions);
        var roundTrip = JsonSerializer.Deserialize<IpcResponse<RhinoToolResponse>>(json, JsonOptions);

        Assert.NotNull(roundTrip);
        Assert.Null(roundTrip!.Validate());
        Assert.Equal("session-1", roundTrip.SessionId);
        Assert.Equal("42", roundTrip.Payload?.Snapshot?.DocumentId);
    }

    [Fact]
    public void FrameCodec_UsesBigEndianAndRejectsZeroNegativeAndOversizedFrames()
    {
        var prefix = IpcFrameCodec.CreateLengthPrefix(0x01020304);

        Assert.Equal(new byte[] { 1, 2, 3, 4 }, prefix);
        Assert.Equal(0x01020304, IpcFrameCodec.ReadLengthPrefix(prefix, int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => IpcFrameCodec.CreateLengthPrefix(0));
        Assert.Throws<InvalidDataException>(() => IpcFrameCodec.ReadLengthPrefix(new byte[4], 1024));
        Assert.Throws<InvalidDataException>(() => IpcFrameCodec.ReadLengthPrefix(new byte[] { 255, 255, 255, 255 }, int.MaxValue));
        Assert.Throws<InvalidDataException>(() => IpcFrameCodec.ReadLengthPrefix(IpcFrameCodec.CreateLengthPrefix(1025), 1024));
    }

    [Fact]
    public void ErrorContract_RejectsUnboundedFields()
    {
        Assert.Throws<ArgumentException>(() => new ServiceError("bad\ncode", "message"));
        Assert.Throws<ArgumentException>(() => new ServiceError("code", new string('x', 513)));
    }

    private static RhinoJewelleryRequest CreateJewelleryRequest(RhinoJewelleryOperationKind operation)
    {
        var mutates = operation is RhinoJewelleryOperationKind.CreateRingBand or
            RhinoJewelleryOperationKind.RegenerateRingBand;
        var needsParameters = operation is RhinoJewelleryOperationKind.CreateRingBand or RhinoJewelleryOperationKind.RegenerateRingBand;
        return new RhinoJewelleryRequest(
            operation,
            "42",
            Guid.NewGuid().ToString("D"),
            Guid.NewGuid().ToString("D"),
            mutates ? new string('a', 64) : null,
            needsParameters ? CreateRingParameters() : null);
    }

    private static RhinoRingBandParameters CreateRingParameters() => new(
        18d,
        2.5d,
        1.4d,
        RhinoLengthUnit.Millimeters,
        RhinoJewelleryProfileKind.Flat,
        "profile-flat",
        "Flat band",
        1);
}
