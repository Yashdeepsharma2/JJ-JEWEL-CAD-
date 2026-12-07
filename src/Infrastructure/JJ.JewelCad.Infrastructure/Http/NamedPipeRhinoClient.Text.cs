using JJ.JewelCad.Infrastructure.Logging;
using System.Security.Cryptography;
using System.Text.Json;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Text;
using Microsoft.Extensions.Logging;

namespace JJ.JewelCad.Infrastructure.Http;

/// <summary>
/// Typed text transport. Maps the application request to the closed wire payload, sends it over the existing named pipe, and
/// maps the Rhino result back into domain validation results and host object references.
///
/// Two rules distinguish this from the other transports:
///
/// <list type="bullet">
/// <item>A destructive operation is refused locally when the approval is missing, before a request is written to the pipe. The
/// host checks too — a host must never trust its client — but a round trip that can only end in a refusal is a round trip
/// wasted, and it is one more chance for a half-sent request.</item>
/// <item><see cref="TextModellingResult.PreviousModelPreserved"/> is carried through unchanged. If the host says the model was
/// damaged, the caller must see that, not a generic failure.</item>
/// </list>
/// </summary>
public sealed partial class NamedPipeRhinoClient : ITextModellingService
{
    /// <inheritdoc />
    public async Task<TextModellingResult> ExecuteAsync(TextModellingRequest request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        var requestError = request.Validate();
        if (requestError is not null)
            return TextModellingResult.Failure(request.ComponentId, 0, "text.request.invalid", requestError);

        RhinoTextRequest payload;
        try
        {
            payload = ToContractTextRequest(request);
        }
        catch (DomainValidationException exception)
        {
            return TextModellingResult.Failure(request.ComponentId, 0, "text.request.invalid", exception.Message);
        }

        var payloadError = payload.Validate();
        if (payloadError is not null)
            return TextModellingResult.Failure(request.ComponentId, 0, "text.request.invalid",
                "The text request failed local validation and was not sent to Rhino: " + payloadError);

        IpcResponse<RhinoToolResponse> response;
        try
        {
            response = await SendAsync(
                RhinoIpcOperations.TextOperationExecute,
                request.DocumentRevision,
                RhinoToolRequest.ForText(payload),
                cancellationToken,
                lifetimeSeconds: 90).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception,
                "Rhino text IPC timed out without a confirmed outcome for document {DocumentId}; correlation {CorrelationId}",
                request.DocumentId, CorrelationContext.Current);
            return TextModellingResult.Failure(request.ComponentId, 0, "ipc.transport.uncertain",
                "Rhino did not return a confirmed text outcome within the allowed time. Inspect the Rhino document " +
                "before requesting another operation.", previousModelPreserved: false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException
            or InvalidDataException or JsonException or CryptographicException)
        {
            _logger.LogWarning(exception,
                "Rhino text IPC did not return a confirmed outcome for document {DocumentId}; correlation {CorrelationId}",
                request.DocumentId, CorrelationContext.Current);
            return TextModellingResult.Failure(request.ComponentId, 0, "ipc.transport.uncertain",
                "Rhino did not return a confirmed text outcome. Inspect the Rhino document before requesting another operation.",
                previousModelPreserved: false);
        }

        var result = response.Payload?.TextResult;
        if (result is null)
        {
            return TextModellingResult.Failure(
                request.ComponentId,
                0,
                response.Succeeded ? "ipc.response.invalid" : response.Error?.Code ?? "rhino.operation.failed",
                response.Succeeded
                    ? "Rhino reported success without a text result; inspect the document before retrying."
                    : response.Error?.Message ?? "Rhino rejected the text operation.",
                previousModelPreserved: !response.Succeeded);
        }

        if (result.Succeeded && result.Validate() is not null)
            return TextModellingResult.Failure(request.ComponentId, 0, "ipc.response.invalid",
                "Rhino reported success with an invalid text result; inspect the document before retrying.",
                previousModelPreserved: false);

        var objects = new List<TextHostObject>(result.Parts.Count);
        foreach (var part in result.Parts)
        {
            if (!Guid.TryParse(part.RhinoObjectId, out var objectId)) continue;
            objects.Add(new TextHostObject(
                TextUserStringKey(part), objectId, part.Label, part.IsClosedSolid, part.VolumeCubicMillimeters));
        }

        var issues = new List<GeometryValidationIssue>();
        foreach (var entry in result.Warnings)
        {
            // A warning the host prefixed with "error:" is an error that stopped the operation; both arrive in one list, so
            // the prefix is what keeps the severity honest rather than everything defaulting to a warning.
            var isError = entry.StartsWith("error: ", StringComparison.Ordinal);
            issues.Add(new GeometryValidationIssue(
                isError ? "rhino.text.error" : "rhino.text.warning",
                isError ? entry.Substring("error: ".Length) : entry,
                isError ? GeometryValidationSeverity.Error : GeometryValidationSeverity.Warning));
        }
        if (!result.Succeeded && !string.IsNullOrWhiteSpace(result.ErrorMessage))
            issues.Add(new GeometryValidationIssue(
                result.ErrorCode ?? "rhino.text.error", result.ErrorMessage!,
                GeometryValidationSeverity.Error));

        if (result.Succeeded)
            return new TextModellingResult(true, request.ComponentId, 0, objects.AsReadOnly(), issues.AsReadOnly(),
                null, result.SubstitutedFont, result.PreviousModelPreserved, null);

        return new TextModellingResult(false, request.ComponentId, 0, objects.AsReadOnly(), issues.AsReadOnly(),
            result.ErrorCode ?? "rhino.operation.failed", result.SubstitutedFont, result.PreviousModelPreserved, null);
    }

    /// <summary>The stable key linking one host object back to its text part across a rebuild.</summary>
    private static string TextUserStringKey(RhinoTextPart part) => $"text:{part.PartId}";

    /// <summary>
    /// Maps the application request onto the wire payload.
    ///
    /// The domain types do the mapping because they are the single source of the parameters: a translation that recomputed a
    /// default here would be a second place for the two sides to disagree about what "centred" or "middle" means.
    /// </summary>
    private static RhinoTextRequest ToContractTextRequest(TextModellingRequest request)
    {
        if (request.Text is null)
            throw new DomainValidationException("A text operation requires text to set.", nameof(request));

        var text = request.Text;
        var placement = request.Placement;

        return new RhinoTextRequest(
            ToContractTextOperation(request.Operation),
            request.DesignId,
            request.ComponentId,
            text.Content,
            text.Font.FamilyName,
            text.Font.StyleName,
            text.SizeMillimeters,
            text.TrackingMillimeters,
            text.WordSpacingMillimeters,
            text.LineSpacingMillimeters,
            ToContractPlacement(placement.Mode),
            ToContractRelief(request),
            request.DepthMillimeters,
            text.RotationDegrees,
            placement.OriginX,
            placement.OriginY,
            placement.OriginZ,
            placement.RadiusMillimeters,
            placement.ArcCentreAngleDegrees,
            placement.SweepDegrees,
            displayName: null,
            hostComponentId: request.HostComponentId,
            approvalId: request.ApprovalId,
            flatteningToleranceMillimeters: request.FlatteningToleranceMillimeters,
            isUppercase: text.IsUppercase,
            languageTag: text.LanguageTag);
    }

    /// <summary>
    /// Relief follows the operation: engraving is recessed by definition and embossing is raised. Exporting it as a separate
    /// request field would let a caller ask for a raised engraving, which is not an operation that exists.
    /// </summary>
    private static RhinoTextRelief ToContractRelief(TextModellingRequest request) =>
        request.Operation switch
        {
            TextModellingOperation.Engrave => RhinoTextRelief.Recessed,
            TextModellingOperation.Emboss => RhinoTextRelief.Raised,
            TextModellingOperation.CreateNameplate => RhinoTextRelief.Raised,
            _ => RhinoTextRelief.Raised
        };

    private static RhinoTextOperationKind ToContractTextOperation(TextModellingOperation operation) =>
        operation switch
        {
            TextModellingOperation.CreateCurves => RhinoTextOperationKind.CreateCurves,
            TextModellingOperation.CreateSolid => RhinoTextOperationKind.CreateSolid,
            TextModellingOperation.Engrave => RhinoTextOperationKind.Engrave,
            TextModellingOperation.Emboss => RhinoTextOperationKind.Emboss,
            TextModellingOperation.CreateNameplate => RhinoTextOperationKind.CreateNameplate,
            TextModellingOperation.ImportLogo => RhinoTextOperationKind.ImportLogo,
            _ => throw new DomainValidationException("The text operation is unsupported.", nameof(operation))
        };

    private static RhinoTextPlacement ToContractPlacement(TextPlacementMode mode) =>
        mode switch
        {
            TextPlacementMode.Planar => RhinoTextPlacement.Planar,
            TextPlacementMode.Cylindrical => RhinoTextPlacement.Cylindrical,
            TextPlacementMode.Arc => RhinoTextPlacement.Arc,
            TextPlacementMode.Mapped => RhinoTextPlacement.Mapped,
            _ => throw new DomainValidationException("The text placement is unsupported.", nameof(mode))
        };
}
