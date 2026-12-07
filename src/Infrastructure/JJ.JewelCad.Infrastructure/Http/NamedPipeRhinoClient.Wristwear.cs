using JJ.JewelCad.Infrastructure.Logging;
using System.Security.Cryptography;
using System.Text.Json;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Microsoft.Extensions.Logging;

namespace JJ.JewelCad.Infrastructure.Http;

/// <summary>
/// Typed wristwear transport. Maps the application request onto the closed wire payload, sends it over the
/// existing named pipe, and maps the Rhino result back into domain validation results and host object
/// references.
///
/// Success is never inferred. A missing result, a malformed result, or a success that fails its own validation
/// is reported as an uncertain outcome, because the alternative - assuming a bangle was built because no error
/// came back - is how a document ends up with geometry nobody asked for. A recovery result is passed through as
/// a failure that names the version still on screen, so the UI cannot claim an update that did not happen.
/// </summary>
public sealed partial class NamedPipeRhinoClient : IWristwearModellingService
{
    public async Task<WristwearModellingResult> ExecuteAsync(WristwearModellingRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        var requestError = request.Validate();
        if (requestError is not null)
            return WristwearModellingResult.Failure(request.DesignId, request.ComponentId, 0,
                "wristwear.request.invalid", requestError);

        RhinoWristwearRequest payload;
        try
        {
            payload = ToContractWristwearRequest(request);
        }
        catch (DomainValidationException exception)
        {
            return WristwearModellingResult.Failure(request.DesignId, request.ComponentId, 0,
                "wristwear.request.invalid", exception.Message);
        }

        var payloadError = payload.Validate();
        if (payloadError is not null)
            return WristwearModellingResult.Failure(request.DesignId, request.ComponentId, 0,
                "wristwear.request.invalid",
                "The wristwear request failed local validation and was not sent to Rhino.");

        IpcResponse<RhinoToolResponse> response;
        try
        {
            response = await SendAsync(
                RhinoIpcOperations.WristwearOperationExecute,
                request.DocumentRevision,
                RhinoToolRequest.ForWristwear(payload),
                cancellationToken,
                lifetimeSeconds: 60).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception,
                "Rhino wristwear IPC timed out without a confirmed outcome for document {DocumentId}; " +
                "correlation {CorrelationId}", request.DocumentId, CorrelationContext.Current);
            return WristwearModellingResult.Failure(request.DesignId, request.ComponentId, 0,
                "ipc.transport.uncertain",
                "Rhino did not return a confirmed wristwear outcome within the allowed time. Inspect the Rhino " +
                "document before requesting another operation.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException
            or UnauthorizedAccessException or InvalidDataException or JsonException or CryptographicException)
        {
            _logger.LogWarning(exception,
                "Rhino wristwear IPC did not return a confirmed outcome for document {DocumentId}; " +
                "correlation {CorrelationId}", request.DocumentId, CorrelationContext.Current);
            return WristwearModellingResult.Failure(request.DesignId, request.ComponentId, 0,
                "ipc.transport.uncertain",
                "Rhino did not return a confirmed wristwear outcome. Inspect the Rhino document before requesting " +
                "another operation.");
        }

        var result = response.Payload?.WristwearResult;
        if (result is null)
        {
            return WristwearModellingResult.Failure(
                request.DesignId,
                request.ComponentId,
                0,
                response.Succeeded ? "ipc.response.invalid" : response.Error?.Code ?? "rhino.operation.failed",
                response.Succeeded
                    ? "Rhino reported success without a wristwear result; inspect the document before retrying."
                    : response.Error?.Message ?? "Rhino rejected the wristwear operation.");
        }

        if (result.Succeeded && result.Validate() is not null)
            return WristwearModellingResult.Failure(request.DesignId, request.ComponentId, result.Revision,
                "ipc.response.invalid",
                "Rhino reported success with an invalid wristwear result; inspect the document before retrying.");

        var objects = new List<WristwearHostObject>(result.Parts.Count);
        foreach (var part in result.Parts)
        {
            if (Guid.TryParse(part.ObjectId, out var objectId))
                objects.Add(new WristwearHostObject(
                    $"wristwear:{part.Kind}:{part.Label}", objectId, part.Label, part.Kind,
                    part.VolumeCubicMillimeters, part.IsCavity));
        }

        var issues = new List<GeometryValidationIssue>();
        foreach (var entry in result.Errors)
            issues.Add(new GeometryValidationIssue("rhino.wristwear.error", entry,
                GeometryValidationSeverity.Error));
        foreach (var entry in result.Warnings)
            issues.Add(new GeometryValidationIssue("rhino.wristwear.warning", entry,
                GeometryValidationSeverity.Warning));
        foreach (var entry in result.Diagnostics)
            issues.Add(new GeometryValidationIssue("rhino.wristwear.diagnostic", entry,
                GeometryValidationSeverity.Information));

        // A success that passed validation but lost its limitation text has still lost the one warning that
        // keeps the geometry honest. It is restored here rather than being trusted from the wire.
        if (result.Succeeded && !result.CarriesMechanicalLimitationDisclosure &&
            request.Component.Configuration is HingeParameters or LockingParameters)
            issues.Add(new GeometryValidationIssue("wristwear.limitation.restored",
                "The host did not return a limitation notice for a mechanism; wristwear mechanism geometry is " +
                "not a mechanical performance certification and no strength, fatigue or safety claim is made.",
                GeometryValidationSeverity.Warning));

        if (result.Succeeded)
            return new WristwearModellingResult(true, result.DesignId, result.ComponentId, result.Revision,
                objects.AsReadOnly(), issues.AsReadOnly(), null, result.MetalVolumeCubicMillimeters,
                result.CavityVolumeCubicMillimeters, result.InstanceCount, null);

        // A recovered result means the OLD geometry is still in the document. It is a failure, and it says so.
        if (result.IsShowingPreviousGeometry)
            issues.Add(new GeometryValidationIssue("wristwear.geometry.recovered",
                $"Regeneration failed; the geometry from version {result.RecoveredFromVersion} is still in the " +
                "document and has not changed. Fix the reported problem before regenerating again.",
                GeometryValidationSeverity.Warning));

        return new WristwearModellingResult(false, result.DesignId, result.ComponentId, result.Revision,
            objects.AsReadOnly(), issues.AsReadOnly(),
            result.FailureCode ?? "rhino.operation.failed",
            result.MetalVolumeCubicMillimeters, result.CavityVolumeCubicMillimeters, result.InstanceCount,
            result.RecoveredFromVersion);
    }

    /// <summary>Maps the domain request onto the wire payload. Public for the protocol tests.</summary>
    public static RhinoWristwearRequest ToContractWristwearRequest(WristwearModellingRequest request)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        var operation = request.Operation switch
        {
            WristwearModellingOperation.Generate => RhinoWristwearOperationKind.CreateWristwear,
            WristwearModellingOperation.Regenerate => RhinoWristwearOperationKind.RegenerateComponent,
            WristwearModellingOperation.Remove => RhinoWristwearOperationKind.RemoveWristwear,
            WristwearModellingOperation.Inspect => RhinoWristwearOperationKind.InspectWristwear,
            WristwearModellingOperation.SimulateOpening => RhinoWristwearOperationKind.SimulateOpening,
            _ => throw new DomainValidationException("The wristwear operation is unsupported.", nameof(request))
        };

        // Inspection and removal carry no parameters: a read must not be able to describe a build.
        var parameters = operation is RhinoWristwearOperationKind.InspectWristwear
            or RhinoWristwearOperationKind.RemoveWristwear
            ? null
            : ToContractWristwearParameters(request.Component);

        return new RhinoWristwearRequest(operation, request.DocumentId, request.DesignId, request.ComponentId,
            operation == RhinoWristwearOperationKind.InspectWristwear ? null : request.ApprovalId, parameters);
    }

    /// <summary>Maps a domain component onto the flat wire block. Exhaustive: an unknown configuration throws.</summary>
    public static RhinoWristwearParameters ToContractWristwearParameters(WristwearComponent component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));

        var parameters = new RhinoWristwearParameters
        {
            GemstoneId = component.GemstoneId,
            SettingId = component.SettingId
        };

        switch (component.Configuration)
        {
            case BangleConfiguration bangle:
            {
                parameters.Kind = RhinoBandKind.Bangle;
                parameters.Category = RhinoWristwearCategory.Bangle;
                parameters.Style = bangle.Style.ToString();
                parameters.Profile = bangle.Profile.ToString();
                ApplyDimensions(parameters, bangle.Dimensions);
                parameters.RadialSegments = bangle.RadialSegments;
                parameters.Closed = bangle.Closed;
                parameters.CustomProfile = ToWireOutline(bangle.CustomProfile);
                break;
            }
            case KadaConfiguration kada:
            {
                parameters.Kind = RhinoBandKind.Kada;
                parameters.Category = RhinoWristwearCategory.Kada;
                parameters.Style = kada.Style.ToString();
                parameters.Profile = kada.Profile.ToString();
                ApplyDimensions(parameters, kada.Dimensions);
                parameters.WallThicknessMillimeters = kada.WallThicknessMillimeters;
                parameters.Closed = kada.Closed;
                parameters.StoneCount = kada.StoneCount;
                parameters.StoneDiameterMillimeters = kada.StoneDiameterMillimeters;
                parameters.CustomProfile = ToWireOutline(kada.CustomProfile);
                if (kada.Decoration is not null) ApplyDecoration(parameters, kada.Decoration);
                break;
            }
            case BraceletConfiguration bracelet:
            {
                parameters.Kind = RhinoBandKind.Bracelet;
                parameters.Category = bracelet.Style == BraceletStyle.Cuff
                    ? RhinoWristwearCategory.Cuff
                    : RhinoWristwearCategory.Bracelet;
                parameters.Style = bracelet.Style.ToString();
                parameters.Profile = BandProfile.Rectangular.ToString();
                parameters.BraceletLengthMillimeters = bracelet.Sizing.LengthMillimeters;
                parameters.FitAllowanceMillimeters = bracelet.Sizing.FitAllowanceMillimeters;
                parameters.WidthMillimeters = bracelet.Sizing.WidthMillimeters;
                parameters.InnerDiameterMillimeters = bracelet.Sizing.LengthMillimeters / Math.PI;
                parameters.ThicknessMillimeters = Math.Max(0.2d, bracelet.LinkThicknessMillimeters);
                parameters.LinkLengthMillimeters = bracelet.LinkLengthMillimeters;
                parameters.LinkWidthMillimeters = bracelet.LinkWidthMillimeters;
                parameters.LinkThicknessMillimeters = bracelet.LinkThicknessMillimeters;
                parameters.LinkPitchMillimeters = bracelet.LinkPitchMillimeters;
                parameters.Rows = bracelet.Rows;
                parameters.BeadDiameterMillimeters = bracelet.BeadDiameterMillimeters;
                parameters.StoneCount = bracelet.StoneCount;
                parameters.StoneDiameterMillimeters = bracelet.StoneDiameterMillimeters;
                parameters.Closed = true;
                if (bracelet.Hinge is not null) ApplyHinge(parameters, bracelet.Hinge);
                if (bracelet.Clasp is not null) ApplyClasp(parameters, bracelet.Clasp);
                break;
            }
            case HingeParameters hinge:
            {
                parameters.Kind = RhinoBandKind.Hinge;
                parameters.Category = RhinoWristwearCategory.Bangle;
                parameters.Style = hinge.Mechanism.ToString();
                ApplyHinge(parameters, hinge);
                break;
            }
            case LockingParameters clasp:
            {
                parameters.Kind = RhinoBandKind.Clasp;
                parameters.Category = RhinoWristwearCategory.Bracelet;
                parameters.Style = clasp.Mechanism.ToString();
                ApplyClasp(parameters, clasp);
                break;
            }
            case DecorationParameters decoration:
            {
                parameters.Kind = RhinoBandKind.Decoration;
                parameters.Category = RhinoWristwearCategory.Bangle;
                parameters.Style = decoration.Pattern.ToString();
                ApplyDecoration(parameters, decoration);
                break;
            }
            default:
                throw new DomainValidationException(
                    $"A {component.Configuration.GetType().Name} cannot be sent to the Rhino host.",
                    nameof(component));
        }
        return parameters;
    }

    private static void ApplyDimensions(RhinoWristwearParameters parameters, BandDimensions dimensions)
    {
        parameters.InnerDiameterMillimeters = dimensions.InnerDiameterMillimeters;
        parameters.WidthMillimeters = dimensions.WidthMillimeters;
        parameters.ThicknessMillimeters = dimensions.ThicknessMillimeters;
        parameters.OvalRatio = dimensions.OvalRatio;
        parameters.TaperRatio = dimensions.TaperRatio;
    }

    private static void ApplyHinge(RhinoWristwearParameters parameters, HingeParameters hinge)
    {
        parameters.HasHinge = true;
        parameters.HingeMechanism = hinge.Mechanism.ToString();
        parameters.KnuckleDiameterMillimeters = hinge.KnuckleDiameterMillimeters;
        parameters.KnuckleLengthMillimeters = hinge.KnuckleLengthMillimeters;
        parameters.PinDiameterMillimeters = hinge.PinDiameterMillimeters;
        parameters.KnuckleCount = hinge.KnuckleCount;
        parameters.OpeningAngleDegrees = hinge.OpeningAngleDegrees;
        parameters.AxialClearanceMillimeters = hinge.AxialClearanceMillimeters;
        parameters.AxisAngleRadians = hinge.AxisAngleRadians;
        // The hinge cannot be thicker than the band it sits in; the wire validator checks exactly this, so a
        // component that carries hinge parameters but no band thickness sends the knuckle width instead.
        if (parameters.ThicknessMillimeters < hinge.KnuckleDiameterMillimeters)
            parameters.ThicknessMillimeters = hinge.KnuckleDiameterMillimeters + 0.8d;
    }

    private static void ApplyClasp(RhinoWristwearParameters parameters, LockingParameters clasp)
    {
        parameters.HasClasp = true;
        parameters.ClaspMechanism = clasp.Mechanism.ToString();
        parameters.ClaspLengthMillimeters = clasp.BodyLengthMillimeters;
        parameters.ClaspWidthMillimeters = clasp.BodyWidthMillimeters;
        parameters.ClaspThicknessMillimeters = clasp.BodyThicknessMillimeters;
    }

    private static void ApplyDecoration(RhinoWristwearParameters parameters, DecorationParameters decoration)
    {
        parameters.HasDecoration = true;
        parameters.DecorationPattern = decoration.Pattern.ToString();
        parameters.DecorationDepthMillimeters = decoration.DepthMillimeters;
        parameters.DecorationRepeatCount = decoration.RepeatCount;
        parameters.DecorationSpacingDegrees = decoration.SpacingDegrees;
        parameters.DecorationSymmetric = decoration.Symmetric;
    }

    private static double[][]? ToWireOutline(IReadOnlyList<OutlinePoint>? outline) =>
        outline?.Select(point => new[] { point.X, point.Y }).ToArray();
}
