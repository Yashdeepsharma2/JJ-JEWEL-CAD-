using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

/// <summary>
/// Protocol-level tests for the Phase 10 wristwear operation (minor 7). They prove the typed union, the version
/// gate, the approval rules, the payload guards and the recovery contract before any Rhino host is involved.
///
/// Authored but not executed here: this sandbox has no .NET SDK.
/// </summary>
public sealed class RhinoWristwearProtocolTests
{
    private static readonly string DesignId = Guid.NewGuid().ToString("D");
    private static readonly string ComponentId = Guid.NewGuid().ToString("D");
    private static readonly string Approval = new string('c', 64);
    private static readonly string DocumentId = Guid.NewGuid().ToString("D");

    private static RhinoWristwearParameters Bangle() => new()
    {
        Kind = RhinoBandKind.Bangle,
        Category = RhinoWristwearCategory.Bangle,
        Style = nameof(BangleStyle.Round),
        Profile = nameof(BandProfile.Round),
        InnerDiameterMillimeters = 65d,
        WidthMillimeters = 10d,
        ThicknessMillimeters = 4d
    };

    private static RhinoWristwearRequest Request(RhinoWristwearOperationKind operation,
        RhinoWristwearParameters? parameters = null, string? approvalId = null, string? componentId = null) =>
        new(operation, DocumentId, DesignId, componentId ?? ComponentId,
            approvalId ?? (operation == RhinoWristwearOperationKind.InspectWristwear ? null : Approval),
            parameters);

    private static void AssertValid(RhinoWristwearRequest request) =>
        Assert.Null(request.Validate());

    private static void AssertInvalid(RhinoWristwearRequest request, string because)
    {
        var error = request.Validate();
        Assert.False(string.IsNullOrWhiteSpace(error), because);
    }

    // ---------------------------------------------------------------- union and version

    [Fact]
    public void The_wristwear_payload_is_part_of_the_typed_union()
    {
        var payload = RhinoToolRequest.ForWristwear(Request(RhinoWristwearOperationKind.CreateWristwear, Bangle()));

        Assert.NotNull(payload.Wristwear);
        Assert.Null(payload.Ornament);
        Assert.Null(payload.Setting);
        Assert.Null(payload.Document);
    }

    [Fact]
    public void The_envelope_advertises_minor_version_seven_or_later()
    {
        // Never pin the exact minor version: the assertion is that wristwear is available, not that nothing has
        // been added since.
        Assert.True(IpcEnvelope<RhinoToolRequest>.CurrentMinorVersion >=
                    RhinoIpcOperations.WristwearOperationsMinimumMinorVersion);
        Assert.Equal(7, RhinoIpcOperations.WristwearOperationsMinimumMinorVersion);
    }

    [Fact]
    public void A_wristwear_request_only_validates_for_the_wristwear_operation()
    {
        var payload = RhinoToolRequest.ForWristwear(Request(RhinoWristwearOperationKind.CreateWristwear, Bangle()));

        Assert.Null(payload.ValidateForOperation(RhinoIpcOperations.WristwearOperationExecute));
        // The same payload under a different operation is a shape error, so it cannot be smuggled past a gate.
        Assert.NotNull(payload.ValidateForOperation(RhinoIpcOperations.OrnamentOperationExecute));
        Assert.NotNull(payload.ValidateForOperation(RhinoIpcOperations.DocumentSnapshotGet));
    }

    [Fact]
    public void Every_other_payload_shape_is_refused_under_the_wristwear_operation()
    {
        var ornamentToolRequest = RhinoToolRequest.ForOrnament(new RhinoOrnamentRequest(
            RhinoOrnamentOperationKind.InspectOrnament, DocumentId, DesignId, ComponentId,
            Guid.NewGuid().ToString("N"), null));

        Assert.NotNull(ornamentToolRequest.ValidateForOperation(RhinoIpcOperations.WristwearOperationExecute));
    }

    // ---------------------------------------------------------------- approval and operation rules

    [Fact]
    public void A_creation_needs_a_64_hex_approval_identifier()
    {
        AssertValid(Request(RhinoWristwearOperationKind.CreateWristwear, Bangle()));
        AssertInvalid(Request(RhinoWristwearOperationKind.CreateWristwear, Bangle(), approvalId: "short"),
            "a short approval id must be refused");
        AssertInvalid(Request(RhinoWristwearOperationKind.CreateWristwear, Bangle(),
            approvalId: new string('z', 64)), "a non-hex approval id must be refused");
    }

    [Fact]
    public void Inspection_must_not_carry_an_approval_identifier_or_parameters()
    {
        AssertValid(Request(RhinoWristwearOperationKind.InspectWristwear, parameters: null));
        AssertInvalid(Request(RhinoWristwearOperationKind.InspectWristwear, Bangle(), approvalId: Approval),
            "inspection with parameters must be refused");
        AssertInvalid(Request(RhinoWristwearOperationKind.InspectWristwear, null, approvalId: Approval),
            "inspection with an approval id must be refused");
    }

    [Fact]
    public void Removing_does_not_accept_a_parameter_payload()
    {
        AssertValid(Request(RhinoWristwearOperationKind.RemoveWristwear, parameters: null));
        AssertInvalid(Request(RhinoWristwearOperationKind.RemoveWristwear, Bangle()),
            "removal with parameters must be refused");
    }

    [Fact]
    public void Component_level_regeneration_requires_a_stable_component_identifier()
    {
        AssertValid(Request(RhinoWristwearOperationKind.RegenerateComponent, Bangle()));
        AssertInvalid(new RhinoWristwearRequest(RhinoWristwearOperationKind.RegenerateComponent, DocumentId,
            DesignId, "not-a-stable-id", Approval, Bangle()),
            "an unstable component id must be refused");
    }

    [Fact]
    public void An_unknown_operation_is_refused()
    {
        AssertInvalid(new RhinoWristwearRequest((RhinoWristwearOperationKind)99, DocumentId, DesignId,
            ComponentId, Approval, Bangle()), "an out-of-range operation must be refused");
    }

    // ---------------------------------------------------------------- payload guards

    [Theory]
    [InlineData(0d, 10d, 4d)]
    [InlineData(65d, 0.1d, 4d)]
    [InlineData(65d, 10d, 0.05d)]
    [InlineData(250d, 10d, 4d)]
    [InlineData(65d, 10d, 80d)]
    public void Implausible_band_dimensions_are_refused_on_the_wire(double inner, double width, double thickness)
    {
        var parameters = Bangle();
        parameters.InnerDiameterMillimeters = inner;
        parameters.WidthMillimeters = width;
        parameters.ThicknessMillimeters = thickness;

        Assert.False(string.IsNullOrWhiteSpace(parameters.Validate()));
    }

    [Fact]
    public void A_nan_dimension_is_refused_rather_than_reaching_geometry()
    {
        var parameters = Bangle();
        parameters.WidthMillimeters = double.NaN;
        Assert.NotNull(parameters.Validate());
    }

    [Fact]
    public void A_hollow_kada_needs_a_wall_that_leaves_a_cavity()
    {
        var parameters = Bangle();
        parameters.Kind = RhinoBandKind.Kada;
        parameters.Category = RhinoWristwearCategory.Kada;
        parameters.Style = nameof(KadaStyle.Hollow);
        parameters.ThicknessMillimeters = 6d;
        parameters.WallThicknessMillimeters = 1.6d;
        Assert.Null(parameters.Validate());

        parameters.WallThicknessMillimeters = 0.5d;
        Assert.NotNull(parameters.Validate());

        parameters.WallThicknessMillimeters = 3.5d;
        Assert.NotNull(parameters.Validate());
    }

    [Fact]
    public void A_bracelet_allowance_cannot_consume_the_whole_length()
    {
        var parameters = Bangle();
        parameters.Kind = RhinoBandKind.Bracelet;
        parameters.Category = RhinoWristwearCategory.Bracelet;
        parameters.Style = nameof(BraceletStyle.Link);
        parameters.BraceletLengthMillimeters = 180d;
        parameters.FitAllowanceMillimeters = 12d;
        Assert.Null(parameters.Validate());

        parameters.FitAllowanceMillimeters = 180d;
        Assert.NotNull(parameters.Validate());
    }

    [Fact]
    public void A_hinge_knuckle_must_fit_its_band_and_clear_its_pin()
    {
        var parameters = Bangle();
        parameters.HasHinge = true;
        parameters.HingeMechanism = nameof(HingeMechanism.Barrel);
        parameters.ThicknessMillimeters = 6d;
        parameters.KnuckleDiameterMillimeters = 3.2d;
        parameters.PinDiameterMillimeters = 1.4d;
        Assert.Null(parameters.Validate());

        // A knuckle as thick as the band would protrude through both faces.
        parameters.KnuckleDiameterMillimeters = 6d;
        Assert.NotNull(parameters.Validate());

        parameters.KnuckleDiameterMillimeters = 3.2d;
        parameters.PinDiameterMillimeters = 3.1d;
        Assert.NotNull(parameters.Validate());
    }

    [Fact]
    public void A_custom_profile_selected_without_an_outline_is_refused()
    {
        var parameters = Bangle();
        parameters.Profile = nameof(BandProfile.Custom);
        Assert.NotNull(parameters.Validate());

        parameters.CustomProfile = new[] { new[] { -1d, -1d }, new[] { 1d, -1d }, new[] { 1d, 1d } };
        Assert.Null(parameters.Validate());

        parameters.CustomProfile = new[] { new[] { -1d, -1d }, new[] { 1d, -1d } };
        Assert.NotNull(parameters.Validate());
    }

    [Fact]
    public void A_stone_must_be_narrower_than_the_band_and_a_setting_must_accompany_it()
    {
        var parameters = Bangle();
        parameters.StoneCount = 4;
        parameters.StoneDiameterMillimeters = 4d;
        Assert.Null(parameters.Validate());

        parameters.StoneDiameterMillimeters = 12d;
        Assert.NotNull(parameters.Validate());

        parameters.StoneDiameterMillimeters = 4d;
        parameters.GemstoneId = Guid.NewGuid().ToString("N");
        Assert.NotNull(parameters.Validate());
        parameters.SettingId = Guid.NewGuid().ToString("N");
        Assert.Null(parameters.Validate());
    }

    [Fact]
    public void Decoration_cannot_cut_more_than_half_way_through_the_band()
    {
        var parameters = Bangle();
        parameters.HasDecoration = true;
        parameters.DecorationDepthMillimeters = 0.4d;
        Assert.Null(parameters.Validate());

        parameters.DecorationDepthMillimeters = 3d;
        Assert.NotNull(parameters.Validate());
    }

    // ---------------------------------------------------------------- result contract

    [Fact]
    public void A_successful_result_must_not_carry_errors_or_a_failure_code()
    {
        var part = new RhinoWristwearPartSummary("band", "Band", Guid.NewGuid().ToString("D"), 2675d, true, false);
        var result = new RhinoWristwearResult(true, DesignId, ComponentId, 3, null, new[] { part },
            Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(), 1, 2675d, 0d, "test/1.0.0");
        Assert.Null(result.Validate());

        var withError = new RhinoWristwearResult(true, DesignId, ComponentId, 3, null, new[] { part },
            new[] { "something failed" }, Array.Empty<string>(), Array.Empty<string>(), 1, 2675d, 0d,
            "test/1.0.0");
        Assert.NotNull(withError.Validate());
    }

    [Fact]
    public void A_failed_result_must_carry_a_failure_code()
    {
        var result = new RhinoWristwearResult(false, DesignId, ComponentId, 0, null,
            Array.Empty<RhinoWristwearPartSummary>(), new[] { "failed" }, Array.Empty<string>(),
            Array.Empty<string>(), 0, 0d, 0d, "test/1.0.0");
        Assert.NotNull(result.Validate());
    }

    [Fact]
    public void A_successful_result_must_contain_metal_and_not_only_a_cavity()
    {
        var cavity = new RhinoWristwearPartSummary("cavity", "Void", Guid.NewGuid().ToString("D"), 13227d,
            true, true);
        var onlyCavity = new RhinoWristwearResult(true, DesignId, ComponentId, 1, null, new[] { cavity },
            Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(), 1, 0d, 13227d, "test/1.0.0");

        Assert.NotNull(onlyCavity.Validate());
    }

    [Fact]
    public void A_recovery_result_is_a_failure_and_names_the_version_still_on_screen()
    {
        var result = new RhinoWristwearResult(false, DesignId, ComponentId, 4, "wristwear.engine.recovered",
            Array.Empty<RhinoWristwearPartSummary>(), new[] { "cavity too large" }, Array.Empty<string>(),
            Array.Empty<string>(), 0, 32000d, 0d, "test/1.0.0", "wristwear.engine/1.0.0#2");

        Assert.Null(result.Validate());
        Assert.True(result.IsShowingPreviousGeometry);
        Assert.Equal("wristwear.engine/1.0.0#2", result.RecoveredFromVersion);
    }

    [Fact]
    public void The_limitation_disclosure_is_detected_on_a_result()
    {
        var disclosed = new RhinoWristwearResult(true, DesignId, ComponentId, 1, null,
            new[] { new RhinoWristwearPartSummary("band", "Band", Guid.NewGuid().ToString("D"), 100d, true, false) },
            Array.Empty<string>(),
            new[] { "wristwear.hinge.geometric_only: Hinge motion is simulated geometrically. It is not a mechanical performance certification." },
            Array.Empty<string>(), 1, 100d, 0d, "test/1.0.0");
        Assert.True(disclosed.CarriesMechanicalLimitationDisclosure);
    }

    // ---------------------------------------------------------------- transport mapping

    [Fact]
    public void A_domain_kada_maps_to_a_hollow_wire_payload_with_its_wall()
    {
        var kada = new WristwearComponent(ComponentId, "hollow kada", WristwearComponentRole.Band,
            new KadaConfiguration(KadaStyle.Hollow, new BandDimensions(60d, 26d, 6d), BandProfile.Rectangular,
                1.6d, true));
        var wire = NamedPipeRhinoClient.ToContractWristwearParameters(kada);

        Assert.Equal(RhinoBandKind.Kada, wire.Kind);
        Assert.Equal(RhinoWristwearCategory.Kada, wire.Category);
        Assert.Equal(nameof(KadaStyle.Hollow), wire.Style);
        Assert.Equal(1.6d, wire.WallThicknessMillimeters, 6);
        Assert.Null(wire.Validate());
    }

    [Fact]
    public void A_domain_bracelet_keeps_length_and_allowance_apart_on_the_wire()
    {
        var bracelet = new WristwearComponent(ComponentId, "link bracelet", WristwearComponentRole.Band,
            new BraceletConfiguration(BraceletStyle.Link, new BraceletSizing(180d, 12d, 8d), 5d, 3d, 1.2d, 4.2d));
        var wire = NamedPipeRhinoClient.ToContractWristwearParameters(bracelet);

        // The wire carries length and allowance, never a wrist measurement: the host derives the wrist the same
        // way the domain does, so the two can never disagree.
        Assert.Equal(180d, wire.BraceletLengthMillimeters, 6);
        Assert.Equal(12d, wire.FitAllowanceMillimeters, 6);
        Assert.Null(wire.Validate());
    }

    [Fact]
    public void Inspection_and_removal_requests_carry_no_parameters()
    {
        var component = new WristwearComponent(ComponentId, "bangle", WristwearComponentRole.Band,
            new BangleConfiguration(BangleStyle.Round, new BandDimensions(65d, 10d, 4d), BandProfile.Round));

        var inspect = NamedPipeRhinoClient.ToContractWristwearRequest(
            WristwearModellingRequest.For(
                WristwearModellingOperation.Inspect, component, Approval,
                DocumentId, DesignId, "7"));
        var remove = NamedPipeRhinoClient.ToContractWristwearRequest(
            WristwearModellingRequest.For(
                WristwearModellingOperation.Remove, component, Approval,
                DocumentId, DesignId, "7"));

        Assert.Equal(RhinoWristwearOperationKind.InspectWristwear, inspect.Operation);
        Assert.Null(inspect.Parameters);
        Assert.Null(inspect.ApprovalId);
        Assert.Null(remove.Parameters);
        Assert.Null(inspect.Validate());
        Assert.Null(remove.Validate());
    }

    [Fact]
    public void A_domain_hinge_maps_to_the_wire_with_its_clearance_and_axis()
    {
        var hinge = new WristwearComponent(ComponentId, "hidden hinge", WristwearComponentRole.Hinge,
            new HingeParameters(HingeMechanism.Hidden, 3.2d, 5d, 1.4d, 3, 30d, 0.05d, 0.1d, 1.2d, 25d));
        var wire = NamedPipeRhinoClient.ToContractWristwearParameters(hinge);

        Assert.Equal(RhinoBandKind.Hinge, wire.Kind);
        Assert.True(wire.HasHinge);
        Assert.Equal("Hidden", wire.HingeMechanism);
        Assert.Equal(0.1d, wire.AxialClearanceMillimeters, 6);
        Assert.Equal(1.2d, wire.AxisAngleRadians, 6);
        Assert.Null(wire.Validate());
    }

    [Fact]
    public void Every_wire_limitation_warning_is_present_for_a_mechanism()
    {
        var parameters = Bangle();
        parameters.HasHinge = true;
        parameters.HingeMechanism = nameof(HingeMechanism.SpringLoaded);
        parameters.ThicknessMillimeters = 6d;
        parameters.HasClasp = true;
        parameters.ClaspMechanism = nameof(LockingMechanism.Magnetic);

        var warnings = parameters.Warnings.ToArray();
        Assert.Contains(warnings, warning => warning.Contains("Clasp geometry is a fit",
            StringComparison.OrdinalIgnoreCase));
        Assert.Contains(warnings, warning => warning.Contains("Hinge motion is simulated",
            StringComparison.OrdinalIgnoreCase));
        Assert.Contains(warnings, warning => warning.Contains("spring-loaded",
            StringComparison.OrdinalIgnoreCase));
        Assert.Contains(warnings, warning => warning.Contains("magnetic", StringComparison.OrdinalIgnoreCase));
    }
}
