using JJ.JewelCad.Infrastructure.Logging;
using System.Text.Json;
using System.Security.Cryptography;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Microsoft.Extensions.Logging;

namespace JJ.JewelCad.Infrastructure.Http;

/// <summary>
/// Typed setting transport. Maps the application request to the closed wire payload, sends it over the existing named
/// pipe, and maps the Rhino result back into domain validation results and host object references. Success is never
/// inferred: a missing or malformed result is reported as an uncertain outcome.
/// </summary>
public sealed partial class NamedPipeRhinoClient : ISettingModellingService
{
    public async Task<SettingModellingResult> ExecuteAsync(SettingModellingRequest request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        RhinoSettingRequest payload;
        try
        {
            payload = ToContractSettingRequest(request);
        }
        catch (DomainValidationException exception)
        {
            return SettingModellingResult.Failure(request.SettingId, request.Definition.Revision, "setting.request.invalid", exception.Message);
        }

        var payloadError = payload.Validate();
        if (payloadError is not null)
            return SettingModellingResult.Failure(request.SettingId, request.Definition.Revision, "setting.request.invalid",
                "The setting request failed local validation and was not sent to Rhino.");

        // Required channel semantics are negotiated on the SAME connection before the mutation frame.
        IpcResponse<RhinoToolResponse> response;
        try
        {
            response = await SendAsync(
                RhinoIpcOperations.SettingOperationExecute,
                request.DocumentRevision,
                RhinoToolRequest.ForSetting(payload),
                cancellationToken,
                lifetimeSeconds: 30).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "Rhino setting IPC timed out without a confirmed outcome for document {DocumentId}; correlation {CorrelationId}",
                request.DocumentId, CorrelationContext.Current);
            return SettingModellingResult.Failure(request.SettingId, request.Definition.Revision, "ipc.transport.uncertain",
                "Rhino did not return a confirmed setting outcome within the allowed time. Inspect the Rhino document before requesting another operation.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException
            or InvalidDataException or JsonException or CryptographicException)
        {
            _logger.LogWarning(exception, "Rhino setting IPC did not return a confirmed outcome for document {DocumentId}; correlation {CorrelationId}",
                request.DocumentId, CorrelationContext.Current);
            return SettingModellingResult.Failure(request.SettingId, request.Definition.Revision, "ipc.transport.uncertain",
                "Rhino did not return a confirmed setting outcome. Inspect the Rhino document before requesting another operation.");
        }

        var result = response.Payload?.SettingResult;
        if (result is null)
        {
            return SettingModellingResult.Failure(
                request.SettingId,
                request.Definition.Revision,
                response.Succeeded ? "ipc.response.invalid" : response.Error?.Code ?? "rhino.operation.failed",
                response.Succeeded
                    ? "Rhino reported success without a setting result; inspect the document before retrying."
                    : response.Error?.Message ?? "Rhino rejected the setting operation.");
        }

        if (result.Succeeded && result.Validate() is not null)
            return SettingModellingResult.Failure(request.SettingId, result.Revision, "ipc.response.invalid",
                "Rhino reported success with an invalid setting result; inspect the document before retrying.");

        var objects = new List<SettingHostObject>(result.Parts.Count);
        foreach (var part in result.Parts)
            if (Guid.TryParse(part.ObjectId, out var objectId))
                objects.Add(new SettingHostObject(SettingUserStringKey(part), objectId, part.Label, part.VolumeCubicMillimeters));

        var issues = new List<GeometryValidationIssue>();
        foreach (var entry in result.Errors)
            issues.Add(new GeometryValidationIssue("rhino.setting.error", entry, GeometryValidationSeverity.Error));
        foreach (var entry in result.Warnings)
            issues.Add(new GeometryValidationIssue("rhino.setting.warning", entry, GeometryValidationSeverity.Warning));
        foreach (var entry in result.Diagnostics)
            issues.Add(new GeometryValidationIssue("rhino.setting.diagnostic", entry, GeometryValidationSeverity.Information));

        if (result.Succeeded)
            return new SettingModellingResult(true, result.SettingId, result.Revision, objects.AsReadOnly(), null, issues.AsReadOnly(), null);

        return new SettingModellingResult(false, result.SettingId, result.Revision, objects.AsReadOnly(), null, issues.AsReadOnly(),
            result.FailureCode ?? "rhino.operation.failed");
    }

    private static string SettingUserStringKey(RhinoSettingPartSummary part) => $"setting:{part.Label}";

    private static RhinoSettingRequest ToContractSettingRequest(SettingModellingRequest request)
    {
        var operation = request.Operation switch
        {
            SettingModellingOperation.Generate => RhinoSettingOperationKind.CreateSetting,
            SettingModellingOperation.Regenerate => RhinoSettingOperationKind.RegenerateSetting,
            SettingModellingOperation.Remove => RhinoSettingOperationKind.RemoveSetting,
            _ => throw new DomainValidationException("Setting operation is unsupported.", nameof(request))
        };

        if (operation == RhinoSettingOperationKind.RemoveSetting)
            return new RhinoSettingRequest(operation, request.DocumentId, request.DesignId, request.ComponentId,
                request.SettingId, request.ApprovalId, null);

        return new RhinoSettingRequest(operation, request.DocumentId, request.DesignId, request.ComponentId,
            request.SettingId, request.ApprovalId, ToContractSettingParameters(request.Definition));
    }

    internal static RhinoSettingParameters ToContractSettingParameters(SettingDefinition definition) =>
        JJ.JewelCad.Application.Cad.SettingContractMapper.ToContract(definition);
}
