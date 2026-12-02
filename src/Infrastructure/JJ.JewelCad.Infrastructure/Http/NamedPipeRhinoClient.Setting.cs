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

    internal static RhinoSettingParameters ToContractSettingParameters(SettingDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        var stone = definition.Stone;

        var outlineX = new double[stone.Outline.Count];
        var outlineY = new double[stone.Outline.Count];
        for (var index = 0; index < stone.Outline.Count; index++)
        {
            outlineX[index] = stone.Outline[index].X;
            outlineY[index] = stone.Outline[index].Y;
        }

        var stoneSnapshot = new RhinoSettingStoneSnapshot(
            stone.GemstoneId,
            stone.DisplayName,
            stone.LengthMillimeters,
            stone.WidthMillimeters,
            stone.HeightMillimeters,
            stone.GirdleHeightMillimeters,
            stone.PavilionDepthMillimeters,
            outlineX,
            outlineY,
            stone.StoneSignature);

        RhinoProngSettingParameters? prong = null;
        RhinoBezelSettingParameters? bezel = null;
        RhinoChannelSettingParameters? channel = null;
        RhinoPaveSettingParameters? pave = null;
        RhinoAdvancedSettingParameters? advanced = null;
        var category = RhinoSettingCategory.Prong;

        switch (definition.Configuration)
        {
            case ProngSettingConfiguration value:
                category = RhinoSettingCategory.Prong;
                prong = new RhinoProngSettingParameters(
                    (RhinoSettingProngStyle)value.Style, value.ProngCount,
                    value.Prong.DiameterMillimeters, value.Prong.BaseDiameterMillimeters,
                    value.Prong.HeightAboveGirdleMillimeters, value.Prong.AngleDegrees, value.Prong.TipLengthMillimeters,
                    (RhinoSettingProngTip)value.TipShape, value.GirdleGripMillimeters, value.AddGalleryRail, value.AddBasket);
                break;
            case BezelSettingConfiguration value:
                category = RhinoSettingCategory.Bezel;
                bezel = new RhinoBezelSettingParameters(
                    (RhinoSettingBezelStyle)value.Style, value.WallThicknessMillimeters, value.HeightMillimeters,
                    value.RimThicknessMillimeters, value.SeatDepthMillimeters, value.ClearanceMillimeters,
                    value.ArcDegrees, value.RolledRim, value.DecorativeMilgrain);
                break;
            case ChannelSettingConfiguration value:
                category = RhinoSettingCategory.Channel;
                channel = new RhinoChannelSettingParameters(
                    (RhinoSettingChannelStyle)value.Style, value.WallThicknessMillimeters, value.WallHeightMillimeters,
                    value.FloorThicknessMillimeters, value.GrooveDepthMillimeters, value.StoneSpacingMillimeters,
                    value.CurvatureDegrees, value.ClosedEnds, value.DecorativeRim);
                break;
            case PaveSettingConfiguration value:
                category = RhinoSettingCategory.Pave;
                pave = new RhinoPaveSettingParameters(
                    (RhinoSettingPaveStyle)value.Style, value.Rows, value.StonesPerRow, value.StoneSpacingMillimeters,
                    value.RowSpacingMillimeters, value.BeadDiameterMillimeters, value.PatternRotationDegrees,
                    value.SurfaceCurvatureRadiusMillimeters, value.UseBeads, value.DrillDepthMillimeters);
                break;
            case AdvancedSettingConfiguration value:
                category = RhinoSettingCategory.Advanced;
                advanced = new RhinoAdvancedSettingParameters(
                    (RhinoSettingAdvancedStyle)value.Style, value.WallThicknessMillimeters, value.HeightMillimeters,
                    value.SettingDepthMillimeters, value.ClearanceMillimeters, value.BandWidthMillimeters,
                    value.BandThicknessMillimeters, value.BarAngleDegrees, value.ClusterStoneCount,
                    value.OpenGallery, value.ReportStructuralLimits);
                break;
            default:
                throw new DomainValidationException("The setting configuration type is not transportable.", nameof(definition));
        }

        return new RhinoSettingParameters(
            category,
            stoneSnapshot,
            definition.Seat.SeatDepthMillimeters,
            definition.Seat.BearingWidthMillimeters,
            definition.Seat.GirdleOverlapMillimeters,
            (RhinoSettingSeatMode)definition.Seat.Mode,
            definition.Dimensions.WallThickness,
            definition.Dimensions.Height,
            definition.Dimensions.Clearance,
            definition.Dimensions.Tolerance,
            definition.Dimensions.BaseThickness,
            prong, bezel, channel, pave, advanced);
    }
}
