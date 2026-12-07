using JJ.JewelCad.Infrastructure.Logging;
using System.Security.Cryptography;
using System.Text.Json;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Microsoft.Extensions.Logging;

namespace JJ.JewelCad.Infrastructure.Http;

/// <summary>
/// Typed ornament transport. Maps the application request to the closed wire payload, sends it over the existing named
/// pipe, and maps the Rhino result back into domain validation results and host object references. Success is never
/// inferred: a missing or malformed result is reported as an uncertain outcome.
/// </summary>
public sealed partial class NamedPipeRhinoClient : IOrnamentModellingService
{
    public async Task<OrnamentModellingResult> ExecuteAsync(OrnamentModellingRequest request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        RhinoOrnamentRequest payload;
        try
        {
            payload = ToContractOrnamentRequest(request);
        }
        catch (DomainValidationException exception)
        {
            return OrnamentModellingResult.Failure(request.OrnamentId, 0, "ornament.request.invalid", exception.Message);
        }

        var payloadError = payload.Validate();
        if (payloadError is not null)
            return OrnamentModellingResult.Failure(request.OrnamentId, 0, "ornament.request.invalid",
                "The ornament request failed local validation and was not sent to Rhino.");

        IpcResponse<RhinoToolResponse> response;
        try
        {
            response = await SendAsync(
                RhinoIpcOperations.OrnamentOperationExecute,
                request.DocumentRevision,
                RhinoToolRequest.ForOrnament(payload),
                cancellationToken,
                lifetimeSeconds: 60).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception,
                "Rhino ornament IPC timed out without a confirmed outcome for document {DocumentId}; correlation {CorrelationId}",
                request.DocumentId, CorrelationContext.Current);
            return OrnamentModellingResult.Failure(request.OrnamentId, 0, "ipc.transport.uncertain",
                "Rhino did not return a confirmed ornament outcome within the allowed time. Inspect the Rhino document before requesting another operation.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException
            or InvalidDataException or JsonException or CryptographicException)
        {
            _logger.LogWarning(exception,
                "Rhino ornament IPC did not return a confirmed outcome for document {DocumentId}; correlation {CorrelationId}",
                request.DocumentId, CorrelationContext.Current);
            return OrnamentModellingResult.Failure(request.OrnamentId, 0, "ipc.transport.uncertain",
                "Rhino did not return a confirmed ornament outcome. Inspect the Rhino document before requesting another operation.");
        }

        var result = response.Payload?.OrnamentResult;
        if (result is null)
        {
            return OrnamentModellingResult.Failure(
                request.OrnamentId,
                0,
                response.Succeeded ? "ipc.response.invalid" : response.Error?.Code ?? "rhino.operation.failed",
                response.Succeeded
                    ? "Rhino reported success without an ornament result; inspect the document before retrying."
                    : response.Error?.Message ?? "Rhino rejected the ornament operation.");
        }

        if (result.Succeeded && result.Validate() is not null)
            return OrnamentModellingResult.Failure(request.OrnamentId, result.Revision, "ipc.response.invalid",
                "Rhino reported success with an invalid ornament result; inspect the document before retrying.");

        var objects = new List<OrnamentHostObject>(result.Parts.Count);
        foreach (var part in result.Parts)
            if (Guid.TryParse(part.ObjectId, out var objectId))
                objects.Add(new OrnamentHostObject(OrnamentUserStringKey(part), objectId, part.Label, part.VolumeCubicMillimeters));

        var issues = new List<GeometryValidationIssue>();
        foreach (var entry in result.Errors)
            issues.Add(new GeometryValidationIssue("rhino.ornament.error", entry, GeometryValidationSeverity.Error));
        foreach (var entry in result.Warnings)
            issues.Add(new GeometryValidationIssue("rhino.ornament.warning", entry, GeometryValidationSeverity.Warning));
        foreach (var entry in result.Diagnostics)
            issues.Add(new GeometryValidationIssue("rhino.ornament.diagnostic", entry, GeometryValidationSeverity.Information));

        if (result.Succeeded)
            return new OrnamentModellingResult(true, result.OrnamentId, result.Revision, objects.AsReadOnly(), null,
                issues.AsReadOnly(), null);

        return new OrnamentModellingResult(false, result.OrnamentId, result.Revision, objects.AsReadOnly(), null,
            issues.AsReadOnly(), result.FailureCode ?? "rhino.operation.failed");
    }

    private static string OrnamentUserStringKey(RhinoOrnamentPartSummary part) => $"ornament:{part.Label}";

    private static RhinoOrnamentRequest ToContractOrnamentRequest(OrnamentModellingRequest request)
    {
        var operation = request.Operation switch
        {
            OrnamentModellingOperation.Generate => RhinoOrnamentOperationKind.CreateOrnament,
            OrnamentModellingOperation.Regenerate => RhinoOrnamentOperationKind.RegenerateOrnament,
            OrnamentModellingOperation.Remove => RhinoOrnamentOperationKind.RemoveOrnament,
            _ => throw new DomainValidationException("The ornament operation is unsupported.", nameof(request))
        };

        var parameters = operation == RhinoOrnamentOperationKind.RemoveOrnament
            ? null
            : ToContractOrnamentParameters(request.Component);

        RhinoOrnamentConnection[]? connections = null;
        if (request.Connections.Count > 0)
        {
            var list = new List<RhinoOrnamentConnection>(request.Connections.Count);
            foreach (var connection in request.Connections)
            {
                list.Add(new RhinoOrnamentConnection(
                    connection.FromComponentId, connection.FromAttachment,
                    connection.ToComponentId, connection.ToAttachment,
                    connection.ClaspStyle is null ? null : ToContractClasp(connection.ClaspStyle.Value)));
            }
            connections = list.ToArray();
        }

        return new RhinoOrnamentRequest(operation, request.DocumentId, request.DesignId, request.ComponentId,
            request.OrnamentId, request.ApprovalId, parameters, connections);
    }

    private static RhinoOrnamentParameters ToContractOrnamentParameters(OrnamentComponent component)
    {
        var dimensions = component.Configuration.Dimensions;
        var role = ToContractRole(component.Role);
        var side = ToContractSide(component.Side);

        switch (component.Configuration)
        {
            case EarringConfiguration earring:
                return new RhinoOrnamentParameters(RhinoOrnamentCategory.Earring, component.DisplayName, role, side,
                    dimensions.WidthMillimeters, dimensions.HeightMillimeters, dimensions.ThicknessMillimeters,
                    dimensions.WallThicknessMillimeters, dimensions.ProfileRadiusMillimeters,
                    earring: new RhinoEarringParameters(
                        ToContractEarringStyle(earring.Style), ToContractBackStyle(earring.BackStyle), side,
                        earring.StoneCount, earring.StoneDiameterMillimeters, earring.PostLengthMillimeters,
                        earring.HoopDiameterMillimeters, earring.AddDropConnector, earring.AddDecorativeFrame,
                        ToContractStoneSeat(earring.StoneSeat)));
            case PendantConfiguration pendant:
                return new RhinoOrnamentParameters(RhinoOrnamentCategory.Pendant, component.DisplayName, role, side,
                    dimensions.WidthMillimeters, dimensions.HeightMillimeters, dimensions.ThicknessMillimeters,
                    dimensions.WallThicknessMillimeters, dimensions.ProfileRadiusMillimeters,
                    pendant: new RhinoPendantParameters(
                        ToContractPendantStyle(pendant.Style), pendant.StoneCount, pendant.StoneDiameterMillimeters,
                        pendant.HollowConstruction, pendant.CavityDepthMillimeters, pendant.BailInnerDiameterMillimeters,
                        pendant.BailWireMillimeters, pendant.RaisedBezel, pendant.RecessedCentre,
                        string.IsNullOrEmpty(pendant.InitialText) ? null : pendant.InitialText,
                        ToContractStoneSeat(pendant.StoneSeat)));
            case NecklaceConfiguration necklace:
                return new RhinoOrnamentParameters(RhinoOrnamentCategory.Necklace, component.DisplayName, role, side,
                    dimensions.WidthMillimeters, dimensions.HeightMillimeters, dimensions.ThicknessMillimeters,
                    dimensions.WallThicknessMillimeters, dimensions.ProfileRadiusMillimeters,
                    necklace: new RhinoNecklaceParameters(
                        ToContractNecklaceStyle(necklace.Style), necklace.LengthMillimeters, necklace.LinkLengthMillimeters,
                        necklace.LinkWidthMillimeters, necklace.LinkThicknessMillimeters, necklace.LinkPitchMillimeters,
                        necklace.FigureEightRepeat, necklace.AddClasp, ToContractClasp(necklace.Clasp),
                        necklace.BeadCount, necklace.BeadDiameterMillimeters));
            default:
                throw new DomainValidationException(
                    $"The configuration type '{component.Configuration.GetType().Name}' cannot be sent to the host.",
                    nameof(component));
        }
    }

    private static RhinoOrnamentComponentRole ToContractRole(OrnamentComponentRole role) => role switch
    {
        OrnamentComponentRole.Body => RhinoOrnamentComponentRole.Body,
        OrnamentComponentRole.Post => RhinoOrnamentComponentRole.Post,
        OrnamentComponentRole.Back => RhinoOrnamentComponentRole.Back,
        OrnamentComponentRole.Hinge => RhinoOrnamentComponentRole.Hinge,
        OrnamentComponentRole.Bail => RhinoOrnamentComponentRole.Bail,
        OrnamentComponentRole.Clasp => RhinoOrnamentComponentRole.Clasp,
        OrnamentComponentRole.Connector => RhinoOrnamentComponentRole.Connector,
        OrnamentComponentRole.Drop => RhinoOrnamentComponentRole.Drop,
        OrnamentComponentRole.Link => RhinoOrnamentComponentRole.Link,
        OrnamentComponentRole.Stone => RhinoOrnamentComponentRole.Stone,
        _ => RhinoOrnamentComponentRole.Decorative
    };

    private static RhinoOrnamentSide ToContractSide(OrnamentSide side) => side switch
    {
        OrnamentSide.Left => RhinoOrnamentSide.Left,
        OrnamentSide.Right => RhinoOrnamentSide.Right,
        _ => RhinoOrnamentSide.Centre
    };

    private static RhinoStoneSeatShape ToContractStoneSeat(StoneSeatShape seat) => seat switch
    {
        StoneSeatShape.Round => RhinoStoneSeatShape.Round,
        StoneSeatShape.Oval => RhinoStoneSeatShape.Oval,
        StoneSeatShape.Pear => RhinoStoneSeatShape.Pear,
        StoneSeatShape.Marquise => RhinoStoneSeatShape.Marquise,
        StoneSeatShape.Cushion => RhinoStoneSeatShape.Cushion,
        StoneSeatShape.Heart => RhinoStoneSeatShape.Heart,
        _ => throw new ArgumentOutOfRangeException(nameof(seat), seat, "Unsupported stone seat shape.")
    };

    private static RhinoEarringStyle ToContractEarringStyle(EarringStyle style) => style switch
    {
        EarringStyle.Stud => RhinoEarringStyle.Stud,
        EarringStyle.Drop => RhinoEarringStyle.Drop,
        EarringStyle.Dangle => RhinoEarringStyle.Dangle,
        EarringStyle.Hoop => RhinoEarringStyle.Hoop,
        EarringStyle.Huggie => RhinoEarringStyle.Huggie,
        EarringStyle.Jhumka => RhinoEarringStyle.Jhumka,
        EarringStyle.Chandelier => RhinoEarringStyle.Chandelier,
        EarringStyle.Cluster => RhinoEarringStyle.Cluster,
        EarringStyle.EarCuff => RhinoEarringStyle.EarCuff,
        _ => RhinoEarringStyle.Custom
    };

    private static RhinoEarringBackStyle ToContractBackStyle(EarringBackStyle style) => style switch
    {
        EarringBackStyle.None => RhinoEarringBackStyle.None,
        EarringBackStyle.PushBack => RhinoEarringBackStyle.PushBack,
        EarringBackStyle.ScrewBack => RhinoEarringBackStyle.ScrewBack,
        EarringBackStyle.Butterfly => RhinoEarringBackStyle.Butterfly,
        EarringBackStyle.LeverBack => RhinoEarringBackStyle.LeverBack,
        EarringBackStyle.HoopHinge => RhinoEarringBackStyle.HoopHinge,
        _ => RhinoEarringBackStyle.PaddleBack
    };

    private static RhinoPendantStyle ToContractPendantStyle(PendantStyle style) => style switch
    {
        PendantStyle.Solitaire => RhinoPendantStyle.Solitaire,
        PendantStyle.Halo => RhinoPendantStyle.Halo,
        PendantStyle.Initial => RhinoPendantStyle.Initial,
        PendantStyle.Name => RhinoPendantStyle.Name,
        PendantStyle.ReligiousSymbol => RhinoPendantStyle.ReligiousSymbol,
        PendantStyle.Geometric => RhinoPendantStyle.Geometric,
        PendantStyle.Floral => RhinoPendantStyle.Floral,
        PendantStyle.PhotoLocket => RhinoPendantStyle.PhotoLocket,
        PendantStyle.HeartLocket => RhinoPendantStyle.HeartLocket,
        _ => RhinoPendantStyle.Custom
    };

    private static RhinoNecklaceStyle ToContractNecklaceStyle(NecklaceStyle style) => style switch
    {
        NecklaceStyle.Cable => RhinoNecklaceStyle.Cable,
        NecklaceStyle.Box => RhinoNecklaceStyle.Box,
        NecklaceStyle.Rope => RhinoNecklaceStyle.Rope,
        NecklaceStyle.Snake => RhinoNecklaceStyle.Snake,
        NecklaceStyle.Curb => RhinoNecklaceStyle.Curb,
        NecklaceStyle.Figaro => RhinoNecklaceStyle.Figaro,
        NecklaceStyle.Ball => RhinoNecklaceStyle.Ball,
        NecklaceStyle.LinkChain => RhinoNecklaceStyle.LinkChain,
        NecklaceStyle.BeadNecklace => RhinoNecklaceStyle.BeadNecklace,
        _ => RhinoNecklaceStyle.Custom
    };

    private static RhinoClaspStyle ToContractClasp(ClaspStyle style) => style switch
    {
        ClaspStyle.SpringRing => RhinoClaspStyle.SpringRing,
        ClaspStyle.Lobster => RhinoClaspStyle.Lobster,
        ClaspStyle.Toggle => RhinoClaspStyle.Toggle,
        ClaspStyle.Magnetic => RhinoClaspStyle.Magnetic,
        ClaspStyle.Box => RhinoClaspStyle.Box,
        ClaspStyle.Hook => RhinoClaspStyle.Hook,
        ClaspStyle.JumpRing => RhinoClaspStyle.JumpRing,
        ClaspStyle.Bail => RhinoClaspStyle.Bail,
        ClaspStyle.EndCap => RhinoClaspStyle.EndCap,
        _ => RhinoClaspStyle.Custom
    };
}
