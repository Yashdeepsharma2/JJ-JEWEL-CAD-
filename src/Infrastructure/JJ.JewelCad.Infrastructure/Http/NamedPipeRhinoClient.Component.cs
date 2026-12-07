using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Infrastructure.Http;

/// <summary>
/// Client half of the component-library transport.
///
/// The mapping is deliberately total in both directions, and the two places where it is not are the ones that matter:
///
///  * A failure code returned by the host is preserved rather than flattened into a generic message. "The component
///    could not be inserted" is not actionable; "Rhino rejected the geometry as a non-solid" is.
///  * A host that reports it is showing previous geometry has that fact carried through to the result, so the UI can
///    say the edit did not land instead of implying it did.
/// </summary>
public sealed partial class NamedPipeRhinoClient : IComponentInsertionService
{
    /// <inheritdoc />
    public async Task<ComponentInsertionResult> ExecuteAsync(ComponentInsertionRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        var requestError = request.Validate();
        if (requestError is not null)
            return ComponentInsertionResult.Failure(request.DesignId, request.ComponentId, request.InstanceId,
                "component.request.invalid", requestError);

        var payload = ToContractComponentRequest(request);
        var payloadError = payload.Validate();
        if (payloadError is not null)
            return ComponentInsertionResult.Failure(request.DesignId, request.ComponentId, request.InstanceId,
                "component.request.invalid",
                "The component request failed local validation and was not sent to Rhino.");

        IpcResponse<RhinoToolResponse> response;
        try
        {
            response = await SendAsync(
                    RhinoIpcOperations.ComponentOperationExecute,
                    request.DocumentRevision,
                    RhinoToolRequest.ForComponent(payload),
                    cancellationToken,
                    lifetimeSeconds: 90)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return ComponentInsertionResult.Failure(request.DesignId, request.ComponentId, request.InstanceId,
                "component.operation.cancelled", "The component operation was cancelled.");
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException
            or InvalidDataException or System.Text.Json.JsonException or System.Security.Cryptography.CryptographicException)
        {
            // The operation may or may not have landed. Saying so is the only honest option, and the caller must not
            // retry automatically: a retried insert creates a second component.
            return ComponentInsertionResult.Failure(request.DesignId, request.ComponentId, request.InstanceId,
                "component.operation.state_uncertain",
                $"The Rhino host did not answer, so it is unknown whether the component operation completed. " +
                $"Check the document before retrying. ({Shorten(exception.Message)})");
        }

        if (!response.Succeeded || response.Payload?.ComponentResult is null)
            return ComponentInsertionResult.Failure(request.DesignId, request.ComponentId, request.InstanceId,
                response.Error?.Code ?? "component.response.invalid",
                response.Error?.Message ?? "The Rhino host returned no component result.");

        return FromContract(response.Payload.ComponentResult, request);
    }

    /// <summary>Maps the application request onto the wire type. Every member is named, so a field cannot silently
    /// swap position with another of the same type.</summary>
    internal static RhinoComponentRequest ToContractComponentRequest(ComponentInsertionRequest request) =>
        new(
            Operation: request.Operation switch
            {
                ComponentInsertionOperation.Insert => RhinoComponentOperationKind.InsertComponent,
                ComponentInsertionOperation.Regenerate => RhinoComponentOperationKind.RegenerateComponent,
                ComponentInsertionOperation.Remove => RhinoComponentOperationKind.RemoveComponent,
                ComponentInsertionOperation.Inspect => RhinoComponentOperationKind.InspectComponents,
                ComponentInsertionOperation.InsertAssembly => RhinoComponentOperationKind.InsertAssembly,
                _ => RhinoComponentOperationKind.ValidateComponent
            },
            DesignId: request.DesignId,
            ComponentId: request.ComponentId,
            InstanceId: request.InstanceId,
            ComponentName: request.ComponentName,
            ComponentVersion: request.ComponentVersion,
            LibraryComponentId: request.ComponentId,
            ParameterValues: request.ParameterValues,
            Placement: request.Placement switch
            {
                ComponentInsertionPlacement.Origin => RhinoComponentPlacement.Origin,
                ComponentInsertionPlacement.Point => RhinoComponentPlacement.Point,
                ComponentInsertionPlacement.Plane => RhinoComponentPlacement.Plane,
                _ => RhinoComponentPlacement.Origin
            },
            PointX: request.PointX,
            PointY: request.PointY,
            PointZ: request.PointZ,
            PlaneNormalX: request.PlaneNormalX,
            PlaneNormalY: request.PlaneNormalY,
            PlaneNormalZ: request.PlaneNormalZ,
            Scale: request.Scale,
            AssemblyNodes: request.AssemblyNodes?
                .Select(node => new RhinoAssemblyNode(
                    node.NodeId,
                    node.ComponentId,
                    node.ComponentVersion,
                    node.OffsetXMillimeters,
                    node.OffsetYMillimeters,
                    node.OffsetZMillimeters,
                    node.RotationXRadians,
                    node.RotationYRadians,
                    node.RotationZRadians,
                    node.Scale,
                    null,
                    node.ParentNodeId))
                .ToArray(),
            AssemblyName: request.AssemblyName,
            ApprovalId: request.ApprovalId);

    /// <summary>Maps the wire result back, preserving the failure code and the recovered-version fact.</summary>
    internal static ComponentInsertionResult FromContract(RhinoComponentResult result,
        ComponentInsertionRequest request)
    {
        var contractError = result.Validate();
        var objects = (result.Objects ?? Array.Empty<RhinoComponentObject>())
            .Select(item => new ComponentHostObject(
                item.UserStringKey, item.InstanceId, item.ComponentId, item.ObjectId, item.PartLabel,
                item.GeometryKind, item.VolumeCubicMillimeters, item.IsClosedSolid))
            .ToArray();

        var issues = new List<GeometryValidationIssue>();
        foreach (var warning in result.Warnings ?? Array.Empty<RhinoValidationIssueDto>())
        {
            issues.Add(new GeometryValidationIssue(
                warning.Code, Truncate(warning.Message), ToDomain(warning.Severity)));
        }
        if (contractError is not null)
        {
            // A host that returned an inconsistent result is reported as a warning rather than thrown, because the
            // objects it did create are real and hiding them would be worse than flagging them.
            issues.Add(new GeometryValidationIssue("component.response.inconsistent", Truncate(contractError),
                GeometryValidationSeverity.Warning));
        }
        if (!result.Succeeded && issues.All(issue => issue.Severity != GeometryValidationSeverity.Error))
        {
            issues.Add(new GeometryValidationIssue(
                result.ErrorCode ?? "component.operation.failed",
                Truncate(result.ErrorMessage ?? "The component operation failed."),
                GeometryValidationSeverity.Error));
        }

        return new ComponentInsertionResult(
            result.Succeeded,
            string.IsNullOrWhiteSpace(result.DesignId) ? request.DesignId : result.DesignId,
            string.IsNullOrWhiteSpace(result.ComponentId) ? request.ComponentId : result.ComponentId,
            result.InstanceId ?? request.InstanceId,
            objects,
            issues.AsReadOnly(),
            result.ErrorCode,
            result.TotalVolumeCubicMillimeters,
            result.IsShowingPreviousGeometry && result.RecoveredFromVersion is { } version
                ? version.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : null);
    }

    private static GeometryValidationSeverity ToDomain(RhinoValidationSeverity severity) => severity switch
    {
        RhinoValidationSeverity.Error => GeometryValidationSeverity.Error,
        RhinoValidationSeverity.Warning => GeometryValidationSeverity.Warning,
        _ => GeometryValidationSeverity.Information
    };

    private static string Truncate(string message) =>
        message.Length <= 500 ? message : message.Substring(0, 497) + "...";

    private static string Shorten(string message) =>
        message.Length <= 200 ? message : message.Substring(0, 197) + "...";
}
