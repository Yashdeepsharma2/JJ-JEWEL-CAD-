#!/usr/bin/env python3
"""Static validation for Phase 08 (advanced gemstone setting engine).

Checks that the setting domain module, the five generator families, the seat engine, the component manager,
the typed protocol minor-5 surface, the Rhino bridge, the WPF workspace and the authored tests all exist and keep
their required public contracts. It cannot compile C# or execute tests; the Phase 08 report states that explicitly.
"""
from __future__ import annotations

import pathlib
import re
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


def require_min_minor_version(relative: str, minimum: int, label: str) -> None:
    """Asserts the protocol minor version is at least `minimum`, never that it is exactly a value.

    A phase validator that pins the current minor version fails the moment a later phase legitimately adds one,
    which makes the whole suite red for the wrong reason. The contract is a floor.
    """
    global CHECKS
    CHECKS += 1
    text = read(relative)
    if not text:
        return
    match = re.search(r"CurrentMinorVersion\s*=\s*(\d+)\s*;", text)
    if match is None:
        fail(f"{label} ({relative}) does not declare CurrentMinorVersion")
        return
    value = int(match.group(1))
    if value < minimum:
        fail(f"{label} ({relative}) declares CurrentMinorVersion {value}, expected at least {minimum}")


def fail(message: str) -> None:
    FAILURES.append(message)


def main() -> int:
    settings = "src/Core/JJ.JewelCad.Domain/Settings/"

    # --- Task 01: domain module -------------------------------------------------------------
    require(settings + "SettingEnums.cs", [
        "public enum SettingCategory", "public enum ProngStyle", "public enum ProngTipShape",
        "public enum ProngBaseShape", "public enum BezelStyle", "public enum ChannelStyle",
        "public enum PaveStyle", "public enum AdvancedSettingStyle", "public enum SettingPartKind",
        "public enum StoneSeatMode"], "setting enums")
    require(settings + "SettingDimensionParameters.cs", [
        "public sealed record SettingDimensions", "public double WallThickness", "public double EffectiveGap",
        "public sealed record ProngDimensions", "public sealed record StoneSeatParameters",
        "public static StoneSeatParameters DefaultFor(StoneSeatMode mode)"], "dimension parameters")
    require(settings + "SettingStoneReference.cs", [
        "public sealed record SettingStoneReference", "public static SettingStoneReference FromGemstone(GemstoneDefinition definition)",
        "public string StoneSignature", "public string? DiffersFrom(SettingStoneReference other)",
        "public SettingStoneReference At(double x, double y)"], "stone reference")
    require(settings + "SettingConfigurations.cs", [
        "public interface ISettingConfiguration", "public sealed record ProngSettingConfiguration",
        "public sealed record BezelSettingConfiguration", "public sealed record ChannelSettingConfiguration",
        "public sealed record PaveSettingConfiguration", "public sealed record AdvancedSettingConfiguration"],
        "setting configurations")
    require(settings + "SettingDefinition.cs", [
        "public sealed record SettingDefinition", "public static SettingDefinition Create(",
        "public SettingDefinition AsTemplate(string name)", "public SettingDefinition Instantiate(",
        "public SettingDefinition WithConfiguration(", "public SettingDefinition MarkGenerated()",
        "public int GeneratedRevision", "public bool IsGeometryOutdated", "SettingDefinition Restore("],
        "setting definition")
    require(settings + "SettingGenerationResult.cs", [
        "public sealed class SettingGenerationResult", "public sealed record SettingRegenerationOutcome",
        "bool PreviousModelPreserved", "public bool IsRecoverableFailure", "public string Summary"], "generation result")
    require(settings + "ISettingGenerator.cs", [
        "public interface ISettingGenerator", "public interface ISettingEngine",
        "SettingGenerationResult? LastValidResult(string settingId)"], "generator interfaces")

    # --- Task 02-06: the five generator families ---------------------------------------------
    require(settings + "ProngSettingGenerator.cs", [
        "public sealed class ProngSettingGenerator : ISettingGenerator", "ProngStyle.Double", "ProngStyle.Shared",
        "ProngStyle.V", "CheckProngSpacing", "setting.prong.collision"], "prong generator")
    require(settings + "BezelSettingGenerator.cs", [
        "public sealed class BezelSettingGenerator : ISettingGenerator", "BezelStyle.Half", "BezelStyle.Partial", "IsOpenStyle", "DefaultArcDegrees",
        "BezelStyle.Open", "DecorativeMilgrain", "SettingOutlineSampler", "setting.bezel.interference"],
        "bezel generator")
    require(settings + "ChannelSettingGenerator.cs", [
        "public sealed class ChannelSettingGenerator : ISettingGenerator", "ChannelStyle.Curved",
        "BuildCurvedChannel", "RadialEndCap", "setting.channel.collision", "ChannelStoneRun"],
        "channel generator")
    require(settings + "ChannelStoneRun.cs", [
        "public static IReadOnlyList<ChannelStonePosition> Straight(", "public static IReadOnlyList<ChannelStonePosition> Curved("],
        "channel stone run")
    require(settings + "PaveSettingGenerator.cs", [
        "public sealed class PaveSettingGenerator : ISettingGenerator", "PaveStyle.BrightCut", "PaveStyle.French",
        "PaveStyle.Micro", "PaveStyle.MultiRow", "IsMicroStyle", "ImpliedRows", "BuildCurvedPlate", "BuildSharedProngs"], "pave generator")
    require(settings + "PaveFieldLayout.cs", [
        "public static IReadOnlyList<PaveStonePosition> Build(", "public static IReadOnlyList<PaveBeadPosition> BuildBeads(",
        "public static IReadOnlyList<GeometryValidationIssue> CheckStoneCollisions(",
        "public static IReadOnlyList<GeometryValidationIssue> CheckBeadClearance("], "pave layout")
    require(settings + "AdvancedSettingGenerator.cs", [
        "public sealed class AdvancedSettingGenerator : ISettingGenerator", "AdvancedSettingStyle.Tension",
        "AdvancedSettingStyle.Gypsy", "AdvancedSettingStyle.Cluster", "AdvancedSettingStyle.PegHead"],
        "advanced generator")
    require(settings + "TensionLimits.cs", [
        "no structural", "interference", "public static IReadOnlyList<GeometryValidationIssue> Report("],
        "tension limits")

    # --- Task 07: seat / cutout / clearance engine -------------------------------------------
    require(settings + "StoneSeatEngine.cs", [
        "public static class StoneSeatEngine", "public sealed record SeatAnalysis", "public sealed record SeatBearing",
        "public static SeatAnalysis Analyse(", "setting.seat.interference", "setting.seat.bearing_area",
        "public static IReadOnlyList<SettingPart> BuildSeatGeometry("], "seat engine")
    require(settings + "StoneEnvelope.cs", [
        "public sealed class StoneEnvelope", "public double SignedClearance(double x, double y, double z)",
        "SegmentDistance", "IsInsideMeridian"], "stone envelope")
    require(settings + "SettingPlacement.cs", [
        "public static double ProngRadialPosition(", "public static double WallRadialPosition(",
        "public static ClearanceReport MeasureBelowGirdleClearance("], "placement rules")
    require(settings + "OutlineGeometry.cs", [
        "public static double SignedArea(", "public static double RadiusAt(", "public static bool Contains(",
        "public static IReadOnlyList<OutlinePoint> Offset(", "public static (double Minimum, double Maximum) Radii("],
        "outline geometry")

    # --- Task 08: component management --------------------------------------------------------
    require(settings + "SettingComponentManager.cs", [
        "public sealed class SettingComponentManager", "public IReadOnlyList<SettingDefinition> ForGemstone(",
        "public IReadOnlyList<SettingDefinition> ForComponent(", "public SettingRegenerationOutcome Regenerate(",
        "public IReadOnlyList<SettingRegenerationOutcome> RegenerateForStone(",
        "public bool Undo(out string message)", "public IReadOnlyList<SettingSnapshot> Save()",
        "public IReadOnlyList<GeometryValidationIssue> Restore(", "public SettingOperationOutcome CreateTemplate(",
        "public SettingOperationOutcome Instantiate("], "component manager")
    require(settings + "SettingPersistence.cs", [
        "public static class SettingPersistence", "public const string Header = \"jjjcad-setting/1\"",
        "public static string Serialize(SettingDefinition definition)",
        "public static SettingDefinition? Deserialize(string payload)"], "persistence")
    require(settings + "SettingEngine.cs", [
        "public sealed class SettingEngine : ISettingEngine", "public static SettingEngine CreateDefault()",
        "SettingRegenerationOutcome.Failed", "public SettingDefinition? LastValidDefinition(string settingId)"],
        "setting engine")

    # --- geometry primitives --------------------------------------------------------------
    require(settings + "SettingMesh.cs", [
        "public sealed class SettingMesh", "public bool IsClosedManifold()", "public bool HasNoDegenerateTriangles()",
        "public double VolumeCubicMillimeters()", "public sealed record SettingPart"], "setting mesh")
    require(settings + "SettingMeshPrimitives.cs", [
        "public static class SettingMeshPrimitives", "public static SettingMesh Loft(", "public static SettingMesh Revolve(",
        "public static SettingMesh AnnulusPrism(", "public static SettingMesh Extrude(", "public static SettingMesh Prong(",
        "public static SettingMesh Bead(", "public static SettingMesh TorusArc("], "mesh primitives")

    # --- application layer ------------------------------------------------------------------
    require("src/Core/JJ.JewelCad.Application/Abstractions/ISettingModellingService.cs", [
        "public interface ISettingModellingService", "public enum SettingModellingOperation",
        "public sealed record SettingModellingRequest", "public sealed record SettingModellingResult",
        "public sealed record SettingHostObject", "public static class SettingModellingRequests"],
        "setting modelling abstraction")
    require("src/Core/JJ.JewelCad.Application/Services/SettingDesignService.cs", [
        "public sealed class SettingDesignService", "public SettingDesignOutcome Create(",
        "public SettingDesignOutcome Edit(", "public SettingDesignOutcome Retarget(",
        "public async Task<SettingDesignOutcome> GenerateInRhinoAsync("], "setting design service")

    # --- protocol minor 5 -------------------------------------------------------------------
    # Phase 09 lifted the minor version to 6; assert the declaration exists rather than pinning a number.
    # Never pin the exact minor version: this validator asserts that the setting feature exists at minor 5 or
    # later, not that no phase has bumped the protocol since. Pinning it here is what broke when Phase 10 added
    # minor 7, and a phase validator that fails on a later phase's progress is testing the wrong thing.
    require_min_minor_version("src/Core/JJ.JewelCad.Contracts/IpcEnvelope.cs", 5,
            "protocol minor version")
    require("src/Core/JJ.JewelCad.Contracts/RhinoIpcOperations.cs", [
        "SettingOperationExecute = \"setting.operation.execute\"", "SettingOperationsMinimumMinorVersion = 5"],
        "setting operation registration")
    require("src/Core/JJ.JewelCad.Contracts/RhinoSettingEnums.cs", [
        "public enum RhinoSettingOperationKind", "public enum RhinoSettingCategory", "public enum RhinoSettingPaveStyle",
        "public sealed class RhinoSettingStoneSnapshot"], "setting wire enums")
    require("src/Core/JJ.JewelCad.Contracts/RhinoSettingParameters.cs", [
        "public sealed class RhinoSettingParameters", "public sealed class RhinoProngSettingParameters",
        "public sealed class RhinoBezelSettingParameters", "public sealed class RhinoChannelSettingParameters",
        "public sealed class RhinoPaveSettingParameters", "public sealed class RhinoAdvancedSettingParameters",
        "exactly one family configuration block"], "setting parameters")
    require("src/Core/JJ.JewelCad.Contracts/RhinoSettingRequest.cs", [
        "public sealed class RhinoSettingRequest", "public string? Validate()", "IsStableId"],
        "setting request")
    require("src/Core/JJ.JewelCad.Contracts/RhinoSettingResult.cs", [
        "public sealed class RhinoSettingResult", "public sealed class RhinoSettingPartSummary", "no structural"],
        "setting result")
    require("src/Core/JJ.JewelCad.Contracts/RhinoToolRequest.cs", [
        "RhinoSettingRequest? setting = null", "public RhinoSettingRequest? Setting { get; }",
        "RhinoToolRequest ForSetting(RhinoSettingRequest setting)", "RhinoIpcOperations.SettingOperationExecute"],
        "tool request union")
    require("src/Core/JJ.JewelCad.Contracts/RhinoToolResponse.cs", ["RhinoSettingResult? SettingResult"],
            "tool response union")

    # --- Rhino host bridge ------------------------------------------------------------------
    require("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoSettingGeometryEngine.cs", [
        "internal static class RhinoSettingGeometryEngine", "public static SettingDefinition ToDefinition(",
        "public static bool TryBuildBrepParts(", "Brep.CreateFromMesh(mesh, false)"], "rhino setting engine")
    require("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoSettingCommandService.cs", [
        "internal sealed class RhinoSettingCommandService", "public RhinoSettingResult Execute(",
        "JJ.JewelCad.SettingId", "JJ.JewelCad.GemstoneId", "BeginUndoRecord", "approval.already_used",
        "setting.regeneration.replace_failed", "setting.operation.state_uncertain"], "rhino setting service")
    require("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoIpcDispatcher.cs", [
        "RhinoSettingCommandService _setting", "ExecuteSetting(", "SettingOperationsMinimumMinorVersion",
        "one-time setting approval identifier"], "rhino dispatcher")
    require("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoCommandRegistry.cs", ["RhinoIpcOperations.SettingOperationExecute"],
            "rhino command registry")
    require("src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs", ["RhinoSettingCommandService"],
            "plugin registration")

    # --- infrastructure transport -----------------------------------------------------------
    require("src/Infrastructure/JJ.JewelCad.Infrastructure/Http/NamedPipeRhinoClient.Setting.cs", [
        "ISettingModellingService", "ToContractSettingParameters", "RhinoSettingParameters",
        "RhinoIpcOperations.SettingOperationExecute"], "setting transport")
    require("src/Infrastructure/JJ.JewelCad.Infrastructure/Http/NamedPipeRhinoClient.cs", [
        "public sealed partial class NamedPipeRhinoClient", "ISettingModellingService"], "client declaration")
    require("src/Infrastructure/JJ.JewelCad.Infrastructure/Configuration/ConfigurationServiceCollectionExtensions.cs", [
        "ISettingModellingService", "SettingDesignService"], "setting DI registration")

    # --- tests ------------------------------------------------------------------------------
    require("tests/JJ.JewelCad.Application.Tests/SettingEngineTests.cs", [
        "ProngSetting_ProducesClosedManifoldParts_AndPassesClearance", "BezelStyles_ProduceClosedWalls",
        "ChannelStyles_ProduceWallsAndFloor", "PaveField_ProducesStonesSeatsAndRealBeadGeometry",
        "TensionSetting_ReportsItsStructuralLimits", "FailedRegeneration_PreservesTheLastValidModel",
        "ComponentManager_UndoRestoresThePreviousDefinition", "SettingDefinitions_RoundTripThroughPersistence"],
        "engine tests")
    require("tests/JJ.JewelCad.Infrastructure.Tests/RhinoSettingProtocolTests.cs", [
        "MinorVersion_IsFiveAndTheSettingOperationIsRegistered", "SettingPayload_RejectsATwoBlockFamilyUnion",
        "TensionResult_WithoutAStructuralNotice_IsRejectedByTheClientSideValidator"], "protocol tests")

    # --- forbidden regressions --------------------------------------------------------------
    require("src/Core/JJ.JewelCad.Contracts/RhinoGemstoneParameters.cs", [
        "public sealed class RhinoGemstoneParameters", "double diameter", "RhinoStoneCutKind cut"],
        "phase 06 gemstone DTO intact")
    require("src/Core/JJ.JewelCad.Contracts/RhinoGemstoneDefinitionParameters.cs", [
        "public sealed class RhinoGemstoneDefinitionParameters"], "phase 07 payload intact")

    report = ROOT / "docs/development/Phase-08-Report.md"
    if not report.exists():
        fail("missing docs/development/Phase-08-Report.md")

    if FAILURES:
        print(f"FAIL: {len(FAILURES)} Phase 08 problem(s) across {CHECKS} checks")
        for failure in FAILURES:
            print(f"  - {failure}")
        return 1
    print(f"PASS: Phase 08 setting engine static checks ({CHECKS} file contracts)")
    print("NOTE: this validates source inventory and public contracts only; it does not compile C#, run tests, or load Rhino")
    return 0


if __name__ == "__main__":
    sys.exit(main())
