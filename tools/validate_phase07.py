#!/usr/bin/env python3
"""Check Phase 07 gemstone database and stone modelling source inventory and safety boundaries.

The checks inspect repository text only. They do not compile C#, run C# tests,
generate Rhino geometry, tessellate meshes, launch WPF, or exercise a live Rhino 8 host.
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
        # ---- Domain: gemstone aggregate, geometry maths -----------------------------
        reference = text("src/Core/JJ.JewelCad.Domain/Gemstones/GemstoneReferenceData.cs")
        require("PublishedRangeNotice" in reference, "Reference data must publish an explicit range notice")
        require("DensitySource" in reference, "Reference data must record density provenance")

        definition = text("src/Core/JJ.JewelCad.Domain/Gemstones/GemstoneDefinition.cs")
        for phrase in (
            "GeometryValidationResult Validate()",
            "gemstone.cut.table_out_of_range",
            "gemstone.shape.ratio_out_of_range",
            "gemstone.dimensions.height_mismatch",
            "gemstone.facets.main_invalid",
            "DerivedHeightMillimeters",
        ):
            require(phrase in definition, f"Gemstone definition validation is missing: {phrase}")

        calc = text("src/Core/JJ.JewelCad.Domain/Gemstones/GemstoneCaratCalculator.cs")
        for phrase in (
            "GramsPerCarat = 0.2d",
            "FromGeometryVolume",
            "FromDimensions",
            "FromRecordedWeight",
            "Not a gemological certification",
            "requires its source to be recorded",
        ):
            require(phrase in calc, f"Carat mathematics is missing: {phrase}")
        require("certification" in calc.lower(), "Carat maths must state the certification boundary")

        mesh = text("src/Core/JJ.JewelCad.Domain/Gemstones/GemstoneMesh.cs")
        for phrase in ("IsClosedManifold", "HasNoDegenerateTriangles", "VolumeCubicMillimeters", "Bounds"):
            require(phrase in mesh, f"Host-independent mesh is missing: {phrase}")

        material = text("src/Core/JJ.JewelCad.Domain/Gemstones/GemstoneMaterialPreset.cs")
        require("GemstoneMaterialPresets" in material and "Validated()" in material,
                "Material presets must be validated records")
        require("illustrative" in material.lower(), "Material presets must label colours as illustrative render hints")

        catalogue_entry = text("src/Core/JJ.JewelCad.Domain/Gemstones/GemstoneCatalogueEntry.cs")
        for phrase in ("IsVerifiedReferenceData", "DensitySource", "SearchableText", "KnownCaratWeight"):
            require(phrase in catalogue_entry, f"Catalogue entry is missing: {phrase}")

        # ---- Application: topology engine, catalogue service, abstractions ----------
        builder = text("src/Core/JJ.JewelCad.Application/Geometry/GemstoneMeshBuilder.cs")
        for phrase in (
            "ResolveSampleCount",
            "BuildCrownRings",
            "BuildPavilionRings",
            "CapToPoint",
            "IsClosedManifold",
            "gemstone.topology.not_closed",
            "gemstone.topology.degenerate_triangle",
            "gemstone.topology.zero_volume",
        ):
            require(phrase in builder, f"Topology engine is missing: {phrase}")
        require("Rhino" not in builder.split("namespace", 1)[0],
                "The topology engine must not reference Rhino types")

        catalogue = text("src/Core/JJ.JewelCad.Application/Services/GemstoneCatalogue.cs")
        for phrase in (
            "FindPotentialDuplicates",
            "Rename",
            "Duplicate",
            "Remove",
            "Import",
            "Export",
            "LoadWithDiagnostics",
            "MaximumEntries",
            "DuplicateDimensionToleranceMillimeters",
        ):
            require(phrase in catalogue, f"Catalogue service is missing: {phrase}")

        store_contract = text("src/Core/JJ.JewelCad.Application/Abstractions/IGemstoneCatalogueStore.cs")
        for phrase in ("LoadAll", "SaveAll", "ExportToFile", "ImportFromFile", "GemstoneCatalogueImportMode"):
            require(phrase in store_contract, f"Catalogue store contract is missing: {phrase}")
        require("IGemstoneModellingService" in text("src/Core/JJ.JewelCad.Application/Abstractions/IGemstoneModellingService.cs"),
                "Gemstone modelling abstraction must exist")

        # ---- Infrastructure: bounded, corruption-tolerant JSON store ----------------
        store = text("src/Infrastructure/JJ.JewelCad.Infrastructure/Files/JsonFileGemstoneCatalogueStore.cs")
        for phrase in (
            "CurrentSchemaVersion",
            "MaximumFileBytes",
            "WriteAtomically",
            "PreserveCorruptFile",
            "gemstone-catalogue.corrupt_file",
            "gemstone-catalogue.entry_skipped",
            "gemstone-catalogue.library_capped",
            "Exporting onto the live catalogue file is refused",
        ):
            require(phrase in store, f"JSON catalogue store is missing: {phrase}")
        require("FileMode.CreateNew" in store, "The store must write through a fresh temporary file")
        require("File.Move(" in store, "The store must replace the catalogue atomically")

        # ---- Contracts: typed gemstone payload union, minor 4 gating ----------------
        operations = text("src/Core/JJ.JewelCad.Contracts/RhinoIpcOperations.cs")
        require('GemstoneOperationExecute = "gemstone.operation.execute"' in operations,
                "Gemstone operation identifier must be registered")
        require("GemstoneOperationsMinimumMinorVersion = 4" in operations,
                "Gemstone operations must require protocol minor version 4")
        envelope = text("src/Core/JJ.JewelCad.Contracts/IpcEnvelope.cs")
        require("public const int CurrentMinorVersion = " in envelope, "The protocol must declare a current minor version")

        request_union = text("src/Core/JJ.JewelCad.Contracts/RhinoToolRequest.cs")
        for phrase in ("RhinoGemstoneRequest? gemstone = null", "public RhinoGemstoneRequest? Gemstone", "ForGemstone", "RhinoIpcOperations.GemstoneOperationExecute"):
            require(phrase in request_union, f"Request union is missing the gemstone member: {phrase}")
        gemstone_case = request_union.split("case RhinoIpcOperations.GemstoneOperationExecute:", 1)
        require(len(gemstone_case) == 2, "The gemstone operation case must exist in ValidateForOperation")
        require("RingDesign is not null" in gemstone_case[1].split("return WrongPayload", 1)[0],
                "The gemstone case must reject a stray ring design payload")

        gemstone_request = text("src/Core/JJ.JewelCad.Contracts/RhinoGemstoneRequest.cs")
        for phrase in (
            "A valid one-time approval identifier is required for a gemstone mutation",
            "Read-only gemstone inspection must not carry an approval identifier",
            "IsApprovalId",
            "IsStableId",
        ):
            require(phrase in gemstone_request, f"Gemstone request validation is missing: {phrase}")

        # The Phase 06 stone-sizing DTO must survive untouched: ring-design arrangements still use it.
        sizing = text("src/Core/JJ.JewelCad.Contracts/RhinoGemstoneParameters.cs")
        for phrase in ("RhinoStoneCutKind cut", "double diameter", "Stone dimensions must be finite and within (0, 30] mm"):
            require(phrase in sizing, f"The Phase 06 stone-sizing DTO was damaged: {phrase}")

        gemstone_parameters = text("src/Core/JJ.JewelCad.Contracts/RhinoGemstoneDefinitionParameters.cs")
        for phrase in (
            "MaximumCustomOutlinePoints",
            "Only the Custom shape accepts outline points",
            "Every facet count must be within [0, 48]",
            "Gemstone dimensions must be finite and within (0, 80] mm",
        ):
            require(phrase in gemstone_parameters, f"Gemstone parameter contract is missing: {phrase}")

        gemstone_result = text("src/Core/JJ.JewelCad.Contracts/RhinoGemstoneResult.cs")
        for phrase in ("MeasuredVolumeCubicMillimeters", "EstimatedCaratWeight", "CaratIsApproximation", "DensitySource", "public string? Validate()"):
            require(phrase in gemstone_result, f"Gemstone result contract is missing: {phrase}")

        response = text("src/Core/JJ.JewelCad.Contracts/RhinoToolResponse.cs")
        require("RhinoGemstoneResult? gemstoneResult" in response, "Response union must carry the gemstone result")

        # ---- Rhino plugin: gate, approval, engine, service, registry ---------------
        dispatcher = text("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoIpcDispatcher.cs")
        for phrase in (
            "RhinoIpcOperations.GemstoneOperationsMinimumMinorVersion",
            "Typed gemstone operations require protocol minor version 4 or later",
            "RhinoGemstoneOperationKind.CreateGemstone or RhinoGemstoneOperationKind.RegenerateGemstone",
            "A valid, one-time gemstone approval identifier is required",
            "ExecuteGemstone",
            "gemstoneResult: gemstoneResult",
            "RhinoIpcOperations.GemstoneOperationExecute => payload.Gemstone?.DocumentId",
        ):
            require(phrase in dispatcher, f"Dispatcher gemstone wiring is missing: {phrase}")

        registry = text("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoCommandRegistry.cs")
        require("dispatcher.ExecuteGemstone" in registry, "The command registry must route the gemstone operation")

        engine = text("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoGemstoneGeometryEngine.cs")
        for phrase in ("Brep.CreateFromMesh", "rhinoMesh.Weld", "rhinoMesh.IsClosed", "brep.IsSolid", "gemstone.mesh.open", "gemstone.brep.invalid"):
            require(phrase in engine, f"Rhino gemstone engine is missing: {phrase}")
        require("authored" not in engine.lower() or "has been executed" in engine.lower(),
                "The engine must not overstate verification")

        service = text("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoGemstoneCommandService.cs")
        for phrase in (
            "AdvancedGemstone",
            "approval.document.mismatch",
            "document.revision_changed",
            "component.identity.conflict",
            "component.geometry.ambiguous",
            "approval.already_used",
            "component.already_exists",
            "BeginUndoRecord",
            "EndUndoRecord",
            "gemstone.operation.state_uncertain",
            "JJ.JewelCad.VolumeCubicMillimeters",
            "EstimateCaratWeight",
            "MaximumParameterJsonLength",
        ):
            require(phrase in service, f"Rhino gemstone service is missing: {phrase}")

        plugin = text("src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs")
        require("RhinoGemstoneCommandService" in plugin, "The plugin must register the gemstone command service")

        # ---- Desktop: typed client, DI, WPF workspace ------------------------------
        client = text("src/Infrastructure/JJ.JewelCad.Infrastructure/Http/NamedPipeRhinoClient.cs")
        for phrase in (
            "IGemstoneModellingService",
            "RhinoIpcOperations.GemstoneOperationsMinimumMinorVersion",
            "does not support typed gemstone operations",
            "response.Payload?.GemstoneResult",
            "ipc.transport.uncertain",
            "ToContractGemstoneRequest",
            "ToDomainGemstoneDefinition",
        ):
            require(phrase in client, f"Named pipe client gemstone support is missing: {phrase}")

        di = text("src/Infrastructure/JJ.JewelCad.Infrastructure/Configuration/ConfigurationServiceCollectionExtensions.cs")
        for phrase in ("IGemstoneModellingService", "IGemstoneCatalogueStore", "GemstoneCatalogue", "gemstone-catalogue.json"):
            require(phrase in di, f"DI registration is missing: {phrase}")

        view_model = text("src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Gemstone.cs")
        for phrase in (
            "CreateGemstoneCommand",
            "RegenerateGemstoneCommand",
            "InspectGemstoneCommand",
            "SaveGemstoneToCatalogueCommand",
            "CreateGemstoneApprovalId",
            "IsStatusError = true",
            "carat",
        ):
            require(phrase in view_model, f"Gemstone workspace view-model is missing: {phrase}")
        require("ConfirmAsync" in view_model, "Gemstone mutations must ask for explicit confirmation")
        host = text("src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.cs")
        require("InitializeGemstone(" in host, "The main view-model must initialize the gemstone workspace")

        window = text("src/Desktop/JJ.JewelCad.Customer/MainWindow.xaml")
        for phrase in ("GEMSTONE STUDIO", "SelectedGemstoneShape", "GemstoneCatalogueEntries", "CreateGemstoneCommand"):
            require(phrase in window, f"Gemstone workflow panel is missing: {phrase}")

        # ---- Tests are authored (unexecuted) ---------------------------------------
        mesh_tests = text("tests/JJ.JewelCad.Application.Tests/GemstoneMeshBuilderTests.cs")
        for phrase in ("IsClosedManifold", "VolumeCubicMillimeters", "FromGeometryVolume", "ShapeCutMatrix"):
            require(phrase in mesh_tests, f"Topology tests are missing: {phrase}")
        catalogue_tests = text("tests/JJ.JewelCad.Application.Tests/GemstoneCatalogueTests.cs")
        require("FindPotentialDuplicates" in text("src/Core/JJ.JewelCad.Application/Services/GemstoneCatalogue.cs")
                and "NearDuplicate" in catalogue_tests, "Catalogue duplicate behaviour must be covered")
        protocol_tests = text("tests/JJ.JewelCad.Infrastructure.Tests/RhinoIpcProtocolTests.cs")
        # The envelope's current minor version advances with every phase, so this must not pin a literal (it was
        # pinned to 4 and broke when Phase 09 bumped the envelope to 6). What matters is that the test asserts the
        # envelope can still carry the gemstone operation's own minimum, which is what Phase 07 actually introduced.
        require("GemstoneOperationsMinimumMinorVersion" in protocol_tests,
                "The protocol test must still assert the gemstone operation's minimum minor version")
        require("IpcEnvelope<RhinoToolRequest>.CurrentMinorVersion" in protocol_tests,
                "The protocol test must still assert the envelope's current minor version")

        # ---- Docs and report -------------------------------------------------------
        report = text("docs/development/Phase-07-Report.md").lower()
        for phrase in ("phase 07", "rhino 8", "not run", "dotnet", "estimate"):
            require(phrase in report, f"Phase 07 report must record verification honestly: {phrase}")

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
        for csproj in ROOT.glob("tests/**/*.csproj"):
            ET.parse(csproj)
        for xaml in ROOT.glob("src/**/*.xaml"):
            ET.parse(xaml)
    except AssertionError as error:
        print(f"FAIL: {error}", file=sys.stderr)
        return 1

    print("PASS: Phase 07 gemstone inventory — protocol minor 4 gating, typed gemstone operations, host-independent topology engine, measured-volume carat estimates with explicit caveats, bounded local catalogue with import/export, Rhino mesh-to-solid bridge, WPF gemstone workspace, and authored (unexecuted) tests")
    print("NOTE: static inspection only; it does not compile C#, run C# tests, tessellate meshes, generate Rhino geometry, launch WPF, or verify a Rhino 8 host")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
