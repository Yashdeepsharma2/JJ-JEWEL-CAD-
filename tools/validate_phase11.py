#!/usr/bin/env python3
"""Static validation for Phase 11 (advanced NURBS, SubD, organic surface and Boolean engine).

Checks that the wristwear domain, the three generator families, the hinge and clasp builders, the decoration
builder, the sizing validator, the engine with its last-valid recovery, the persistence format, the typed-command
surface, the protocol minor-7 wire contract, the Rhino bridge, the WPF workspace, the transport client and the
authored tests all exist and keep their public contracts.

It cannot compile C#, execute tests or load Rhino; docs/development/Phase-11-Report.md states that explicitly.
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
    surfaces = "src/Core/JJ.JewelCad.Domain/Surfaces/"
    contracts = "src/Core/JJ.JewelCad.Contracts/"
    plugin = "src/Rhino/JJ.JewelCad.RhinoPlugin/"
    app = "src/Core/JJ.JewelCad.Application/"

    # ---------------------------------------------------------------- Task 01: domain architecture
    require(surfaces + "SurfaceEnums.cs", [
        "public enum AdvancedGeometryCategory",
        "public enum CurveDefinitionKind",
        "public enum SurfaceDefinitionKind",
        "public enum SweepProfile",
        "public enum SweepFrame",
        "public enum SubdPrimitive",
        "public enum SubdConversion",
        "public enum BooleanOperationKind",
        "public enum RepairOutcome",
        "public enum SurfaceDecoration",
        "public enum AdvancedToleranceClass",
    ], "surface enums")

    require(surfaces + "SurfaceParameters.cs", [
        "public const double MaximumMillimetres = 500d",
        "public const int MaximumSections = 256",
        "public sealed record CurveDefinition",
        "public sealed record ControlNet",
        "public sealed record SweepConfiguration",
        "public sealed record LoftConfiguration",
        "public sealed record RevolveConfiguration",
        "public sealed record PipeConfiguration",
        "public sealed record BlendConfiguration",
        "public bool IsVariableRadius",
        "public NurbsSurface4 ToSurface()",
    ], "surface parameters")

    require(surfaces + "NurbsBasis.cs", [
        "public static double[] CreateUniformClampedKnots",
        "public static int EvaluateBasis",
        "public static bool IsValidKnotVector",
        "public const int MaximumDegree = 9",
    ], "NURBS basis")

    require(surfaces + "NurbsCurve3.cs", [
        "public NurbsCurve3(",
        "public double Length(",
        "public double? Curvature(",
        "public NurbsCurve3 Rebuild(",
        "public static NurbsCurve3 Interpolate(",
        "public bool IsDegenerate",
    ], "NURBS curve kernel")

    require(surfaces + "NurbsSurface4.cs", [
        "public NurbsSurface4(",
        "public SurfacePoint3 Evaluate(",
        "public bool IsConsistentlyOriented(",
        "public SettingMesh Triangulate(",
        "public bool IsDegenerate()",
    ], "NURBS surface kernel")

    require(surfaces + "ContinuityAnalysis.cs", [
        "public enum ContinuityLevel",
        "public sealed record ContinuityTolerance",
        "public static ContinuityTolerance Jewellery => new(0.002d, 0.5d, 2.0d);",
        "public static ContinuityReport Measure(",
    ], "continuity analysis")

    require(surfaces + "SweepBuilders.cs", [
        "public static SettingMesh Sweep(",
        "public static SettingMesh SweepClosed(",
        "public static SettingMesh Loft(",
        "public static SettingMesh Revolve(",
        "public static SettingMesh Pipe(",
        "CloseAndOrient",
    ], "sweep, loft and revolve builders")

    # The winding correction must be measured, never predicted: the flip parameter was removed because a
    # handedness predicate was wrong twice.
    require_absent(surfaces + "SweepBuilders.cs", ["FrameIsLeftHanded"], "measured winding only")
    require(surfaces + "SweepBuilders.cs", [
        "SignedVolumeCubicMillimeters()",
        "IsClosedManifold()",
    ], "winding correction measures the volume")

    require(surfaces + "SolidRepairEngine.cs", [
        "public static InspectionReport Inspect(",
        "public static RepairReport Repair(",
        "IsManufacturableSolid",
        "NonManifoldEdges",
        "surface.repair.hole_not_filled",
    ], "solid repair engine")

    require_absent(surfaces + "SolidRepairEngine.cs", [
        "hole filling is automatic",
    ], "repair refuses to silently fill holes")

    require(surfaces + "SubdModels.cs", [
        "public sealed class SubdCage",
        "public SubdCage Subdivide(",
        "public SubdCage Mirror(",
        "public (int OpenEdges, int NonManifoldEdges) EdgeTopology()",
        "public int ConnectedComponentCount",
        "public SettingMesh Triangulate()",
        "public sealed record SubdConfiguration",
        "public string ConversionLimitation",
    ], "SubD cage")

    require(surfaces + "SubdPrimitives.cs", [
        "public static SubdCage Build(SubdConfiguration configuration)",
        "public static SubdCage CreateBox(",
        "public static SubdCage CreateSphere(",
        "public static SubdCage CreateCylinder(",
        "public static SubdCage CreateCone(",
        "public static SubdCage CreateTorus(",
        "public static SubdCage CreatePlane(",
        "public static SubdCage CreateExtrusion(",
        "public static SubdCage CreateRevolved(",
    ], "SubD primitives")

    # The primitive cages are oriented by measurement, the same discipline as the solids.
    require(surfaces + "SubdPrimitives.cs", [
        "private static SubdCage Orient(",
        "private static double SignedVolume(",
    ], "SubD cages are oriented by measurement")

    require(surfaces + "SurfaceDecorationBuilder.cs", [
        "public static DecorationResult Apply(",
        "public sealed record DecorationConfiguration",
        "public const int MaximumMotifs",
        "surface.decoration.glyphs_delegated",
    ], "surface decoration builder")

    require(surfaces + "AdvancedGeometryEngine.cs", [
        "public const string Version",
        "public AdvancedGeometryResult BuildCurve(",
        "public AdvancedGeometryResult BuildSurface(",
        "public AdvancedGeometryResult BuildSweep(",
        "public AdvancedGeometryResult BuildLoft(",
        "public AdvancedGeometryResult BuildRevolve(",
        "public AdvancedGeometryResult BuildPipe(",
        "public AdvancedGeometryResult BuildDecoration(",
        "public static double? MinimumCurvatureRadius(",
        "surface.sweep.self_intersection",
        "surface.pipe.self_intersection",
    ], "advanced geometry engine")

    # ---------------------------------------------------------------- Task 09: contracts layer
    require(contracts + "RhinoSurfaceEnums.cs", [
        "public enum RhinoSurfaceOperationKind",
        "public enum RhinoSurfaceCategory",
        "public enum RhinoSurfaceGeometryKind",
        "public enum RhinoSweepProfile",
        "public enum RhinoSubdPrimitive",
        "public enum RhinoSubdConversion",
        "public enum RhinoBooleanOperation",
        "public enum RhinoContinuityLevel",
        "public enum RhinoSurfaceDecoration",
    ], "surface wire enums")

    require(contracts + "RhinoSurfaceParameters.cs", [
        "public sealed class RhinoSurfacePoint",
        "public sealed class RhinoSurfaceParameters",
        "public string? Validate()",
        "public static bool IsConsistent(",
        "public sealed class RhinoContinuityReport",
    ], "surface wire parameters")

    require(contracts + "RhinoSurfaceRequest.cs", [
        "public sealed class RhinoSurfaceRequest",
        "public const int ApprovalLength = 64",
        "public static bool RequiresApproval(",
        "An inspection request must not carry an approval id.",
    ], "surface wire request")

    require(any := contracts + "RhinoSurfaceResult.cs", [
        "public sealed class RhinoSurfaceResult",
        "public sealed class RhinoSurfacePart",
        "public string? Validate()",
        "CarriesGeometryLimitationDisclosure",
        "RecoveredFromVersion",
    ], "surface wire result")

    require(contracts + "RhinoIpcOperations.cs", [
        'public const string SurfaceOperationExecute = "surface.operation.execute";',
        "public const int SurfaceOperationsMinimumMinorVersion = 8;",
    ], "surface operation registration")

    require(contracts + "IpcEnvelope.cs", [
        "public const int CurrentMinorVersion = 8;",
    ], "protocol minor version 8")

    require(contracts + "RhinoToolRequest.cs", [
        "RhinoSurfaceRequest? surface = null",
        "public static RhinoToolRequest ForSurface(",
        "case RhinoIpcOperations.SurfaceOperationExecute:",
        '"surface.request.invalid"',
    ], "surface payload in the typed union")

    require(contracts + "RhinoToolResponse.cs", [
        "RhinoSurfaceResult? surfaceResult = null",
        "public RhinoSurfaceResult? SurfaceResult",
    ], "surface result in the response union")

    # ---------------------------------------------------------------- application layer
    require(app + "Abstractions/IAdvancedGeometryModellingService.cs", [
        "public enum SurfaceModellingOperation",
        "public sealed record AdvancedGeometryModellingRequest",
        "public string OperationId =>",
        "public sealed record AdvancedGeometryModellingResult",
        "public interface IAdvancedGeometryModellingService",
        "CarriesGeometryLimitationDisclosure",
    ], "advanced geometry application contract")

    require(app + "Services/AdvancedGeometryCommandCompiler.cs", [
        "public sealed class AdvancedGeometryCommandCompiler",
        "public AdvancedGeometryIntent Interpret(",
        "public AdvancedGeometryPlanResult Compile(",
        "public sealed record AdvancedGeometryIntent",
    ], "advanced geometry command compiler")

    require(app + "Services/UnavailableAdvancedGeometryModellingService.cs", [
        "rhino.disconnected",
        "public sealed class UnavailableAdvancedGeometryModellingService",
    ], "unavailable surface host service")

    # ---------------------------------------------------------------- Task 09: Rhino host
    require(plugin + "RhinoAdvancedGeometryEngine.cs", [
        "public const string EngineVersion",
        "public static Mesh ToRhinoMesh(",
        "public static NurbsCurve ToNurbsCurve(",
        "public static NurbsSurface ToNurbsSurface(",
        "public static (Brep Brep, bool IsSolid) ToBrep(",
        "public static (SubD? Subd, Brep? Brep, Mesh? Mesh) ToSubdGeometry(",
        "public static Brep[] Boolean(",
    ], "Rhino advanced geometry engine")

    require(plugin + "RhinoSurfaceCommandService.cs", [
        "internal sealed class RhinoSurfaceCommandService",
        "RhinoSurfaceOperationKind.BooleanCombine",
        "RhinoSurfaceOperationKind.AnalyseContinuity",
        "surface.boolean.open_operand",
        "surface.continuity.unmet",
        "surface.operation.state_uncertain",
        "RhinoAdvancedGeometryEngine.EngineVersion",
    ], "Rhino surface command service")

    require(plugin + "RhinoSurfaceCommandService.cs", [
        "BeginUndoRecord", "EndUndoRecord", "RollBackStaged",
    ], "surface operations are undoable and staged")

    require(plugin + "RhinoIpcDispatcher.cs", [
        "ExecuteSurface",
        "SurfaceOperationsMinimumMinorVersion",
        "RhinoSurfaceRequest.RequiresApproval",
    ], "dispatcher routes the surface operation")

    require(plugin + "RhinoCommandRegistry.cs", [
        "RhinoIpcOperations.SurfaceOperationExecute",
    ], "registry allow-lists the surface operation")

    require(plugin + "JJJewelCadPlugin.cs", [
        "RhinoSurfaceCommandService",
        "AdvancedGeometryEngine",
    ], "plugin resolves the surface service")

    # ---------------------------------------------------------------- transport
    require("src/Infrastructure/JJ.JewelCad.Infrastructure/Http/NamedPipeRhinoClient.Surface.cs", [
        "IAdvancedGeometryModellingService",
        "public static RhinoSurfaceRequest ToContractSurfaceRequest(",
        "public static RhinoSurfaceParameters ToContractSurfaceParameters(",
        "surface.limitation.restored",
        "ipc.transport.uncertain",
    ], "surface transport client")

    require("src/Infrastructure/JJ.JewelCad.Infrastructure/Configuration/ConfigurationServiceCollectionExtensions.cs", [
        "IAdvancedGeometryModellingService",
    ], "surface transport registered")

    # ---------------------------------------------------------------- Task 09: WPF workspace
    require("src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Surface.cs", [
        "public sealed partial class CustomerMainViewModel",
        "InterpretSurfaceRequestCommand",
        "GenerateSurfaceCommand",
        "RegenerateSurfaceCommand",
        "SurfaceContinuityReadout",
        "result.IsShowingPreviousGeometry",
        "result.RecoveredFromVersion",
    ], "surface view model")

    require("src/Desktop/JJ.JewelCad.Customer/MainWindow.xaml", [
        "ADVANCED MODELLING",
        "SurfaceAiRequest",
        "SurfaceCategoryList",
        "SurfaceDecorationList",
        "GenerateSurfaceCommand",
    ], "advanced modelling workspace panel")

    # ---------------------------------------------------------------- tests
    require("tests/JJ.JewelCad.Application.Tests/AdvancedGeometryEngineTests.cs", [
        "public class AdvancedGeometryEngineTests",
    ], "advanced geometry engine tests")

    require("tests/JJ.JewelCad.Application.Tests/AdvancedGeometryCommandCompilerTests.cs", [
        "public sealed class AdvancedGeometryCommandCompilerTests",
        "The_worked_example_resolves_to_a_decorated_organic_form",
        "A_request_with_no_depth_uses_the_jewellery_default_not_the_size",
        "A_stated_relief_depth_is_not_mistaken_for_the_piece_size",
    ], "advanced geometry compiler tests")

    require("tests/JJ.JewelCad.Infrastructure.Tests/RhinoSurfaceProtocolTests.cs", [
        "public sealed class RhinoSurfaceProtocolTests",
        "The_envelope_advertises_minor_version_eight_or_later",
        "An_inspection_forbids_an_approval_and_forbids_parameters",
        "A_curvature_claim_without_a_measured_difference_is_refused",
        "The_operation_key_is_deterministic_and_stable",
    ], "surface protocol tests")

    # ---------------------------------------------------------------- report
    require("docs/development/Phase-11-Report.md", [
        "T01", "T10", "not executed",
    ], "phase 11 report")

    print()
    if FAILURES:
        print(f"Phase 11 validation: {len(FAILURES)} failure(s) across {CHECKS} checks")
        for failure in FAILURES:
            print(f"  - {failure}")
        return 1
    print(f"Phase 11 validation: {CHECKS} checks passed, 0 failures")
    return 0


if __name__ == "__main__":
    sys.exit(main())
