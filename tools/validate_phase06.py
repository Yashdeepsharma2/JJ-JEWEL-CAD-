#!/usr/bin/env python3
"""Check Phase 06 advanced ring design source inventory and safety boundaries.

The checks inspect repository text only. They do not compile C#, run C# tests,
generate Rhino geometry, launch WPF, or exercise a live Rhino 8 host.
"""
from __future__ import annotations

import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def require(condition: bool, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def text(relative: str) -> str:
    return (ROOT / relative).read_text(encoding="utf-8")


def main() -> int:
    try:
        # ---- Domain: advanced ring design aggregate -------------------------------
        design = text("src/Core/JJ.JewelCad.Domain/RingDesignParameters.cs")
        for phrase in (
            "RequiredArrangementFor",
            "ring.design.style.arrangement_mismatch",
            "ring.head.missing",
            "ring.head.unexpected",
            "GeometryValidationResult Validate(ModellingPrecision precision)",
        ):
            require(phrase in design, f"Ring design aggregate is missing: {phrase}")

        arrangement = text("src/Core/JJ.JewelCad.Domain/StoneArrangementParameters.cs")
        for phrase in (
            "ring.stones.collision",
            "ring.stones.row_overflow",
            "ring.stones.eternity.too_few",
            "MaxHaloCount",
            "ExpectedStoneCount",
        ):
            require(phrase in arrangement, f"Stone arrangement validation is missing: {phrase}")

        layout = text("src/Core/JJ.JewelCad.Domain/StoneLayout.cs")
        for phrase in (
            "ComputeRowPlacements",
            "ComputeFullEternityPlacements",
            "ComputeHalfEternityPlacements",
            "ComputeEternityCount",
            "ComputeHaloPlacements",
            "MaxHaloCount",
            "SeatRadiusMillimeters",
        ):
            require(phrase in layout, f"Deterministic stone layout helper is missing: {phrase}")

        template = text("src/Core/JJ.JewelCad.Domain/RingDesignTemplate.cs")
        for phrase in ("CurrentVersion = 1", "Import(", "FingerprintSource"):
            require(phrase in template, f"Ring design template domain type is missing: {phrase}")

        styles = text("src/Core/JJ.JewelCad.Domain/RingDesignStyles.cs")
        for style in (
            "Solitaire", "Halo", "DoubleHalo", "ThreeStone", "FiveStone", "SevenStone",
            "Eternity", "HalfEternity", "WeddingBand", "Engagement",
        ):
            require(style in styles, f"Style catalogue is missing style: {style}")

        for relative in (
            "src/Core/JJ.JewelCad.Domain/RingShankParameters.cs",
            "src/Core/JJ.JewelCad.Domain/RingShoulderParameters.cs",
            "src/Core/JJ.JewelCad.Domain/RingHeadParameters.cs",
            "src/Core/JJ.JewelCad.Domain/GemstoneParameters.cs",
            "src/Core/JJ.JewelCad.Domain/RingShankKind.cs",
            "src/Core/JJ.JewelCad.Domain/RingShoulderKind.cs",
            "src/Core/JJ.JewelCad.Domain/RingHeadKind.cs",
            "src/Core/JJ.JewelCad.Domain/StoneCutKind.cs",
            "src/Core/JJ.JewelCad.Domain/RingSide.cs",
        ):
            require((ROOT / relative).is_file(), f"Phase 06 domain source is missing: {relative}")

        operation_kind = text("src/Core/JJ.JewelCad.Domain/JewelleryModellingOperationKind.cs")
        for kind in ("CreateRingDesign", "RegenerateRingDesign", "InspectRingDesign"):
            require(kind in operation_kind, f"Jewellery operation kind is missing ring design member: {kind}")

        request = text("src/Core/JJ.JewelCad.Domain/JewelleryModellingRequest.cs")
        require("RingDesignParameters" in request, "Modelling request must carry the ring design parameter payload")
        result = text("src/Core/JJ.JewelCad.Domain/JewelleryModellingResult.cs")
        require("PersistedRingDesignParameters" in result, "Modelling result must surface persisted ring design parameters")

        # ---- Typed IPC at protocol minor 3 -----------------------------------------
        envelope = text("src/Core/JJ.JewelCad.Contracts/IpcEnvelope.cs")
        require("public const int CurrentMinorVersion = " in envelope,
                "IPC envelope must advertise a current protocol minor version (5 as of Phase 08)")
        operations = text("src/Core/JJ.JewelCad.Contracts/RhinoIpcOperations.cs")
        require('RingDesignOperationExecute = "ringdesign.operation.execute"' in operations,
                "Ring design operation identifier is missing")
        require("RingDesignOperationsMinimumMinorVersion = 3" in operations,
                "Ring design operations must require protocol minor version 3")

        tool_request = text("src/Core/JJ.JewelCad.Contracts/RhinoToolRequest.cs")
        for phrase in ("ForRingDesign", "RingDesignOperationExecute"):
            require(phrase in tool_request, f"Typed payload union is missing ring design support: {phrase}")
        for banned in ("CommandText", "ScriptText", "ArbitraryCommand", "RawCommand", "RhinoCommandLine"):
            require(banned not in tool_request, f"Typed payload must not carry arbitrary command text: {banned}")

        ring_request = text("src/Core/JJ.JewelCad.Contracts/RhinoRingDesignRequest.cs")
        for token in ("approval", "Guid.TryParse", "one-time"):
            require(token.lower() in ring_request.lower(),
                    f"Ring design mutation requests must require a one-time approval identifier: {token}")
        for banned in ("CommandText", "ScriptText", "ArbitraryCommand", "RawCommand", "DeleteComponent"):
            require(banned not in ring_request, f"Ring design contract must not carry arbitrary command text or delete: {banned}")

        ring_params = text("src/Core/JJ.JewelCad.Contracts/RhinoRingDesignParameters.cs")
        require("The selected style expects" in ring_params,
                "Wire parameters must enforce style/arrangement coherence")

        ring_result = text("src/Core/JJ.JewelCad.Contracts/RhinoRingDesignResult.cs")
        require("GeometryChanged && GeometryReferences.Length == 0" in ring_result,
                "Successful geometry-changing results must require geometry references")

        tool_response = text("src/Core/JJ.JewelCad.Contracts/RhinoToolResponse.cs")
        for phrase in ("RingDesignResult", "Clone()"):
            require(phrase in tool_response, f"Response union is missing: {phrase}")

        # ---- Infrastructure: client and persistence ---------------------------------
        client = text("src/Infrastructure/JJ.JewelCad.Infrastructure/Http/NamedPipeRhinoClient.cs")
        for phrase in ("RingDesignOperationExecute", "RingDesignOperationsMinimumMinorVersion",
                       "ipc.transport.uncertain", "outcomeKnown: false", "IRingDesignModellingService"):
            require(phrase in client, f"Named-pipe client is missing ring design support: {phrase}")

        infra = text("src/Infrastructure/JJ.JewelCad.Infrastructure/Configuration/ConfigurationServiceCollectionExtensions.cs")
        for phrase in ("IRingDesignTemplateStore", "RingDesignTemplateLibrary", "JsonFileRingDesignTemplateStore",
                       "IRingDesignModellingService"):
            require(phrase in infra, f"DI registration is missing: {phrase}")

        store = text("src/Infrastructure/JJ.JewelCad.Infrastructure/Files/JsonFileRingDesignTemplateStore.cs")
        for phrase in ("CurrentSchemaVersion", "File.Move(temporary", "ring-templates.corrupt_file",
                       "ring-templates.entry_skipped", "RingDesignTemplate.Import", "Validate("):
            require(phrase in store, f"Template store is missing its safety property: {phrase}")

        library = text("src/Core/JJ.JewelCad.Application/Services/RingDesignTemplateLibrary.cs")
        for phrase in ("MaximumTemplates = 2_000", "LoadWithDiagnostics", "RingDesignTemplateNotFoundException"):
            require(phrase in library, f"Template library is missing: {phrase}")

        # ---- Rhino plugin: genuine geometry only -----------------------------------
        engine = text("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoRingDesignGeometryEngine.cs")
        for phrase in ("CreateFromLoft", "RevSurface", "CreateBooleanUnion", "VolumeMassProperties",
                       "IsSolid", "LoftType"):
            require(phrase in engine, f"Ring design geometry engine is missing genuine RhinoCommon usage: {phrase}")

        service = text("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoRingDesignCommandService.cs")
        for phrase in ("BeginUndoRecord", "EndUndoRecord", "AddBrep", "GetUserString", "SetUserString",
                       "AdvancedRing", "already_used", "ParameterFingerprintKey", "ComponentSchemaVersion"):
            require(phrase in service, f"Ring design command service is missing safety step: {phrase}")
        require("DeleteComponent" not in service,
                "Ring design command service must not expose destructive component deletion")

        dispatcher = text("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoIpcDispatcher.cs")
        for phrase in ("ExecuteRingDesign", "RingDesignOperationsMinimumMinorVersion"):
            require(phrase in dispatcher, f"Dispatcher is missing: {phrase}")
        registry = text("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoCommandRegistry.cs")
        require("RingDesignOperationExecute" in registry, "Registry must explicitly allow-list the ring design operation")
        plugin = text("src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs")
        require("RhinoRingDesignCommandService" in plugin, "Plugin composition must register the ring design command service")

        # ---- Customer WPF advanced ring workspace -----------------------------------
        view_model = text("src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.RingDesign.cs")
        for phrase in (
            "InitializeRingDesign", "CreateRingDesignCommand", "RegenerateRingDesignCommand",
            "InspectRingDesignCommand", "NewRingDesignIdentityCommand", "ExecuteRingDesignMutationAsync",
            "ring.design.approved", "ring.design.completed", "ring.design.failed",
            "SHA256", "LoadParametersFromTemplate", "IRingDesignModellingService",
        ):
            require(phrase in view_model, f"Advanced ring view model is missing: {phrase}")

        main_view_model = text("src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.cs")
        for phrase in ("IRingDesignModellingService", "ringDesignTemplates", "InitializeRingDesign",
                       "CreateRingDesignCommand", "InspectRingDesignCommand",
                       "advanced ring design"):
            require(phrase in main_view_model, f"Customer view model wiring is missing: {phrase}")

        window_xaml = text("src/Desktop/JJ.JewelCad.Customer/MainWindow.xaml")
        for phrase in ("ADVANCED RING DESIGN", "CreateRingDesignCommand", "RegenerateRingDesignCommand",
                       "InspectRingDesignCommand", "SaveTemplateCommand", "RingDesignInnerDiameterMm",
                       "TemplateLibraryStatus"):
            require(phrase in window_xaml, f"Customer window is missing ring design binding: {phrase}")

        # ---- Tests authored (not executed here) ------------------------------------
        for relative in (
            "tests/JJ.JewelCad.Domain.Tests/RingDesignParametersTests.cs",
            "tests/JJ.JewelCad.Domain.Tests/StoneLayoutTests.cs",
            "tests/JJ.JewelCad.Application.Tests/RingDesignTemplateLibraryTests.cs",
            "tests/JJ.JewelCad.Infrastructure.Tests/JsonFileRingDesignTemplateStoreTests.cs",
            "tests/JJ.JewelCad.Infrastructure.Tests/RhinoRingDesignProtocolTests.cs",
        ):
            require((ROOT / relative).is_file(), f"Phase 06 test source is missing: {relative}")

        protocol_tests = text("tests/JJ.JewelCad.Infrastructure.Tests/RhinoIpcProtocolTests.cs")
        require("RingDesignOperationsMinimumMinorVersion" in protocol_tests,
                "IPC protocol tests must cover ring design minor gating")
        typed_protocol_tests = text("tests/JJ.JewelCad.Infrastructure.Tests/RhinoRingDesignProtocolTests.cs")
        for phrase in ("ringdesign.operation.execute", "ForRingDesign"):
            require(phrase in typed_protocol_tests, f"Ring design protocol tests must cover: {phrase}")
        template_tests = text("tests/JJ.JewelCad.Infrastructure.Tests/JsonFileRingDesignTemplateStoreTests.cs")
        for phrase in ("corrupt_file", "newer_version", "entry_skipped"):
            require(phrase in template_tests, f"Template store tests must cover: {phrase}")
        domain_tests = text("tests/JJ.JewelCad.Domain.Tests/RingDesignParametersTests.cs")
        require("RequiredArrangementFor" in domain_tests, "Domain tests must cover style catalogue coherence")
        layout_tests = text("tests/JJ.JewelCad.Domain.Tests/StoneLayoutTests.cs")
        require("ComputeEternityCount" in layout_tests, "Stone layout tests must cover eternity counting")
        library_tests = text("tests/JJ.JewelCad.Application.Tests/RingDesignTemplateLibraryTests.cs")
        require("Duplicate" in library_tests and "SaveNew" in library_tests,
                "Template library tests must cover save and duplicate flows")

        # ---- Documentation keeps the in-progress status honest ----------------------
        report = text("docs/development/Phase-06-Report.md").lower()
        for phrase in ("phase 06", "rhino 8", "not run", "dotnet"):
            require(phrase in report, f"Phase 06 report must record verification honestly: {phrase}")
        for relative in (
            "docs/plan/phase-tracker.md",
            "docs/development/Development-Tracker.md",
            "docs/development/Previous-Phases-Outstanding-Work.md",
        ):
            require("Phase-06-Report.md" in text(relative) or "Phase 06" in text(relative),
                    f"Tracker/report must mention Phase 06: {relative}")

        # ---- Solution maps every touched project ------------------------------------
        solution = text("JJ-JEWEL-CAD.sln")
        for project in (
            "src\\Core\\JJ.JewelCad.Domain",
            "src\\Core\\JJ.JewelCad.Contracts",
            "src\\Core\\JJ.JewelCad.Application",
            "src\\Infrastructure\\JJ.JewelCad.Infrastructure",
            "src\\Rhino\\JJ.JewelCad.RhinoPlugin",
            "src\\Desktop\\JJ.JewelCad.Customer",
        ):
            require(project in solution, f"Solution does not map touched project: {project}")

        for csproj in ROOT.glob("src/**/*.csproj"):
            ET.parse(csproj)
        for csproj in ROOT.glob("tests/**/*.csproj"):
            ET.parse(csproj)
        for xaml in ROOT.glob("src/**/*.xaml"):
            ET.parse(xaml)
    except AssertionError as error:
        print(f"FAIL: {error}", file=sys.stderr)
        return 1

    print("PASS: Phase 06 advanced ring design source inventory — protocol minor 3 gating, typed ring design operations, genuine RhinoCommon advanced-ring engine, guarded staged replacement, local template library/store, WPF advanced ring workspace, and authored (unexecuted) tests")
    print("NOTE: static inspection only; it does not compile C#, run C# tests, generate Rhino geometry, launch WPF, or verify a Rhino 8 host")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
