using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Contracts;
using Microsoft.Extensions.Logging;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

internal sealed class RhinoIpcDispatcher
{
    private const int ProtocolMajorVersion = 1;
    private const int MaximumCachedApprovals = 1024;
    private const int MaximumDeadlineSeconds = 30;
    private readonly DocumentRevisionTracker _revisions;
    private readonly RhinoCommandRegistry _commands;
    private readonly RhinoJewelleryCommandService _jewellery;
    private readonly RhinoRingDesignCommandService _ringDesign;
    private readonly RhinoGemstoneCommandService _gemstone;
    private readonly RhinoSettingCommandService _setting;
    private readonly RhinoOrnamentCommandService _ornament;
    private readonly RhinoWristwearCommandService _wristwear;
    private readonly RhinoSurfaceCommandService _surface;
    private readonly RhinoComponentCommandService _component;
    private readonly RhinoTextCommandService _text;
    private readonly RhinoValidationCommandService _validation;
    private readonly RhinoMeasurementCommandService _measurement;
    private readonly RhinoViewProjectionService _views;
    private readonly RhinoMaterialCommandService _materials;
    private readonly RhinoAnimationCommandService _animation;
    private readonly RhinoRenderSceneService _renderScenes;
    private readonly RhinoExportService _exports;
    private readonly RhinoMeshPreparationService _meshPreparation;
    private readonly RhinoManufacturingValidationService _manufacturingValidation;
    private readonly ILogger<RhinoIpcDispatcher> _logger;
    private readonly Dictionary<string, CachedOperation> _completedApprovals = new(StringComparer.Ordinal);
    private readonly Queue<string> _approvalOrder = new();

    public RhinoIpcDispatcher(
        DocumentRevisionTracker revisions,
        RhinoCommandRegistry commands,
        RhinoJewelleryCommandService jewellery,
        RhinoRingDesignCommandService ringDesign,
        RhinoGemstoneCommandService gemstone,
        RhinoSettingCommandService setting,
        RhinoOrnamentCommandService ornament,
        RhinoWristwearCommandService wristwear,
        RhinoSurfaceCommandService surface,
        RhinoComponentCommandService component,
        RhinoTextCommandService text,
        RhinoValidationCommandService validation,
        RhinoMeasurementCommandService measurement,
        RhinoViewProjectionService views,
        RhinoMaterialCommandService materials,
        RhinoAnimationCommandService animation,
        RhinoRenderSceneService renderScenes,
        RhinoExportService exports,
        RhinoMeshPreparationService meshPreparation,
        RhinoManufacturingValidationService manufacturingValidation,
        ILogger<RhinoIpcDispatcher> logger)
    {
        _revisions = revisions ?? throw new ArgumentNullException(nameof(revisions));
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _jewellery = jewellery ?? throw new ArgumentNullException(nameof(jewellery));
        _ringDesign = ringDesign ?? throw new ArgumentNullException(nameof(ringDesign));
        _gemstone = gemstone ?? throw new ArgumentNullException(nameof(gemstone));
        _setting = setting ?? throw new ArgumentNullException(nameof(setting));
        _ornament = ornament ?? throw new ArgumentNullException(nameof(ornament));
        _wristwear = wristwear ?? throw new ArgumentNullException(nameof(wristwear));
        _surface = surface ?? throw new ArgumentNullException(nameof(surface));
        _component = component ?? throw new ArgumentNullException(nameof(component));
        _text = text ?? throw new ArgumentNullException(nameof(text));
        _validation = validation ?? throw new ArgumentNullException(nameof(validation));
        _measurement = measurement ?? throw new ArgumentNullException(nameof(measurement));
        _views = views ?? throw new ArgumentNullException(nameof(views));
        _materials = materials ?? throw new ArgumentNullException(nameof(materials));
        _animation = animation ?? throw new ArgumentNullException(nameof(animation));
        _renderScenes = renderScenes ?? throw new ArgumentNullException(nameof(renderScenes));
        _exports = exports ?? throw new ArgumentNullException(nameof(exports));
        _meshPreparation = meshPreparation ?? throw new ArgumentNullException(nameof(meshPreparation));
        _manufacturingValidation = manufacturingValidation ?? throw new ArgumentNullException(nameof(manufacturingValidation));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<IpcResponse<RhinoToolResponse>> DispatchAsync(IpcEnvelope<RhinoToolRequest> request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        var envelopeError = request.Validate();
        if (envelopeError is not null) return Failure(request, "ipc.envelope.invalid", envelopeError);
        if (request.MajorVersion != ProtocolMajorVersion)
            return Failure(request, "ipc.version.unsupported", "The negotiated IPC major version is not supported by Rhino.");
        if (request.Deadline <= DateTimeOffset.UtcNow)
            return Failure(request, "ipc.deadline.expired", "The request expired before it reached Rhino.");
        if (request.Deadline > DateTimeOffset.UtcNow.AddSeconds(MaximumDeadlineSeconds))
            return Failure(request, "ipc.deadline.invalid", "The request deadline exceeds the supported maximum.");
        if (request.Operation == RhinoIpcOperations.JewelleryOperationExecute &&
            request.MinorVersion < RhinoIpcOperations.JewelleryOperationsMinimumMinorVersion)
            return Failure(request, "ipc.feature.unavailable", "Typed jewellery operations require protocol minor version 2 or later.");
        if (request.Operation == RhinoIpcOperations.RingDesignOperationExecute &&
            request.MinorVersion < RhinoIpcOperations.RingDesignOperationsMinimumMinorVersion)
            return Failure(request, "ipc.feature.unavailable", "Typed ring design operations require protocol minor version 3 or later.");
        if (request.Operation == RhinoIpcOperations.GemstoneOperationExecute &&
            request.MinorVersion < RhinoIpcOperations.GemstoneOperationsMinimumMinorVersion)
            return Failure(request, "ipc.feature.unavailable", "Typed gemstone operations require protocol minor version 4 or later.");
        if (request.Operation == RhinoIpcOperations.SettingOperationExecute &&
            request.MinorVersion < RhinoIpcOperations.SettingOperationsMinimumMinorVersion)
            return Failure(request, "ipc.feature.unavailable", "Typed setting operations require protocol minor version 5 or later.");
        if (request.Operation == RhinoIpcOperations.OrnamentOperationExecute &&
            request.MinorVersion < RhinoIpcOperations.OrnamentOperationsMinimumMinorVersion)
            return Failure(request, "ipc.feature.unavailable", "Typed ornament operations require protocol minor version 6 or later.");
        if (request.Operation == RhinoIpcOperations.WristwearOperationExecute &&
            request.MinorVersion < RhinoIpcOperations.WristwearOperationsMinimumMinorVersion)
            return Failure(request, "ipc.feature.unavailable", "Typed wristwear operations require protocol minor version 7 or later.");
        if (request.Operation == RhinoIpcOperations.ValidationOperationExecute &&
            request.MinorVersion < RhinoIpcOperations.ValidationOperationsMinimumMinorVersion)
            return Failure(request, "ipc.feature.unavailable",
                $"Manufacturing validation requires protocol minor version {RhinoIpcOperations.ValidationOperationsMinimumMinorVersion} or later.");
        if (request.Operation == RhinoIpcOperations.TextOperationExecute &&
            request.MinorVersion < RhinoIpcOperations.TextOperationsMinimumMinorVersion)
            return Failure(request, "ipc.feature.unavailable", "Typed text operations require protocol minor version 10 or later.");
        if (request.Operation == RhinoIpcOperations.MeasurementOperationExecute &&
            request.MinorVersion < RhinoIpcOperations.MeasurementOperationsMinimumMinorVersion)
            return Failure(request, "ipc.feature.unavailable",
                $"Measurement requires protocol minor version {RhinoIpcOperations.MeasurementOperationsMinimumMinorVersion} or later.");
        if (request.Operation == RhinoIpcOperations.ComponentOperationExecute &&
            request.MinorVersion < RhinoIpcOperations.ComponentOperationsMinimumMinorVersion)
            return Failure(request, "ipc.version.unsupported",
                $"The component operation requires protocol minor version {RhinoIpcOperations.ComponentOperationsMinimumMinorVersion} or later.");
        if (request.Operation == RhinoIpcOperations.SurfaceOperationExecute &&
            request.MinorVersion < RhinoIpcOperations.SurfaceOperationsMinimumMinorVersion)
            return Failure(request, "ipc.feature.unavailable", "Typed advanced-surface operations require protocol minor version 8 or later.");

        var payloadError = request.Payload.ValidateForOperation(request.Operation);
        if (payloadError is not null)
        {
            // A wristwear payload that fails its own validation must say so under a wristwear code as well as
            // the generic shape code, so a client can tell which allow-listed command was rejected.
            if (request.Payload.Wristwear is not null &&
                payloadError.Code is "ipc.payload.shape" or "ipc.payload.invalid")
                return Failure(request, "wristwear.request.invalid", payloadError.Message);
            if (request.Payload.Surface is not null &&
                payloadError.Code is "ipc.payload.shape" or "ipc.payload.invalid")
                return Failure(request, "surface.request.invalid", payloadError.Message);
            return Failure(request, payloadError.Code, payloadError.Message);
        }
        cancellationToken.ThrowIfCancellationRequested();

        var completion = new TaskCompletionSource<IpcResponse<RhinoToolResponse>>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        try
        {
            RhinoApp.InvokeOnUiThread((Action)(() =>
            {
                if (cancellationToken.IsCancellationRequested) return;
                try
                {
                    if (request.Deadline <= DateTimeOffset.UtcNow)
                    {
                        completion.TrySetResult(Failure(request, "ipc.deadline.expired", "The request expired before Rhino executed it."));
                        return;
                    }
                    completion.TrySetResult(DispatchOnRhinoThread(request, cancellationToken));
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    completion.TrySetCanceled(cancellationToken);
                }
                catch (Exception exception)
                {
                    _logger.LogError(new EventId(2101, "RhinoCommandFailed"), exception, "A registered Rhino command failed.");
                    completion.TrySetResult(Failure(request, "rhino.operation.failed", "Rhino could not complete the requested operation."));
                }
            }));
        }
        catch (Exception exception)
        {
            _logger.LogWarning(new EventId(2102, "UiThreadDispatchUnavailable"), exception, "Rhino rejected a queued document operation.");
            completion.TrySetResult(Failure(request, "rhino.dispatch.unavailable", "Rhino could not accept the operation on its document thread."));
        }

        return await completion.Task.ConfigureAwait(false);
    }

    private IpcResponse<RhinoToolResponse> DispatchOnRhinoThread(IpcEnvelope<RhinoToolRequest> request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_commands.TryGet(request.Operation, out var command))
            return Failure(request, "ipc.operation.unsupported", "The requested Rhino operation is not allow-listed.");

        RhinoDoc? document = null;
        if (command.RequiresDocument)
        {
            var documentId = GetRequestedDocumentId(request.Payload, request.Operation);
            if (string.IsNullOrWhiteSpace(documentId) && command.AllowActiveDocument)
                document = RhinoDoc.ActiveDoc;
            else if (!TryResolveDocument(documentId, out document))
                return Failure(request, "rhino.document.unavailable", "The requested Rhino document is no longer open.");

            if (document is null)
                return Failure(request, "rhino.document.unavailable", "Open a Rhino document before using the companion.");
        }

        if (command.RequiresApproval && !IsApprovalId(request.Payload.Geometry?.ApprovalId))
            return Failure(request, "approval.required", "A valid, one-time plan approval identifier is required.");

        // Defense in depth: jewellery mutations carry a distinct typed approval id that the geometry
        // check above does not inspect. Refuse at the dispatch layer as well; the typed payload validation
        // and the service's one-time replay cache still apply behind this gate.
        if (request.Payload.Jewellery is { } jewellery &&
            jewellery.Operation is RhinoJewelleryOperationKind.CreateRingBand or RhinoJewelleryOperationKind.RegenerateRingBand &&
            !IsApprovalId(jewellery.ApprovalId))
            return Failure(request, "approval.required", "A valid, one-time jewellery approval identifier is required.");
        if (request.Payload.RingDesign is { } ringDesignRequest &&
            ringDesignRequest.Operation is RhinoRingDesignOperationKind.CreateRingDesign or RhinoRingDesignOperationKind.RegenerateRingDesign &&
            !IsApprovalId(ringDesignRequest.ApprovalId))
            return Failure(request, "approval.required", "A valid, one-time ring design approval identifier is required.");
        if (request.Payload.Gemstone is { } gemstoneRequest &&
            gemstoneRequest.Operation is RhinoGemstoneOperationKind.CreateGemstone or RhinoGemstoneOperationKind.RegenerateGemstone &&
            !IsApprovalId(gemstoneRequest.ApprovalId))
            return Failure(request, "approval.required", "A valid, one-time gemstone approval identifier is required.");
        if (request.Payload.Setting is { } settingRequest &&
            settingRequest.Operation is RhinoSettingOperationKind.CreateSetting
                or RhinoSettingOperationKind.RegenerateSetting or RhinoSettingOperationKind.RemoveSetting &&
            !IsApprovalId(settingRequest.ApprovalId))
            return Failure(request, "approval.required", "A valid, one-time setting approval identifier is required.");
        // Wristwear carries its own typed approval id; the generic geometry check does not see it.
        if (request.Payload.Wristwear is { } wristwearRequest &&
            wristwearRequest.Operation is RhinoWristwearOperationKind.CreateWristwear
                or RhinoWristwearOperationKind.RegenerateComponent
                or RhinoWristwearOperationKind.RemoveWristwear
                or RhinoWristwearOperationKind.SimulateOpening &&
            !IsApprovalId(wristwearRequest.ApprovalId))
            return Failure(request, "approval.required", "A valid, one-time wristwear approval identifier is required.");
        // Advanced surface geometry carries its own typed approval, required for every mutation and forbidden for
        // inspection; the payload validation already enforces that, and this is the dispatch-layer backstop.
        if (request.Payload.Surface is { } surfaceRequest &&
            RhinoSurfaceRequest.RequiresApproval(surfaceRequest.Operation) &&
            !IsApprovalId(surfaceRequest.ApprovalId))
            return Failure(request, "approval.required", "A valid, one-time advanced-surface approval identifier is required.");
        // The component family carries its own typed approval. The payload validation enforces both directions; this is
        // the dispatch-layer backstop, and it must return a failure rather than fall through, or an unapproved mutation
        // would reach the host handler.
        if (request.Payload.Component is { } componentRequest &&
            RhinoComponentRequest.RequiresApproval(componentRequest.Operation) &&
            !IsApprovalId(componentRequest.ApprovalId))
            return Failure(request, "approval.required",
                "A valid, one-time component approval identifier is required.");
        if (request.Payload.Component is { } componentInspection &&
            !RhinoComponentRequest.RequiresApproval(componentInspection.Operation) &&
            !string.IsNullOrWhiteSpace(componentInspection.ApprovalId))
            return Failure(request, "ipc.payload.shape",
                "A component inspection must not carry an approval identifier.");
        if (request.Payload.Surface is { } inspectionRequest &&
            !RhinoSurfaceRequest.RequiresApproval(inspectionRequest.Operation) &&
            !string.IsNullOrWhiteSpace(inspectionRequest.ApprovalId))
            return Failure(request, "ipc.payload.shape", "An advanced-surface inspection must not carry an approval identifier.");

        var result = command.Handler(this, request, document, cancellationToken);
        if (result.Succeeded)
            _logger.LogInformation(new EventId(2100, "RhinoCommandCompleted"), "A registered Rhino command completed.");
        else
            _logger.LogWarning(new EventId(2103, "RhinoCommandRejected"), "A registered Rhino command was rejected by a precondition.");
        return result;
    }

    internal IpcResponse<RhinoToolResponse> ExecuteJewellery(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var result = _jewellery.Execute(request, document, cancellationToken);
        return Success(request, CreateResponse(document, jewelleryResult: result));
    }

    internal IpcResponse<RhinoToolResponse> ExecuteRingDesign(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var result = _ringDesign.Execute(request, document, cancellationToken);
        return Success(request, CreateResponse(document, ringDesignResult: result));
    }

    internal IpcResponse<RhinoToolResponse> ExecuteGemstone(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var result = _gemstone.Execute(request, document, cancellationToken);
        return Success(request, CreateResponse(document, gemstoneResult: result));
    }

    internal IpcResponse<RhinoToolResponse> ExecuteSetting(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var result = _setting.Execute(request, document, cancellationToken);
        return Success(request, CreateResponse(document, settingResult: result));
    }

    internal IpcResponse<RhinoToolResponse> ExecuteOrnament(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var result = _ornament.Execute(request, document, cancellationToken);
        return Success(request, CreateResponse(document, ornamentResult: result));
    }

    internal IpcResponse<RhinoToolResponse> ExecuteWristwear(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var result = _wristwear.Execute(request, document, cancellationToken);
        return Success(request, CreateResponse(document, wristwearResult: result));
    }

    internal IpcResponse<RhinoToolResponse> ExecuteSurface(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var result = _surface.Execute(request, document, cancellationToken);
        return Success(request, CreateResponse(document, surfaceResult: result));
    }

    internal IpcResponse<RhinoToolResponse> ExecuteComponent(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var componentRequest = request.Payload.Component!;
        if (cancellationToken.IsCancellationRequested)
            return Failure(request, "ipc.cancelled", "The component operation was cancelled before it started.");
        var result = _component.Execute(document, componentRequest, request.DocumentRevision);
        return Success(request, CreateResponse(document, componentResult: result));
    }

    /// <summary>
    /// Runs a manufacturing validation.
    ///
    /// This is a read. It changes nothing, so it needs no approval and takes no revision before and after; the revision is
    /// recorded on the result only so a stored report can be matched to the document state it describes. A validation
    /// that could not run returns a failure, never an empty passing result.
    /// </summary>
    internal IpcResponse<RhinoToolResponse> ExecuteValidation(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var validationRequest = request.Payload.Validation!;
        if (cancellationToken.IsCancellationRequested)
            return Failure(request, "ipc.cancelled", "The validation was cancelled before it started.");

        RhinoValidationResult? result;
        string? error;
        try
        {
            (result, error) = _validation.Execute(document, validationRequest);
        }
        catch (Exception exception)
        {
            // The inspector walks arbitrary geometry. A failure there is a failure to inspect, and must not surface as a
            // validation that found nothing wrong.
            _logger.LogError(new EventId(4202, "ValidationFailed"), exception,
                "Manufacturing validation could not complete.");
            return Failure(request, "validation.failed",
                "The validation could not complete, so nothing is known about this design. " + exception.Message);
        }

        if (result is null)
            return Failure(request, "validation.unavailable",
                error ?? "The validation produced no result, so nothing is known about this design.");

        return Success(request, CreateResponse(document, validationResult: result));
    }

    /// <summary>
    /// Runs a measurement request against the live document.
    ///
    /// Measurement is a read, so there is no approval path and no change record. What there is, is the same discipline as
    /// validation: a host failure is a failure to measure, never a result with no measurements that a caller could read as
    /// "nothing to report".
    /// </summary>
    internal IpcResponse<RhinoToolResponse> ExecuteMeasurement(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var measurementRequest = request.Payload.Measurement!;
        if (cancellationToken.IsCancellationRequested)
            return Failure(request, "ipc.cancelled", "The measurement was cancelled before it started.");

        RhinoMeasurementResult? result;
        string? error;
        try
        {
            (result, error) = _measurement.Execute(document, measurementRequest);
        }
        catch (Exception exception)
        {
            // The measurement service walks arbitrary geometry. A failure there is a failure to measure, and must not surface
            // as a result containing no measurements.
            _logger.LogError(new EventId(4302, "MeasurementDispatchFailed"), exception,
                "A measurement request could not complete.");
            return Failure(request, "measurement.failed",
                "The measurement could not complete, so nothing is known about this geometry. " + exception.Message);
        }

        if (result is null)
            return Failure(request, "measurement.unavailable",
                error ?? "The measurement produced no result, so nothing is known about this geometry.");

        return Success(request, CreateResponse(document, measurementResult: result));
    }

    /// <summary>
    /// Runs a material request against the live document.
    ///
    /// A material change is a document mutation, so it is not free of consequence — but it does not need a plan approval, for
    /// the same reason that setting a layer colour does not: it changes appearance, not geometry, and the geometry that a
    /// workshop cuts is untouched. What it must never do is claim a change that Rhino refused, which is why every refusal is
    /// returned rather than swallowed.
    /// </summary>
    internal IpcResponse<RhinoToolResponse> ExecuteMaterial(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var materialRequest = request.Payload.Material!;
        if (cancellationToken.IsCancellationRequested)
            return Failure(request, "ipc.cancelled", "The material operation was cancelled before it started.");

        RhinoMaterialResult? result;
        string? error;
        try
        {
            (result, error) = _materials.Execute(document, materialRequest);
        }
        catch (Exception exception)
        {
            _logger.LogError(new EventId(4503, "MaterialDispatchFailed"), exception,
                "A material request could not complete.");
            return Failure(request, "material.failed",
                "The material operation could not complete, so nothing is known about what was applied. " + exception.Message);
        }

        if (result is null)
            return Failure(request, "material.unavailable",
                error ?? "The material operation produced no result, so nothing is claimed.");

        return Success(request, CreateResponse(document, materialResult: result));
    }

    /// <summary>
    /// Runs an animation request against the live document.
    ///
    /// <para>Poses are applied to object frames, which move a display without touching geometry, and every request runs inside a
    /// single undo record so a preview is one undo step. A partial application is returned as a result with refusals rather than as
    /// an error, because "nine of ten objects moved" is information the caller needs — but the response is never a silent success
    /// with nothing moved, since the service refuses that itself.</para>
    /// </summary>
    internal IpcResponse<RhinoToolResponse> ExecuteAnimation(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var animationRequest = request.Payload.Animation!;
        if (cancellationToken.IsCancellationRequested)
            return Failure(request, "ipc.cancelled", "The animation operation was cancelled before it started.");

        RhinoAnimationResult result;
        try
        {
            result = _animation.Execute(document, animationRequest, cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogError(new EventId(4504, "AnimationDispatchFailed"), exception,
                "An animation request could not complete.");
            return Failure(request, "animation.failed",
                "The animation operation could not complete. Any objects posed before the failure are in one undo step in Rhino, " +
                "so the document can be put back. " + exception.Message);
        }

        return Success(request, CreateResponse(document, animationResult: result));
    }

    /// <summary>
    /// Runs a rendering request against the live document: applies a studio scene and, when asked, captures the viewport.
    ///
    /// <para>Applying a scene adds lights and sets the ground plane inside one undo record, so the change is a single step a user can undo.
    /// A capture that fails returns a refusal naming the reason and leaves <c>ImagePath</c> null — there is no path to a file that was not
    /// written.</para>
    /// </summary>
    internal IpcResponse<RhinoToolResponse> ExecuteRender(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var renderRequest = request.Payload.Render!;
        if (cancellationToken.IsCancellationRequested)
            return Failure(request, "ipc.cancelled", "The rendering operation was cancelled before it started.");

        RhinoRenderResult result;
        try
        {
            result = _renderScenes.Execute(document, renderRequest, cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogError(new EventId(4505, "RenderDispatchFailed"), exception,
                "A rendering operation could not complete.");
            return Failure(request, "render.failed",
                "The rendering operation could not complete. Any lights added before the failure are in one undo step in Rhino, so " +
                "the document can be put back. " + exception.Message);
        }

        return Success(request, CreateResponse(document, renderResult: result));
    }

    /// <summary>
    /// Runs a drawing-view request against the live document.
    ///
    /// A view is a read: it projects geometry and changes nothing, so there is no approval path and no change record. The
    /// failure discipline is the same as measurement — a host failure is a failure to draw, never a result with no line work
    /// that a caller could read as "this body has no edges".
    /// </summary>
    internal IpcResponse<RhinoToolResponse> ExecuteView(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var viewRequest = request.Payload.View!;
        if (cancellationToken.IsCancellationRequested)
            return Failure(request, "ipc.cancelled", "The view was cancelled before it started.");

        // Every id is resolved before anything is projected. A request that names three bodies and one bad id is refused
        // whole, because a view drawn from two of the three would look complete and be wrong.
        var objects = new List<RhinoObject>(viewRequest.TargetObjectIds.Count);
        foreach (var id in viewRequest.TargetObjectIds)
        {
            if (!Guid.TryParse(id, out var objectId))
                return Failure(request, "view.request.invalid", $"'{id}' is not a Rhino object id.");

            var rhinoObject = document.Objects.FindId(objectId);
            if (rhinoObject is null)
                return Failure(request, "view.target.missing",
                    $"The object {id} is not in this document, so no view of it can be drawn.");

            objects.Add(rhinoObject);
        }

        ViewGeometry? geometry;
        string? error;
        try
        {
            (geometry, error) = _views.Project(document, objects, viewRequest.ToDrawingViewDirection());
        }
        catch (Exception exception)
        {
            _logger.LogError(new EventId(4403, "ViewDispatchFailed"), exception, "A view request could not complete.");
            return Failure(request, "view.failed",
                "The view could not be produced, so nothing has been drawn. " + exception.Message);
        }

        if (geometry is null)
            return Failure(request, "view.unavailable",
                error ?? "The view produced no result, so nothing has been drawn.");

        // The scale is chosen from the sheet area the caller gave, or 1:1 when it gave none. A view that does not fit is
        // returned at the smallest scale with Fits=false rather than refused: the jeweller needs to see that the body exists
        // and is too large for the sheet, not an error with nothing in it.
        var viewResult = RhinoViewResult.FromGeometry(
            viewRequest.Direction,
            geometry,
            viewRequest.AvailableWidthMillimeters,
            viewRequest.AvailableHeightMillimeters);

        return Success(request, CreateResponse(document, viewResult: viewResult));
    }

    /// <summary>
    /// Runs a text operation.
    ///
    /// Approval is decided here rather than by the registry entry, because one command covers six operations and only three of
    /// them are destructive. The check happens before the engine is called, so an unapproved engraving never reaches the
    /// document at all.
    /// </summary>
    internal IpcResponse<RhinoToolResponse> ExecuteText(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var textRequest = request.Payload.Text!;
        if (cancellationToken.IsCancellationRequested)
            return Failure(request, "ipc.cancelled", "The text operation was cancelled before it started.");

        if (textRequest.RequiresApproval && string.IsNullOrWhiteSpace(textRequest.ApprovalId))
            return Failure(request, "text.approval.required",
                "This text operation changes existing geometry and needs the user's approval first.");

        // Captured before the engine runs: "unchanged" can only be judged against the state the client last saw, and by the
        // time the geometry exists the revision has already moved.
        var revisionBefore = _revisions.GetRevision(document);
        var sequenceBefore = _revisions.GetCurrentSequence();

        var result = _text.Execute(document, textRequest);
        var resultError = result.Validate();
        if (resultError is not null)
        {
            // A self-inconsistent result means the host produced something it cannot describe. Reporting it as a failure is
            // the only honest option: committing geometry whose report is wrong is worse than refusing it.
            _logger.LogError(new EventId(3210, "TextResultInvalid"), "Text result failed self-validation: {Error}", resultError);
            return Failure(request, "text.result.invalid", "The text operation produced an inconsistent result and was not committed.");
        }

        if (!result.Succeeded)
            return Failure(request, result.ErrorCode ?? "text.failed", result.ErrorMessage ?? "The text operation failed.");

        RecordTextChange(document, revisionBefore, sequenceBefore, result);
        return Success(request, CreateResponse(document, textResult: result));
    }

    /// <summary>
    /// Records the change so the change feed reports it, exactly as the other geometry operations do.
    ///
    /// The record is written after the geometry is committed, because a change recorded before it happened would tell a
    /// watching client to reload a document that has not changed yet.
    /// </summary>
    private void RecordTextChange(RhinoDoc document, string revisionBefore, long sequenceBefore, RhinoTextResult result)
    {
        var ids = new List<string>(result.CurveObjectIds);
        foreach (var part in result.Parts) ids.Add(part.RhinoObjectId);

        try
        {
            _revisions.RecordChangeIfUnchanged(
                document,
                revisionBefore,
                sequenceBefore,
                "text.changed",
                ids.ToArray(),
                incrementsRevision: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            _logger.LogDebug(new EventId(3211, "TextChangeRecordFailed"), exception,
                "The text geometry was created but the change feed could not be updated.");
        }
    }

    internal IpcResponse<RhinoToolResponse> GetDocumentSnapshot(IpcEnvelope<RhinoToolRequest> request, RhinoDoc? document)
    {
        if (document is null) return Failure(request, "rhino.document.unavailable", "Open a Rhino document before requesting a snapshot.");
        return Success(request, CreateResponse(document));
    }

    internal IpcResponse<RhinoToolResponse> GetOpenDocuments(IpcEnvelope<RhinoToolRequest> request)
    {
        var activeDocument = RhinoDoc.ActiveDoc;
        var documents = _revisions.GetKnownDocumentSerialNumbers(activeDocument)
            .Select(RhinoDoc.FromRuntimeSerialNumber)
            .Where(document => document is not null)
            .Select(document => CreateSnapshot(document!, IsActiveDocument(document!)))
            .OrderBy(document => document.DocumentName, StringComparer.OrdinalIgnoreCase)
            .Take(100)
            .ToArray();
        var activeSnapshot = activeDocument is null ? null : CreateSnapshot(activeDocument, isActive: true);
        return Success(request, new RhinoToolResponse(
            activeSnapshot?.DocumentId,
            activeSnapshot?.DocumentName,
            activeSnapshot?.DocumentRevision,
            activeSnapshot?.FileName,
            modifiedAt: null,
            rhinoVersion: activeSnapshot?.RhinoVersion ?? GetRhinoVersion(),
            snapshot: activeSnapshot,
            documents: documents));
    }

    internal IpcResponse<RhinoToolResponse> ListObjects(IpcEnvelope<RhinoToolRequest> request, RhinoDoc document)
    {
        var query = request.Payload.ObjectQuery!;
        var objects = EnumerateObjects(document)
            .Skip(query.Offset)
            .Take(query.Limit)
            .Select(item => CreateObjectSummary(document, item))
            .ToArray();
        return Success(request, CreateResponse(document, objects: objects));
    }

    internal IpcResponse<RhinoToolResponse> InspectObject(IpcEnvelope<RhinoToolRequest> request, RhinoDoc document)
    {
        var query = request.Payload.ObjectQuery!;
        if (!Guid.TryParse(query.ObjectId, out var objectId))
            return Failure(request, "rhino.object.id.invalid", "The requested Rhino object identifier is invalid.");
        var item = document.Objects.FindId(objectId);
        if (item is null)
            return Failure(request, "rhino.object.not_found", "The requested Rhino object is not present in this document.");
        return Success(request, CreateResponse(document, objects: new[] { CreateObjectSummary(document, item) }));
    }

    internal IpcResponse<RhinoToolResponse> GetSelection(IpcEnvelope<RhinoToolRequest> request, RhinoDoc document)
    {
        var selected = EnumerateObjects(document)
            .Where(item => item.IsSelected(false) != 0)
            .Select(item => item.Id.ToString("D"))
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return Success(request, CreateResponse(document, selectedObjectIds: selected));
    }

    internal IpcResponse<RhinoToolResponse> SetSelection(IpcEnvelope<RhinoToolRequest> request, RhinoDoc document)
    {
        var selection = request.Payload.Selection!;
        var requested = new List<RhinoObject>(selection.ObjectIds.Length);
        foreach (var objectIdText in selection.ObjectIds)
        {
            if (!Guid.TryParse(objectIdText, out var objectId))
                return Failure(request, "rhino.object.id.invalid", "A selection object identifier is invalid.");
            var item = document.Objects.FindId(objectId);
            if (item is null)
                return Failure(request, "rhino.object.not_found", "A selection object is no longer present in the requested document.");
            if (selection.Mode is not RhinoSelectionMode.Remove && !item.IsSelectable())
                return Failure(request, "rhino.object.not_selectable", "A requested Rhino object cannot be selected in its current state.");
            requested.Add(item);
        }

        var revisionBefore = _revisions.GetRevision(document);
        var sequenceBefore = _revisions.GetCurrentSequence();
        if (selection.Mode is RhinoSelectionMode.Replace or RhinoSelectionMode.Clear)
            document.Objects.UnselectAll();
        if (selection.Mode is RhinoSelectionMode.Replace or RhinoSelectionMode.Add)
        {
            foreach (var item in requested) item.Select(true);
        }
        else if (selection.Mode == RhinoSelectionMode.Remove)
        {
            foreach (var item in requested) item.Select(false);
        }

        _revisions.RecordChangeIfUnchanged(
            document,
            revisionBefore,
            sequenceBefore,
            "selection.changed",
            selection.ObjectIds,
            incrementsRevision: false);
        try { document.Views.Redraw(); }
        catch (Exception exception) { _logger.LogDebug(new EventId(2110, "SelectionRedrawFailed"), exception, "The Rhino selection changed but redraw failed."); }

        var selectedIds = EnumerateObjects(document)
            .Where(item => item.IsSelected(false) != 0)
            .Select(item => item.Id.ToString("D"))
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return Success(request, CreateResponse(document, selectedObjectIds: selectedIds));
    }

    internal IpcResponse<RhinoToolResponse> GetChanges(IpcEnvelope<RhinoToolRequest> request)
    {
        var query = request.Payload.Changes!;
        var feed = _revisions.ReadChanges(query.DocumentId!, query.AfterSequence, query.Limit);
        return Success(request, new RhinoToolResponse(
            documentId: query.DocumentId,
            documentName: null,
            documentRevision: null,
            fileName: null,
            modifiedAt: null,
            rhinoVersion: GetRhinoVersion(),
            changeFeed: feed));
    }

    internal IpcResponse<RhinoToolResponse> ExecuteGeometry(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var geometry = request.Payload.Geometry!;
        var documentId = GetDocumentId(document);
        if (!string.Equals(geometry.DocumentId, documentId, StringComparison.Ordinal))
            return Failure(request, "approval.document.mismatch", "The approved plan targets a different Rhino document.");

        var fingerprint = CreateFingerprint(request, geometry, documentId);
        if (_completedApprovals.TryGetValue(geometry.ApprovalId!, out var completed))
        {
            if (!string.Equals(completed.DocumentId, documentId, StringComparison.Ordinal))
                return Failure(request, "approval.document.mismatch", "This approval belongs to a different Rhino document.");
            return string.Equals(completed.Fingerprint, fingerprint, StringComparison.Ordinal)
                ? Failure(request, "approval.already_used", "This approved operation was already processed. Refresh the Rhino document before continuing.")
                : Failure(request, "approval.reused", "An approval identifier cannot be reused for a different operation.");
        }

        var currentRevision = _revisions.GetRevision(document);
        if (!string.Equals(request.DocumentRevision, currentRevision, StringComparison.Ordinal))
            return Failure(request, "document.revision_changed", "The Rhino document changed after the plan was approved.");
        if (cancellationToken.IsCancellationRequested)
            return Failure(request, "operation.canceled", "The operation was canceled before Rhino began the change.");

        if (!IsFiniteCoordinate(geometry.X) || !IsFiniteCoordinate(geometry.Y) || !IsFiniteCoordinate(geometry.Z))
            return Failure(request, "geometry.coordinate.invalid", "Geometry coordinates are outside the supported range.");
        if (geometry.GeometryKind == RhinoGeometryKind.Sphere &&
            (!double.IsFinite(geometry.Radius) || geometry.Radius <= 0 || geometry.Radius > 1_000_000))
            return Failure(request, "geometry.radius.invalid", "Sphere radius is outside the supported range.");
        if (geometry.GeometryKind == RhinoGeometryKind.Line &&
            (!IsFiniteCoordinate(geometry.EndX) || !IsFiniteCoordinate(geometry.EndY) || !IsFiniteCoordinate(geometry.EndZ)))
            return Failure(request, "geometry.coordinate.invalid", "Line endpoint coordinates are outside the supported range.");

        if (geometry.GeometryKind == RhinoGeometryKind.Line)
        {
            var dx = geometry.EndX - geometry.X;
            var dy = geometry.EndY - geometry.Y;
            var dz = geometry.EndZ - geometry.Z;
            var tolerance = document.ModelAbsoluteTolerance;
            if (!double.IsFinite(tolerance) || tolerance <= 0 || dx * dx + dy * dy + dz * dz <= tolerance * tolerance)
                return Failure(request, "geometry.line.degenerate", "Line endpoints must be separated by more than the document tolerance.");
        }

        var priorRevision = _revisions.GetRevision(document);
        var priorSequence = _revisions.GetCurrentSequence();
        var undoRecord = document.BeginUndoRecord("JJ-JEWEL-CAD approved plan step");
        if (undoRecord == 0)
            return Failure(request, "rhino.undo.unavailable", "Rhino could not open an undo record; no geometry was created.");
        var createdObjectId = Guid.Empty;
        Exception? undoFailure = null;
        try
        {
            switch (geometry.GeometryKind)
            {
                case RhinoGeometryKind.Point:
                    createdObjectId = document.Objects.AddPoint(new Point3d(geometry.X, geometry.Y, geometry.Z));
                    break;
                case RhinoGeometryKind.Sphere:
                    createdObjectId = document.Objects.AddSphere(new Sphere(new Point3d(geometry.X, geometry.Y, geometry.Z), geometry.Radius));
                    break;
                case RhinoGeometryKind.Line:
                    createdObjectId = document.Objects.AddLine(new Line(
                        new Point3d(geometry.X, geometry.Y, geometry.Z),
                        new Point3d(geometry.EndX, geometry.EndY, geometry.EndZ)));
                    break;
                default:
                    return Failure(request, "geometry.kind.unsupported", "Only approved point, sphere, and line operations are supported.");
            }
        }
        finally
        {
            if (undoRecord != 0)
            {
                try { document.EndUndoRecord(undoRecord); }
                catch (Exception exception) { undoFailure = exception; }
            }
        }

        if (createdObjectId == Guid.Empty)
            return Failure(request, "geometry.create.failed", "Rhino did not create the requested object.");

        RememberApproval(geometry.ApprovalId!, fingerprint, documentId);
        _revisions.RecordChangeIfUnchanged(
            document,
            priorRevision,
            priorSequence,
            "geometry.created",
            new[] { createdObjectId.ToString("D") },
            incrementsRevision: true);
        if (undoFailure is not null)
            _logger.LogError(new EventId(2111, "UndoRecordCloseFailed"), undoFailure, "Geometry was created but Rhino reported an undo-record finalization failure.");

        try { document.Views.Redraw(); }
        catch (Exception exception) { _logger.LogDebug(new EventId(2112, "GeometryRedrawFailed"), exception, "Geometry was created but viewport redraw failed."); }

        var response = CreateResponse(document, createdObjectId.ToString("D"));
        return Success(request, response);
    }

    private void RememberApproval(string approvalId, string fingerprint, string documentId)
    {
        _completedApprovals[approvalId] = new CachedOperation(fingerprint, documentId);
        _approvalOrder.Enqueue(approvalId);
        while (_approvalOrder.Count > MaximumCachedApprovals)
        {
            var expired = _approvalOrder.Dequeue();
            _completedApprovals.Remove(expired);
        }
    }

    private IEnumerable<RhinoObject> EnumerateObjects(RhinoDoc document)
    {
        var settings = new ObjectEnumeratorSettings
        {
            NormalObjects = true,
            LockedObjects = true,
            HiddenObjects = true,
            ActiveObjects = true,
            ReferenceObjects = true,
            IncludeLights = false,
            IncludeGrips = false
        };
        return document.Objects.GetObjectList(settings);
    }

    private static RhinoObjectSummary CreateObjectSummary(RhinoDoc document, RhinoObject item)
    {
        RhinoBoundingBox? bounds = null;
        var geometry = item.Geometry;
        if (geometry is not null)
        {
            var box = geometry.GetBoundingBox(true);
            if (box.IsValid)
                bounds = new RhinoBoundingBox(box.Min.X, box.Min.Y, box.Min.Z, box.Max.X, box.Max.Y, box.Max.Z);
        }

        string? layerName = null;
        var layerIndex = item.Attributes.LayerIndex;
        if (layerIndex >= 0 && layerIndex < document.Layers.Count)
            layerName = document.Layers[layerIndex].FullPath;

        return new RhinoObjectSummary(
            item.Id.ToString("D"),
            item.ObjectType.ToString(),
            item.Attributes.Name,
            layerName,
            item.IsSelected(false) != 0,
            bounds);
    }

    private RhinoToolResponse CreateResponse(
        RhinoDoc document,
        string? createdObjectId = null,
        RhinoObjectSummary[]? objects = null,
        string[]? selectedObjectIds = null,
        RhinoJewelleryResult? jewelleryResult = null,
        RhinoRingDesignResult? ringDesignResult = null,
        RhinoGemstoneResult? gemstoneResult = null,
        RhinoSettingResult? settingResult = null,
        RhinoOrnamentResult? ornamentResult = null,
        RhinoWristwearResult? wristwearResult = null,
        RhinoSurfaceResult? surfaceResult = null,
        RhinoComponentResult? componentResult = null,
        RhinoTextResult? textResult = null,
        RhinoValidationResult? validationResult = null,
        RhinoMeasurementResult? measurementResult = null,
        RhinoViewResult? viewResult = null,
        RhinoMaterialResult? materialResult = null,
        RhinoAnimationResult? animationResult = null,
        RhinoRenderResult? renderResult = null,
        RhinoExportResult? exportResult = null)
    {
        var snapshot = CreateSnapshot(document, IsActiveDocument(document));
        return new RhinoToolResponse(
            snapshot.DocumentId,
            snapshot.DocumentName,
            snapshot.DocumentRevision,
            snapshot.FileName,
            modifiedAt: null,
            createdObjectId: createdObjectId,
            rhinoVersion: snapshot.RhinoVersion,
            snapshot: snapshot,
            objects: objects,
            selectedObjectIds: selectedObjectIds,
            jewelleryResult: jewelleryResult,
            ringDesignResult: ringDesignResult,
            gemstoneResult: gemstoneResult,
            settingResult: settingResult,
            ornamentResult: ornamentResult,
            wristwearResult: wristwearResult,
            surfaceResult: surfaceResult,
            componentResult: componentResult,
            textResult: textResult,
            validationResult: validationResult,
            measurementResult: measurementResult,
            viewResult: viewResult,
            materialResult: materialResult,
            animationResult: animationResult,
            renderResult: renderResult,
            exportResult: exportResult);
    }

    private RhinoDocumentSnapshot CreateSnapshot(RhinoDoc document, bool isActive) => CreateSnapshot(document, isActive, _revisions.GetRevision(document));

    private RhinoDocumentSnapshot CreateSnapshot(RhinoDoc document, bool isActive, string revision)
    {
        var name = string.IsNullOrWhiteSpace(document.Name) ? "Untitled" : document.Name;
        var fileName = string.IsNullOrWhiteSpace(document.Path) ? null : Path.GetFileName(document.Path);
        return new RhinoDocumentSnapshot(
            GetDocumentId(document),
            name,
            revision,
            fileName,
            GetRhinoVersion(),
            document.ModelUnitSystem.ToString(),
            document.ModelAbsoluteTolerance,
            document.Modified,
            isActive);
    }

    private static bool IsActiveDocument(RhinoDoc document) =>
        RhinoDoc.ActiveDoc is { } active && active.RuntimeSerialNumber == document.RuntimeSerialNumber;

    private static bool TryResolveDocument(string? documentId, out RhinoDoc? document)
    {
        document = null;
        if (!uint.TryParse(documentId, NumberStyles.None, CultureInfo.InvariantCulture, out var serial) || serial == 0)
            return false;
        document = RhinoDoc.FromRuntimeSerialNumber(serial);
        return document is not null;
    }

    private static string? GetRequestedDocumentId(RhinoToolRequest payload, string operation) => operation switch
    {
        RhinoIpcOperations.DocumentSnapshotGet => payload.Document?.DocumentId,
        RhinoIpcOperations.GeometryOperationExecute => payload.Geometry?.DocumentId,
        RhinoIpcOperations.JewelleryOperationExecute => payload.Jewellery?.DocumentId,
        RhinoIpcOperations.RingDesignOperationExecute => payload.RingDesign?.DocumentId,
        RhinoIpcOperations.GemstoneOperationExecute => payload.Gemstone?.DocumentId,
        RhinoIpcOperations.SettingOperationExecute => payload.Setting?.DocumentId,
        RhinoIpcOperations.OrnamentOperationExecute => payload.Ornament?.DocumentId,
        RhinoIpcOperations.WristwearOperationExecute => payload.Wristwear?.DocumentId,
        RhinoIpcOperations.SurfaceOperationExecute => payload.Surface?.DocumentId,
        RhinoIpcOperations.ComponentOperationExecute => payload.Component?.DesignId,
        // Text, validation, measurement and view each carry their own document id. They were missing from this switch, and
        // because the registry marks all four as requiring a document with no active-document fallback, every one of those
        // operations would have been refused as "document unavailable" before doing any work - a request that is well formed
        // and can never succeed. Surface looked handled because it has a case, but its request type had no DocumentId member
        // at all, which is a compile error rather than a refusal.
        RhinoIpcOperations.TextOperationExecute => payload.Text?.DocumentId,
        RhinoIpcOperations.ValidationOperationExecute => payload.Validation?.DocumentId,
        RhinoIpcOperations.MeasurementOperationExecute => payload.Measurement?.DocumentId,
        RhinoIpcOperations.ViewOperationExecute => payload.View?.DocumentId,
        RhinoIpcOperations.MaterialOperationExecute => payload.Material?.DocumentId,
        RhinoIpcOperations.AnimationOperationExecute => payload.Animation?.DocumentId,
        RhinoIpcOperations.RenderOperationExecute => payload.Render?.DocumentId,
        RhinoIpcOperations.ExportOperationExecute => payload.Export?.DocumentId,
        RhinoIpcOperations.ObjectsList or RhinoIpcOperations.ObjectInspect => payload.ObjectQuery?.DocumentId,
        RhinoIpcOperations.SelectionGet or RhinoIpcOperations.SelectionSet => payload.Selection?.DocumentId,
        _ => null
    };

    private static string GetDocumentId(RhinoDoc document) =>
        document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture);

    private static string GetRhinoVersion() => RhinoApp.Version.ToString();

    private static bool IsFiniteCoordinate(double value) =>
        double.IsFinite(value) && Math.Abs(value) <= 1_000_000;

    private static bool IsApprovalId(string? value) =>
        value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static string CreateFingerprint(IpcEnvelope<RhinoToolRequest> request, RhinoGeometryRequest payload, string documentId)
    {
        var text = string.Join("|",
            request.Operation,
            documentId,
            request.DocumentRevision,
            payload.GeometryKind.ToString(),
            payload.X.ToString("R", CultureInfo.InvariantCulture),
            payload.Y.ToString("R", CultureInfo.InvariantCulture),
            payload.Z.ToString("R", CultureInfo.InvariantCulture),
            payload.Radius.ToString("R", CultureInfo.InvariantCulture),
            payload.EndX.ToString("R", CultureInfo.InvariantCulture),
            payload.EndY.ToString("R", CultureInfo.InvariantCulture),
            payload.EndZ.ToString("R", CultureInfo.InvariantCulture));
        var bytes = Encoding.UTF8.GetBytes(text);
        try { return Convert.ToHexString(SHA256.HashData(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static IpcResponse<RhinoToolResponse> Success(IpcEnvelope<RhinoToolRequest> request, RhinoToolResponse result) =>
        new(request.MajorVersion, request.MinorVersion, request.RequestId, request.CorrelationId, true, result, sessionId: request.SessionId);

    private static IpcResponse<RhinoToolResponse> Failure(IpcEnvelope<RhinoToolRequest> request, string code, string message)
    {
        var requestId = IsBounded(request.RequestId, 160) ? request.RequestId : Guid.NewGuid().ToString("N");
        var correlationId = IsBounded(request.CorrelationId, 160) ? request.CorrelationId : Guid.NewGuid().ToString("N");
        var sessionId = IsBounded(request.SessionId, 128) ? request.SessionId : "unbound";
        var minorVersion = request.MinorVersion is >= 0 and <= IpcEnvelope<RhinoToolRequest>.CurrentMinorVersion
            ? request.MinorVersion
            : IpcEnvelope<RhinoToolRequest>.CurrentMinorVersion;
        return new IpcResponse<RhinoToolResponse>(
            ProtocolMajorVersion,
            minorVersion,
            requestId,
            correlationId,
            false,
            error: new ServiceError(code, message, correlationId: IsBounded(request.CorrelationId, 160) ? request.CorrelationId : null),
            sessionId: sessionId);
    }

    private static bool IsBounded(string? value, int maximumLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximumLength && !value.Any(char.IsControl);

    private sealed record CachedOperation(string Fingerprint, string DocumentId);
}
