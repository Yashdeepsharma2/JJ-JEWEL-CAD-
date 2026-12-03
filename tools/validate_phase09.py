#!/usr/bin/env python3
"""Static validation for Phase 09 (advanced earrings, pendants and necklace CAD engine).

Checks that the ornament domain, the three generator families, the pair and component system, the clasp and
repetition engines, the template library, the typed-command surface, the protocol minor-6 wire contract, the Rhino
bridge, the WPF workspaces, the transport client and the authored tests all exist and keep their public contracts.

It cannot compile C#, execute tests or load Rhino; docs/development/Phase-09-Report.md states that explicitly.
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
    ornaments = "src/Core/JJ.JewelCad.Domain/Ornaments/"

    # ---------------------------------------------------------------- Task 01: domain architecture
    require(ornaments + "OrnamentEnums.cs", [
        "public enum OrnamentCategory", "public enum EarringStyle", "public enum EarringBackStyle",
        "public enum PendantStyle", "public enum NecklaceStyle", "public enum ClaspStyle",
        "public enum OrnamentSide", "public enum OrnamentComponentRole", "public enum OrnamentPartKind",
        "public enum StoneSeatShape"], "ornament enums")
    require(ornaments + "OrnamentEnums.cs", [
        "Stud", "Drop", "Dangle", "Hoop", "Huggie", "Jhumka", "Chandelier", "Cluster", "EarCuff", "Custom"],
        "ten earring styles")
    require(ornaments + "OrnamentEnums.cs", [
        "Solitaire", "Halo", "Initial", "Name", "ReligiousSymbol", "Geometric", "Floral", "PhotoLocket",
        "HeartLocket"], "ten pendant styles")
    require(ornaments + "OrnamentEnums.cs", [
        "Cable", "Box", "Rope", "Snake", "Curb", "Figaro", "Ball", "LinkChain", "BeadNecklace"],
        "nine chain styles")
    require(ornaments + "OrnamentEnums.cs", [
        "SpringRing", "Lobster", "Toggle", "Magnetic", "Hook", "JumpRing", "Bail", "EndCap"],
        "clasp and connector styles")
    require(ornaments + "OrnamentEnums.cs", [
        "ScrewBack", "PushBack", "Butterfly", "LeverBack", "HoopHinge", "PaddleBack"],
        "earring back fittings")

    require(ornaments + "OrnamentConfigurations.cs", [
        "public interface IOrnamentConfiguration", "public sealed record OrnamentDimensions",
        "public sealed record EarringConfiguration", "public sealed record PendantConfiguration",
        "public sealed record NecklaceConfiguration", "public sealed record ConnectorConfiguration",
        "IReadOnlyList<GeometryValidationIssue> Validate()", "StoneAspectRatio"],
        "ornament configurations",)

    require(ornaments + "OrnamentAttachment.cs", [
        "AttachmentPoint"], "attachment points")
    require(ornaments + "OrnamentDefinition.cs", [
        "public sealed class OrnamentComponent", "public sealed class OrnamentDesign",
        "IsStableId", "MirrorAs", "WithConfiguration", "ValidateConnections", "Connect(",
        "public IReadOnlyList<OrnamentOperation> History", "record OrnamentOperation"],
        "design and component graph")
    require(ornaments + "OrnamentGeneration.cs", [
        "public sealed record OrnamentPart", "public sealed class OrnamentGenerationResult",
        "public bool IsValid", "MetalVolumeCubicMillimeters", "public string Summary",
        "public interface IOrnamentGenerator", "public interface IOrnamentEngine",
        "public sealed record OrnamentPlacement", "public sealed record OrnamentInstance"],
        "generation contracts")

    # ---------------------------------------------------------------- Task 02: earring generator
    earrings = ornaments + "EarringGenerator.cs"
    require(earrings, [
        "public sealed class EarringGenerator", "OrnamentCategory.Earring"],
        "earring generator")
    require_any(earrings, [
        ["EarringStyle.Jhumka"], ["EarringStyle.Chandelier"], ["EarringStyle.Hoop"],
        ["EarringStyle.EarCuff"]], "earring styles are handled individually")
    require(earrings, ["EarringBackStyle.ScrewBack", "EarringBackStyle.LeverBack"],
            "back fittings are modelled")
    require(earrings, ["OrnamentSide.Right"], "the right earring is mirrored")

    # ---------------------------------------------------------------- Task 03: components and pairs
    manager = ornaments + "OrnamentComponentManager.cs"
    require(manager, [
        "public sealed class OrnamentComponentManager", "public OrnamentComponentOutcome Add(",
        "public OrnamentComponentOutcome Edit(", "public OrnamentComponentOutcome Remove(",
        "Connect(OrnamentConnection", "CreatePair", "Regenerate",
        "RegenerateAll", "public bool Undo()", "PreviousModelPreserved", "MaximumUndoDepth"],
        "component manager and pairs")
    require(manager, ["Loa", "Add(", "Replace("], "component replacement")
    require_any(manager, [["RestoreTemplates"], ["InstantiateTemplate"], ["SaveTemplate"]],
                "template integration")

    # ---------------------------------------------------------------- Task 04: pendant and locket
    pendant = ornaments + "PendantGenerator.cs"
    require(pendant, ["public sealed class PendantGenerator", "PendantStyle.HeartLocket",
                      "PendantStyle.PhotoLocket", "Bezel", "OrnamentPendantText"],
            "pendant and locket generator")
    require(pendant, ["CavityDepthMillimeters", "cavity"], "a locket cavity is real")
    require(pendant, ["OrnamentPartKind.Bail"], "the bail is modelled")
    require(pendant, ["EllipticAnnulus", "Annulus"], "stone seats follow the requested outline")

    # ---------------------------------------------------------------- Task 05: necklace engine
    necklace = ornaments + "NecklaceGenerator.cs"
    require(necklace, ["public sealed class NecklaceGenerator", "GenerateInstanced",
                       "InstancedOrnamentGenerationResult", "SourceParts", "Placements",
                       "SourceTriangleCount", "MaterialisedTriangleCount"],
            "necklace engine and instancing")
    require(ornaments + "OrnamentMeshPrimitives.cs", [
        "public static SettingMesh Torus(", "public static SettingMesh Sweep(",
        "public static SettingMesh Annulus(", "public static SettingMesh EllipticAnnulus(",
        "public static SettingMesh Sphere("],
        "mesh primitives")

    # ---------------------------------------------------------------- Task 06: connectors and clasps
    clasp = ornaments + "OrnamentClaspBuilder.cs"
    require(clasp, ["public static", "Build(", "OrnamentClaspBuilder"],
            "clasp builder")
    require(clasp, ["ornament.clasp.geometric_only"],
            "geometric checks are distinguished from a strength certification")
    require(clasp, ["magnetic_shell_only"], "the magnetic clasp declares that it models its shell only")

    # ---------------------------------------------------------------- Task 07: repetition and symmetry
    repetition = ornaments + "OrnamentRepetition.cs"
    require(repetition, [
        "public static IReadOnlyList<OrnamentPlacement> Linear(",
        "public static IReadOnlyList<OrnamentPlacement> Circular(",
        "FindCollisions", "MirrorMeshX", "ValidateCount"],
        "repetition and symmetry engine")
    require_any(repetition, [["Radial("], ["AlongPath("], ["OnSurface("]],
                "advanced placement patterns are present")

    # ---------------------------------------------------------------- Task 08: templates and library
    template = ornaments + "OrnamentTemplate.cs"
    require(template, ["public sealed class OrnamentTemplate", "public sealed class OrnamentComponentBlueprint",
                       "CurrentSchemaVersion", "BuildConfiguration", "Instantiate",
                       "public static OrnamentTemplate FromDesign("],
            "template model")
    require(ornaments + "OrnamentPersistence.cs", ["Serialize", "Deserialize"], "template persistence")
    library = "src/Core/JJ.JewelCad.Application/Services/OrnamentTemplateLibrary.cs"
    require(library, [
        "public IReadOnlyList<OrnamentTemplateSummary> List(", "public OrnamentTemplate Get(",
        "SaveNew", "SaveFromDesign", "IsDuplicate", "public bool Remove(", "Import",
        "Instantiate", "BuiltInTemplates", "MaximumTemplates"],
        "template library")

    # ---------------------------------------------------------------- Task 09: integration
    require("src/Core/JJ.JewelCad.Application/Abstractions/IOrnamentModellingService.cs",
            ["IOrnamentModellingService", "ExecuteAsync"], "ornament modelling abstraction")
    require("src/Core/JJ.JewelCad.Application/Services/OrnamentDesignService.cs",
            ["public sealed class OrnamentDesignService", "Preview", "GenerateInRhinoAsync",
             "RemoveInRhinoAsync"], "ornament design application service")
    require("src/Core/JJ.JewelCad.Application/Abstractions/IOrnamentModellingService.cs",
            ["OutcomeUncertain", "ornament.operation.state_uncertain"],
            "an uncertain host outcome is distinguishable from a clean failure")

    commands = "src/Core/JJ.JewelCad.Application/Services/OrnamentCommandPlan.cs"
    require(commands, ["public enum OrnamentCommandKind", "public sealed class OrnamentCommand",
                       "public sealed class OrnamentCommandPlan", "MaximumSteps"],
            "typed command surface")
    compiler = "src/Core/JJ.JewelCad.Application/Services/OrnamentCommandCompiler.cs"
    require(compiler, ["public sealed class OrnamentCommandCompiler", "public OrnamentCommandPlanResult Compile(",
                       "Interpret(", "ornament.plan.geometry_invalid"],
            "typed command compiler")

    view_model = "src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Ornament.cs"
    require(view_model, [
        "EarringStyleValue", "PendantStyleValue", "NecklaceStyleValue", "RefreshOrnamentPreview",
        "GenerateOrnamentCommand", "OrnamentApprovalConfirmed", "NewOrnamentDesignCommand",
        "LoadOrnamentTemplateCommand", "SaveOrnamentTemplateCommand"],
        "ornament workspaces view-model")
    require("src/Desktop/JJ.JewelCad.Customer/MainWindow.xaml", [
        "EARRINGS · PENDANTS · NECKLACES", "GenerateOrnamentCommand", "OrnamentTemplates",
        "OrnamentReadout", "OrnamentValidation", "NecklaceStyles"],
        "ornament workspaces panel")

    # ---------------------------------------------------------------- wire contract (minor 6)
    operations = "src/Core/JJ.JewelCad.Contracts/RhinoIpcOperations.cs"
    require(operations, [
        'OrnamentOperationExecute = "ornament.operation.execute"',
        "OrnamentOperationsMinimumMinorVersion = 6"],
        "ornament operation registration")
    contracts = "src/Core/JJ.JewelCad.Contracts/"
    require(contracts + "RhinoOrnamentEnums.cs", [
        "public enum RhinoOrnamentCategory", "public enum RhinoOrnamentOperationKind",
        "RhinoStoneSeatShape"], "ornament contract enums")
    require(contracts + "RhinoOrnamentParameters.cs", [
        "public sealed class RhinoOrnamentParameters", "public sealed class RhinoEarringParameters",
        "public sealed class RhinoPendantParameters", "public sealed class RhinoNecklaceParameters",
        "public sealed class RhinoConnectorParameters", "public string? Validate()"], "ornament payloads")
    require(contracts + "RhinoOrnamentRequest.cs", [
        "public sealed class RhinoOrnamentRequest", "ApprovalId", "public string? Validate()"],
        "ornament request")
    require(contracts + "RhinoOrnamentResult.cs", [
        "public sealed class RhinoOrnamentResult", "public sealed class RhinoOrnamentPartSummary",
        "MaximumParts", "EngineVersion", "public string? Validate()"], "ornament result")
    require(contracts + "RhinoToolRequest.cs", ["Ornament", "ForOrnament"], "tool request union")
    require(contracts + "RhinoToolResponse.cs", ["RhinoOrnamentResult? OrnamentResult"],
            "tool response union")

    # ---------------------------------------------------------------- Rhino host
    host = "src/Rhino/JJ.JewelCad.RhinoPlugin/"
    require(host + "RhinoOrnamentGeometryEngine.cs", [
        "RhinoOrnamentGeometryEngine", "EngineVersion", "ToComponent(", "TryBuildBrepParts",
        "TryBuildInstancedParts", "ToRhinoMesh"], "Rhino ornament geometry engine")
    require(host + "RhinoOrnamentCommandService.cs", [
        "RhinoOrnamentCommandService", "public RhinoOrnamentResult Execute(",
        "ornament.approval.replayed", "ornament.identity.mismatch", "ornament.removed"],
        "Rhino ornament command service")
    require(host + "RhinoIpcDispatcher.cs", [
        "_ornament", "ExecuteOrnament", "OrnamentOperationsMinimumMinorVersion"], "dispatcher wiring")
    require(host + "RhinoCommandRegistry.cs", ["Ornament"], "registry entry")
    require(host + "JJJewelCadPlugin.cs", ["RhinoOrnamentCommandService", "OrnamentComponentManager"],
            "plugin registration")

    # ---------------------------------------------------------------- transport
    client = "src/Infrastructure/JJ.JewelCad.Infrastructure/Http/"
    require(client + "NamedPipeRhinoClient.Ornament.cs", [
        "IOrnamentModellingService", "ExecuteAsync", "ToContractOrnamentRequest"],
        "named pipe ornament client")
    require(client + "NamedPipeRhinoClient.cs", ["IOrnamentModellingService"],
            "client exposes the ornament interface")
    require("src/Infrastructure/JJ.JewelCad.Infrastructure/Configuration/ConfigurationServiceCollectionExtensions.cs",
            ["IOrnamentModellingService", "OrnamentDesignService", "OrnamentTemplateLibrary"],
            "ornament services are registered")

    # ---------------------------------------------------------------- tests are authored
    engine_tests = "tests/JJ.JewelCad.Application.Tests/OrnamentEngineTests.cs"
    require(engine_tests, [
        "EveryEarringStyle_ProducesClosedPositiveSolids", "EarringPair_LeftAndRight_MirrorExactly",
        "RightEarring_IsWoundOutward_NotInsideOut", "EveryPendantStyle_ProducesAClosedPendantWithABail",
        "HollowLocket_IsBuiltFromSeparateFaces", "EveryChainStyle_ProducesClosedLinks",
        "InstancedNecklace_KeepsOneSourcePartAndAPlacementTable", "EveryClasp_IsAClosedSolid",
        "FailedEdit_KeepsTheLastValidGeometry", "Compiler_CompilesTheAcceptanceRequestExactly",
        "OvalStoneSeat_IsRealEllipticalGeometry", "CorruptTemplateData_ReturnsNullInsteadOfThrowing"],
        "ornament engine tests")
    protocol_tests = "tests/JJ.JewelCad.Infrastructure.Tests/RhinoOrnamentProtocolTests.cs"
    require(protocol_tests, [
        "OrnamentOperation_IsRegisteredAtMinorSix", "AMinorFivePeer_CannotCarryTheOrnamentOperation",
        "OrnamentPayload_IsExclusiveWithTheOtherOperations", "ExactlyOneFamilyBlock_IsRequired",
        "CreateWithoutApproval_IsRejected", "InspectMustNotCarryAnApproval",
        "ASuccessfulResult_CannotCarryErrors", "AFailedResult_MustCarryAFailureCode"],
        "ornament protocol tests")

    # ---------------------------------------------------------------- forbidden regressions
    # The pole fans must run opposite to the adjacent strip triangle or the solid is rejected as non-manifold.
    require(ornaments + "OrnamentMeshPrimitives.cs",
            ["Triangle(top, levels[0][segment], levels[0][next])"],
            "sphere pole fan keeps the corrected orientation")
    require(ornaments + "OrnamentMeshPrimitives.cs", ["EllipseRing"],
            "elliptical seats are built from a dedicated ring helper")
    require(engine_tests, ["IsClosedManifold", "VolumeCubicMillimeters"],
            "tests assert real topology and volume")

    report = ROOT / "docs/development/Phase-09-Report.md"
    if not report.exists():
        fail("missing docs/development/Phase-09-Report.md")

    if FAILURES:
        print(f"FAIL: {len(FAILURES)} Phase 09 problem(s) across {CHECKS} checks")
        for failure in FAILURES:
            print(f"  - {failure}")
        return 1
    print(f"PASS: Phase 09 ornament engine static checks ({CHECKS} file contracts)")
    print("NOTE: this validates source inventory and public contracts only; "
          "it does not compile C#, run tests, or load Rhino")
    return 0


if __name__ == "__main__":
    sys.exit(main())
