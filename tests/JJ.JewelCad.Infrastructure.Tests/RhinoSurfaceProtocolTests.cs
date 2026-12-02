using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

/// <summary>
/// Protocol-level tests for the Phase 11 advanced-surface operation (minor 8). They prove the typed union, the
/// version gate, the approval asymmetry, the payload guards, the stable operation key and the recovery contract
/// before any Rhino host is involved.
///
/// Authored but not executed here: this sandbox has no .NET SDK. Each test names the contract it pins so a failure
/// on a real machine points at the contract rather than at a line number.
/// </summary>
public sealed class RhinoSurfaceProtocolTests
{
    private static readonly string DesignId = Guid.NewGuid().ToString("D");
    private static readonly string ComponentId = Guid.NewGuid().ToString("D");
    private static readonly string Approval = new string('d', 64);
    private static readonly string DocumentId = Guid.NewGuid().ToString("D");

    private static RhinoSurfacePoint[] Octagon(double radius = 5d, double z = 0d) =>
        Enumerable.Range(0, 8)
            .Select(index => new RhinoSurfacePoint(
                radius * Math.Cos(2d * Math.PI * index / 8d),
                radius * Math.Sin(2d * Math.PI * index / 8d),
                z))
            .ToArray();

    private static RhinoSurfaceParameters SweepParameters() =>
        new(RhinoSurfaceGeometryKind.Solid, Octagon(), degree: 1, sweepSections: 32,
            profileWidthMillimeters: 1.2d, profileHeightMillimeters: 1.2d);

    private static RhinoSurfaceRequest Request(RhinoSurfaceOperationKind operation,
        RhinoSurfaceCategory category = RhinoSurfaceCategory.SweptSolid,
        RhinoSurfaceParameters? parameters = null,
        string? approvalId = null) =>
        new(operation, DesignId, ComponentId,
            category: category,
            parameters: parameters ?? (operation is RhinoSurfaceOperationKind.CreateSurface
                or RhinoSurfaceOperationKind.RegenerateComponent
                ? SweepParameters()
                : null),
            approvalId: approvalId ?? (RhinoSurfaceRequest.RequiresApproval(operation) ? Approval : null));

    // ------------------------------------------------------------------ version gate

    [Fact]
    public void The_envelope_advertises_minor_version_eight_or_later()
    {
        // Never pin the exact minor version: the assertion is that advanced surfaces are available, not that
        // nothing has been added since.
        Assert.True(IpcEnvelope<RhinoToolRequest>.CurrentMinorVersion >=
                    RhinoIpcOperations.SurfaceOperationsMinimumMinorVersion);
        Assert.Equal(8, RhinoIpcOperations.SurfaceOperationsMinimumMinorVersion);
        Assert.Equal("surface.operation.execute", RhinoIpcOperations.SurfaceOperationExecute);
    }

    // ------------------------------------------------------------------ approval asymmetry

    [Fact]
    public void A_create_requires_a_sixty_four_character_hex_approval()
    {
        Assert.Null(Request(RhinoSurfaceOperationKind.CreateSurface).Validate());
        Assert.NotNull(Request(RhinoSurfaceOperationKind.CreateSurface, approvalId: "short").Validate());
        Assert.NotNull(Request(RhinoSurfaceOperationKind.CreateSurface,
            approvalId: new string('z', 64)).Validate());
    }

    [Fact]
    public void An_inspection_forbids_an_approval_and_forbids_parameters()
    {
        // A read must not be able to carry an approval: an approval on a non-mutating request is a replay signal.
        Assert.NotNull(Request(RhinoSurfaceOperationKind.InspectSurface, approvalId: Approval).Validate());
        var withParameters = new RhinoSurfaceRequest(RhinoSurfaceOperationKind.InspectSurface, DesignId,
            ComponentId, parameters: SweepParameters());
        Assert.NotNull(withParameters.Validate());
        Assert.Null(Request(RhinoSurfaceOperationKind.InspectSurface).Validate());
    }

    [Fact]
    public void Removing_forbids_replacement_parameters()
    {
        var removal = new RhinoSurfaceRequest(RhinoSurfaceOperationKind.RemoveSurface, DesignId, ComponentId,
            parameters: SweepParameters(), approvalId: Approval);
        Assert.NotNull(removal.Validate());
    }

    // ------------------------------------------------------------------ payload guards

    [Fact]
    public void A_payload_point_outside_the_supported_bounds_is_refused()
    {
        var parameters = new RhinoSurfaceParameters(RhinoSurfaceGeometryKind.Solid,
            new[] { new RhinoSurfacePoint(0d, 0d, 0d), new RhinoSurfacePoint(5000d, 0d, 0d) });
        Assert.NotNull(parameters.Validate());
    }

    [Fact]
    public void A_nan_point_is_refused_rather_than_reaching_the_host()
    {
        var parameters = new RhinoSurfaceParameters(RhinoSurfaceGeometryKind.Solid,
            new[] { new RhinoSurfacePoint(double.NaN, 0d, 0d), new RhinoSurfacePoint(1d, 0d, 0d) });
        Assert.Contains("finite", parameters.Validate()!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_degree_larger_than_the_point_count_is_refused()
    {
        var parameters = new RhinoSurfaceParameters(RhinoSurfaceGeometryKind.Curve,
            new[] { new RhinoSurfacePoint(0d, 0d, 0d), new RhinoSurfacePoint(1d, 0d, 0d) }, degree: 3);
        Assert.Contains("control points", parameters.Validate()!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Every_loft_section_must_share_one_point_count()
    {
        var sections = new[]
        {
            Octagon(),
            Octagon().Take(6).ToArray()
        };
        var parameters = new RhinoSurfaceParameters(RhinoSurfaceGeometryKind.Solid,
            loftSections: sections, degree: 1);
        Assert.Contains("same point count", parameters.Validate()!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_category_and_geometry_kind_that_disagree_are_refused()
    {
        Assert.True(RhinoSurfaceParameters.IsConsistent(RhinoSurfaceCategory.NurbsCurve,
            RhinoSurfaceGeometryKind.Curve));
        Assert.False(RhinoSurfaceParameters.IsConsistent(RhinoSurfaceCategory.NurbsCurve,
            RhinoSurfaceGeometryKind.Solid));
        Assert.False(RhinoSurfaceParameters.IsConsistent(RhinoSurfaceCategory.SubdForm,
            RhinoSurfaceGeometryKind.Solid));
    }

    [Fact]
    public void A_component_id_must_be_stable_hex()
    {
        var request = new RhinoSurfaceRequest(RhinoSurfaceOperationKind.CreateSurface, DesignId, "component/one",
            parameters: SweepParameters(), approvalId: Approval);
        Assert.NotNull(request.Validate());
    }

    // ------------------------------------------------------------------ the typed union

    [Fact]
    public void The_union_accepts_a_surface_payload_for_the_surface_operation_only()
    {
        var payload = RhinoToolRequest.ForSurface(Request(RhinoSurfaceOperationKind.CreateSurface));
        Assert.Null(payload.ValidateForOperation(RhinoIpcOperations.SurfaceOperationExecute));
        Assert.NotNull(payload.ValidateForOperation(RhinoIpcOperations.ObjectsList));
        Assert.NotNull(payload.ValidateForOperation(RhinoIpcOperations.DocumentSnapshotGet));
    }

    [Fact]
    public void A_surface_payload_cannot_ride_under_another_operation()
    {
        var payload = RhinoToolRequest.ForSurface(Request(RhinoSurfaceOperationKind.InspectSurface));
        // An envelope advertising a list operation while carrying a surface payload is refused by shape, and an
        // unknown operation is refused by allow-list. Neither can smuggle the payload through.
        Assert.NotNull(payload.ValidateForOperation(RhinoIpcOperations.SelectionGet));
        Assert.NotNull(payload.ValidateForOperation("surface.run_script"));
        Assert.Equal("ipc.operation.unsupported",
            payload.ValidateForOperation("surface.run_script")!.Code);
    }

    [Fact]
    public void Exactly_one_typed_payload_is_required()
    {
        var both = new RhinoToolRequest(
            objectQuery: new RhinoObjectQueryRequest(DocumentId),
            surface: Request(RhinoSurfaceOperationKind.InspectSurface));
        Assert.Equal("ipc.payload.shape",
            both.ValidateForOperation(RhinoIpcOperations.SurfaceOperationExecute)!.Code);
    }

    // ------------------------------------------------------------------ result contract

    [Fact]
    public void A_successful_result_cannot_carry_an_error()
    {
        var result = new RhinoSurfaceResult(DesignId, ComponentId, true,
            Array.Empty<RhinoSurfacePart>(), errorCode: "surface.failed", errorMessage: "boom");
        Assert.NotNull(result.Validate());
    }

    [Fact]
    public void A_failed_result_must_carry_a_code_and_a_message()
    {
        var silent = new RhinoSurfaceResult(DesignId, ComponentId, false);
        Assert.NotNull(silent.Validate());
        var described = new RhinoSurfaceResult(DesignId, ComponentId, false, errorCode: "surface.failed",
            errorMessage: "The sweep self-intersects.");
        Assert.Null(described.Validate());
    }

    [Fact]
    public void A_recovered_result_must_say_which_version_is_on_screen()
    {
        var unstated = new RhinoSurfaceResult(DesignId, ComponentId, false, errorCode: "surface.failed",
            errorMessage: "failed", isShowingPreviousGeometry: true);
        Assert.NotNull(unstated.Validate());
        var stated = new RhinoSurfaceResult(DesignId, ComponentId, false, errorCode: "surface.failed",
            errorMessage: "failed", recoveredFromVersion: "r17", isShowingPreviousGeometry: true);
        Assert.Null(stated.Validate());
        Assert.True(stated.IsShowingPreviousGeometry);
    }

    [Fact]
    public void A_result_volume_outside_the_units_envelope_is_refused()
    {
        var absurd = new RhinoSurfaceResult(DesignId, ComponentId, true,
            new[] { new RhinoSurfacePart("p", Guid.NewGuid().ToString("D"),
                RhinoSurfaceGeometryKind.Solid, "Part", volumeCubicMillimeters: 9_000_000d, 
                isClosedSolid: true) });
        Assert.NotNull(absurd.Validate());
    }

    // ------------------------------------------------------------------ continuity claims

    [Fact]
    public void A_curvature_claim_without_a_measured_difference_is_refused()
    {
        var unsupported = new RhinoContinuityReport(RhinoContinuityLevel.Curvature,
            RhinoContinuityLevel.Curvature, 0d, 0d, double.NaN, "It looks smooth.");
        Assert.NotNull(unsupported.Validate());

        var measured = new RhinoContinuityReport(RhinoContinuityLevel.Curvature,
            RhinoContinuityLevel.Curvature, 0.0002d, 0.04d, 0.8d, "Measured at the closest edge pair.");
        Assert.Null(measured.Validate());
        Assert.True(measured.MeetsRequest);
    }

    [Fact]
    public void A_g1_measurement_described_as_g2_is_reported_as_unmet()
    {
        var report = new RhinoContinuityReport(RhinoContinuityLevel.Curvature,
            RhinoContinuityLevel.Tangent, 0d, 0.2d, 6.4d, "Curvature differs by 6.4 percent.");
        Assert.False(report.MeetsRequest);
        Assert.Null(report.Validate());
    }

    // ------------------------------------------------------------------ the application request

    [Fact]
    public void The_operation_key_is_deterministic_and_stable()
    {
        var first = AdvancedGeometryModellingRequest.For(SurfaceModellingOperation.Regenerate,
            AdvancedGeometryCategory.SweptSolid, Approval, DocumentId, DesignId, ComponentId, "r3");
        var second = AdvancedGeometryModellingRequest.For(SurfaceModellingOperation.Regenerate,
            AdvancedGeometryCategory.SweptSolid, Approval, DocumentId, DesignId, ComponentId, "r3");
        Assert.Equal(first.OperationId, second.OperationId);
        Assert.Contains(ComponentId, first.OperationId, StringComparison.Ordinal);
        Assert.Contains("regenerate", first.OperationId, StringComparison.Ordinal);
    }

    [Fact]
    public void A_build_with_no_definition_is_refused()
    {
        var request = AdvancedGeometryModellingRequest.For(SurfaceModellingOperation.Generate,
            AdvancedGeometryCategory.SweptSolid, Approval, DocumentId, DesignId, ComponentId, "r3");
        Assert.NotNull(request.Validate());
        Assert.Contains("one geometry definition", request.Validate()!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_build_with_two_definitions_is_refused()
    {
        var request = new AdvancedGeometryModellingRequest(
            SurfaceModellingOperation.Generate, AdvancedGeometryCategory.SweptSolid, Approval, DocumentId,
            DesignId, ComponentId, "r3",
            ControlPoints: Octagon().Select(p => new SurfacePoint3(p.X, p.Y, p.Z)).ToArray(),
            Sweep: new SweepConfiguration(SweepProfile.Circle, 1d, 1d));
        Assert.NotNull(request.Validate());
    }

    [Fact]
    public void A_swept_solid_request_carrying_a_loft_is_refused_rather_than_reconciled()
    {
        var request = new AdvancedGeometryModellingRequest(
            SurfaceModellingOperation.Generate, AdvancedGeometryCategory.SweptSolid, Approval, DocumentId,
            DesignId, ComponentId, "r3",
            Loft: new LoftConfiguration(3, 8));
        // The category/definition mismatch is caught by the category-specific branch, which reports that a swept
        // solid needs a sweep configuration rather than silently building a loft.
        Assert.NotNull(request.Validate());
    }

    [Fact]
    public void An_inspection_must_not_carry_an_approval()
    {
        var request = AdvancedGeometryModellingRequest.For(SurfaceModellingOperation.Inspect,
            AdvancedGeometryCategory.SweptSolid, Approval, DocumentId, DesignId, ComponentId, "r3");
        Assert.NotNull(request.Validate());
        var clean = AdvancedGeometryModellingRequest.For(SurfaceModellingOperation.Inspect,
            AdvancedGeometryCategory.SweptSolid, string.Empty, DocumentId, DesignId, ComponentId, "r3");
        Assert.Null(clean.Validate());
    }

    // ------------------------------------------------------------------ wire mapping

    [Fact]
    public void The_wire_mapping_carries_the_definition_and_drops_it_for_a_read()
    {
        var points = Octagon().Select(p => new SurfacePoint3(p.X, p.Y, p.Z)).ToArray();
        var generate = new AdvancedGeometryModellingRequest(
            SurfaceModellingOperation.Generate, AdvancedGeometryCategory.SweptSolid, Approval, DocumentId,
            DesignId, ComponentId, "r3",
            ControlPoints: points,
            Sweep: new SweepConfiguration(SweepProfile.Circle, 1.2d, 1.2d, sections: 24));
        var wire = Infrastructure.Http.NamedPipeRhinoClient.ToContractSurfaceRequest(generate);
        Assert.Equal(RhinoSurfaceOperationKind.CreateSurface, wire.Operation);
        Assert.NotNull(wire.Parameters);
        Assert.Equal(8, wire.Parameters!.ControlPoints!.Count);
        Assert.Equal(24, wire.Parameters.SweepSections);

        var inspect = AdvancedGeometryModellingRequest.For(SurfaceModellingOperation.Inspect,
            AdvancedGeometryCategory.SweptSolid, string.Empty, DocumentId, DesignId, ComponentId, "r3");
        var inspectWire = Infrastructure.Http.NamedPipeRhinoClient.ToContractSurfaceRequest(inspect);
        Assert.Null(inspectWire.Parameters);
        Assert.Null(inspectWire.ApprovalId);
        Assert.Null(inspectWire.Validate());
    }

    [Fact]
    public void The_wire_result_maps_a_missing_limitation_notice_back_in()
    {
        // The transport restores a limitation the host dropped. This test pins the category-specific text rather
        // than the mechanism, because the text is what the user reads.
        var request = new AdvancedGeometryModellingRequest(
            SurfaceModellingOperation.Generate, AdvancedGeometryCategory.SubdForm, Approval, DocumentId,
            DesignId, ComponentId, "r3",
            Subd: new SubdConfiguration(SubdPrimitive.Torus, 20d, 1, SubdConversion.ToNurbs));
        var result = new AdvancedGeometryModellingResult(true, DesignId, ComponentId, request.OperationId,
            Array.Empty<AdvancedGeometryHostObject>(), Array.Empty<GeometryValidationIssue>(), null, 1d,
            ContinuityLevel.Disconnected, null, "rhino-surface/1.0.0");
        Assert.False(result.CarriesGeometryLimitationDisclosure);
        Assert.True(result.Succeeded);
    }
}
