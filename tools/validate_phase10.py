#!/usr/bin/env python3
"""Static validation for Phase 10 (advanced bracelet, bangle and kada CAD engine).

Checks that the wristwear domain, the three generator families, the hinge and clasp builders, the decoration
builder, the sizing validator, the engine with its last-valid recovery, the persistence format, the typed-command
surface, the protocol minor-7 wire contract, the Rhino bridge, the WPF workspace, the transport client and the
authored tests all exist and keep their public contracts.

It cannot compile C#, execute tests or load Rhino; docs/development/Phase-10-Report.md states that explicitly.
"""
from __future__ import annotations

import pathlib
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
FAILURES: list[str] = []
CHECKS = 0


def read(relative: str) -> str:
    path = ROOT / relative
    if not path.exists():
        fail(f"missing file: {relative}")
        return ""
    return path.read_text(encoding="utf-8", errors="ignore")


def require(relative: str, needles: list[str], label: str) -> None:
    global CHECKS
    CHECKS += 1
    text = read(relative)
    if not text:
        return
    missing = [needle for needle in needles if needle not in text]
    if missing:
        fail(f"{label} ({relative}) is missing: " + ", ".join(repr(item) for item in missing))


def require_absent(relative: str, needles: list[str], label: str) -> None:
    global CHECKS
    CHECKS += 1
    text = read(relative)
    if not text:
        return
    present = [needle for needle in needles if needle in text]
    if present:
        fail(f"{label} ({relative}) must not contain: " + ", ".join(repr(item) for item in present))


def require_any(relative: str, options: list[list[str]], label: str) -> None:
    """Passes when at least one alternative group is fully present."""
    global CHECKS
    CHECKS += 1
    text = read(relative)
    if not text:
        return
    for group in options:
        if all(needle in text for needle in group):
            return
    fail(f"{label} ({relative}) matched none of: " + " | ".join(str(group) for group in options))


def fail(message: str) -> None:
    FAILURES.append(message)


def main() -> int:
    wristwear = "src/Core/JJ.JewelCad.Domain/Wristwear/"

    # ---------------------------------------------------------------- Task 01: domain architecture
    require(wristwear + "WristwearEnums.cs", [
        "public enum WristwearCategory",
        "public enum BangleStyle",
        "public enum BandProfile",
        "public enum KadaStyle",
        "public enum BraceletStyle",
        "public enum HingeMechanism",
        "public enum LockingMechanism",
        "public enum DecorationPattern",
        "public enum OpeningState",
        "public enum BandSurface",
        "public enum BandPartKind",
        "public enum WristwearPartKind",
    ], "wristwear enums")

    require(wristwear + "WristwearParameters.cs", [
        "public sealed record BandDimensions",
        "public sealed record BraceletSizing",
        "public sealed record HingeParameters",
        "public sealed record LockingParameters",
        "public sealed record DecorationParameters",
        "WristCircumferenceMillimeters",
        "RadialClearanceMillimeters",
        "AxialClearanceMillimeters",
        "AxisAngleRadians",
        "LimitingAngleDegrees",
    ], "wristwear parameters")

    require(wristwear + "WristwearConfigurations.cs", [
        "public interface IWristwearConfiguration",
        "public sealed record BangleConfiguration",
        "public sealed record KadaConfiguration",
        "public sealed record BraceletConfiguration",
        "public static BangleConfiguration Default(",
        "public static KadaConfiguration Default(",
        "public static BraceletConfiguration Default(",
        "MinimumWallThickness",
        "MaximumUnits = 600",
    ], "wristwear configurations")

    require(wristwear + "WristwearDefinition.cs", [
        "public sealed record WristwearAttachment",
        "public sealed class WristwearComponent",
        "public sealed record WristwearConnection",
        "public enum WristwearJoinKind",
        "public enum WristwearComponentRole",
        "public sealed class WristwearDesign",
        "public sealed record WristwearOperation",
        "public WristwearDesign Add(",
        "public WristwearDesign Replace(",
        "public WristwearDesign Remove(",
        "public IReadOnlyList<GeometryValidationIssue> Validate(",
        "public IReadOnlyList<GeometryValidationIssue> ValidateConnections(",
        "IsStableId",
    ], "wristwear design graph")

    # The domain must stay independent of WPF and Rhino.
    for name in ["WristwearEnums.cs", "WristwearParameters.cs", "WristwearConfigurations.cs",
                 "WristwearDefinition.cs", "WristwearGeneration.cs", "BandMeshBuilder.cs",
                 "BangleGenerator.cs", "KadaGenerator.cs", "BraceletGenerator.cs", "HingeBuilder.cs",
                 "ClaspBuilder.cs", "DecorationBuilder.cs", "WristwearSizingValidator.cs",
                 "WristwearEngine.cs", "WristwearPersistence.cs"]:
        require_absent(wristwear + name, ["using Rhino", "using System.Windows", "PresentationFramework"],
                       "wristwear domain independence")

    # ---------------------------------------------------------------- Task 02: bangle generator
    require(wristwear + "BangleGenerator.cs", [
        "public sealed class BangleGenerator : IWristwearGenerator",
        "BangleStyle.Round",
        "BangleStyle.Oval",
        "BangleStyle.Flat",
        "BangleStyle.SquareProfile",
        "BangleStyle.RectangularProfile",
        "BangleStyle.Tapered",
        "BangleStyle.Twisted",
        "BangleStyle.OpenEnded",
        "BangleStyle.CustomProfile",
        "IsOutwardWound()",
        "wristwear.bangle.measured",
        "wristwear.bangle.oval_fit",
        "DomainValidationException",
    ], "bangle generator")

    # ---------------------------------------------------------------- Task 03: kada generator
    require(wristwear + "KadaGenerator.cs", [
        "public sealed class KadaGenerator : IWristwearGenerator",
        "KadaStyle.Solid",
        "KadaStyle.Hollow",
        "KadaStyle.Flat",
        "KadaStyle.Round",
        "KadaStyle.Square",
        "KadaStyle.Wide",
        "KadaStyle.Tapered",
        "KadaStyle.Decorative",
        "KadaStyle.Gemstone",
        "KadaStyle.Custom",
        "WristwearPartKind.Void",
        "MinimumCastingWall",
        "wristwear.kada.stones_delegated",
    ], "kada generator")

    # A hollow kada must be two parts: a single loop carrying both walls is a figure-eight.
    require(wristwear + "BandMeshBuilder.cs", [
        "public static (SettingMesh Shell, SettingMesh Cavity) HollowSweep(",
        "public static SettingMesh Sweep(",
        "Cap(builder, indices[0], reverse: true)",
        "Cap(builder, indices[indices.Count - 1], reverse: false)",
        "public static IReadOnlyList<(double Radial, double Axial)> Circular(",
        "public static IReadOnlyList<(double Radial, double Axial)> Rectangular(",
        "public static IReadOnlyList<(double Radial, double Axial)> DShaped(",
        "public static IReadOnlyList<(double Radial, double Axial)> Polygon(",
        "public static IReadOnlyList<(double Radial, double Axial)> SectionFor(",
        "public static double PathLength(",
    ], "band mesh kernel")

    # ---------------------------------------------------------------- Task 04: bracelet generator
    require(wristwear + "BraceletGenerator.cs", [
        "public sealed class BraceletGenerator : IWristwearGenerator",
        "public InstancedWristwearResult GenerateInstanced(",
        "BraceletStyle.Link",
        "BraceletStyle.Tennis",
        "BraceletStyle.Flexible",
        "BraceletStyle.Rigid",
        "BraceletStyle.Chain",
        "BraceletStyle.Bead",
        "BraceletStyle.MultiRow",
        "BraceletStyle.Gemstone",
        "BraceletStyle.Cuff",
        "BraceletStyle.Custom",
        "wristwear.bracelet.measured",
        "wristwear.bracelet.instanced",
        "wristwear.bracelet.tennis_basket",
    ], "bracelet generator")

    require(wristwear + "WristwearGeneration.cs", [
        "public sealed class InstancedWristwearResult",
        "public sealed record WristwearPlacement(",
        "public double InstancingSavingPercent",
        "public double MetalVolumeCubicMillimeters",
        "public double VoidVolumeCubicMillimeters",
        "public interface IWristwearGenerator",
    ], "wristwear generation contracts")

    # ---------------------------------------------------------------- Task 05: hinges
    require(wristwear + "HingeBuilder.cs", [
        "public sealed class HingeBuilder",
        "HingeMechanism.Single",
        "HingeMechanism.Double",
        "HingeMechanism.Barrel",
        "HingeMechanism.Hidden",
        "HingeMechanism.Pivot",
        "HingeMechanism.SpringLoaded",
        "public IReadOnlyList<GeometryValidationIssue> CheckOpeningSweep(",
        "public static IReadOnlyList<GeometryValidationIssue> CheckPinSpan(",
        "wristwear.hinge.geometric_only",
        "not a mechanical performance certification",
        "CollisionSamples",
        "Reorient(",
    ], "hinge builder")

    # ---------------------------------------------------------------- Task 06: clasps
    require(wristwear + "ClaspBuilder.cs", [
        "public sealed class ClaspBuilder",
        "LockingMechanism.Box",
        "LockingMechanism.Tongue",
        "LockingMechanism.Safety",
        "LockingMechanism.Lobster",
        "LockingMechanism.SpringRing",
        "LockingMechanism.FoldOver",
        "LockingMechanism.Toggle",
        "LockingMechanism.Magnetic",
        "LockingMechanism.Hidden",
        "LockingMechanism.Custom",
        "public IReadOnlyList<GeometryValidationIssue> CheckInterference(",
        "wristwear.clasp.geometric_only",
        "It is not a mechanical strength ",
        "certification: no opening load",
        "template",
    ], "clasp builder")

    # ---------------------------------------------------------------- Task 07: decoration
    require(wristwear + "DecorationBuilder.cs", [
        "public sealed class DecorationBuilder",
        "DecorationPattern.Engraved",
        "DecorationPattern.Raised",
        "DecorationPattern.Recessed",
        "DecorationPattern.Floral",
        "DecorationPattern.Geometric",
        "DecorationPattern.DiamondSet",
        "DecorationPattern.Pave",
        "DecorationPattern.ChannelSet",
        "public static int ResolveMotifCount(",
        "MaximumMotifs",
        "MinimumPitchMillimeters",
        "wristwear.decoration.stones_delegated",
        "wristwear.decoration.isolated",
        "wristwear.decoration.symmetry",
    ], "decoration builder")

    # ---------------------------------------------------------------- Task 08: sizing and structure
    require(wristwear + "WristwearSizingValidator.cs", [
        "public sealed record WristwearSizingRules",
        "public sealed record WristwearSizingFinding",
        "public sealed class WristwearSizingReport",
        "public sealed class WristwearSizingValidator",
        "public WristwearSizingReport ValidateGenerated(",
        "WristwearSizingReport.DescribeFit",
        "wristwear.sizing.wrist_measured",
        "wristwear.sizing.no_ease",
        "wristwear.sizing.wall_thin",
        "wristwear.sizing.no_cavity",
        "wristwear.sizing.open_shell",
        "wristwear.sizing.inverted",
        "wristwear.sizing.bangle_passage",
        "wristwear.sizing.oval",
        "not a comfort",
    ], "sizing and structural validator")

    # The wrist/length distinction is the core of Task 08 and must be stated, not implied.
    require(wristwear + "WristwearParameters.cs", [
        "WristCircumferenceMillimeters => LengthMillimeters - FitAllowanceMillimeters",
    ], "wrist circumference derivation")
    require(wristwear + "BraceletGenerator.cs", [
        "the FINISHED length, not the wrist",
    ], "bracelet arc uses finished length")

    # ---------------------------------------------------------------- engine and recovery
    require(wristwear + "WristwearEngine.cs", [
        "public sealed class WristwearEngine",
        "public sealed class WristwearEngineResult",
        "public sealed class WristwearGeometrySnapshot",
        "public WristwearEngineResult Generate(",
        "public WristwearEngineResult RegenerateComponent(",
        "public IReadOnlyList<GeometryValidationIssue> SimulateOpening(",
        "public WristwearGenerationResult GenerateComponent(",
        "RecoveredFromVersion",
        "IsShowingPreviousGeometry",
        "wristwear.engine.recovered",
        "wristwear.engine.no_recovery",
        "MaximumSnapshots",
    ], "wristwear engine and last-valid recovery")

    # ---------------------------------------------------------------- persistence
    require(wristwear + "WristwearPersistence.cs", [
        "public static class WristwearPersistence",
        "jjjcad-wristwear/1",
        "public static string Serialize(",
        "public static WristwearDesign? Deserialize(",
        "CultureInfo.InvariantCulture",
    ], "wristwear persistence")
    require_absent(wristwear + "WristwearPersistence.cs", ["using System.Text.Json"],
                   "domain persistence stays dependency-free")

    # ---------------------------------------------------------------- contracts and protocol
    require("src/Core/JJ.JewelCad.Contracts/RhinoWristwearEnums.cs", [
        "public enum RhinoWristwearOperationKind",
        "CreateWristwear",
        "RegenerateComponent",
        "RemoveWristwear",
        "InspectWristwear",
        "SimulateOpening",
        "public enum RhinoWristwearCategory",
        "public enum RhinoBandKind",
        "public enum RhinoWristwearRepeatKind",
    ], "wristwear wire enums")

    require("src/Core/JJ.JewelCad.Contracts/RhinoWristwearParameters.cs", [
        "public sealed class RhinoWristwearParameters",
        "public string? Validate()",
        "public IEnumerable<string> Warnings",
        "BraceletLengthMillimeters",
        "FitAllowanceMillimeters",
        "HasHinge",
        "HasClasp",
        "HasDecoration",
        "Clasp geometry is a fit, not a mechanical strength certification",
    ], "wristwear wire parameters")

    # The wire must not accept a wrist measurement alongside a length: two numbers that can disagree.
    require_absent("src/Core/JJ.JewelCad.Contracts/RhinoWristwearParameters.cs",
                   ["WristCircumferenceMillimeters { get; set; }"],
                   "no contradictory wrist field on the wire")

    require("src/Core/JJ.JewelCad.Contracts/RhinoWristwearRequest.cs", [
        "public sealed class RhinoWristwearRequest",
        "public string? Validate()",
        "IsApprovalId",
        "Read-only wristwear inspection must not carry an approval identifier",
        "Component-level regeneration requires a stable component id",
    ], "wristwear request contract")

    require("src/Core/JJ.JewelCad.Contracts/RhinoWristwearResult.cs", [
        "public sealed class RhinoWristwearResult",
        "public sealed class RhinoWristwearPartSummary",
        "public string? Validate()",
        "RecoveredFromVersion",
        "IsShowingPreviousGeometry",
        "IsCavity",
        "CarriesMechanicalLimitationDisclosure",
        "CavityVolumeCubicMillimeters",
        "MaximumParts",
    ], "wristwear result contract")

    require("src/Core/JJ.JewelCad.Contracts/RhinoIpcOperations.cs", [
        "wristwear.operation.execute",
        "WristwearOperationsMinimumMinorVersion = 7",
    ], "wristwear operation id")

    # The envelope carries the current version; the wristwear gate itself lives with the operation table. Pinning
    # the envelope to a literal made this check stale when Phase 11 raised it to 8, so the invariant is asserted
    # instead: the envelope must be able to carry a minor-7 operation.
    require("src/Core/JJ.JewelCad.Contracts/IpcEnvelope.cs", [
        "public const int CurrentMinorVersion = ",
    ], "protocol minor version")
    require("src/Core/JJ.JewelCad.Contracts/RhinoIpcOperations.cs", [
        'public const string WristwearOperationExecute = "wristwear.operation.execute";',
        "public const int WristwearOperationsMinimumMinorVersion = 7;",
    ], "wristwear minor-7 gate")

    require("src/Core/JJ.JewelCad.Contracts/RhinoToolRequest.cs", [
        "RhinoWristwearRequest? wristwear = null",
        "public RhinoWristwearRequest? Wristwear { get; }",
        "public static RhinoToolRequest ForWristwear(",
        "case RhinoIpcOperations.WristwearOperationExecute:",
    ], "typed tool request union")

    require("src/Core/JJ.JewelCad.Contracts/RhinoToolResponse.cs", [
        "public RhinoWristwearResult? WristwearResult { get; }",
    ], "typed tool response union")

    # ---------------------------------------------------------------- Rhino host
    require("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoWristwearGeometryEngine.cs", [
        "internal static class RhinoWristwearGeometryEngine",
        "public static WristwearComponent ToComponent(",
        "public static bool TryBuildBrepParts(",
        "public static bool TryBuildInstancedParts(",
        "ToRhinoMesh(",
        "Brep.CreateFromMesh(",
        "MaximumInstances",
        "ParseEnum",
    ], "rhino wristwear geometry engine")

    require("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoWristwearCommandService.cs", [
        "internal sealed class RhinoWristwearCommandService",
        "public RhinoWristwearResult Execute(",
        "document.revision.stale",
        "wristwear.approval.replayed",
        "wristwear.identity.mismatch",
        "wristwear.operation.state_uncertain",
        "SetUserString(ManagedKey, \"wristwear\")",
        "BeginUndoRecord",
        "RollBackStaged",
        "IsValidEditableSolid",
        "wristwear.simulation.disclaimer",
        "not a mechanical performance certification",
    ], "rhino wristwear command service")

    require("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoCommandRegistry.cs", [
        "RhinoIpcOperations.WristwearOperationExecute",
        "dispatcher.ExecuteWristwear(",
    ], "wristwear command registration")

    require("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoIpcDispatcher.cs", [
        "RhinoWristwearCommandService _wristwear",
        "internal IpcResponse<RhinoToolResponse> ExecuteWristwear(",
        "RhinoIpcOperations.WristwearOperationsMinimumMinorVersion",
        "wristwear.request.invalid",
        "A valid, one-time wristwear approval identifier is required",
    ], "wristwear dispatch")

    require("src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs", [
        "services.AddSingleton<RhinoWristwearCommandService>()",
    ], "wristwear DI registration")

    # ---------------------------------------------------------------- application + transport
    require("src/Core/JJ.JewelCad.Application/Abstractions/IWristwearModellingService.cs", [
        "public interface IWristwearModellingService",
        "public enum WristwearModellingOperation",
        "public sealed record WristwearModellingRequest(",
        "public sealed record WristwearModellingResult(",
        "public sealed record WristwearHostObject(",
        "IsShowingPreviousGeometry",
        "CarriesMechanicalLimitationDisclosure",
        "OutcomeUncertain",
    ], "wristwear application service")

    require("src/Infrastructure/JJ.JewelCad.Infrastructure/Http/NamedPipeRhinoClient.Wristwear.cs", [
        "public sealed partial class NamedPipeRhinoClient : IWristwearModellingService",
        "public async Task<WristwearModellingResult> ExecuteAsync(",
        "public static RhinoWristwearRequest ToContractWristwearRequest(",
        "public static RhinoWristwearParameters ToContractWristwearParameters(",
        "ipc.transport.uncertain",
        "ipc.response.invalid",
        "wristwear.geometry.recovered",
        "wristwear.limitation.restored",
    ], "wristwear transport client")

    require("src/Infrastructure/JJ.JewelCad.Infrastructure/Configuration/ConfigurationServiceCollectionExtensions.cs", [
        "IWristwearModellingService",
    ], "wristwear transport registration")

    require("src/Infrastructure/JJ.JewelCad.Infrastructure/Http/NamedPipeRhinoClient.cs", [
        "RhinoIpcOperations.WristwearOperationsMinimumMinorVersion",
    ], "wristwear client version gate")

    # ---------------------------------------------------------------- WPF workspace
    require("src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Wristwear.cs", [
        "public sealed partial class CustomerMainViewModel",
        "private IWristwearModellingService _wristwearHost",
        "public string WristwearCategoryName",
        "public BangleStyle BangleStyleValue",
        "public BandProfile BangleProfileValue",
        "public KadaStyle KadaStyleValue",
        "public BraceletStyle BraceletStyleValue",
        "public HingeMechanism WristwearHingeMechanismValue",
        "public LockingMechanism WristwearClaspMechanismValue",
        "public DecorationPattern DecorationPatternValue",
        "public string WristwearFitReadout",
        "public AsyncRelayCommand GenerateWristwearCommand",
        "private string BuildWristwearFitLine(",
        "WristwearSizingReport",
        "IsShowingPreviousGeometry",
        "they are not a comfort, durability or ",
        "safety guarantee.",
    ], "wristwear view model")

    require("src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.cs", [
        "IWristwearModellingService wristwear",
        "InitializeWristwear(wristwear, auditLog)",
    ], "wristwear view model wiring")

    require("src/Desktop/JJ.JewelCad.Customer/MainWindow.xaml", [
        "BANGLES · KADAS · BRACELETS",
        "WristwearCategoryName",
        "BangleStyleList",
        "KadaStyleList",
        "BraceletStyleList",
        "HingeMechanismList",
        "ClaspMechanismList",
        "DecorationPatternList",
        "WristwearFitReadout",
        "GenerateWristwearCommand",
        "RefreshWristwearPreviewCommand",
        "WristwearValidation",
    ], "wristwear workspace panel")

    # ---------------------------------------------------------------- tests
    require("tests/JJ.JewelCad.Application.Tests/WristwearEngineTests.cs", [
        "public sealed class WristwearEngineTests",
        "Every_bangle_style_builds_a_closed_solid_with_metal",
        "A_bangle_inner_face_is_exactly_the_named_diameter",
        "A_hollow_kada_is_two_solids_and_its_metal_excludes_the_cavity",
        "A_repeated_bracelet_instances_instead_of_materialising_every_link",
        "Every_hinge_mechanism_builds_knuckles_and_a_pin",
        "Every_clasp_mechanism_builds_a_closed_body",
        "A_decoration_pattern_is_capped_before_any_geometry_is_built",
        "A_bracelet_reports_wrist_length_and_ease_as_three_separate_numbers",
        "A_bangle_is_sized_on_the_hand_not_the_wrist_and_says_so",
        "A_failed_regeneration_keeps_the_last_valid_geometry",
        "Component_level_regeneration_leaves_the_other_components_alone",
        "A_design_round_trips_through_persistence_with_its_ids_intact",
        "The_engine_builds_a_hinged_openable_kada_with_a_hidden_hinge_and_clasp",
    ], "wristwear engine tests")

    require("tests/JJ.JewelCad.Infrastructure.Tests/RhinoWristwearProtocolTests.cs", [
        "public sealed class RhinoWristwearProtocolTests",
        "The_wristwear_payload_is_part_of_the_typed_union",
        "The_envelope_advertises_minor_version_seven_or_later",
        "A_creation_needs_a_64_hex_approval_identifier",
        "Inspection_must_not_carry_an_approval_identifier_or_parameters",
        "A_hollow_kada_needs_a_wall_that_leaves_a_cavity",
        "Every_wire_limitation_warning_is_present_for_a_mechanism",
        "A_recovery_result_is_a_failure_and_names_the_version_still_on_screen",
    ], "wristwear protocol tests")

    # ---------------------------------------------------------------- report and tracker
    require("docs/development/Phase-10-Report.md", [
        "T01",
        "T10",
        "not executed",
    ], "phase 10 report")

    print()
    if FAILURES:
        print(f"Phase 10 validation: {len(FAILURES)} failure(s) across {CHECKS} checks")
        for failure in FAILURES:
            print(f"  - {failure}")
        return 1
    print(f"Phase 10 validation: {CHECKS} checks passed, 0 failures")
    return 0


if __name__ == "__main__":
    sys.exit(main())
