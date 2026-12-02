#!/usr/bin/env python3
"""Check Phase 04 source inventory, draft schemas, and deterministic fixtures.

The script is stdlib-only by default. If python-jsonschema is installed, it
also validates Draft 2020-12 fixtures. Its source and cross-field checks are
design-time assertions, not C# / IPC / Rhino integration tests.
"""
from __future__ import annotations

import copy
import json
import sys
import xml.etree.ElementTree as ET
from datetime import datetime
from pathlib import Path
from typing import Any, Callable

ROOT = Path(__file__).resolve().parents[1]
CONTRACTS = ROOT / "docs/contracts"
SCHEMAS = {
    "ipc": CONTRACTS / "ipc-envelope.schema.json",
    "operations": CONTRACTS / "ipc-operations.schema.json",
    "domain": CONTRACTS / "domain-contracts.schema.json",
}
IPC_EXAMPLES = {
    "hello.json": "hello",
    "request.json": "request",
    "success-response.json": "response",
    "error-response.json": "response",
    "event.json": "event",
}
DOMAIN_EXAMPLES = (
    "user-profile.json",
    "project.json",
    "document-reference.json",
    "device.json",
    "document-metadata.json",
    "provider-descriptor.json",
    "model-descriptor.json",
    "design-plan.json",
    "execution-result.json",
    "license-plan.json",
    "activation.json",
    "signed-entitlement.json",
)


def require(condition: bool, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def reject_non_json_constant(value: str) -> None:
    raise ValueError(f"Non-JSON numeric token is not allowed: {value}")


def load_json(path: Path) -> Any:
    return json.loads(path.read_text(encoding="utf-8"), parse_constant=reject_non_json_constant)


def check_schema_structure(
    schema: dict[str, Any],
    expected_defs: set[str],
    label: str,
    external_schemas: dict[str, dict[str, Any]] | None = None,
) -> None:
    require(
        schema.get("$schema") == "https://json-schema.org/draft/2020-12/schema",
        f"{label} schema must declare JSON Schema Draft 2020-12",
    )
    definitions = schema.get("$defs", {})
    require(isinstance(definitions, dict) and definitions, f"{label} schema must contain reusable definitions")
    external_schemas = external_schemas or {}

    def visit(value: Any) -> None:
        if isinstance(value, dict):
            reference = value.get("$ref")
            if reference is not None:
                if reference.startswith("#/$defs/"):
                    name = reference.removeprefix("#/$defs/")
                    require("/" not in name and name in definitions, f"Unresolved local schema ref: {reference}")
                else:
                    base_uri, separator, fragment = reference.partition("#")
                    require(
                        bool(separator) and base_uri in external_schemas,
                        f"Unapproved external schema ref: {reference}",
                    )
                    external_definitions = external_schemas[base_uri].get("$defs", {})
                    target = fragment.removeprefix("/")
                    require(
                        target.startswith("$defs/") and target.removeprefix("$defs/") in external_definitions,
                        f"Unresolved external schema ref: {reference}",
                    )
            for child in value.values():
                visit(child)
        elif isinstance(value, list):
            for child in value:
                visit(child)

    visit(schema)
    top_level_refs = {item.get("$ref") for item in schema.get("oneOf", []) if isinstance(item, dict)}
    require(
        top_level_refs == {f"#/$defs/{name}" for name in expected_defs},
        f"{label} top-level oneOf does not match its contract catalogue",
    )


def round_trip(instance: Any, filename: str) -> None:
    try:
        encoded = json.dumps(instance, ensure_ascii=False, allow_nan=False)
        decoded = json.loads(encoded, parse_constant=reject_non_json_constant)
    except (TypeError, ValueError) as error:
        raise AssertionError(f"JSON round-trip failed for {filename}") from error
    require(decoded == instance, f"JSON round-trip failed for {filename}")


def parse_utc(value: Any, label: str) -> datetime:
    require(isinstance(value, str) and value.endswith("Z"), f"{label} must be a UTC timestamp ending in Z")
    try:
        return datetime.fromisoformat(value[:-1] + "+00:00")
    except ValueError as error:
        raise AssertionError(f"{label} is not a parseable UTC timestamp") from error


def check_time_order(instance: dict[str, Any], earlier: str, later: str, label: str) -> None:
    first = parse_utc(instance[earlier], f"{label}.{earlier}")
    second = parse_utc(instance[later], f"{label}.{later}")
    require(first <= second, f"{label}.{earlier} must not be later than {label}.{later}")


def unit_identity(unit: dict[str, Any]) -> tuple[Any, ...]:
    system = unit["system"]
    if system == "custom":
        return system, unit["scaleToMillimeters"]
    if system == "unknown":
        return system, unit.get("symbol")
    return (system,)


def check_unique_step_ids(steps: list[dict[str, Any]], label: str) -> None:
    step_ids = [step["stepId"] for step in steps]
    require(len(step_ids) == len(set(step_ids)), f"{label} step IDs must be unique")


def check_plan_dependencies(plan: dict[str, Any]) -> None:
    steps = plan["steps"]
    check_unique_step_ids(steps, "DesignPlan")
    dependencies = {step["stepId"]: step["dependsOn"] for step in steps}
    for step_id, required_steps in dependencies.items():
        require(step_id not in required_steps, "DesignPlan step cannot depend on itself")
        require(
            all(dependency in dependencies for dependency in required_steps),
            "DesignPlan dependencies must reference steps in the same plan",
        )

    visiting: set[str] = set()
    visited: set[str] = set()

    def visit(step_id: str) -> None:
        require(step_id not in visiting, "DesignPlan dependencies must be acyclic")
        if step_id in visited:
            return
        visiting.add(step_id)
        for dependency in dependencies[step_id]:
            visit(dependency)
        visiting.remove(step_id)
        visited.add(step_id)

    for step_id in dependencies:
        visit(step_id)


def check_ipc_semantics(filename: str, instance: dict[str, Any]) -> None:
    if filename == "hello.json":
        for version_range in instance["supportedProtocols"]:
            require(
                version_range["minMinor"] <= version_range["maxMinor"],
                "ProtocolRange minMinor must not exceed maxMinor",
            )


def check_operation_exchange(_: str, exchange: dict[str, Any]) -> None:
    request = exchange["request"]
    response = exchange["response"]
    require(response["inReplyTo"] == request["messageId"], "SuccessResponse inReplyTo must match the request messageId")
    require(response["correlationId"] == request["correlationId"], "SuccessResponse correlationId must match the request")
    require(response["sessionId"] == request["sessionId"], "SuccessResponse sessionId must match the request")
    require(response["protocol"] == request["protocol"], "SuccessResponse protocol must match the request")
    result = response["result"]
    require(result["documentId"] == request["payload"]["documentId"], "Snapshot result documentId must match the request")
    require(result["revision"] == request["payload"]["expectedRevision"], "Snapshot result revision must match expectedRevision")


def check_domain_semantics(filename: str, instance: dict[str, Any]) -> None:
    if filename in {"user-profile.json", "project.json"}:
        check_time_order(instance, "createdAt", "updatedAt", filename.removesuffix(".json"))
    elif filename == "device.json":
        if "activatedAt" in instance:
            check_time_order(instance, "createdAt", "activatedAt", "Device")
        if "lastSeenAt" in instance:
            check_time_order(instance, "createdAt", "lastSeenAt", "Device")
            if "activatedAt" in instance:
                check_time_order(instance, "activatedAt", "lastSeenAt", "Device")
    elif filename == "document-metadata.json" and "bounds" in instance:
        bounds = instance["bounds"]
        require(
            unit_identity(instance["unit"]) == unit_identity(bounds["unit"]),
            "DocumentMetadata bounds unit must match document unit",
        )
        require(
            all(low <= high for low, high in zip(bounds["minimum"], bounds["maximum"])),
            "Bounds minimum coordinates must not exceed maximum coordinates",
        )
    elif filename in {"provider-descriptor.json", "model-descriptor.json"}:
        capability_ids = [item["capability"] for item in instance["capabilities"]]
        require(
            len(capability_ids) == len(set(capability_ids)),
            "Descriptor capability IDs must be unique",
        )
    elif filename == "design-plan.json":
        check_plan_dependencies(instance)
        if "approval" in instance:
            require(
                instance["approval"]["documentRevision"] == instance["documentRevision"],
                "DesignPlan approval document revision must match the plan revision",
            )
    elif filename == "execution-result.json":
        check_unique_step_ids(instance["steps"], "ExecutionResult")
        if instance["status"] == "running":
            require("finishedAt" not in instance, "Running ExecutionResult must not have finishedAt")
        else:
            require("finishedAt" in instance, "Terminal ExecutionResult must have finishedAt")
        if "finishedAt" in instance:
            check_time_order(instance, "startedAt", "finishedAt", "ExecutionResult")
    elif filename == "activation.json" and "expiresAt" in instance:
        check_time_order(instance, "activatedAt", "expiresAt", "Activation")
    elif filename == "signed-entitlement.json":
        claims = instance["claims"]
        check_time_order(claims, "issuedAt", "notBefore", "EntitlementClaims")
        issued = parse_utc(claims["issuedAt"], "EntitlementClaims.issuedAt")
        not_before = parse_utc(claims["notBefore"], "EntitlementClaims.notBefore")
        expires = parse_utc(claims["expiresAt"], "EntitlementClaims.expiresAt")
        require(not_before < expires, "Entitlement expiresAt must be later than notBefore")
        require(issued < expires, "Entitlement expiresAt must be later than issuedAt")


def assert_semantic_rejection(
    checker: Callable[[str, dict[str, Any]], None],
    filename: str,
    instance: dict[str, Any],
    label: str,
    expected_message: str,
) -> None:
    try:
        checker(filename, instance)
    except AssertionError as error:
        require(expected_message in str(error), f"{label} failed for an unexpected reason: {error}")
        return
    raise AssertionError(f"Semantic checker accepted invalid case: {label}")


def check_phase04_source() -> None:
    plugin_project = ET.parse(ROOT / "src/Rhino/JJ.JewelCad.RhinoPlugin/JJ.JewelCad.RhinoPlugin.csproj").getroot()
    test_project = ET.parse(ROOT / "tests/JJ.JewelCad.Infrastructure.Tests/JJ.JewelCad.Infrastructure.Tests.csproj").getroot()
    plugin_files = {
        path.name: path.read_text(encoding="utf-8")
        for path in (ROOT / "src/Rhino/JJ.JewelCad.RhinoPlugin").rglob("*.cs")
    }
    contracts = (ROOT / "src/Core/JJ.JewelCad.Contracts/IpcEnvelope.cs").read_text(encoding="utf-8")
    requests = (ROOT / "src/Core/JJ.JewelCad.Contracts/RhinoToolRequest.cs").read_text(encoding="utf-8")
    client = (ROOT / "src/Infrastructure/JJ.JewelCad.Infrastructure/Http/NamedPipeRhinoClient.cs").read_text(encoding="utf-8")
    design_plan = (ROOT / "src/Core/JJ.JewelCad.Application/Services/DesignPlanService.cs").read_text(encoding="utf-8")
    protocol_tests = (ROOT / "tests/JJ.JewelCad.Infrastructure.Tests/RhinoIpcProtocolTests.cs").read_text(encoding="utf-8")
    domain_tests = (ROOT / "tests/JJ.JewelCad.Domain.Tests/GeometryOperationTests.cs").read_text(encoding="utf-8")

    plugin_properties = plugin_project.find("./PropertyGroup")
    require(plugin_properties is not None and plugin_properties.findtext("TargetFramework") == "net8.0",
            "Rhino plugin must preserve the user-selected net8.0 target")
    rhino_reference = plugin_project.find(".//Reference[@Include='RhinoCommon']")
    require(rhino_reference is not None and rhino_reference.findtext("Private") == "false",
            "Plugin must use the host RhinoCommon reference without copying McNeel's assembly")
    require(plugin_project.find(".//PackageReference[@Include='Microsoft.Extensions.DependencyInjection']") is not None,
            "Rhino plugin must compose services through the existing dependency-injection stack")
    require(test_project.find(".//ProjectReference[@Include='../../src/Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj']") is not None,
            "Protocol tests must exercise the production contract/client dependency graph")

    server = plugin_files.get("RhinoIpcServer.cs", "")
    dispatcher = plugin_files.get("RhinoIpcDispatcher.cs", "")
    tracker = plugin_files.get("DocumentRevisionTracker.cs", "")
    plugin_lifecycle = plugin_files.get("JJJewelCadPlugin.cs", "")
    logger = plugin_files.get("RhinoJsonLoggerProvider.cs", "")
    registry = plugin_files.get("RhinoCommandRegistry.cs", "")
    for token in ("PipeOptions.CurrentUserOnly", "IpcProtocolNegotiator", "IpcFrameCodec", "SessionId", "MaximumMessageSizeBytes", "JsonUnmappedMemberHandling.Disallow"):
        require(token in server, f"Rhino IPC server is missing security/protocol control: {token}")
    require("JsonUnmappedMemberHandling.Disallow" in client, "Desktop IPC client must reject unknown JSON contract members")
    for token in (
        "request.MajorVersion != helloResponse.MajorVersion",
        "request.MinorVersion != helloResponse.MinorVersion",
        "!string.Equals(request.SessionId, helloResponse.SessionId, StringComparison.Ordinal)",
    ):
        require(token in server, f"Rhino server is missing a negotiated request binding check: {token}")
    for token in (
        "!offeredProtocols.Contains(welcome.MajorVersion, welcome.MinorVersion)",
        "response.MajorVersion != welcome.MajorVersion",
        "response.MinorVersion != welcome.MinorVersion",
        "!string.Equals(response.SessionId, welcome.SessionId, StringComparison.Ordinal)",
        "!string.Equals(response.RequestId, boundRequest.RequestId, StringComparison.Ordinal)",
        "!string.Equals(response.CorrelationId, boundRequest.CorrelationId, StringComparison.Ordinal)",
    ):
        require(token in client, f"Desktop client is missing a negotiated response binding check: {token}")
    for token in ("RhinoApp.InvokeOnUiThread", "BeginUndoRecord", "AddPoint", "AddSphere", "AddLine", "GetBoundingBox(true)", "GetObjectList", "FindId", "UnselectAll", "document.revision_changed"):
        require(token in dispatcher, f"Rhino dispatcher is missing real document/API behavior: {token}")
    for token in ("RhinoDoc.NewDocument", "RhinoDoc.EndOpenDocument", "RhinoDoc.CloseDocument", "RhinoDoc.AddRhinoObject", "RhinoDoc.SelectObjects", "RhinoReplaceObjectEventArgs", "ReadChanges"):
        require(token in tracker, f"Document synchronization tracker is missing lifecycle/change handling: {token}")
    for token in ("ServiceCollection", "BuildServiceProvider", "AddLogging", "OnShutdown", "StopServicesBestEffort"):
        require(token in plugin_lifecycle, f"Rhino plugin lifecycle/DI is missing: {token}")
    require("JsonSerializer.Serialize(entry" in logger and "exceptionType" in logger,
            "Plugin diagnostics must emit bounded structured events and avoid raw exception messages")
    require("Dictionary<string, RhinoCommandDefinition>" in registry and "RhinoIpcOperations.GeometryOperationExecute" in registry,
            "Rhino operations must be dispatched only through an explicit registry")
    for token in ("IpcProtocolVersionRange", "offeredProtocols.Contains", "IpcFrameCodec", "CurrentUserOnly", "SetSelectionAsync", "GetChangesAsync", "ValidateForOperation"):
        require(token in client + contracts + requests, f"Desktop bridge is missing the typed/versioned IPC contract: {token}")
    require("if (undoRecord == 0)" in dispatcher, "Geometry mutations must be refused when Rhino cannot open an undo record")
    require("plan.DocumentId" in design_plan, "Approved geometry dispatch must bind the operation to the plan's exact document ID")
    require("RunScript" not in "\n".join(plugin_files.values()) and "ExecuteScript" not in "\n".join(plugin_files.values()),
            "The plugin must not forward arbitrary scripts or command text to Rhino")
    for scenario in (
        "Negotiate_SelectsHighestCommonMinorVersion", "ProtocolRange_RejectsSelectionOutsideAdvertisedRange",
        "Negotiate_RejectsAnUnsupportedMajorVersion", "EnvelopeAndTypedGeometryPayload_RoundTripWithSessionBinding",
        "JsonDeserializer_RejectsUnknownIpcPayloadMembers", "FrameCodec_UsesBigEndianAndRejectsZeroNegativeAndOversizedFrames",
    ):
        require(scenario in protocol_tests, f"Automated IPC contract test scenario is missing: {scenario}")
    require("CreateLine_RejectsCoincidentEndpointsAndPreservesTypedCoordinates" in domain_tests,
            "Geometry domain validation test coverage is missing")

    required_reports = (
        "docs/development/RhinoCompatibilityReport.md",
        "docs/development/RhinoSdkVersionInfo.md",
        "docs/development/RhinoApiSupportMatrix.md",
        "docs/development/Previous-Phases-Outstanding-Work.md",
        "docs/development/Phase-04-Report.md",
    )
    for report in required_reports:
        require((ROOT / report).is_file(), f"Phase 04 evidence/report is missing: {report}")
    print("PASS: Phase 04 source inventory — typed/versioned IPC, current-user pipe boundary, DI/lifecycle, allow-listed Rhino operations, document/object/selection synchronization, and redacted structured diagnostics")
    print("PASS: contract/unit-test source scenarios are present; these are not real Rhino integration evidence and were not executed here")


def main() -> int:
    check_phase04_source()
    schemas = {name: load_json(path) for name, path in SCHEMAS.items()}
    check_schema_structure(
        schemas["ipc"],
        {"Hello", "Request", "SuccessResponse", "ErrorResponse", "Event"},
        "IPC",
    )
    check_schema_structure(
        schemas["operations"],
        {"DocumentSnapshotGetRequest", "DocumentSnapshotGetSuccess"},
        "IPC operations",
        {schemas["domain"]["$id"]: schemas["domain"]},
    )
    check_schema_structure(
        schemas["domain"],
        {
            "UserProfile", "Project", "DocumentReference", "Device", "DocumentMetadata",
            "ProviderDescriptor", "ModelDescriptor", "DesignPlan", "ExecutionResult",
            "LicensePlan", "Activation", "SignedEntitlement",
        },
        "Domain",
    )

    ipc_examples: dict[str, Any] = {}
    for filename, expected_kind in IPC_EXAMPLES.items():
        instance = load_json(CONTRACTS / "examples" / filename)
        require(instance.get("kind") == expected_kind, f"Unexpected IPC message kind in {filename}")
        round_trip(instance, filename)
        ipc_examples[filename] = instance

    domain_examples: dict[str, Any] = {}
    for filename in DOMAIN_EXAMPLES:
        instance = load_json(CONTRACTS / "examples" / "domain" / filename)
        require(isinstance(instance, dict), f"Domain fixture must be an object: {filename}")
        round_trip(instance, filename)
        domain_examples[filename] = instance

    request = ipc_examples["request.json"]
    success_response = ipc_examples["success-response.json"]
    operation_examples = {
        "request.json": {"operation": request["operation"], "payload": request["payload"]},
        "success-response.json": {
            "operation": request["operation"],
            "outcome": success_response["outcome"],
            "result": success_response["result"],
        },
    }
    for filename, projection in operation_examples.items():
        round_trip(projection, f"{filename} operation projection")
    operation_exchange = {"request": request, "response": success_response}
    check_operation_exchange("document-snapshot-get", operation_exchange)

    try:
        round_trip({"value": float("nan")}, "non-finite number")
    except AssertionError as error:
        require("non-finite number" in str(error), f"Non-finite rejection failed unexpectedly: {error}")
    else:
        raise AssertionError("JSON round-trip accepted a non-finite number")

    for filename, instance in ipc_examples.items():
        check_ipc_semantics(filename, instance)
    for filename, instance in domain_examples.items():
        check_domain_semantics(filename, instance)
    print(f"PASS: IPC/domain/operation schema JSON, Draft 2020-12 declarations, local references, strict JSON round-trips, 17 fixtures, and {len(operation_examples)} request/success projections")

    invalid_ipc = []
    mutation = copy.deepcopy(ipc_examples["request.json"])
    del mutation["sessionId"]
    invalid_ipc.append(("missing required sessionId", mutation))
    mutation = copy.deepcopy(ipc_examples["request.json"])
    mutation["messageId"] = "not-a-uuid"
    invalid_ipc.append(("malformed UUID", mutation))
    mutation = copy.deepcopy(ipc_examples["request.json"])
    mutation["protocol"]["major"] = 2
    invalid_ipc.append(("unsupported major version", mutation))
    mutation = copy.deepcopy(ipc_examples["request.json"])
    mutation["sentAt"] = "2026-12-01T00:00:01+00:00"
    invalid_ipc.append(("non-canonical UTC timestamp", mutation))
    mutation = copy.deepcopy(ipc_examples["request.json"])
    mutation["accessToken"] = "must-not-be-carried"
    invalid_ipc.append(("unexpected envelope field", mutation))

    invalid_domain = []
    mutation = copy.deepcopy(domain_examples["document-reference.json"])
    mutation["unit"]["system"] = "furlongs"
    invalid_domain.append(("unsupported unit system", mutation))
    mutation = copy.deepcopy(domain_examples["license-plan.json"])
    mutation["deviceLimit"] = 2
    invalid_domain.append(("multi-device plan", mutation))
    mutation = copy.deepcopy(domain_examples["design-plan.json"])
    mutation["steps"][0]["requiresApproval"] = False
    invalid_domain.append(("step without approval gate", mutation))
    mutation = copy.deepcopy(domain_examples["provider-descriptor.json"])
    del mutation["capabilities"][0]["source"]
    invalid_domain.append(("unverified available capability", mutation))
    mutation = copy.deepcopy(domain_examples["document-metadata.json"])
    mutation["bounds"]["maximum"] = [1, 2]
    invalid_domain.append(("invalid bounds vector", mutation))
    mutation = copy.deepcopy(domain_examples["activation.json"])
    mutation["hardwareFingerprint"] = "raw-device-identifier"
    invalid_domain.append(("raw hardware fingerprint field", mutation))
    mutation = copy.deepcopy(domain_examples["signed-entitlement.json"])
    mutation["signature"]["value"] = "!!!"
    invalid_domain.append(("invalid signature encoding", mutation))
    mutation = copy.deepcopy(domain_examples["design-plan.json"])
    mutation["status"] = "approved"
    invalid_domain.append(("approved plan without approval record", mutation))
    mutation = copy.deepcopy(domain_examples["execution-result.json"])
    del mutation["finishedAt"]
    invalid_domain.append(("terminal execution without finishedAt", mutation))
    mutation = copy.deepcopy(domain_examples["execution-result.json"])
    mutation["status"] = "running"
    invalid_domain.append(("running execution with finishedAt", mutation))

    invalid_operations = []
    mutation = copy.deepcopy(operation_examples["request.json"])
    mutation["operation"] = "document.script.execute"
    invalid_operations.append(("unknown operation ID", mutation))
    mutation = copy.deepcopy(operation_examples["request.json"])
    mutation["payload"]["arbitraryCommand"] = "not-allowed"
    invalid_operations.append(("unknown operation payload field", mutation))
    mutation = copy.deepcopy(operation_examples["request.json"])
    del mutation["payload"]["expectedRevision"]
    invalid_operations.append(("missing operation revision", mutation))

    invalid_operation_success = []
    mutation = copy.deepcopy(operation_examples["success-response.json"])
    del mutation["result"]["unit"]
    invalid_operation_success.append(("snapshot result missing required unit", mutation))
    mutation = copy.deepcopy(operation_examples["success-response.json"])
    mutation["result"]["geometryBytes"] = "must-not-be-returned"
    invalid_operation_success.append(("snapshot result contains extra field", mutation))
    mutation = copy.deepcopy(operation_examples["success-response.json"])
    mutation["result"]["unit"]["system"] = "furlongs"
    invalid_operation_success.append(("snapshot result has unsupported unit", mutation))

    semantic_invalid_ipc = []
    mutation = copy.deepcopy(ipc_examples["hello.json"])
    mutation["supportedProtocols"][0].update({"minMinor": 2, "maxMinor": 1})
    semantic_invalid_ipc.append(("reversed protocol minor range", "hello.json", mutation, "minMinor must not exceed maxMinor"))

    semantic_invalid_domain = []
    mutation = copy.deepcopy(domain_examples["user-profile.json"])
    mutation["updatedAt"] = "2026-11-30T23:59:59Z"
    semantic_invalid_domain.append(("profile update precedes creation", "user-profile.json", mutation, ".createdAt must not be later than user-profile.updatedAt"))
    mutation = copy.deepcopy(domain_examples["project.json"])
    mutation["updatedAt"] = "2025-01-01T00:00:00Z"
    semantic_invalid_domain.append(("project update precedes creation", "project.json", mutation, ".createdAt must not be later than project.updatedAt"))
    mutation = copy.deepcopy(domain_examples["device.json"])
    mutation["lastSeenAt"] = "2026-12-01T00:00:00Z"
    semantic_invalid_domain.append(("device last seen precedes activation", "device.json", mutation, "activatedAt must not be later than Device.lastSeenAt"))
    mutation = copy.deepcopy(domain_examples["document-metadata.json"])
    mutation["bounds"]["minimum"] = [11, 0, 0]
    semantic_invalid_domain.append(("bounds minimum exceeds maximum", "document-metadata.json", mutation, "Bounds minimum coordinates"))
    mutation = copy.deepcopy(domain_examples["document-metadata.json"])
    mutation["bounds"]["unit"]["system"] = "inches"
    mutation["bounds"]["unit"]["symbol"] = "in"
    semantic_invalid_domain.append(("bounds unit differs from document unit", "document-metadata.json", mutation, "bounds unit must match document unit"))
    mutation = copy.deepcopy(domain_examples["provider-descriptor.json"])
    mutation["capabilities"].append({"capability": "text", "state": "unknown"})
    semantic_invalid_domain.append(("duplicate provider capability", "provider-descriptor.json", mutation, "capability IDs must be unique"))
    mutation = copy.deepcopy(domain_examples["design-plan.json"])
    mutation["status"] = "approved"
    mutation["approval"] = {
        "approvedByUserId": "00000000-0000-4000-8000-000000000101",
        "approvedAt": "2026-12-01T00:00:04Z",
        "documentRevision": "different-revision",
    }
    semantic_invalid_domain.append(("approval revision differs from plan", "design-plan.json", mutation, "approval document revision must match"))
    mutation = copy.deepcopy(domain_examples["design-plan.json"])
    mutation["steps"].append(copy.deepcopy(mutation["steps"][0]))
    semantic_invalid_domain.append(("duplicate plan step ID", "design-plan.json", mutation, "step IDs must be unique"))
    mutation = copy.deepcopy(domain_examples["design-plan.json"])
    mutation["steps"][0]["dependsOn"] = ["00000000-0000-4000-8000-000000000199"]
    semantic_invalid_domain.append(("dependency references missing step", "design-plan.json", mutation, "must reference steps in the same plan"))
    mutation = copy.deepcopy(domain_examples["design-plan.json"])
    second_step = copy.deepcopy(mutation["steps"][0])
    second_step["stepId"] = "00000000-0000-4000-8000-000000000198"
    mutation["steps"][0]["dependsOn"] = [second_step["stepId"]]
    second_step["dependsOn"] = [mutation["steps"][0]["stepId"]]
    mutation["steps"].append(second_step)
    semantic_invalid_domain.append(("cyclic plan dependencies", "design-plan.json", mutation, "dependencies must be acyclic"))
    mutation = copy.deepcopy(domain_examples["execution-result.json"])
    mutation["steps"].append(copy.deepcopy(mutation["steps"][0]))
    semantic_invalid_domain.append(("duplicate execution step ID", "execution-result.json", mutation, "step IDs must be unique"))
    mutation = copy.deepcopy(domain_examples["execution-result.json"])
    mutation["finishedAt"] = "2026-12-01T00:00:03Z"
    semantic_invalid_domain.append(("execution finishes before start", "execution-result.json", mutation, "startedAt must not be later than ExecutionResult.finishedAt"))
    mutation = copy.deepcopy(domain_examples["signed-entitlement.json"])
    mutation["claims"]["expiresAt"] = "2026-11-30T23:59:59Z"
    semantic_invalid_domain.append(("entitlement expires before not-before", "signed-entitlement.json", mutation, "expiresAt must be later than notBefore"))

    semantic_invalid_exchange = []
    mutation = copy.deepcopy(operation_exchange)
    mutation["response"]["inReplyTo"] = "00000000-0000-4000-8000-000000000098"
    semantic_invalid_exchange.append(("response references a different request", mutation, "inReplyTo must match"))
    mutation = copy.deepcopy(operation_exchange)
    mutation["response"]["sessionId"] = "00000000-0000-4000-8000-000000000098"
    semantic_invalid_exchange.append(("response uses a different session", mutation, "sessionId must match"))
    mutation = copy.deepcopy(operation_exchange)
    mutation["response"]["result"]["documentId"] = "00000000-0000-4000-8000-000000000098"
    semantic_invalid_exchange.append(("snapshot result refers to a different document", mutation, "result documentId must match"))
    mutation = copy.deepcopy(operation_exchange)
    mutation["response"]["result"]["revision"] = "different-revision"
    semantic_invalid_exchange.append(("snapshot result revision differs from request", mutation, "result revision must match"))

    for label, filename, instance, expected in semantic_invalid_ipc:
        assert_semantic_rejection(check_ipc_semantics, filename, instance, label, expected)
    for label, filename, instance, expected in semantic_invalid_domain:
        assert_semantic_rejection(check_domain_semantics, filename, instance, label, expected)
    for label, exchange, expected in semantic_invalid_exchange:
        assert_semantic_rejection(check_operation_exchange, "operation-exchange", exchange, label, expected)
    semantic_count = len(semantic_invalid_ipc) + len(semantic_invalid_domain) + len(semantic_invalid_exchange)
    print(f"PASS: draft cross-field checks — 17 valid fixtures and {semantic_count} rejected semantic counterexamples")

    try:
        from jsonschema import Draft202012Validator, FormatChecker, ValidationError
        from referencing import Registry, Resource
    except ImportError:
        print("NOTE: install python-jsonschema to run full JSON Schema instance checks; no product dependency is declared")
        return 0

    registry = Registry()
    for schema in schemas.values():
        Draft202012Validator.check_schema(schema)
        registry = registry.with_resource(schema["$id"], Resource.from_contents(schema))
    validators = {
        name: Draft202012Validator(schema, registry=registry, format_checker=FormatChecker())
        for name, schema in schemas.items()
    }

    for instance in ipc_examples.values():
        validators["ipc"].validate(instance)
    for instance in domain_examples.values():
        validators["domain"].validate(instance)
    for instance in operation_examples.values():
        validators["operations"].validate(instance)

    for label, instance in invalid_ipc:
        try:
            validators["ipc"].validate(instance)
        except ValidationError:
            continue
        raise AssertionError(f"IPC schema accepted invalid case: {label}")
    for label, instance in invalid_domain:
        try:
            validators["domain"].validate(instance)
        except ValidationError:
            continue
        raise AssertionError(f"Domain schema accepted invalid case: {label}")
    for label, instance in invalid_operations:
        envelope = copy.deepcopy(ipc_examples["request.json"])
        envelope["operation"] = instance["operation"]
        envelope["payload"] = instance["payload"]
        validators["ipc"].validate(envelope)
        try:
            validators["operations"].validate(instance)
        except ValidationError:
            continue
        raise AssertionError(f"IPC operation schema accepted invalid case: {label}")
    for label, instance in invalid_operation_success:
        envelope = copy.deepcopy(ipc_examples["success-response.json"])
        envelope["result"] = instance["result"]
        validators["ipc"].validate(envelope)
        try:
            validators["operations"].validate(instance)
        except ValidationError:
            continue
        raise AssertionError(f"IPC operation result schema accepted invalid case: {label}")
    for label, filename, instance, _ in semantic_invalid_ipc:
        try:
            validators["ipc"].validate(instance)
        except ValidationError as error:
            raise AssertionError(f"IPC semantic counterexample should pass shape validation: {label}: {error.message}") from error
    for label, filename, instance, _ in semantic_invalid_domain:
        try:
            validators["domain"].validate(instance)
        except ValidationError as error:
            raise AssertionError(f"Domain semantic counterexample should pass shape validation: {label}: {error.message}") from error
    for label, exchange, _ in semantic_invalid_exchange:
        validators["ipc"].validate(exchange["request"])
        validators["ipc"].validate(exchange["response"])
        request_projection = {
            "operation": exchange["request"]["operation"],
            "payload": exchange["request"]["payload"],
        }
        success_projection = {
            "operation": exchange["request"]["operation"],
            "outcome": exchange["response"]["outcome"],
            "result": exchange["response"]["result"],
        }
        validators["operations"].validate(request_projection)
        validators["operations"].validate(success_projection)

    schema_negative_count = (
        len(invalid_ipc) + len(invalid_domain) + len(invalid_operations) + len(invalid_operation_success)
    )
    operation_negative_count = len(invalid_operations) + len(invalid_operation_success)
    print(
        f"PASS: Draft 2020-12 validation — 17 valid fixtures, {len(operation_examples)} operation projections, and "
        f"{schema_negative_count} schema-negative mutations; {semantic_count} semantic counterexamples "
        "remain shape-valid and are rejected by the offline checks"
    )
    print(f"PASS: operation-specific schema rejects {operation_negative_count} cases that still pass the generic IPC envelope")
    print("NOTE: C# serialization, runtime operation authorization/dispatch, other operation results, resource limits, Windows IPC, and Rhino runtime security require implementation tests")
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (AssertionError, OSError, ValueError) as error:
        print(f"FAIL: {error}", file=sys.stderr)
        raise SystemExit(1)
