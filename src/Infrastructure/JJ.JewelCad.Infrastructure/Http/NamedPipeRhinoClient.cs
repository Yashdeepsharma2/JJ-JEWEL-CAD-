using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Infrastructure.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Infrastructure.Http;

public sealed partial class NamedPipeRhinoClient : IRhinoDocumentSessionService, ICadDocumentService, IGeometryOperationService, IRhinoToolDispatcher, IRingBandModellingService, IRingDesignModellingService, IGemstoneModellingService, ISettingModellingService, IOrnamentModellingService, ITextModellingService
{
    // IWristwearModellingService, IAdvancedGeometryModellingService and IComponentInsertionService are declared on the
    // sibling partial files that implement them.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        MaxDepth = 32,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private readonly RhinoOptions _options;
    private readonly ILogger<NamedPipeRhinoClient> _logger;

    public NamedPipeRhinoClient(IOptions<RhinoOptions> options, ILogger<NamedPipeRhinoClient> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task<RhinoDocumentSession> GetSessionAsync(CancellationToken cancellationToken)
    {
        try
        {
            var response = await SendAsync(
                RhinoIpcOperations.DocumentSnapshotGet,
                "none",
                RhinoToolRequest.ForDocumentSnapshot(),
                cancellationToken).ConfigureAwait(false);
            if (!response.Succeeded || response.Payload?.Snapshot is null)
                return new RhinoDocumentSession("disconnected", "Rhino 8", null, RhinoConnectionState.Faulted);

            var snapshot = response.Payload.Snapshot;
            if (!Version.TryParse(snapshot.RhinoVersion, out var version) || version.Major < _options.MinimumMajorVersion)
            {
                _logger.LogWarning("Rhino host version did not meet the configured minimum; correlation {CorrelationId}", CorrelationContext.Current);
                return new RhinoDocumentSession("incompatible", snapshot.RhinoVersion, null, RhinoConnectionState.Faulted);
            }

            var document = ToDocument(snapshot);
            return new RhinoDocumentSession("rhino-" + snapshot.DocumentId, snapshot.RhinoVersion, document, RhinoConnectionState.Connected);
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException or OperationCanceledException)
        {
            if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested) throw;
            _logger.LogInformation("Rhino IPC is unavailable; correlation {CorrelationId}", CorrelationContext.Current);
            return new RhinoDocumentSession("disconnected", "Rhino 8", null, RhinoConnectionState.Disconnected);
        }
    }

    public Task<RhinoDocumentSession> ConnectAsync(CancellationToken cancellationToken) => GetSessionAsync(cancellationToken);

    public Task DisconnectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    public async Task<CadDocument?> GetActiveDocumentAsync(CancellationToken cancellationToken)
    {
        var response = await SendAsync(
            RhinoIpcOperations.DocumentSnapshotGet,
            "none",
            RhinoToolRequest.ForDocumentSnapshot(),
            cancellationToken).ConfigureAwait(false);
        return response.Succeeded && response.Payload?.Snapshot is not null ? ToDocument(response.Payload.Snapshot) : null;
    }

    public async Task<IReadOnlyList<CadDocument>> GetRecentDocumentsAsync(CancellationToken cancellationToken)
    {
        var response = await SendAsync(
            RhinoIpcOperations.DocumentList,
            "none",
            RhinoToolRequest.ForDocumentList(),
            cancellationToken).ConfigureAwait(false);
        if (!response.Succeeded || response.Payload is null) return Array.Empty<CadDocument>();
        return response.Payload.Documents.Select(ToDocument).ToArray();
    }

    public async Task<IReadOnlyList<CadObjectSummary>> GetObjectSummariesAsync(string documentId, int offset, int limit, CancellationToken cancellationToken)
    {
        var response = await SendAsync(
            RhinoIpcOperations.ObjectsList,
            "none",
            RhinoToolRequest.ForObjectList(documentId, offset, limit),
            cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, "Rhino could not list document objects.");
        return response.Payload!.Objects.Select(ToDomainObject).ToArray();
    }

    public async Task<IReadOnlyList<string>> GetSelectedObjectIdsAsync(string documentId, CancellationToken cancellationToken)
    {
        var response = await SendAsync(
            RhinoIpcOperations.SelectionGet,
            "none",
            RhinoToolRequest.ForSelection(documentId, RhinoSelectionMode.Get),
            cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, "Rhino could not return the document selection.");
        return response.Payload!.SelectedObjectIds.ToArray();
    }

    public async Task<ServiceResult<string>> SetSelectionAsync(
        string documentId,
        IReadOnlyList<string> objectIds,
        CadSelectionMode mode,
        CancellationToken cancellationToken)
    {
        if (objectIds is null) throw new ArgumentNullException(nameof(objectIds));
        var rhinoMode = mode switch
        {
            CadSelectionMode.Replace => RhinoSelectionMode.Replace,
            CadSelectionMode.Add => RhinoSelectionMode.Add,
            CadSelectionMode.Remove => RhinoSelectionMode.Remove,
            CadSelectionMode.Clear => RhinoSelectionMode.Clear,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
        var response = await SendAsync(
            RhinoIpcOperations.SelectionSet,
            "none",
            RhinoToolRequest.ForSelection(documentId, rhinoMode, objectIds.ToArray()),
            cancellationToken).ConfigureAwait(false);
        if (!response.Succeeded)
            return ServiceResult<string>.Failure(response.Error ?? new ServiceError("rhino.selection.failed", "Rhino rejected the selection update."));
        return ServiceResult<string>.Success(response.Payload?.Snapshot?.DocumentRevision ?? "unknown");
    }

    public async Task<CadDocumentChangeBatch> GetChangesAsync(string documentId, long afterSequence, int limit, CancellationToken cancellationToken)
    {
        var response = await SendAsync(
            RhinoIpcOperations.DocumentChangesGet,
            "none",
            RhinoToolRequest.ForChanges(documentId, afterSequence, limit),
            cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, "Rhino could not return document changes.");
        var feed = response.Payload!.ChangeFeed ?? new RhinoChangeFeed(Array.Empty<RhinoDocumentChange>(), afterSequence, false, false);
        var changes = feed.Changes.Select(change => new CadDocumentChange(
            change.Sequence,
            change.DocumentId,
            change.DocumentRevision,
            change.Kind,
            change.ObjectIds,
            change.OccurredAt));
        return new CadDocumentChangeBatch(changes, feed.Cursor, feed.HistoryTruncated, feed.HasMore);
    }

    public async Task<ServiceResult<string>> ExecuteAsync(
        GeometryOperation operation,
        string expectedDocumentId,
        string expectedDocumentRevision,
        string approvalId,
        CancellationToken cancellationToken)
    {
        if (operation is null) throw new ArgumentNullException(nameof(operation));
        if (string.IsNullOrWhiteSpace(expectedDocumentId))
            return ServiceResult<string>.Failure(new ServiceError("document.id.required", "An approved plan must identify its Rhino document."));
        if (string.IsNullOrWhiteSpace(approvalId))
            return ServiceResult<string>.Failure(new ServiceError("approval.required", "An approved plan is required."));

        var geometryKind = operation.Kind switch
        {
            GeometryOperationKind.CreatePoint => RhinoGeometryKind.Point,
            GeometryOperationKind.CreateSphere => RhinoGeometryKind.Sphere,
            GeometryOperationKind.CreateLine => RhinoGeometryKind.Line,
            _ => (RhinoGeometryKind)(-1)
        };
        var payload = RhinoToolRequest.ForGeometry(new RhinoGeometryRequest(
            expectedDocumentId,
            approvalId,
            geometryKind,
            operation.X,
            operation.Y,
            operation.Z,
            operation.Radius,
            operation.EndX,
            operation.EndY,
            operation.EndZ));
        var response = await SendAsync(
            RhinoIpcOperations.GeometryOperationExecute,
            expectedDocumentRevision,
            payload,
            cancellationToken).ConfigureAwait(false);
        if (!response.Succeeded)
            return ServiceResult<string>.Failure(response.Error ?? new ServiceError("rhino.operation.failed", "Rhino rejected the operation."));

        var createdId = response.Payload?.CreatedObjectId;
        return string.IsNullOrWhiteSpace(createdId)
            ? ServiceResult<string>.Failure(new ServiceError("rhino.operation.empty", "Rhino did not return a created object ID."))
            : ServiceResult<string>.Success(response.Payload!.DocumentRevision ?? expectedDocumentRevision);
    }

    public async Task<JewelleryModellingResult> ExecuteAsync(JewelleryModellingRequest request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (request.Operation is JewelleryModellingOperationKind.CreateRingDesign
            or JewelleryModellingOperationKind.RegenerateRingDesign
            or JewelleryModellingOperationKind.InspectRingDesign)
            return await ExecuteRingDesignAsync(request, cancellationToken).ConfigureAwait(false);

        RhinoJewelleryRequest payload;
        try
        {
            payload = ToContractJewelleryRequest(request);
        }
        catch (DomainValidationException exception)
        {
            return JewelleryModellingResult.Failure(
                Guid.NewGuid().ToString("N"),
                "ring.request.invalid",
                exception.Message,
                outcomeKnown: true);
        }

        if (payload.Validate() is not null)
        {
            return JewelleryModellingResult.Failure(
                Guid.NewGuid().ToString("N"),
                "ring.request.invalid",
                "The jewellery request failed local validation and was not sent to Rhino.",
                outcomeKnown: true);
        }

        IpcResponse<RhinoToolResponse> response;
        try
        {
            response = await SendAsync(
                RhinoIpcOperations.JewelleryOperationExecute,
                request.DocumentRevision,
                RhinoToolRequest.ForJewellery(payload),
                cancellationToken,
                lifetimeSeconds: 30).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "Rhino jewellery IPC timed out without a confirmed outcome for document {DocumentId}; correlation {CorrelationId}", request.DocumentId, CorrelationContext.Current);
            return JewelleryModellingResult.Failure(
                Guid.NewGuid().ToString("N"),
                "ipc.transport.uncertain",
                "Rhino did not return a confirmed jewellery outcome within the allowed time. Inspect the Rhino document before requesting another operation.",
                outcomeKnown: false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException
            or InvalidDataException or JsonException or CryptographicException)
        {
            _logger.LogWarning(exception, "Rhino jewellery IPC did not return a confirmed outcome for document {DocumentId}; correlation {CorrelationId}", request.DocumentId, CorrelationContext.Current);
            return JewelleryModellingResult.Failure(
                Guid.NewGuid().ToString("N"),
                "ipc.transport.uncertain",
                "Rhino did not return a confirmed jewellery outcome. Inspect the Rhino document before requesting another operation.",
                outcomeKnown: false);
        }

        var result = response.Payload?.JewelleryResult;
        if (result is not null && result.Succeeded && result.Validate() is not null)
        {
            return JewelleryModellingResult.Failure(
                response.RequestId,
                "ipc.response.invalid",
                "Rhino reported success with an invalid jewellery result; inspect the document before retrying.",
                outcomeKnown: false);
        }
        if (result is null)
        {
            return !response.Succeeded
                ? JewelleryModellingResult.Failure(
                    response.RequestId,
                    response.Error?.Code ?? "rhino.operation.failed",
                    response.Error?.Message ?? "Rhino rejected the jewellery operation.",
                    outcomeKnown: true)
                : JewelleryModellingResult.Failure(
                    response.RequestId,
                    "ipc.response.invalid",
                    "Rhino reported success without a jewellery result; inspect the document before retrying.",
                    outcomeKnown: false);
        }

        if (string.IsNullOrWhiteSpace(result.OperationId))
            return JewelleryModellingResult.Failure(response.RequestId, "ipc.response.invalid",
                "Rhino returned no operation identity; inspect the document before retrying.", outcomeKnown: false);

        try
        {
            var references = result.GeometryReferences
                .Select(reference => ToDomainReference(request, reference))
                .ToArray();
            var validation = ToDomainValidation(result.ValidationIssues);
            if (result.Succeeded)
            {
                if (string.IsNullOrWhiteSpace(result.DocumentRevision))
                    return JewelleryModellingResult.Failure(
                        result.OperationId,
                        "ipc.response.invalid",
                        "Rhino reported success without a resulting document revision; inspect the document before retrying.",
                        validation, references, result.GeometryChanged, outcomeKnown: false);
                return JewelleryModellingResult.Success(
                    result.OperationId,
                    result.DocumentRevision,
                    references,
                    validation,
                    result.GeometryChanged,
                    ToDomainParameters(result.PersistedRingParameters));
            }

            return JewelleryModellingResult.Failure(
                result.OperationId,
                result.ErrorCode ?? "rhino.operation.failed",
                result.Message ?? "Rhino rejected the jewellery operation.",
                validation,
                references,
                result.GeometryChanged,
                outcomeKnown: true,
                documentRevision: result.DocumentRevision);
        }
        catch (Exception exception) when (exception is DomainValidationException or ArgumentException or InvalidOperationException)
        {
            _logger.LogWarning(exception, "Rhino jewellery result could not be mapped to the domain model; correlation {CorrelationId}", CorrelationContext.Current);
            return JewelleryModellingResult.Failure(
                response.RequestId,
                "ipc.response.invalid",
                "Rhino returned a jewellery result that could not be interpreted; inspect the document before retrying.",
                outcomeKnown: false,
                documentRevision: result.DocumentRevision);
        }
    }

    private async Task<JewelleryModellingResult> ExecuteRingDesignAsync(JewelleryModellingRequest request, CancellationToken cancellationToken)
    {
        RhinoRingDesignRequest payload;
        try
        {
            payload = ToContractRingDesignRequest(request);
        }
        catch (DomainValidationException exception)
        {
            return JewelleryModellingResult.Failure(
                Guid.NewGuid().ToString("N"),
                "ring.request.invalid",
                exception.Message,
                outcomeKnown: true);
        }

        if (payload.Validate() is not null)
        {
            return JewelleryModellingResult.Failure(
                Guid.NewGuid().ToString("N"),
                "ring.request.invalid",
                "The ring design request failed local validation and was not sent to Rhino.",
                outcomeKnown: true);
        }

        IpcResponse<RhinoToolResponse> response;
        try
        {
            response = await SendAsync(
                RhinoIpcOperations.RingDesignOperationExecute,
                request.DocumentRevision,
                RhinoToolRequest.ForRingDesign(payload),
                cancellationToken,
                lifetimeSeconds: 30).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "Rhino ring design IPC timed out without a confirmed outcome for document {DocumentId}; correlation {CorrelationId}", request.DocumentId, CorrelationContext.Current);
            return JewelleryModellingResult.Failure(
                Guid.NewGuid().ToString("N"),
                "ipc.transport.uncertain",
                "Rhino did not return a confirmed ring design outcome within the allowed time. Inspect the Rhino document before requesting another operation.",
                outcomeKnown: false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException
            or InvalidDataException or JsonException or CryptographicException)
        {
            _logger.LogWarning(exception, "Rhino ring design IPC did not return a confirmed outcome for document {DocumentId}; correlation {CorrelationId}", request.DocumentId, CorrelationContext.Current);
            return JewelleryModellingResult.Failure(
                Guid.NewGuid().ToString("N"),
                "ipc.transport.uncertain",
                "Rhino did not return a confirmed ring design outcome. Inspect the Rhino document before requesting another operation.",
                outcomeKnown: false);
        }

        var result = response.Payload?.RingDesignResult;
        if (result is not null && result.Succeeded && result.Validate() is not null)
        {
            return JewelleryModellingResult.Failure(
                response.RequestId,
                "ipc.response.invalid",
                "Rhino reported success with an invalid ring design result; inspect the document before retrying.",
                outcomeKnown: false);
        }
        if (result is null)
        {
            return !response.Succeeded
                ? JewelleryModellingResult.Failure(
                    response.RequestId,
                    response.Error?.Code ?? "rhino.operation.failed",
                    response.Error?.Message ?? "Rhino rejected the ring design operation.",
                    outcomeKnown: true)
                : JewelleryModellingResult.Failure(
                    response.RequestId,
                    "ipc.response.invalid",
                    "Rhino reported success without a ring design result; inspect the document before retrying.",
                    outcomeKnown: false);
        }

        if (string.IsNullOrWhiteSpace(result.OperationId))
            return JewelleryModellingResult.Failure(response.RequestId, "ipc.response.invalid",
                "Rhino returned no operation identity; inspect the document before retrying.", outcomeKnown: false);

        try
        {
            var references = result.GeometryReferences
                .Select(reference => ToDomainReference(request, reference))
                .ToArray();
            var validation = ToDomainValidation(result.ValidationIssues);
            if (result.Succeeded)
            {
                if (string.IsNullOrWhiteSpace(result.DocumentRevision))
                    return JewelleryModellingResult.Failure(
                        result.OperationId,
                        "ipc.response.invalid",
                        "Rhino reported success without a resulting document revision; inspect the document before retrying.",
                        validation, references, result.GeometryChanged, outcomeKnown: false);
                return JewelleryModellingResult.Success(
                    result.OperationId,
                    result.DocumentRevision,
                    references,
                    validation,
                    result.GeometryChanged,
                    persistedRingDesignParameters: ToDomainRingDesignParameters(result.PersistedParameters));
            }

            return JewelleryModellingResult.Failure(
                result.OperationId,
                result.ErrorCode ?? "rhino.operation.failed",
                result.Message ?? "Rhino rejected the ring design operation.",
                validation,
                references,
                result.GeometryChanged,
                outcomeKnown: true,
                documentRevision: result.DocumentRevision);
        }
        catch (Exception exception) when (exception is DomainValidationException or ArgumentException or InvalidOperationException)
        {
            _logger.LogWarning(exception, "Rhino ring design result could not be mapped to the domain model; correlation {CorrelationId}", CorrelationContext.Current);
            return JewelleryModellingResult.Failure(
                response.RequestId,
                "ipc.response.invalid",
                "Rhino returned a ring design result that could not be interpreted; inspect the document before retrying.",
                outcomeKnown: false,
                documentRevision: result.DocumentRevision);
        }
    }

    public async Task<GemstoneModellingResult> ExecuteAsync(GemstoneModellingRequest request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        RhinoGemstoneRequest payload;
        try
        {
            payload = ToContractGemstoneRequest(request);
        }
        catch (DomainValidationException exception)
        {
            return GemstoneModellingResult.Failure(Guid.NewGuid().ToString("N"), "gemstone.request.invalid", exception.Message);
        }

        if (payload.Validate() is not null)
        {
            return GemstoneModellingResult.Failure(
                Guid.NewGuid().ToString("N"),
                "gemstone.request.invalid",
                "The gemstone request failed local validation and was not sent to Rhino.");
        }

        IpcResponse<RhinoToolResponse> response;
        try
        {
            response = await SendAsync(
                RhinoIpcOperations.GemstoneOperationExecute,
                request.DocumentRevision,
                RhinoToolRequest.ForGemstone(payload),
                cancellationToken,
                lifetimeSeconds: 30).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "Rhino gemstone IPC timed out without a confirmed outcome for document {DocumentId}; correlation {CorrelationId}", request.DocumentId, CorrelationContext.Current);
            return GemstoneModellingResult.Failure(
                Guid.NewGuid().ToString("N"),
                "ipc.transport.uncertain",
                "Rhino did not return a confirmed gemstone outcome within the allowed time. Inspect the Rhino document before requesting another operation.",
                outcomeKnown: false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException
            or InvalidDataException or JsonException or CryptographicException)
        {
            _logger.LogWarning(exception, "Rhino gemstone IPC did not return a confirmed outcome for document {DocumentId}; correlation {CorrelationId}", request.DocumentId, CorrelationContext.Current);
            return GemstoneModellingResult.Failure(
                Guid.NewGuid().ToString("N"),
                "ipc.transport.uncertain",
                "Rhino did not return a confirmed gemstone outcome. Inspect the Rhino document before requesting another operation.",
                outcomeKnown: false);
        }

        var result = response.Payload?.GemstoneResult;
        if (result is not null && result.Succeeded && result.Validate() is not null)
        {
            return GemstoneModellingResult.Failure(
                response.RequestId,
                "ipc.response.invalid",
                "Rhino reported success with an invalid gemstone result; inspect the document before retrying.",
                outcomeKnown: false);
        }
        if (result is null)
        {
            return !response.Succeeded
                ? GemstoneModellingResult.Failure(
                    response.RequestId,
                    response.Error?.Code ?? "rhino.operation.failed",
                    response.Error?.Message ?? "Rhino rejected the gemstone operation.")
                : GemstoneModellingResult.Failure(
                    response.RequestId,
                    "ipc.response.invalid",
                    "Rhino reported success without a gemstone result; inspect the document before retrying.",
                    outcomeKnown: false);
        }

        if (string.IsNullOrWhiteSpace(result.OperationId))
            return GemstoneModellingResult.Failure(response.RequestId, "ipc.response.invalid",
                "Rhino returned no operation identity; inspect the document before retrying.", outcomeKnown: false);

        try
        {
            var references = result.GeometryReferences
                .Select(reference => ToDomainGemstoneReference(request, reference))
                .ToArray();
            var validation = ToDomainValidation(result.ValidationIssues);
            if (result.Succeeded)
            {
                if (string.IsNullOrWhiteSpace(result.DocumentRevision))
                    return GemstoneModellingResult.Failure(
                        result.OperationId ?? response.RequestId,
                        "ipc.response.invalid",
                        "Rhino reported success without a resulting document revision; inspect the document before retrying.",
                        validation, references, outcomeKnown: false, geometryChanged: result.GeometryChanged);
                return GemstoneModellingResult.Success(
                    result.OperationId!,
                    result.DocumentRevision,
                    references,
                    validation,
                    result.GeometryChanged,
                    ToDomainGemstoneDefinition(result.PersistedParameters),
                    result.MeasuredVolumeCubicMillimeters);
            }

            return GemstoneModellingResult.Failure(
                result.OperationId ?? response.RequestId,
                result.ErrorCode ?? "rhino.operation.failed",
                result.Message ?? "Rhino rejected the gemstone operation.",
                validation,
                references,
                documentRevision: result.DocumentRevision,
                geometryChanged: result.GeometryChanged,
                outcomeKnown: true);
        }
        catch (Exception exception) when (exception is DomainValidationException or ArgumentException or InvalidOperationException)
        {
            _logger.LogWarning(exception, "Rhino gemstone result could not be mapped to the domain model; correlation {CorrelationId}", CorrelationContext.Current);
            return GemstoneModellingResult.Failure(
                response.RequestId,
                "ipc.response.invalid",
                "Rhino returned a gemstone result that could not be interpreted; inspect the document before retrying.",
                outcomeKnown: false,
                documentRevision: result.DocumentRevision);
        }
    }

    private static GeometryReference ToDomainGemstoneReference(GemstoneModellingRequest request, RhinoGeometryReferenceDto reference) =>
        new(
            request.DocumentId,
            reference.ObjectId,
            reference.GeometryKind switch
            {
                "Curve" => GeometryRepresentationKind.Curve,
                "Surface" => GeometryRepresentationKind.Surface,
                "Solid" => GeometryRepresentationKind.Solid,
                "Mesh" => GeometryRepresentationKind.Mesh,
                _ => throw new InvalidOperationException($"Unsupported geometry kind '{reference.GeometryKind}' returned by Rhino.")
            },
            request.ComponentId,
            DateTimeOffset.UtcNow);

    private static RhinoGemstoneRequest ToContractGemstoneRequest(GemstoneModellingRequest request)
    {
        var operation = request.Operation switch
        {
            GemstoneModellingOperationKind.CreateGemstone => RhinoGemstoneOperationKind.CreateGemstone,
            GemstoneModellingOperationKind.RegenerateGemstone => RhinoGemstoneOperationKind.RegenerateGemstone,
            GemstoneModellingOperationKind.InspectGemstone => RhinoGemstoneOperationKind.InspectGemstone,
            _ => throw new DomainValidationException("Gemstone operation is unsupported.", nameof(request))
        };
        if (operation == RhinoGemstoneOperationKind.InspectGemstone)
            return new RhinoGemstoneRequest(operation, request.DocumentId, request.DesignId, request.ComponentId, null, null);
        return new RhinoGemstoneRequest(
            operation,
            request.DocumentId,
            request.DesignId,
            request.ComponentId,
            request.ApprovalId,
            ToContractGemstoneParameters(request.Definition!));
    }

    private static RhinoGemstoneDefinitionParameters ToContractGemstoneParameters(GemstoneDefinition definition)
    {
        var cut = definition.CutParameters;
        var facets = new RhinoGemstoneFacetArrangement(
            cut.Facets.MainFacetCount,
            cut.Facets.StarFacetCount,
            cut.Facets.BezelFacetCount,
            cut.Facets.UpperGirdleFacetCount,
            cut.Facets.LowerGirdleFacetCount,
            cut.Facets.CuletFacetCount);
        var cutParameters = new RhinoGemstoneCutParameters(
            cut.TablePercentage,
            cut.CrownHeightPercentage,
            cut.CrownAngleDegrees,
            cut.PavilionDepthPercentage,
            cut.PavilionAngleDegrees,
            cut.GirdleThicknessPercentage,
            cut.CuletPercentage,
            facets);
        var outline = definition.CustomOutline;
        return new RhinoGemstoneDefinitionParameters(
            ToContractGemstoneCategory(definition.Category),
            ToContractGemstoneShape(definition.Shape),
            ToContractGemstoneCut(definition.Cut),
            definition.Name,
            definition.Dimensions.LengthMillimeters,
            definition.Dimensions.WidthMillimeters,
            definition.Dimensions.HeightMillimeters,
            cutParameters,
            definition.MaterialPresetId,
            outline?.Select(point => point.X).ToArray(),
            outline?.Select(point => point.Y).ToArray(),
            parameterVersion: 1);
    }

    private static RhinoGemstoneCategoryKind ToContractGemstoneCategory(GemstoneCategory category) => category switch
    {
        GemstoneCategory.Diamond => RhinoGemstoneCategoryKind.Diamond,
        GemstoneCategory.Ruby => RhinoGemstoneCategoryKind.Ruby,
        GemstoneCategory.Sapphire => RhinoGemstoneCategoryKind.Sapphire,
        GemstoneCategory.Emerald => RhinoGemstoneCategoryKind.Emerald,
        GemstoneCategory.Amethyst => RhinoGemstoneCategoryKind.Amethyst,
        GemstoneCategory.Topaz => RhinoGemstoneCategoryKind.Topaz,
        GemstoneCategory.Garnet => RhinoGemstoneCategoryKind.Garnet,
        GemstoneCategory.Aquamarine => RhinoGemstoneCategoryKind.Aquamarine,
        GemstoneCategory.Tourmaline => RhinoGemstoneCategoryKind.Tourmaline,
        _ => RhinoGemstoneCategoryKind.Other
    };

    private static RhinoGemstoneShapeKind ToContractGemstoneShape(GemstoneShape shape) => shape switch
    {
        GemstoneShape.Round => RhinoGemstoneShapeKind.Round,
        GemstoneShape.Oval => RhinoGemstoneShapeKind.Oval,
        GemstoneShape.Princess => RhinoGemstoneShapeKind.Princess,
        GemstoneShape.Emerald => RhinoGemstoneShapeKind.Emerald,
        GemstoneShape.Asscher => RhinoGemstoneShapeKind.Asscher,
        GemstoneShape.Radiant => RhinoGemstoneShapeKind.Radiant,
        GemstoneShape.Baguette => RhinoGemstoneShapeKind.Baguette,
        GemstoneShape.Marquise => RhinoGemstoneShapeKind.Marquise,
        GemstoneShape.Pear => RhinoGemstoneShapeKind.Pear,
        GemstoneShape.Cushion => RhinoGemstoneShapeKind.Cushion,
        GemstoneShape.Heart => RhinoGemstoneShapeKind.Heart,
        GemstoneShape.Trillion => RhinoGemstoneShapeKind.Trillion,
        GemstoneShape.Hexagonal => RhinoGemstoneShapeKind.Hexagonal,
        GemstoneShape.Octagonal => RhinoGemstoneShapeKind.Octagonal,
        _ => RhinoGemstoneShapeKind.Custom
    };

    private static RhinoGemstoneCutKind ToContractGemstoneCut(GemstoneCut cut) => cut switch
    {
        GemstoneCut.StepCut => RhinoGemstoneCutKind.StepCut,
        GemstoneCut.MixedCut => RhinoGemstoneCutKind.MixedCut,
        GemstoneCut.RoseCut => RhinoGemstoneCutKind.RoseCut,
        GemstoneCut.SingleCut => RhinoGemstoneCutKind.SingleCut,
        GemstoneCut.Cabochon => RhinoGemstoneCutKind.Cabochon,
        _ => RhinoGemstoneCutKind.RoundBrilliant
    };

    /// <summary>
    /// Rebuilds the advised definition from persisted wire parameters. A null result means the host did not
    /// persist a definition (inspection of foreign geometry); it is never fabricated from defaults.
    /// </summary>
    private static GemstoneDefinition? ToDomainGemstoneDefinition(RhinoGemstoneDefinitionParameters? parameters)
    {
        if (parameters is null) return null;
        if (parameters.Validate() is not null)
            throw new DomainValidationException("Rhino returned gemstone parameters that failed wire validation.", nameof(parameters));

        var facets = new FacetArrangement(
            parameters.CutParameters.Facets.MainFacetCount,
            parameters.CutParameters.Facets.StarFacetCount,
            parameters.CutParameters.Facets.BezelFacetCount,
            parameters.CutParameters.Facets.UpperGirdleFacetCount,
            parameters.CutParameters.Facets.LowerGirdleFacetCount,
            parameters.CutParameters.Facets.CuletFacetCount);
        var cutParameters = new GemstoneCutParameters(
            parameters.CutParameters.TablePercentage,
            parameters.CutParameters.CrownHeightPercentage,
            parameters.CutParameters.CrownAngleDegrees,
            parameters.CutParameters.PavilionDepthPercentage,
            parameters.CutParameters.PavilionAngleDegrees,
            parameters.CutParameters.GirdleThicknessPercentage,
            parameters.CutParameters.CuletPercentage,
            facets);
        IReadOnlyList<OutlinePoint>? outline = null;
        if (parameters.Shape == RhinoGemstoneShapeKind.Custom && parameters.CustomOutlineX is not null && parameters.CustomOutlineY is not null)
        {
            var points = new List<OutlinePoint>(parameters.CustomOutlineX.Length);
            for (var index = 0; index < parameters.CustomOutlineX.Length; index++)
                points.Add(new OutlinePoint(parameters.CustomOutlineX[index], parameters.CustomOutlineY[index]));
            outline = points;
        }
        return GemstoneDefinition.Create(
            parameters.DisplayName,
            FromContractGemstoneCategory(parameters.Category),
            FromContractGemstoneShape(parameters.Shape),
            FromContractGemstoneCut(parameters.Cut),
            GemstoneDimensions.FromMillimeters(parameters.LengthMillimeters, parameters.WidthMillimeters, parameters.HeightMillimeters),
            cutParameters,
            parameters.MaterialPresetId,
            outline);
    }

    private static GemstoneCategory FromContractGemstoneCategory(RhinoGemstoneCategoryKind kind) => kind switch
    {
        RhinoGemstoneCategoryKind.Diamond => GemstoneCategory.Diamond,
        RhinoGemstoneCategoryKind.Ruby => GemstoneCategory.Ruby,
        RhinoGemstoneCategoryKind.Sapphire => GemstoneCategory.Sapphire,
        RhinoGemstoneCategoryKind.Emerald => GemstoneCategory.Emerald,
        RhinoGemstoneCategoryKind.Amethyst => GemstoneCategory.Amethyst,
        RhinoGemstoneCategoryKind.Topaz => GemstoneCategory.Topaz,
        RhinoGemstoneCategoryKind.Garnet => GemstoneCategory.Garnet,
        RhinoGemstoneCategoryKind.Aquamarine => GemstoneCategory.Aquamarine,
        RhinoGemstoneCategoryKind.Tourmaline => GemstoneCategory.Tourmaline,
        _ => GemstoneCategory.Other
    };

    private static GemstoneShape FromContractGemstoneShape(RhinoGemstoneShapeKind kind) => kind switch
    {
        RhinoGemstoneShapeKind.Round => GemstoneShape.Round,
        RhinoGemstoneShapeKind.Oval => GemstoneShape.Oval,
        RhinoGemstoneShapeKind.Princess => GemstoneShape.Princess,
        RhinoGemstoneShapeKind.Emerald => GemstoneShape.Emerald,
        RhinoGemstoneShapeKind.Asscher => GemstoneShape.Asscher,
        RhinoGemstoneShapeKind.Radiant => GemstoneShape.Radiant,
        RhinoGemstoneShapeKind.Baguette => GemstoneShape.Baguette,
        RhinoGemstoneShapeKind.Marquise => GemstoneShape.Marquise,
        RhinoGemstoneShapeKind.Pear => GemstoneShape.Pear,
        RhinoGemstoneShapeKind.Cushion => GemstoneShape.Cushion,
        RhinoGemstoneShapeKind.Heart => GemstoneShape.Heart,
        RhinoGemstoneShapeKind.Trillion => GemstoneShape.Trillion,
        RhinoGemstoneShapeKind.Hexagonal => GemstoneShape.Hexagonal,
        RhinoGemstoneShapeKind.Octagonal => GemstoneShape.Octagonal,
        _ => GemstoneShape.Custom
    };

    private static GemstoneCut FromContractGemstoneCut(RhinoGemstoneCutKind kind) => kind switch
    {
        RhinoGemstoneCutKind.StepCut => GemstoneCut.StepCut,
        RhinoGemstoneCutKind.MixedCut => GemstoneCut.MixedCut,
        RhinoGemstoneCutKind.RoseCut => GemstoneCut.RoseCut,
        RhinoGemstoneCutKind.SingleCut => GemstoneCut.SingleCut,
        RhinoGemstoneCutKind.Cabochon => GemstoneCut.Cabochon,
        _ => GemstoneCut.RoundBrilliant
    };

    private static RhinoJewelleryRequest ToContractJewelleryRequest(JewelleryModellingRequest request)
    {
        var operation = request.Operation switch
        {
            JewelleryModellingOperationKind.CreateRingBand => RhinoJewelleryOperationKind.CreateRingBand,
            JewelleryModellingOperationKind.RegenerateRingBand => RhinoJewelleryOperationKind.RegenerateRingBand,
            JewelleryModellingOperationKind.InspectRingBand => RhinoJewelleryOperationKind.InspectRingBand,
            _ => throw new DomainValidationException("Jewellery modelling operation is unsupported.", nameof(request))
        };
        if (operation == RhinoJewelleryOperationKind.InspectRingBand)
            return new RhinoJewelleryRequest(operation, request.DocumentId, request.DesignId, request.ComponentId, null, null);
        return new RhinoJewelleryRequest(
            operation,
            request.DocumentId,
            request.DesignId,
            request.ComponentId,
            request.ApprovalId,
            ToContractParameters(request.RingBandParameters!));
    }

    private static RhinoRingBandParameters ToContractParameters(RingBandParameters parameters)
    {
        var profile = parameters.Profile;
        var kind = profile.Kind switch
        {
            JewelleryProfileKind.Flat => RhinoJewelleryProfileKind.Flat,
            JewelleryProfileKind.Rounded => RhinoJewelleryProfileKind.Rounded,
            JewelleryProfileKind.Round => RhinoJewelleryProfileKind.Round,
            JewelleryProfileKind.HalfRound => RhinoJewelleryProfileKind.HalfRound,
            JewelleryProfileKind.Square => RhinoJewelleryProfileKind.Square,
            JewelleryProfileKind.Rectangular => RhinoJewelleryProfileKind.Rectangular,
            JewelleryProfileKind.Oval => RhinoJewelleryProfileKind.Oval,
            JewelleryProfileKind.Tapered => RhinoJewelleryProfileKind.Tapered,
            JewelleryProfileKind.CustomClosed => RhinoJewelleryProfileKind.CustomClosed,
            _ => throw new DomainValidationException("Ring profile kind is unsupported.", nameof(profile))
        };
        var vertices = profile.CustomVertices
            .Select(vertex => new RhinoProfileVertex(vertex.RadialFraction, vertex.AxialFraction))
            .ToArray();
        return new RhinoRingBandParameters(
            parameters.InnerDiameter.Millimeters,
            parameters.BandWidth.Millimeters,
            parameters.RadialThickness.Millimeters,
            RhinoLengthUnit.Millimeters,
            kind,
            profile.ProfileId,
            parameters.DisplayName,
            parameters.ParameterVersion,
            profile.TaperRatio,
            vertices.Length == 0 ? null : vertices);
    }

    private static RingBandParameters? ToDomainParameters(RhinoRingBandParameters? parameters)
    {
        if (parameters is null) return null;
        var unit = parameters.Unit switch
        {
            RhinoLengthUnit.Millimeters => LengthUnit.Millimeters,
            RhinoLengthUnit.Centimeters => LengthUnit.Centimeters,
            RhinoLengthUnit.Meters => LengthUnit.Meters,
            RhinoLengthUnit.Inches => LengthUnit.Inches,
            RhinoLengthUnit.Feet => LengthUnit.Feet,
            _ => throw new DomainValidationException("Persisted ring parameters used an unsupported unit.", nameof(parameters))
        };
        var kind = parameters.ProfileKind switch
        {
            RhinoJewelleryProfileKind.Flat => JewelleryProfileKind.Flat,
            RhinoJewelleryProfileKind.Rounded => JewelleryProfileKind.Rounded,
            RhinoJewelleryProfileKind.Round => JewelleryProfileKind.Round,
            RhinoJewelleryProfileKind.HalfRound => JewelleryProfileKind.HalfRound,
            RhinoJewelleryProfileKind.Square => JewelleryProfileKind.Square,
            RhinoJewelleryProfileKind.Rectangular => JewelleryProfileKind.Rectangular,
            RhinoJewelleryProfileKind.Oval => JewelleryProfileKind.Oval,
            RhinoJewelleryProfileKind.Tapered => JewelleryProfileKind.Tapered,
            RhinoJewelleryProfileKind.CustomClosed => JewelleryProfileKind.CustomClosed,
            _ => throw new DomainValidationException("Persisted ring parameters used an unsupported profile kind.", nameof(parameters))
        };
        var profile = new JewelleryProfileDefinition(
            parameters.ProfileId,
            kind,
            parameters.TaperRatio,
            parameters.CustomVertices?.Select(vertex => new ProfileVertex(vertex.RadialFraction, vertex.AxialFraction)));
        return new RingBandParameters(
            Length.From(parameters.InnerDiameter, unit),
            Length.From(parameters.BandWidth, unit),
            Length.From(parameters.RadialThickness, unit),
            profile,
            parameters.DisplayName,
            parameters.ParameterVersion);
    }

    private static RhinoRingDesignRequest ToContractRingDesignRequest(JewelleryModellingRequest request)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        var operation = request.Operation switch
        {
            JewelleryModellingOperationKind.CreateRingDesign => RhinoRingDesignOperationKind.CreateRingDesign,
            JewelleryModellingOperationKind.RegenerateRingDesign => RhinoRingDesignOperationKind.RegenerateRingDesign,
            JewelleryModellingOperationKind.InspectRingDesign => RhinoRingDesignOperationKind.InspectRingDesign,
            _ => throw new DomainValidationException("Ring design operation is unsupported.", nameof(request))
        };
        if (operation == RhinoRingDesignOperationKind.InspectRingDesign)
            return new RhinoRingDesignRequest(operation, request.DocumentId, request.DesignId, request.ComponentId, null, null);
        return new RhinoRingDesignRequest(
            operation,
            request.DocumentId,
            request.DesignId,
            request.ComponentId,
            request.ApprovalId,
            ToContractRingDesignParameters(request.RingDesignParameters!));
    }

    private static RhinoRingDesignParameters ToContractRingDesignParameters(RingDesignParameters parameters)
    {
        return new RhinoRingDesignParameters(
            ToContractStyle(parameters.Style),
            parameters.InnerDiameter.Millimeters,
            RhinoLengthUnit.Millimeters,
            ToContractShankParameters(parameters.Shank),
            ToContractShoulderParameters(parameters.Shoulders),
            ToContractHeadParameters(parameters.Head),
            ToContractArrangementParameters(parameters.Stones),
            parameters.Material,
            parameters.DisplayName,
            parameters.ParameterVersion);
    }

    private static RingDesignParameters? ToDomainRingDesignParameters(RhinoRingDesignParameters? parameters)
    {
        if (parameters is null) return null;
        return new RingDesignParameters(
            FromContractStyle(parameters.Style),
            Length.From(parameters.InnerDiameter, FromContractUnit(parameters.Unit)),
            new RingShankParameters(
                FromContractShankKind(parameters.Shank.Kind),
                Length.From(parameters.Shank.Width, FromContractUnit(parameters.Shank.Unit)),
                Length.From(parameters.Shank.Thickness, FromContractUnit(parameters.Shank.Unit)),
                parameters.Shank.TaperRatio,
                parameters.Shank.SplitDistance > 0d ? Length.From(parameters.Shank.SplitDistance, FromContractUnit(parameters.Shank.Unit)) : null,
                parameters.Shank.TwistDegrees,
                parameters.Shank.CurvatureRatio,
                parameters.Shank.Symmetric,
                parameters.Shank.CustomProfileId is null ? null : new JewelleryProfileDefinition(
                    parameters.Shank.CustomProfileId,
                    FromContractJewelleryProfileKind(parameters.Shank.CustomProfileKind),
                    parameters.Shank.CustomProfileKind == RhinoJewelleryProfileKind.Tapered ? parameters.Shank.TaperRatio : 0d,
                    parameters.Shank.CustomVertices?.Select(vertex => new ProfileVertex(vertex.RadialFraction, vertex.AxialFraction)))),
            new RingShoulderParameters(
                FromContractShoulderKind(parameters.Shoulders.Kind),
                Length.From(parameters.Shoulders.Width, FromContractUnit(parameters.Shoulders.Unit)),
                Length.From(parameters.Shoulders.Height, FromContractUnit(parameters.Shoulders.Unit)),
                Length.From(parameters.Shoulders.Thickness, FromContractUnit(parameters.Shoulders.Unit)),
                Length.From(parameters.Shoulders.HeadHeight, FromContractUnit(parameters.Shoulders.Unit)),
                parameters.Shoulders.HeadPosition,
                FromContractSide(parameters.Shoulders.Side),
                parameters.Shoulders.Symmetric),
            new RingHeadParameters(
                FromContractHeadKind(parameters.Head.Kind),
                Length.From(parameters.Head.HeightAboveShank, FromContractUnit(parameters.Head.Unit)),
                parameters.Head.ProngCount == 0 ? 4 : parameters.Head.ProngCount,
                Length.From(parameters.Head.BezelWallThickness, FromContractUnit(parameters.Head.Unit))),
            new StoneArrangementParameters(
                FromContractArrangementKind(parameters.Stones.Kind),
                FromContractGemstone(parameters.Stones.CenterStone, parameters.Unit),
                FromContractGemstone(parameters.Stones.SideStone, parameters.Unit),
                FromContractGemstone(parameters.Stones.HaloStone, parameters.Unit),
                parameters.Stones.HaloCount,
                Length.From(parameters.Stones.Spacing, FromContractUnit(parameters.Unit)),
                Length.From(parameters.Stones.Clearance, FromContractUnit(parameters.Unit)),
                Length.From(parameters.Stones.HeightAboveSeat, FromContractUnit(parameters.Unit)),
                parameters.Stones.ArcDegrees,
                parameters.Stones.RowCount),
            parameters.Material,
            parameters.DisplayName,
            parameters.ParameterVersion);
    }

    private static RhinoRingShankParameters ToContractShankParameters(RingShankParameters shank)
    {
        var profile = shank.CustomProfile;
        return new RhinoRingShankParameters(
            ToContractShankKind(shank.Kind),
            shank.Width.Millimeters,
            shank.Thickness.Millimeters,
            RhinoLengthUnit.Millimeters,
            shank.TaperRatio,
            shank.SplitDistance.Millimeters,
            shank.TwistDegrees,
            shank.CurvatureRatio,
            shank.Symmetric,
            profile?.ProfileId,
            profile is null ? RhinoJewelleryProfileKind.Rectangular : ToContractJewelleryProfileKind(profile.Kind),
            profile?.CustomVertices.Select(vertex => new RhinoProfileVertex(vertex.RadialFraction, vertex.AxialFraction)).ToArray());
    }

    private static RhinoRingShoulderParameters ToContractShoulderParameters(RingShoulderParameters shoulders) =>
        new(ToContractShoulderKind(shoulders.Kind),
            shoulders.Width.Millimeters,
            shoulders.Height.Millimeters,
            shoulders.Thickness.Millimeters,
            shoulders.HeadHeight.Millimeters,
            RhinoLengthUnit.Millimeters,
            shoulders.HeadPosition,
            ToContractSide(shoulders.Side),
            shoulders.Symmetric);

    private static RhinoRingHeadParameters ToContractHeadParameters(RingHeadParameters head) =>
        new(ToContractHeadKind(head.Kind),
            head.HeightAboveShank.Millimeters,
            RhinoLengthUnit.Millimeters,
            head.ProngCount == 0 ? 4 : head.ProngCount,
            head.BezelWallThickness.Millimeters);

    private static RhinoStoneArrangementParameters ToContractArrangementParameters(StoneArrangementParameters arrangement) =>
        new(ToContractArrangementKind(arrangement.Kind),
            ToContractGemstone(arrangement.CenterStone),
            ToContractGemstone(arrangement.SideStone),
            ToContractGemstone(arrangement.HaloStone),
            arrangement.HaloCount,
            arrangement.Spacing.Millimeters,
            arrangement.Clearance.Millimeters,
            arrangement.HeightAboveSeat.Millimeters,
            arrangement.ArcDegrees,
            arrangement.RowCount);

    private static RhinoGemstoneParameters? ToContractGemstone(GemstoneParameters? stone) =>
        stone is null ? null : new RhinoGemstoneParameters(
            ToContractStoneCut(stone.Cut),
            stone.Diameter.Millimeters,
            stone.Width.Millimeters,
            stone.Height.Millimeters,
            stone.RotationDegrees);

    private static GemstoneParameters? FromContractGemstone(RhinoGemstoneParameters? stone, RhinoLengthUnit unit) =>
        stone is null ? null : new GemstoneParameters(
            FromContractStoneCut(stone.Cut),
            Length.From(stone.Diameter, FromContractUnit(unit)),
            Length.From(stone.Width, FromContractUnit(unit)),
            Length.From(stone.Height, FromContractUnit(unit)),
            stone.RotationDegrees);

    private static RhinoRingStyleKind ToContractStyle(RingStyleKind style) => (RhinoRingStyleKind)Enum.Parse(typeof(RhinoRingStyleKind), style.ToString(), ignoreCase: false);
    private static RingStyleKind FromContractStyle(RhinoRingStyleKind style) => (RingStyleKind)Enum.Parse(typeof(RingStyleKind), style.ToString(), ignoreCase: false);
    private static RhinoRingShankKind ToContractShankKind(RingShankKind kind) => (RhinoRingShankKind)Enum.Parse(typeof(RhinoRingShankKind), kind.ToString(), ignoreCase: false);
    private static RingShankKind FromContractShankKind(RhinoRingShankKind kind) => (RingShankKind)Enum.Parse(typeof(RingShankKind), kind.ToString(), ignoreCase: false);
    private static RhinoRingShoulderKind ToContractShoulderKind(RingShoulderKind kind) => (RhinoRingShoulderKind)Enum.Parse(typeof(RhinoRingShoulderKind), kind.ToString(), ignoreCase: false);
    private static RingShoulderKind FromContractShoulderKind(RhinoRingShoulderKind kind) => (RingShoulderKind)Enum.Parse(typeof(RingShoulderKind), kind.ToString(), ignoreCase: false);
    private static RhinoRingHeadKind ToContractHeadKind(RingHeadKind kind) => (RhinoRingHeadKind)Enum.Parse(typeof(RhinoRingHeadKind), kind.ToString(), ignoreCase: false);
    private static RingHeadKind FromContractHeadKind(RhinoRingHeadKind kind) => (RingHeadKind)Enum.Parse(typeof(RingHeadKind), kind.ToString(), ignoreCase: false);
    private static RhinoStoneArrangementKind ToContractArrangementKind(StoneArrangementKind kind) => (RhinoStoneArrangementKind)Enum.Parse(typeof(RhinoStoneArrangementKind), kind.ToString(), ignoreCase: false);
    private static StoneArrangementKind FromContractArrangementKind(RhinoStoneArrangementKind kind) => (StoneArrangementKind)Enum.Parse(typeof(StoneArrangementKind), kind.ToString(), ignoreCase: false);
    private static RhinoStoneCutKind ToContractStoneCut(StoneCutKind cut) => (RhinoStoneCutKind)Enum.Parse(typeof(RhinoStoneCutKind), cut.ToString(), ignoreCase: false);
    private static StoneCutKind FromContractStoneCut(RhinoStoneCutKind cut) => (StoneCutKind)Enum.Parse(typeof(StoneCutKind), cut.ToString(), ignoreCase: false);
    private static RhinoRingSide ToContractSide(RingSide side) => (RhinoRingSide)Enum.Parse(typeof(RhinoRingSide), side.ToString(), ignoreCase: false);
    private static RingSide FromContractSide(RhinoRingSide side) => (RingSide)Enum.Parse(typeof(RingSide), side.ToString(), ignoreCase: false);
    private static LengthUnit FromContractUnit(RhinoLengthUnit unit) => unit switch
    {
        RhinoLengthUnit.Millimeters => LengthUnit.Millimeters,
        RhinoLengthUnit.Centimeters => LengthUnit.Centimeters,
        RhinoLengthUnit.Meters => LengthUnit.Meters,
        RhinoLengthUnit.Inches => LengthUnit.Inches,
        RhinoLengthUnit.Feet => LengthUnit.Feet,
        _ => throw new DomainValidationException("Persisted ring design parameters used an unsupported unit.", nameof(unit))
    };

    private static RhinoJewelleryProfileKind ToContractJewelleryProfileKind(JewelleryProfileKind kind) => kind switch
    {
        JewelleryProfileKind.Flat => RhinoJewelleryProfileKind.Flat,
        JewelleryProfileKind.Rounded => RhinoJewelleryProfileKind.Rounded,
        JewelleryProfileKind.Round => RhinoJewelleryProfileKind.Round,
        JewelleryProfileKind.HalfRound => RhinoJewelleryProfileKind.HalfRound,
        JewelleryProfileKind.Square => RhinoJewelleryProfileKind.Square,
        JewelleryProfileKind.Rectangular => RhinoJewelleryProfileKind.Rectangular,
        JewelleryProfileKind.Oval => RhinoJewelleryProfileKind.Oval,
        JewelleryProfileKind.Tapered => RhinoJewelleryProfileKind.Tapered,
        JewelleryProfileKind.CustomClosed => RhinoJewelleryProfileKind.CustomClosed,
        _ => throw new DomainValidationException("Ring profile kind is unsupported.", nameof(kind))
    };

    private static JewelleryProfileKind FromContractJewelleryProfileKind(RhinoJewelleryProfileKind kind) => kind switch
    {
        RhinoJewelleryProfileKind.Flat => JewelleryProfileKind.Flat,
        RhinoJewelleryProfileKind.Rounded => JewelleryProfileKind.Rounded,
        RhinoJewelleryProfileKind.Round => JewelleryProfileKind.Round,
        RhinoJewelleryProfileKind.HalfRound => JewelleryProfileKind.HalfRound,
        RhinoJewelleryProfileKind.Square => JewelleryProfileKind.Square,
        RhinoJewelleryProfileKind.Rectangular => JewelleryProfileKind.Rectangular,
        RhinoJewelleryProfileKind.Oval => JewelleryProfileKind.Oval,
        RhinoJewelleryProfileKind.Tapered => JewelleryProfileKind.Tapered,
        RhinoJewelleryProfileKind.CustomClosed => JewelleryProfileKind.CustomClosed,
        _ => throw new DomainValidationException("Persisted ring parameters used an unsupported profile kind.", nameof(kind))
    };

    private static GeometryReference ToDomainReference(JewelleryModellingRequest request, RhinoGeometryReferenceDto reference) =>
        new(
            request.DocumentId,
            reference.ObjectId,
            reference.GeometryKind switch
            {
                "Curve" => GeometryRepresentationKind.Curve,
                "Surface" => GeometryRepresentationKind.Surface,
                "Solid" => GeometryRepresentationKind.Solid,
                "Mesh" => GeometryRepresentationKind.Mesh,
                // Fail closed: the transport validates these literals, but an unknown value here means the
                // response contract changed silently — surface it as an invalid response instead of lying.
                _ => throw new InvalidOperationException($"Unsupported geometry kind '{reference.GeometryKind}' returned by Rhino.")
            },
            request.ComponentId,
            DateTimeOffset.UtcNow); // The contract carries no creation timestamp; this records client observation time.

    private static GeometryValidationResult ToDomainValidation(IEnumerable<RhinoValidationIssueDto> issues) =>
        new(issues.Select(issue => new GeometryValidationIssue(
            issue.Code,
            issue.Message,
            issue.Severity switch
            {
                RhinoValidationSeverity.Information => GeometryValidationSeverity.Information,
                RhinoValidationSeverity.Warning => GeometryValidationSeverity.Warning,
                RhinoValidationSeverity.Error => GeometryValidationSeverity.Error,
                _ => GeometryValidationSeverity.Error
            })));

    public async Task<IpcResponse<RhinoToolResponse>> ExecuteAsync(IpcEnvelope<RhinoToolRequest> request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        var requestError = request.Validate();
        if (requestError is not null) throw new InvalidDataException("Rhino IPC request envelope is invalid.");
        if (request.MajorVersion != IpcEnvelope<RhinoToolRequest>.CurrentMajorVersion)
            throw new InvalidDataException("Rhino IPC request uses an unsupported major version.");
        var payloadError = request.Payload.ValidateForOperation(request.Operation);
        if (payloadError is not null) throw new InvalidDataException("Rhino IPC request payload is invalid.");
        if (request.Deadline <= DateTimeOffset.UtcNow)
            throw new TimeoutException("Rhino IPC request deadline expired before connection.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var remaining = request.Deadline - DateTimeOffset.UtcNow;
        var budget = remaining < TimeSpan.FromSeconds(30) ? remaining : TimeSpan.FromSeconds(30);
        if (budget <= TimeSpan.Zero) budget = TimeSpan.FromMilliseconds(1);
        timeout.CancelAfter(budget);
        await using var pipe = new NamedPipeClientStream(
            ".",
            _options.PipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(2_500, timeout.Token).ConfigureAwait(false);

        var offeredProtocols = new IpcProtocolVersionRange(
            IpcEnvelope<RhinoToolRequest>.CurrentMajorVersion,
            IpcEnvelope<RhinoToolRequest>.CurrentMajorVersion,
            0,
            IpcEnvelope<RhinoToolRequest>.CurrentMinorVersion);
        var hello = new IpcHelloRequest(
            Guid.NewGuid().ToString("N"),
            request.CorrelationId,
            CreateNonce(),
            offeredProtocols,
            IpcFeatureCapabilities.RequiresExplicitChannelCount(request.Operation, request.Payload)
                ? new[] { IpcFeatureCapabilities.ExplicitChannelCount } : null);
        await WriteFrameAsync(pipe, hello, timeout.Token).ConfigureAwait(false);
        var welcome = await ReadFrameAsync<IpcHelloResponse>(pipe, timeout.Token).ConfigureAwait(false)
            ?? throw new InvalidDataException("Rhino returned an empty IPC negotiation response.");
        if (welcome.Validate() is not null ||
            !string.Equals(welcome.RequestId, hello.RequestId, StringComparison.Ordinal) ||
            !string.Equals(welcome.CorrelationId, hello.CorrelationId, StringComparison.Ordinal))
            throw new InvalidDataException("Rhino IPC negotiation response failed validation.");
        if (!welcome.Succeeded || welcome.SessionId is null)
            throw new InvalidDataException("Rhino plugin rejected IPC protocol negotiation.");
        if (!offeredProtocols.Contains(welcome.MajorVersion, welcome.MinorVersion))
            throw new InvalidDataException("Rhino selected a protocol version outside the desktop client's advertised range.");
        if (IpcFeatureCapabilities.RequiresExplicitChannelCount(request.Operation, request.Payload) &&
            !IpcFeatureCapabilities.SupportsExplicitChannelCount(welcome))
            return new IpcResponse<RhinoToolResponse>(welcome.MajorVersion, welcome.MinorVersion,
                request.RequestId, request.CorrelationId, false,
                error: new ServiceError("setting.channel.capability_unverified",
                    "Host did not negotiate explicit channel counts. No mutation was sent; update the Rhino plugin."),
                sessionId: welcome.SessionId);
        if (request.Operation == RhinoIpcOperations.ValidationOperationExecute &&
            welcome.MinorVersion < RhinoIpcOperations.ValidationOperationsMinimumMinorVersion)
        {
            // The host negotiated a protocol that predates validation. Saying so is the only honest answer: sending the
            // request would get an "unsupported operation" back, which reads as a bug rather than an old plugin.
            return new IpcResponse<RhinoToolResponse>(
                welcome.MajorVersion,
                welcome.MinorVersion,
                request.RequestId,
                request.CorrelationId,
                false,
                error: new ServiceError("ipc.feature.unavailable",
                    $"The connected Rhino plugin does not support manufacturing validation (it negotiated protocol " +
                    $"minor {welcome.MinorVersion}; version {RhinoIpcOperations.ValidationOperationsMinimumMinorVersion} " +
                    "is required). Update the plugin."),
                sessionId: welcome.SessionId);
        }
        if (request.Operation == RhinoIpcOperations.TextOperationExecute &&
            welcome.MinorVersion < RhinoIpcOperations.TextOperationsMinimumMinorVersion)
        {
            return new IpcResponse<RhinoToolResponse>(
                welcome.MajorVersion,
                welcome.MinorVersion,
                request.RequestId,
                request.CorrelationId,
                false,
                error: new ServiceError("ipc.feature.unavailable", "The connected Rhino plugin does not support typed text operations."),
                sessionId: welcome.SessionId);
        }
        if (request.Operation == RhinoIpcOperations.JewelleryOperationExecute &&
            welcome.MinorVersion < RhinoIpcOperations.JewelleryOperationsMinimumMinorVersion)
        {
            return new IpcResponse<RhinoToolResponse>(
                welcome.MajorVersion,
                welcome.MinorVersion,
                request.RequestId,
                request.CorrelationId,
                false,
                error: new ServiceError("ipc.feature.unavailable", "The connected Rhino plugin does not support typed jewellery operations."),
                sessionId: welcome.SessionId);
        }
        if (request.Operation == RhinoIpcOperations.RingDesignOperationExecute &&
            welcome.MinorVersion < RhinoIpcOperations.RingDesignOperationsMinimumMinorVersion)
        {
            return new IpcResponse<RhinoToolResponse>(
                welcome.MajorVersion,
                welcome.MinorVersion,
                request.RequestId,
                request.CorrelationId,
                false,
                error: new ServiceError("ipc.feature.unavailable", "The connected Rhino plugin does not support typed ring design operations."),
                sessionId: welcome.SessionId);
        }
        if (request.Operation == RhinoIpcOperations.GemstoneOperationExecute &&
            welcome.MinorVersion < RhinoIpcOperations.GemstoneOperationsMinimumMinorVersion)
        {
            return new IpcResponse<RhinoToolResponse>(
                welcome.MajorVersion,
                welcome.MinorVersion,
                request.RequestId,
                request.CorrelationId,
                false,
                error: new ServiceError("ipc.feature.unavailable", "The connected Rhino plugin does not support typed gemstone operations."),
                sessionId: welcome.SessionId);
        }
        if (request.Operation == RhinoIpcOperations.WristwearOperationExecute &&
            welcome.MinorVersion < RhinoIpcOperations.WristwearOperationsMinimumMinorVersion)
        {
            return new IpcResponse<RhinoToolResponse>(
                welcome.MajorVersion,
                welcome.MinorVersion,
                request.RequestId,
                request.CorrelationId,
                false,
                error: new ServiceError("ipc.feature.unavailable", "The connected Rhino plugin does not support typed wristwear operations."),
                sessionId: welcome.SessionId);
        }

        var boundRequest = new IpcEnvelope<RhinoToolRequest>(
            welcome.MajorVersion,
            welcome.MinorVersion,
            request.RequestId,
            request.CorrelationId,
            request.Operation,
            request.DocumentRevision,
            request.Deadline,
            welcome.SessionId,
            request.Payload);
        if (boundRequest.Validate() is not null)
            throw new InvalidDataException("Rhino IPC session-bound request failed validation.");
        await WriteFrameAsync(pipe, boundRequest, timeout.Token).ConfigureAwait(false);

        var response = await ReadFrameAsync<IpcResponse<RhinoToolResponse>>(pipe, timeout.Token).ConfigureAwait(false)
            ?? throw new InvalidDataException("Rhino returned an empty IPC response.");
        var responseError = response.Validate();
        if (responseError is not null)
            throw new InvalidDataException("Rhino IPC response failed validation.");
        if (response.MajorVersion != welcome.MajorVersion || response.MinorVersion != welcome.MinorVersion)
            throw new InvalidDataException("Rhino IPC response version did not match the negotiated version.");
        if (!string.Equals(response.SessionId, welcome.SessionId, StringComparison.Ordinal) ||
            !string.Equals(response.RequestId, boundRequest.RequestId, StringComparison.Ordinal) ||
            !string.Equals(response.CorrelationId, boundRequest.CorrelationId, StringComparison.Ordinal))
            throw new InvalidDataException("Rhino IPC response did not match the request session and correlation.");
        return response;
    }

    private Task<IpcResponse<RhinoToolResponse>> SendAsync(string operation, string documentRevision, RhinoToolRequest payload, CancellationToken cancellationToken, int lifetimeSeconds = 3)
    {
        var correlationId = string.IsNullOrWhiteSpace(CorrelationContext.Current) ? Guid.NewGuid().ToString("N") : CorrelationContext.Current;
        var requestId = Guid.NewGuid().ToString("N");
        var envelope = new IpcEnvelope<RhinoToolRequest>(
            requestId,
            correlationId,
            operation,
            string.IsNullOrWhiteSpace(documentRevision) ? "none" : documentRevision,
            DateTimeOffset.UtcNow.AddSeconds(lifetimeSeconds),
            payload);
        return ExecuteAsync(envelope, cancellationToken);
    }

    private async Task<TMessage?> ReadFrameAsync<TMessage>(NamedPipeClientStream pipe, CancellationToken cancellationToken)
    {
        var prefix = new byte[IpcFrameCodec.LengthPrefixBytes];
        await pipe.ReadExactlyAsync(prefix, cancellationToken).ConfigureAwait(false);
        var responseLength = IpcFrameCodec.ReadLengthPrefix(prefix, _options.MaximumMessageBytes);
        CryptographicOperations.ZeroMemory(prefix);

        var responseBytes = new byte[responseLength];
        try
        {
            await pipe.ReadExactlyAsync(responseBytes, cancellationToken).ConfigureAwait(false);
            JJ.JewelCad.Ipc.IpcJsonFrameValidator.Validate(responseBytes);
            return JsonSerializer.Deserialize<TMessage>(responseBytes, JsonOptions);
        }
        catch (JsonException)
        {
            // Callers log transport exceptions. JSON paths may contain attacker-controlled
            // property names/design content, so do not propagate the original exception.
            throw new InvalidDataException("Rhino returned an invalid or ambiguous JSON response.");
        }
        finally { CryptographicOperations.ZeroMemory(responseBytes); }
    }

    private async Task WriteFrameAsync<TMessage>(NamedPipeClientStream pipe, TMessage message, CancellationToken cancellationToken)
    {
        var requestBytes = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
        var prefix = Array.Empty<byte>();
        try
        {
            if (requestBytes.Length is < 1 || requestBytes.Length > _options.MaximumMessageBytes)
                throw new InvalidDataException("IPC request exceeds configured size limit.");
            prefix = IpcFrameCodec.CreateLengthPrefix(requestBytes.Length);
            await pipe.WriteAsync(prefix, cancellationToken).ConfigureAwait(false);
            await pipe.WriteAsync(requestBytes, cancellationToken).ConfigureAwait(false);
            await pipe.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(requestBytes);
            if (prefix.Length > 0) CryptographicOperations.ZeroMemory(prefix);
        }
    }

    private static string CreateNonce()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        try { return Convert.ToBase64String(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static void EnsureSuccess(IpcResponse<RhinoToolResponse> response, string fallbackMessage)
    {
        if (!response.Succeeded || response.Payload is null)
            throw new IOException(response.Error?.Message ?? fallbackMessage);
    }

    private static CadDocument ToDocument(RhinoDocumentSnapshot snapshot) => new(
        snapshot.DocumentId,
        snapshot.DocumentName,
        snapshot.DocumentRevision,
        snapshot.FileName,
        DateTimeOffset.UtcNow,
        snapshot.IsModified,
        snapshot.Units,
        snapshot.AbsoluteTolerance,
        snapshot.IsActive);

    private static CadObjectSummary ToDomainObject(RhinoObjectSummary item)
    {
        CadBounds? bounds = item.Bounds is null
            ? null
            : new CadBounds(
                item.Bounds.MinimumX,
                item.Bounds.MinimumY,
                item.Bounds.MinimumZ,
                item.Bounds.MaximumX,
                item.Bounds.MaximumY,
                item.Bounds.MaximumZ);
        return new CadObjectSummary(item.ObjectId, item.ObjectType, item.Name, item.LayerName, item.IsSelected, bounds);
    }
}
