#!/usr/bin/env python3
"""Check Phase 05 typed jewellery source inventory and safety boundaries.

The checks inspect repository text only. They do not compile C#, run C# tests,
revolve a Rhino Brep, launch WPF, or exercise a live Rhino 8 host.
"""
from __future__ import annotations

import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def require(condition: bool, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def text(relative: str) -> str:
    path = ROOT / relative
    require(path.is_file(), f"Required Phase 05 source is missing: {relative}")
    return path.read_text(encoding="utf-8")


def main() -> int:
    try:
        # ---- Typed protocol minor 2 and jewellery operation gating -----------------
        envelope = text("src/Core/JJ.JewelCad.Contracts/IpcEnvelope.cs")
        # Phase 06 bumped the envelope to minor 3 to add typed ring design operations and Phase 07
        # The current minor version has advanced with each phase (5 by Phase 08 setting operations);
        # minor 2 stays the negotiated floor for typed jewellery operations.
        require("public const int CurrentMinorVersion = " in envelope,
                "IPC envelope must advertise a current protocol minor version (5 as of Phase 08)")

        operations = text("src/Core/JJ.JewelCad.Contracts/RhinoIpcOperations.cs")
        require('JewelleryOperationExecute = "jewellery.operation.execute"' in operations,
                "Jewellery operation identifier is missing")
        require("JewelleryOperationsMinimumMinorVersion = 2" in operations,
                "Jewellery operations must require protocol minor version 2")

        client = text("src/Infrastructure/JJ.JewelCad.Infrastructure/Http/NamedPipeRhinoClient.cs")
        server_gate = client + text("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoIpcDispatcher.cs")
        require("JewelleryOperationsMinimumMinorVersion" in server_gate,
                "Client and dispatcher must gate typed jewellery operations on protocol minor 2")
        require("ipc.feature.unavailable" in server_gate,
                "A structured unavailability error must be returned for pre-minor-2 peers")

        for relative in (
            "src/Infrastructure/JJ.JewelCad.Infrastructure/Http/NamedPipeRhinoClient.cs",
            "src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoIpcServer.cs",
            "tests/JJ.JewelCad.Infrastructure.Tests/RhinoIpcProtocolTests.cs",
        ):
            require("WhenWritingNull" in text(relative),
                    f"Null JSON members must be omitted for protocol compatibility: {relative}")

        # ---- Closed typed payload: no scripts or arbitrary command text -----------
        request = text("src/Core/JJ.JewelCad.Contracts/RhinoToolRequest.cs")
        require("ForJewellery" in request, "Typed jewellery payload helper is missing")
        require("Jewellery" in request, "Jewellery payload variant must be part of the typed union")
        for banned in ("CommandText", "ScriptText", "ArbitraryCommand", "RawCommand", "RhinoCommandLine"):
            require(banned not in request, f"Typed payload must not carry arbitrary command text: {banned}")

        jewellery_request = text("src/Core/JJ.JewelCad.Contracts/RhinoJewelleryRequest.cs")
        require("one-time" in jewellery_request.lower() or "approval" in jewellery_request.lower(),
                "Jewellery mutation requests must require a one-time approval identifier")
        require("IsStableId" in jewellery_request and "Guid.TryParse" in jewellery_request,
                "Design/component identifiers must remain stable GUID-shaped values")
        operation_kind = text("src/Core/JJ.JewelCad.Contracts/RhinoJewelleryOperationKind.cs")
        require("DeleteComponent" not in operation_kind,
                "Typed jewellery operations must not silently expose destructive DeleteComponent")
        for kind in ("CreateRingBand", "RegenerateRingBand", "InspectRingBand"):
            require(kind in operation_kind, f"Jewellery operation kind is missing: {kind}")

        tool_response = text("src/Core/JJ.JewelCad.Contracts/RhinoToolResponse.cs")
        require("JewelleryResult" in tool_response, "Response union must carry a typed jewellery result")
        require("Clone()" in tool_response, "Response arrays must be defensively cloned")

        # ---- Domain foundation: units, ring size, validated component state --------
        ring = text("src/Core/JJ.JewelCad.Domain/RingSize.cs")
        require("IsoCircumferenceMillimeters" in ring and "UsCanada" in ring,
                "Supported ring-size scales are missing")
        modelling_result = text("src/Core/JJ.JewelCad.Domain/JewelleryModellingResult.cs")
        require("OutcomeKnown" in modelling_result,
                "Modelling results must distinguish a known failure from an uncertain transport outcome")

        # ---- Rhino plugin: genuine geometry engine and guarded command service -----
        geometry = text("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoRingBandGeometryEngine.cs")
        for phrase in ("RevSurface", "Brep", "IsSolid", "VolumeMassProperties"):
            require(phrase in geometry, f"Ring band geometry engine is missing: {phrase}")
        require("PolylineCurve" in geometry or "NurbsCurve" in geometry,
                "Ring band cross-section curve construction is missing")

        service = text("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoJewelleryCommandService.cs")
        for phrase in (
            "BeginUndoRecord", "EndUndoRecord", "AddBrep",
            "GetUserString", "SetUserString",
            "ComponentIdKey", "ParameterFingerprint",
            "jewellery.ring_band",
        ):
            require(phrase in service, f"Jewellery command service is missing safety step: {phrase}")
        require("DeleteComponent" not in service,
                "Jewellery command service must not expose destructive component deletion")

        registry = text("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoCommandRegistry.cs")
        require("JewelleryOperationExecute" in registry, "Jewellery operation must be explicitly registered")
        dispatcher = text("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoIpcDispatcher.cs")
        require("ExecuteJewellery" in dispatcher, "Dispatcher must route typed jewellery operations")
        plugin = text("src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs")
        require("RhinoJewelleryCommandService" in plugin, "Plugin composition must register the jewellery command service")

        # ---- Desktop: ring band studio wiring --------------------------------------
        view_model = text("src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.RingBand.cs")
        for phrase in (
            "CreateRingBandCommand", "RegenerateRingBandCommand", "InspectRingBandCommand",
            "RingInnerDiameterMm", "NewRingIdentityCommand", "OutcomeKnown",
        ):
            require(phrase in view_model, f"Ring band studio view model is missing: {phrase}")
        main_view_model = text("src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.cs")
        require("IRingBandModellingService" in main_view_model,
                "Customer view model constructor must accept the typed ring band service")
        require("partial" in main_view_model.split("\n")[20].lower() or "partial class CustomerMainViewModel" in main_view_model,
                "Customer view model must remain partial for the ring band studio")
        window_xaml = text("src/Desktop/JJ.JewelCad.Customer/MainWindow.xaml")
        for phrase in ("RING BAND STUDIO", "CreateRingBandCommand", "RegenerateRingBandCommand", "InspectRingBandCommand"):
            require(phrase in window_xaml, f"Customer window is missing ring band studio binding: {phrase}")
        infra = text("src/Infrastructure/JJ.JewelCad.Infrastructure/Configuration/ConfigurationServiceCollectionExtensions.cs")
        require("IRingBandModellingService" in infra,
                "Named-pipe ring band service must be registered in DI")

        # ---- Tests authored (not executed here) ------------------------------------
        for relative in (
            "tests/JJ.JewelCad.Domain.Tests/JewelleryModellingRequestTests.cs",
            "tests/JJ.JewelCad.Domain.Tests/JewelleryDesignStateTests.cs",
            "tests/JJ.JewelCad.Infrastructure.Tests/RhinoIpcProtocolTests.cs",
        ):
            require((ROOT / relative).is_file(), f"Phase 05 test source is missing: {relative}")
        protocol_tests = text("tests/JJ.JewelCad.Infrastructure.Tests/RhinoIpcProtocolTests.cs")
        for phrase in ("JewelleryOperationExecute", "JewelleryOperationsMinimumMinorVersion"):
            require(phrase in protocol_tests, f"IPC protocol tests must cover jewellery gating: {phrase}")

        # ---- Solution maps every touched project -----------------------------------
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
        for xaml in ROOT.glob("src/**/*.xaml"):
            ET.parse(xaml)
    except AssertionError as error:
        print(f"FAIL: {error}", file=sys.stderr)
        return 1

    print("PASS: Phase 05 typed jewellery source inventory — protocol minor 2 gating, typed create/regenerate/inspect operations, genuine Rhino ring-solid engine, guarded staged replacement, DI/dispatcher/UI wiring, and authored (unexecuted) tests")
    print("NOTE: static inspection only; it does not compile C#, run C# tests, revolve geometry, or verify a Rhino 8 host")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
