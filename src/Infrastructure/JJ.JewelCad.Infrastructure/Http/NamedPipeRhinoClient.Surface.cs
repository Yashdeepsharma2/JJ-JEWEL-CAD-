using JJ.JewelCad.Infrastructure.Logging;
using System.Security.Cryptography;
using System.Text.Json;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Microsoft.Extensions.Logging;

namespace JJ.JewelCad.Infrastructure.Http;

/// <summary>
/// Typed advanced-surface transport. Maps the application request onto the closed wire payload, sends it over the
/// existing named pipe, and maps the Rhino result back into domain validation results and host object references.
///
/// The client is deliberately suspicious of the host. A success without a result is an uncertain outcome, not a
/// success; a success whose result fails its own validation is uncertain too. Both are reported as failures that
/// tell the user to inspect the document, because the alternative -- assuming a solid was built because no error
/// came back -- is how a document acquires geometry nobody asked for.
/// </summary>
public sealed partial class NamedPipeRhinoClient : IAdvancedGeometryModellingService
{
    public async Task<AdvancedGeometryModellingResult> ExecuteAsync(
        AdvancedGeometryModellingRequest request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        var requestError = request.Validate();
        if (requestError is not null)
            return AdvancedGeometryModellingResult.Failure(request.DesignId, request.ComponentId,
                request.OperationId, "surface.request.invalid", requestError);

        RhinoSurfaceRequest payload;
        try
        {
            payload = ToContractSurfaceRequest(request);
        }
        catch (DomainValidationException exception)
        {
            return AdvancedGeometryModellingResult.Failure(request.DesignId, request.ComponentId,
                request.OperationId, "surface.request.invalid", exception.Message);
        }

        var payloadError = payload.Validate();
        if (payloadError is not null)
            return AdvancedGeometryModellingResult.Failure(request.DesignId, request.ComponentId,
                request.OperationId, "surface.request.invalid",
                "The advanced-surface request failed local validation and was not sent to Rhino.");

        IpcResponse<RhinoToolResponse> response;
        try
        {
            response = await SendAsync(
                RhinoIpcOperations.SurfaceOperationExecute,
                request.DocumentRevision,
                RhinoToolRequest.ForSurface(payload),
                cancellationToken,
                lifetimeSeconds: 90).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception,
                "Rhino advanced-surface IPC timed out without a confirmed outcome for document {DocumentId}; " +
                "correlation {CorrelationId}", request.DocumentId, CorrelationContext.Current);
            return AdvancedGeometryModellingResult.Failure(request.DesignId, request.ComponentId,
                request.OperationId, "ipc.transport.uncertain",
                "Rhino did not return a confirmed advanced-surface outcome within the allowed time. Inspect the " +
                "Rhino document before requesting another operation.");
        }
        catch (Exception exception) when (exception is IOException or TimeoutException
            or UnauthorizedAccessException or InvalidDataException or JsonException or CryptographicException)
        {
            _logger.LogWarning(exception,
                "Rhino advanced-surface IPC did not return a confirmed outcome for document {DocumentId}; " +
                "correlation {CorrelationId}", request.DocumentId, CorrelationContext.Current);
            return AdvancedGeometryModellingResult.Failure(request.DesignId, request.ComponentId,
                request.OperationId, "ipc.transport.uncertain",
                "Rhino did not return a confirmed advanced-surface outcome. Inspect the Rhino document before " +
                "requesting another operation.");
        }

        var result = response.Payload?.SurfaceResult;
        if (result is null)
            return AdvancedGeometryModellingResult.Failure(
                request.DesignId,
                request.ComponentId,
                request.OperationId,
                response.Succeeded ? "ipc.response.invalid" : response.Error?.Code ?? "rhino.operation.failed",
                response.Succeeded
                    ? "Rhino reported success without an advanced-surface result; inspect the document before " +
                      "retrying."
                    : response.Error?.Message ?? "Rhino rejected the advanced-surface operation.");

        if (result.Succeeded && result.Validate() is not null)
            return AdvancedGeometryModellingResult.Failure(request.DesignId, request.ComponentId,
                request.OperationId, "ipc.response.invalid",
                "Rhino reported success with an invalid advanced-surface result; inspect the document before " +
                "retrying.");

        var objects = new List<AdvancedGeometryHostObject>(result.Parts.Count);
        foreach (var part in result.Parts)
        {
            if (!Guid.TryParse(part.RhinoObjectId, out var objectId)) continue;
            objects.Add(new AdvancedGeometryHostObject(
                $"surface:{part.Kind}:{part.Label}", objectId, part.Label, part.Kind.ToString(),
                part.VolumeCubicMillimeters, part.IsClosedSolid));
        }

        var issues = new List<GeometryValidationIssue>();
        if (result.ErrorCode is not null)
            issues.Add(new GeometryValidationIssue(result.ErrorCode,
                result.ErrorMessage ?? "Rhino reported an advanced-surface failure.",
                GeometryValidationSeverity.Error));
        foreach (var entry in result.Warnings)
            issues.Add(new GeometryValidationIssue("rhino.surface.warning", entry,
                GeometryValidationSeverity.Warning));
        if (result.Continuity is { } continuity && continuity.Validate() is null)
        {
            issues.Add(new GeometryValidationIssue("surface.continuity.measured",
                continuity.Explanation, GeometryValidationSeverity.Information));
            if (!continuity.MeetsRequest)
                issues.Add(new GeometryValidationIssue("surface.continuity.unmet",
                    $"The requested {continuity.Requested} continuity was not achieved; the measured level is " +
                    $"{continuity.Achieved}.", GeometryValidationSeverity.Warning));
        }

        // A success that passed validation but lost its limitation text has still lost the warning that keeps the
        // geometry honest. It is restored here rather than trusted from the wire.
        if (result.Succeeded && !result.CarriesGeometryLimitationDisclosure)
            issues.Add(new GeometryValidationIssue("surface.limitation.restored",
                RestoredLimitation(request), GeometryValidationSeverity.Warning));

        if (result.Succeeded)
            return new AdvancedGeometryModellingResult(true, result.DesignId, result.ComponentId,
                request.OperationId, objects.AsReadOnly(), issues.AsReadOnly(), null,
                result.TotalVolumeCubicMillimeters,
                ToDomainLevel(result.Continuity?.Achieved), null, result.DocumentRevision);

        // A recovered result means the OLD geometry is still in the document. It is a failure, and it says so.
        if (result.IsShowingPreviousGeometry)
            issues.Add(new GeometryValidationIssue("surface.geometry.recovered",
                $"The operation failed; the geometry from version {result.RecoveredFromVersion} is still in the " +
                "document and has not changed. Fix the reported problem before regenerating again.",
                GeometryValidationSeverity.Warning));

        return new AdvancedGeometryModellingResult(false, result.DesignId, result.ComponentId,
            request.OperationId, objects.AsReadOnly(), issues.AsReadOnly(),
            result.ErrorCode ?? "rhino.operation.failed", result.TotalVolumeCubicMillimeters,
            ToDomainLevel(result.Continuity?.Achieved), result.RecoveredFromVersion, result.DocumentRevision);
    }

    /// <summary>
    /// The limitation each category carries when the host forgot it. It is category-specific on purpose: telling a
    /// user that a swept solid is not a SubD would be noise, and the notice that matters has to be the one they
    /// can act on.
    /// </summary>
    private static string RestoredLimitation(AdvancedGeometryModellingRequest request) =>
        request.Category switch
        {
            AdvancedGeometryCategory.SubdForm =>
                "SubD geometry is a control-cage form. A conversion to NURBS or mesh does not preserve SubD cage " +
                "editing, and this result is not a claim that it does.",
            AdvancedGeometryCategory.DecorativeSurface =>
                "Decorative relief is design geometry. Raised or recessed lettering needs a host font, so the " +
                "glyphs are not present in this result; the plate is.",
            AdvancedGeometryCategory.SweptSolid or AdvancedGeometryCategory.LoftedSurface
                or AdvancedGeometryCategory.RevolvedSurface =>
                "This is design geometry, not a certified castable or machinable form: no shell thickness, " +
                "undercut or casting-draft analysis has been performed.",
            AdvancedGeometryCategory.BooleanResult =>
                "A Boolean result replaces its operands. The operation is undoable in Rhino, but it is not a " +
                "non-destructive edit.",
            _ =>
                "This geometry is a design representation, not a manufacturing certification."
        };

    private static ContinuityLevel ToDomainLevel(RhinoContinuityLevel? level) => level switch
    {
        RhinoContinuityLevel.Position => ContinuityLevel.Position,
        RhinoContinuityLevel.Tangent => ContinuityLevel.Tangent,
        RhinoContinuityLevel.Curvature => ContinuityLevel.Curvature,
        _ => ContinuityLevel.Disconnected
    };

    /// <summary>Maps the application request onto the wire payload. Public for the protocol tests.</summary>
    public static RhinoSurfaceRequest ToContractSurfaceRequest(AdvancedGeometryModellingRequest request)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        var operation = request.Operation switch
        {
            SurfaceModellingOperation.Generate => RhinoSurfaceOperationKind.CreateSurface,
            SurfaceModellingOperation.Regenerate => RhinoSurfaceOperationKind.RegenerateComponent,
            SurfaceModellingOperation.Remove => RhinoSurfaceOperationKind.RemoveSurface,
            SurfaceModellingOperation.Inspect => RhinoSurfaceOperationKind.InspectSurface,
            SurfaceModellingOperation.Boolean => RhinoSurfaceOperationKind.BooleanCombine,
            SurfaceModellingOperation.AnalyseContinuity => RhinoSurfaceOperationKind.AnalyseContinuity,
            _ => throw new DomainValidationException("The advanced-surface operation is unsupported.",
                nameof(request))
        };

        // Only a build carries a definition. An inspection that could describe a build is not an inspection.
        var parameters = operation is RhinoSurfaceOperationKind.CreateSurface
            or RhinoSurfaceOperationKind.RegenerateComponent
            ? ToContractSurfaceParameters(request)
            : null;

        var continuity = request.ContinuityTolerance ?? ContinuityTolerance.Jewellery;

        // Every argument after the first three is named: the positional order of this constructor has grown with
        // each phase, and a named call cannot be silently re-bound by a later insertion.
        return new RhinoSurfaceRequest(
            operation: operation,
            designId: request.DesignId,
            componentId: request.ComponentId,
            category: ToContractCategory(request.Category),
            parameters: parameters,
            approvalId: request.RequiresApproval ? request.ApprovalId : null,
            booleanLeftComponentId: request.BooleanLeftComponentId,
            booleanRightComponentId: request.BooleanRightComponentId,
            booleanOperation: ToContractBoolean(request.BooleanOperation),
            continuityFirstComponentId: request.ContinuityFirstComponentId,
            continuitySecondComponentId: request.ContinuitySecondComponentId,
            continuityRequested: ToContractLevel(request.ContinuityRequested),
            continuityGapToleranceMillimeters: continuity.GapMillimeters,
            continuityTangentToleranceDegrees: continuity.TangentDegrees,
            continuityCurvatureTolerancePercent: continuity.CurvaturePercent);
    }

    private static RhinoSurfaceCategory ToContractCategory(AdvancedGeometryCategory category) => category switch
    {
        AdvancedGeometryCategory.NurbsCurve => RhinoSurfaceCategory.NurbsCurve,
        AdvancedGeometryCategory.NurbsSurface => RhinoSurfaceCategory.NurbsSurface,
        AdvancedGeometryCategory.SweptSolid => RhinoSurfaceCategory.SweptSolid,
        AdvancedGeometryCategory.LoftedSurface => RhinoSurfaceCategory.LoftedSurface,
        AdvancedGeometryCategory.RevolvedSurface => RhinoSurfaceCategory.RevolvedSurface,
        AdvancedGeometryCategory.SubdForm => RhinoSurfaceCategory.SubdForm,
        AdvancedGeometryCategory.BooleanResult => RhinoSurfaceCategory.BooleanResult,
        AdvancedGeometryCategory.DecorativeSurface => RhinoSurfaceCategory.DecorativeSurface,
        _ => throw new DomainValidationException("The advanced geometry category is unsupported.",
            nameof(category))
    };

    private static RhinoBooleanOperation ToContractBoolean(BooleanOperationKind operation) => operation switch
    {
        BooleanOperationKind.Union => RhinoBooleanOperation.Union,
        BooleanOperationKind.Difference => RhinoBooleanOperation.Difference,
        BooleanOperationKind.Intersection => RhinoBooleanOperation.Intersection,
        _ => throw new DomainValidationException("The Boolean operation is unsupported.", nameof(operation))
    };

    private static RhinoContinuityLevel ToContractLevel(ContinuityLevel level) => level switch
    {
        ContinuityLevel.Position => RhinoContinuityLevel.Position,
        ContinuityLevel.Tangent => RhinoContinuityLevel.Tangent,
        ContinuityLevel.Curvature => RhinoContinuityLevel.Curvature,
        _ => RhinoContinuityLevel.Disconnected
    };

    /// <summary>
    /// Maps the domain definition onto the flat wire block. Exhaustive: an unknown category throws rather than
    /// sending half a definition, because the host would build from the half it received.
    /// </summary>
    public static RhinoSurfaceParameters ToContractSurfaceParameters(AdvancedGeometryModellingRequest request)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        var points = request.ControlPoints is null ? null : ToWirePoints(request.ControlPoints);
        var sections = request.LoftSections is null ? null : ToWireSections(request.LoftSections);
        var kind = request.Category switch
        {
            AdvancedGeometryCategory.NurbsCurve => RhinoSurfaceGeometryKind.Curve,
            AdvancedGeometryCategory.NurbsSurface => RhinoSurfaceGeometryKind.Surface,
            AdvancedGeometryCategory.SubdForm => RhinoSurfaceGeometryKind.Subd,
            AdvancedGeometryCategory.DecorativeSurface => RhinoSurfaceGeometryKind.Relief,
            _ => RhinoSurfaceGeometryKind.Solid
        };

        if (request.Sweep is { } sweep)
            return new RhinoSurfaceParameters(kind, points, request.Degree, request.Closed, sections,
                profile: ToProfile(sweep.Profile), profileWidthMillimeters: sweep.ProfileWidthMillimeters,
                profileHeightMillimeters: sweep.ProfileHeightMillimeters,
                sweepSections: sweep.Sections, twistDegrees: sweep.TwistDegrees,
                taperRatio: sweep.TaperRatio);

        if (request.Revolve is { } revolve)
            return new RhinoSurfaceParameters(kind, points, request.Degree, request.Closed, sections,
                revolveAngleDegrees: revolve.AngleDegrees, revolveSegments: revolve.Segments,
                sizeMillimeters: Math.Max(1d, AxisLength(revolve)));

        if (request.Subd is { } subd)
            return new RhinoSurfaceParameters(kind, points, request.Degree, request.Closed, sections,
                subdPrimitive: ToPrimitive(subd.Primitive), subdSubdivisions: subd.Subdivisions,
                subdConversion: ToConversion(subd.Conversion), sizeMillimeters: subd.SizeMillimeters);

        if (request.Decoration is { } decoration)
            return new RhinoSurfaceParameters(kind, points, request.Degree, request.Closed, sections,
                decoration: ToDecoration(decoration.Decoration),
                decorationDepthMillimeters: decoration.DepthMillimeters,
                decorationRepeatCount: decoration.RepeatCount,
                decorationSymmetric: decoration.Symmetric);

        return new RhinoSurfaceParameters(kind, points, request.Degree, request.Closed, sections);
    }

    private static double AxisLength(RevolveConfiguration revolve) =>
        revolve.AxisStart.DistanceTo(revolve.AxisEnd);

    private static IReadOnlyList<RhinoSurfacePoint> ToWirePoints(IReadOnlyList<SurfacePoint3> points)
    {
        var wire = new RhinoSurfacePoint[points.Count];
        for (var index = 0; index < points.Count; index++)
            wire[index] = new RhinoSurfacePoint(points[index].X, points[index].Y, points[index].Z);
        return wire;
    }

    private static IReadOnlyList<IReadOnlyList<RhinoSurfacePoint>> ToWireSections(
        IReadOnlyList<IReadOnlyList<SurfacePoint3>> sections)
    {
        var wire = new IReadOnlyList<RhinoSurfacePoint>[sections.Count];
        for (var index = 0; index < sections.Count; index++)
        {
            var points = sections[index];
            var converted = new RhinoSurfacePoint[points.Count];
            for (var inner = 0; inner < points.Count; inner++)
                converted[inner] = new RhinoSurfacePoint(points[inner].X, points[inner].Y, points[inner].Z);
            wire[index] = converted;
        }
        return wire;
    }

    private static RhinoSweepProfile ToProfile(SweepProfile profile) => profile switch
    {
        SweepProfile.Circle => RhinoSweepProfile.Circle,
        SweepProfile.Square => RhinoSweepProfile.Square,
        SweepProfile.Rectangle => RhinoSweepProfile.Rectangle,
        SweepProfile.Oval => RhinoSweepProfile.Oval,
        SweepProfile.Triangle => RhinoSweepProfile.Triangle,
        SweepProfile.Hexagon => RhinoSweepProfile.Hexagon,
        SweepProfile.DShape => RhinoSweepProfile.DShape,
        SweepProfile.Custom => RhinoSweepProfile.Custom,
        _ => throw new DomainValidationException("The sweep profile is unsupported.", nameof(profile))
    };

    private static RhinoSubdPrimitive ToPrimitive(SubdPrimitive primitive) => primitive switch
    {
        SubdPrimitive.Box => RhinoSubdPrimitive.Box,
        SubdPrimitive.Sphere => RhinoSubdPrimitive.Sphere,
        SubdPrimitive.Cylinder => RhinoSubdPrimitive.Cylinder,
        SubdPrimitive.Cone => RhinoSubdPrimitive.Cone,
        SubdPrimitive.Torus => RhinoSubdPrimitive.Torus,
        SubdPrimitive.Plane => RhinoSubdPrimitive.Plane,
        SubdPrimitive.Extrusion => RhinoSubdPrimitive.Extrusion,
        SubdPrimitive.Revolve => RhinoSubdPrimitive.Revolve,
        _ => throw new DomainValidationException("The SubD primitive is unsupported.", nameof(primitive))
    };

    private static RhinoSubdConversion ToConversion(SubdConversion conversion) => conversion switch
    {
        SubdConversion.None => RhinoSubdConversion.None,
        SubdConversion.ToNurbs => RhinoSubdConversion.ToNurbs,
        SubdConversion.ToMesh => RhinoSubdConversion.ToMesh,
        _ => throw new DomainValidationException("The SubD conversion is unsupported.", nameof(conversion))
    };

    private static RhinoSurfaceDecoration ToDecoration(SurfaceDecoration decoration) => decoration switch
    {
        SurfaceDecoration.Plain => RhinoSurfaceDecoration.Plain,
        SurfaceDecoration.Ribs => RhinoSurfaceDecoration.Ribs,
        SurfaceDecoration.Hammered => RhinoSurfaceDecoration.Hammered,
        SurfaceDecoration.RepeatingMotif => RhinoSurfaceDecoration.RepeatingMotif,
        SurfaceDecoration.CentreBoss => RhinoSurfaceDecoration.CentreBoss,
        SurfaceDecoration.Channel => RhinoSurfaceDecoration.Channel,
        SurfaceDecoration.Lattice => RhinoSurfaceDecoration.Lattice,
        SurfaceDecoration.Scaled => RhinoSurfaceDecoration.Scaled,
        SurfaceDecoration.Lettering => RhinoSurfaceDecoration.Lettering,
        _ => throw new DomainValidationException("The surface decoration is unsupported.", nameof(decoration))
    };
}
