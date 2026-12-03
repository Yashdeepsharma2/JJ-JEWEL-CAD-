#!/usr/bin/env python3
"""Static validation for Phase 12 (jewellery components library, smart parts and reusable design assets).

Checks the component domain, the 34-part standard collection, the parametric binder and regeneration, the assembly
model, the persistence and import/export layer, protocol minor 9 and the Rhino host, the AI advisor, the WPF panel and
the authored tests.

It cannot compile C#, execute tests, render WPF or load Rhino. docs/development/Phase-12-Report.md says so explicitly,
and the report is required to keep saying so.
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


def fail(message: str) -> None:
    FAILURES.append(message)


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
        fail(f"{label} ({relative}) still contains: " + ", ".join(repr(item) for item in present))


def require_pattern(relative: str, pattern: str, label: str, count: int | None = None) -> None:
    global CHECKS
    CHECKS += 1
    text = read(relative)
    if not text:
        return
    found = re.findall(pattern, text)
    if count is None and not found:
        fail(f"{label} ({relative}) does not match: {pattern}")
    elif count is not None and len(found) != count:
        fail(f"{label} ({relative}) matched {len(found)} times, expected {count}: {pattern}")


def main() -> int:
    global CHECKS
    components = "src/Core/JJ.JewelCad.Domain/Components/"

    # ---------------------------------------------------------------- T1 architecture
    require(components + "ComponentMetadata.cs", [
        "public sealed class ComponentMetadata",
        "public string ComponentId",
        "public string Name",
        "public ComponentCategory Category",
        "public ComponentKind Kind",
        "public int Version",
        "public string Description",
        "public string Author",
        "public IReadOnlyList<string> Tags",
        "public ComponentDimensionUnit Unit",
        "public string? Material",
        "public string? PreviewReference",
        "public DateTimeOffset CreatedAt",
        "public ComponentScope Scope",
        "public ComponentMetadata NextVersion(",
        "public ComponentMetadata WithIdentity(",
    ], "component metadata model")

    require(components + "ComponentMetadata.cs", [
        "public enum ComponentKind",
        "Static", "Parametric", "Assembly", "Template",
    ], "component kinds")

    require(components + "JewelleryComponentCatalog.cs", [
        "is already registered at version",
        "Publish a new version instead of reusing this one",
        "would move",
        "backwards and break saved designs",
    ], "catalogue versioning rules")

    # Ids are validated, not trusted: this is the collision-safety requirement.
    require(components + "ComponentMetadata.cs", [
        "A component id must be lowercase",
        "ValidateId",
    ], "collision-safe ids")

    # ---------------------------------------------------------------- T2 standard collection
    library = read(components + "StandardComponentLibrary.cs")
    ids = re.findall(r'"([a-z0-9-]+)",\s*"[^"]+",\s*ComponentCategory\.', library)
    CHECKS += 1
    if len(ids) != 34:
        fail(f"standard collection holds {len(ids)} components, expected 34")
    CHECKS += 1
    if len(set(ids)) != len(ids):
        fail("standard collection contains duplicate component ids")

    # Every one of the eight families must be represented.
    for family in ["Ring", "StoneSetting", "Earring", "Pendant", "Necklace", "Bracelet", "Bangle", "General"]:
        CHECKS += 1
        if f"ComponentCategory.{family}" not in library:
            fail(f"standard collection has no component in the {family} family")

    # The parts T2 names by hand must exist by name.
    for part in ["shank-plain-round", "shoulder-cathedral", "gallery-rail", "prong-round", "bezel-rim",
                 "pave-bead", "setting-basket", "shared-prong-twin", "channel-wall", "earring-post",
                 "earring-screw-back", "earring-butterfly", "earring-hoop", "hinge-knuckle", "pendant-bail",
                 "pendant-frame", "pendant-loop", "chain-link-cable", "clasp-lobster", "chain-end-cap",
                 "jump-ring", "bracelet-link", "clasp-box-receiver", "safety-chain-segment",
                 "bracelet-end-piece", "bangle-section", "kada-hinge", "kada-lock", "bangle-panel",
                 "tube-spacer", "rivet-pin", "mount-plate", "ball-joint"]:
        CHECKS += 1
        if f'"{part}"' not in library:
            fail(f"standard collection is missing the '{part}' component")

    # ---------------------------------------------------------------- T3 parametric engine
    require(components + "ComponentParameterBinder.cs", [
        "public", "class ComponentParameterBinder",
    ], "parameter binder")
    require(components + "JewelleryComponentDefinition.cs", [
        "public SettingMesh BuildAt(",
        "public bool IsParametric",
        "public IReadOnlyList<ParametricParameterDefinition> Parameters",
        "public IReadOnlyDictionary<string, ParametricParameterValue>? DefaultValues",
    ], "parametric component surface")
    require("src/Core/JJ.JewelCad.Domain/ParametricParameterDefinition.cs", [
        "public ParametricParameterValue? Minimum",
        "public ParametricParameterValue? Maximum",
        "public bool IsDerived",
        "public string[] Dependencies",
        "public string? ValidateValue(",
    ], "parameter constraints and dependents")

    # ---------------------------------------------------------------- T4 assembly
    require(components + "ComponentAssembly.cs", [
        "public sealed class ComponentAssembly",
    ], "assembly model")
    require_pattern(components + "ComponentAssembly.cs",
                    r"public (?:bool|void|IReadOnlyList<[^>]+>|ComponentAssembly\w*) \w+\(",
                    "assembly operations", count=None)

    # ---------------------------------------------------------------- T5 UI
    panel = "src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.ComponentLibrary.cs"
    require(panel, [
        "public ObservableCollection<ComponentListEntry> ComponentEntries",
        "public string ComponentSearch",
        "public ComponentCategory? SelectedComponentCategory",
        "public ComponentSortOrder SelectedComponentSort",
        "public AsyncRelayCommand InsertComponentCommand",
        "public AsyncRelayCommand PreviewComponentCommand",
        "public AsyncRelayCommand RegenerateComponentCommand",
        "public AsyncRelayCommand DuplicateComponentCommand",
        "public AsyncRelayCommand RenameComponentCommand",
        "public AsyncRelayCommand DeleteComponentCommand",
        "public AsyncRelayCommand RefreshComponentLibraryCommand",
    ], "component library panel surface")

    # Every command must be bound to a handler that acts, never to a status-only stub.
    require_absent(panel, ["NotImplementedException", "WithDefaultValues"], "panel stubs")
    # An assembly button is allowed back only as a real one: it must construct a ComponentAssembly, validate it with the
    # domain, and send it. A handler that only composed a status string is what this asserts against.
    require(panel, [
        "new ComponentAssembly(",
        "assembly.Validate()",
        "ComponentInsertionOperation.InsertAssembly",
        "InsertAssemblyCommand = new AsyncRelayCommand(InsertAssemblyAsync",
    ], "assembly insert is real")

    # T7 import/export must be reachable from the UI, not only from the service.
    require(panel, [
        "_componentLibrary.ExportToFile(",
        "_componentLibrary.ImportFromFile(",
        "_componentLibrary.Backup(",
    ], "library import/export reachable")
    require("src/Desktop/JJ.JewelCad.Customer/WpfComponentLibraryFilePicker.cs", [
        "SaveFileDialog", "OpenFileDialog",
    ], "library package picker")
    require(panel, ["IsBuiltInComponent", "IsEditable => !Definition.IsDerived"], "panel edit rules")

    xaml = read("src/Desktop/JJ.JewelCad.Customer/MainWindow.xaml")
    require("src/Desktop/JJ.JewelCad.Customer/MainWindow.xaml", [
        'Text="COMPONENT LIBRARY"',
        "ComponentEntries",
        "ComponentParameters",
        "InsertComponentCommand",
        "ComponentRecommendations",
    ], "component library workspace")

    # A button without a command in this panel would be a nonfunctional control.
    CHECKS += 1
    if 'Text="COMPONENT LIBRARY"' in xaml:
        start = xaml.rindex("<Border", 0, xaml.index('Text="COMPONENT LIBRARY"'))
        end = xaml.index("<!-- assistant -->", start)
        commandless = [b for b in re.findall(r"<Button\b[^>]*?/>", xaml[start:end], re.S) if "Command=" not in b]
        if commandless:
            fail(f"component library panel has {len(commandless)} button(s) without a command")

    # ---------------------------------------------------------------- T6 preview and insertion
    require("src/Core/JJ.JewelCad.Application/Abstractions/IComponentInsertionService.cs", [
        "public enum ComponentInsertionPlacement",
        "Origin", "Point", "Plane",
        "public sealed record ComponentInsertionRequest",
        "public string? Validate()",
        "public sealed record ComponentInsertionResult",
        "IsShowingPreviousGeometry",
        "OutcomeUncertain",
    ], "component transport contract")
    require("src/Infrastructure/JJ.JewelCad.Infrastructure/Http/NamedPipeRhinoClient.Component.cs", [
        "IComponentInsertionService",
        "component.operation.state_uncertain",
        "RhinoIpcOperations.ComponentOperationExecute",
    ], "component transport client")

    # ---------------------------------------------------------------- T7 storage and backup
    require("src/Infrastructure/JJ.JewelCad.Infrastructure/Files/JsonFileComponentLibraryStore.cs", [
        "File.Replace",
        "Backup",
        "ImportFromFile",
        "RestoreFrom",
        "MaximumEntries",
    ], "component library store")
    require("src/Core/JJ.JewelCad.Application/Services/ComponentLibraryService.cs", [
        "public ComponentImportResult ImportFromFile(",
        "public void ExportToFile(",
        "public string Backup()",
        "public ComponentImportResult RestoreFrom(",
    ], "library import/export surface")

    # Storing a recipe rather than triangles is the decision that makes an import safe to validate.
    require("src/Core/JJ.JewelCad.Application/Abstractions/IComponentLibraryStore.cs", [
        "string BuilderKind",
        "IReadOnlyDictionary<string, double> NumericParameters",
    ], "library entry recipe format")

    # ---------------------------------------------------------------- T8 permissions
    require(components + "ComponentMetadata.cs", [
        "public enum ComponentScope",
        "CustomerLocal", "OrganizationShared", "Published",
    ], "component scopes")
    # The privileged key must never be reachable from either binary.
    for surface in ["src/Desktop/JJ.JewelCad.Customer/", "src/Rhino/JJ.JewelCad.RhinoPlugin/"]:
        CHECKS += 1
        offending = []
        for path in (ROOT / surface).rglob("*.cs"):
            text = path.read_text(encoding="utf-8", errors="ignore")
            if "service_role" in text or "ServiceRole" in text:
                offending.append(path.name)
        if offending:
            fail(f"service-role credentials referenced in {surface}: {offending}")

    # ---------------------------------------------------------------- T9 AI integration
    advisor = "src/Core/JJ.JewelCad.Application/Services/ComponentAiAdvisor.cs"
    require(advisor, [
        "public sealed class ComponentAiAdvisor",
        "public IReadOnlyList<ComponentRecommendation> Recommend(",
        "public ComponentParameterProposal ProposeParameters(",
        "public sealed record ComponentRecommendation",
        "public sealed record ComponentParameterProposal",
    ], "component AI advisor")
    # The advisor must not be able to change a document: no transport, no insertion, no mutation.
    require_absent(advisor, ["IComponentInsertionService", "ExecuteAsync", "Register(", "Remove("],
                   "advisor purity")

    # ---------------------------------------------------------------- protocol and host
    require("src/Core/JJ.JewelCad.Contracts/RhinoIpcOperations.cs", [
        'ComponentOperationExecute = "component.operation.execute"',
        "ComponentOperationsMinimumMinorVersion",
    ], "component protocol operation")
    require_pattern("src/Core/JJ.JewelCad.Contracts/IpcEnvelope.cs",
                    r"CurrentMinorVersion = (\d+)", "envelope minor version")
    CHECKS += 1
    minor = re.search(r"CurrentMinorVersion = (\d+)", read("src/Core/JJ.JewelCad.Contracts/IpcEnvelope.cs"))
    if not minor or int(minor.group(1)) < 9:
        fail("the IPC envelope minor version must be at least 9 to carry component operations")

    require("src/Core/JJ.JewelCad.Contracts/RhinoComponentResult.cs", [
        "public string? Validate()",
        "MaximumObjects",
        "A component result requires a design id",
    ], "component result invariants")

    host = "src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoComponentCommandService.cs"
    require(host, [
        "public sealed class RhinoComponentCommandService",
        "public sealed class ComponentGeometryResolver",
        "IsShowingPreviousGeometry",
        "BeginUndoRecord",
        "Brep.CreateFromMesh",
        "UserStringKey",
    ], "component Rhino host")
    # A validation that can only refuse is a dead enum member; this one must actually build the geometry.
    require_absent(host, ["component.validate.requires_document"], "component validation gap")
    require(host, ["mesh.IsClosedManifold()", "mesh.HasNoDegenerateTriangles()"], "validation dry run")

    require("src/Rhino/JJ.JewelCad.RhinoPlugin/RhinoCommandRegistry.cs", [
        "RhinoIpcOperations.ComponentOperationExecute",
    ], "component command registration")
    require("src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs", [
        "ComponentGeometryResolver",
        "RhinoComponentCommandService",
    ], "component host registration")

    # The wire carries doubles only. A text or choice value must be refused rather than sent as zero, and a choice must
    # be addressed by index -- stringifying the number made every non-zero choice silently select the first one.
    require(host, ["private static string ChoiceAt("], "choice index mapping")
    require_absent(host, ["definition.AllowedChoices.Contains("], "stringified choice comparison")
    require(panel, ["this build cannot carry text choices"], "lossy wire refusal")

    # ---------------------------------------------------------------- tests and report
    require("docs/development/Phase-12-Plan.md", ["T1", "T10", "Jewellery"], "phase 12 plan")
    report = "docs/development/Phase-12-Report.md"
    require(report, [
        "T01", "T10", "not executed",
        # The report must keep naming what is unproven rather than only listing what exists.
        "Source gaps", "Limitations",
    ], "phase 12 report")

    print()
    if FAILURES:
        print(f"Phase 12 validation: {len(FAILURES)} failure(s) across {CHECKS} checks")
        for failure in FAILURES:
            print(f"  - {failure}")
        return 1
    print(f"Phase 12 validation: {CHECKS} checks passed, 0 failures")
    return 0


if __name__ == "__main__":
    sys.exit(main())
