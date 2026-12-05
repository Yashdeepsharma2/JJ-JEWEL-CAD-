#!/usr/bin/env python3
"""Proves every IPC operation can actually be dispatched, and every member read off a payload exists.

Both failures this tool catches were live in the tree, in shipped code, that every existing validator passed:

  1. `GetRequestedDocumentId` in the Rhino dispatcher returned `payload.Surface?.DocumentId`, and
     `RhinoSurfaceRequest` had no `DocumentId` member. That is a compile error, invisible to per-file parsing.
  2. Text, validation and measurement were registered as `requiresDocument: true, allowActiveDocument: false`,
     but the dispatcher had no case resolving a document for any of them. Every such request would have been
     refused as "document unavailable" *before doing any work* — a well-formed request that can never succeed.

Neither is a style problem. The first is a build break; the second is a feature that silently cannot be used, which
is worse, because a refusal with a plausible reason reads like the geometry's fault.

What is checked
    A. Every member read in `GetRequestedDocumentId` (`payload.X?.Y`) exists on the request type that owns it.
    B. Every operation registered `requiresDocument: true, allowActiveDocument: false` has a case resolving its
       document id — or its payload exposes `DocumentId` through a mapping this tool cannot see, in which case it is
       reported rather than guessed at.
    C. Every `RhinoToolRequest` payload property has a constructor parameter of the same name, so a payload variant
       cannot exist without a way to set it. (This caught `View` during the same change that introduced it.)

Honest limits: this is name-and-shape reasoning over source text, not a compiler. It does not resolve inheritance,
generics or records-with-bodies. A clean run means "no payload member is read that is not declared, and no
document-requiring operation lacks a document route", not "this compiles".

Exit code 0 when clean, 1 when a fault is found.
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CONTRACTS = ROOT / "src" / "Core" / "JJ.JewelCad.Contracts"
PLUGIN = ROOT / "src" / "Rhino" / "JJ.JewelCad.RhinoPlugin"

FAIL: list[str] = []


def fail(message: str) -> None:
    FAIL.append(message)


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8")


def strip_comments(text: str) -> str:
    """Comments out, so prose about a member cannot be mistaken for a declaration or a use."""
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def request_types() -> dict[str, set[str]]:
    """Every `Rhino*Request` type mapped to the property names it declares as `{ get; }`."""
    found: dict[str, set[str]] = {}
    for path in sorted(CONTRACTS.glob("*.cs")):
        text = strip_comments(read(path))

        for match in re.finditer(r"public sealed (?:class|record) (Rhino\w*Request)\b", text):
            name = match.group(1)
            start = match.end()

            # The declaration runs to the next type declaration in the file, or the end of it.
            nxt = re.search(r"public (?:sealed )?(?:class|record|enum|struct) ", text[start:])
            body = text[start : start + nxt.start()] if nxt else text[start:]

            properties = set(re.findall(r"public [\w<>\[\], ?\.]+ (\w+) \{ get; \}", body))

            # A positional record carries its members as constructor parameters: `record Foo(string Bar, ...)`.
            header = re.match(r"\s*\(([^)]*)\)", body, flags=re.S)
            if header:
                for part in header.group(1).split(","):
                    before_default = part.strip().split("=")[0].strip()
                    bits = before_default.split()
                    if len(bits) >= 2:
                        properties.add(bits[-1].lstrip("@"))

            found[name] = properties

    return found


def check_payload_members_exist(types: dict[str, set[str]]) -> None:
    """A. Every `payload.X?.Y` in the dispatcher names a real member of the type behind `X`."""
    path = PLUGIN / "RhinoIpcDispatcher.cs"
    if not path.is_file():
        fail("the Rhino dispatcher is missing, so no IPC operation can be routed at all")
        return

    text = strip_comments(read(path))

    # The declaration, not the call site. Searching for the bare name matched `var documentId =
    # GetRequestedDocumentId(...)` inside DispatchOnRhinoThread and parsed the wrong switch entirely, which reported
    # every correctly-routed operation as unrouted.
    declaration = re.search(r"static string\? GetRequestedDocumentId\s*\([^)]*\)\s*=>", text)
    if not declaration:
        fail("the dispatcher has no GetRequestedDocumentId, so no document-scoped request could ever resolve a document")
        return

    # The body is the switch expression that follows, ending at the terminator that closes the expression.
    body_start = declaration.end()
    terminator = text.find("\n    };", body_start)
    if terminator < 0:
        fail("GetRequestedDocumentId does not end in a form this check can read, so document routing cannot be verified")
        return

    segment = text[body_start:terminator]
    checked = 0

    for match in re.finditer(r"payload\.(\w+)\?\.(\w+)", segment):
        payload_name, member = match.group(1), match.group(2)
        owner = "Rhino" + payload_name + "Request"

        if owner not in types:
            # A type this tool cannot see (a record declared elsewhere, an interface). Reported, not guessed.
            fail(
                f"{path.name} reads '{owner}.{member}', but no such request type is declared in "
                f"{CONTRACTS.name}; the member cannot be verified and may not exist"
            )
            continue

        checked += 1
        if member not in types[owner]:
            fail(
                f"{path.name} reads '{owner}.{member}', which {owner} does not declare. This is a compile error, and it "
                f"means the operation reading it can never dispatch"
            )

    if checked == 0:
        fail("no payload member could be checked in GetRequestedDocumentId; the tool is not looking at the right code")

    # The reciprocal: a request type that is never read here cannot resolve a document, so any operation requiring one
    # will be refused before it runs. That is check B.
    #
    # This records the payload PROPERTY that is routed, not the member name: a component request routes its document
    # through `DesignId`, and recording only `DocumentId` reads reported component operations as unrouted when the case
    # is right there.
    return set(re.findall(r"payload\.(\w+)\?\.\w+", segment))


def registered_operations() -> dict[str, tuple[bool, bool, str]]:
    """Operation -> (requiresDocument, allowActiveDocument, dispatcher call) from the command registry."""
    path = PLUGIN / "RhinoCommandRegistry.cs"
    if not path.is_file():
        fail("the Rhino command registry is missing, so the operation allow-list does not exist")
        return {}

    text = strip_comments(read(path))
    found: dict[str, tuple[bool, bool, str]] = {}

    pattern = re.compile(
        r"\[RhinoIpcOperations\.(\w+)\]\s*=\s*new\(\s*"
        r"RhinoIpcOperations\.\w+,\s*requiresDocument:\s*(true|false),\s*"
        r"allowActiveDocument:\s*(true|false),\s*requiresApproval:\s*(true|false),\s*"
        r"static \(dispatcher, request, document, token\) => dispatcher\.(\w+)\(",
        re.S,
    )

    for match in pattern.finditer(text):
        operation, requires, active, _approval, call = match.groups()
        found[operation] = (requires == "true", active == "true", call)

    return found


def check_document_routes(operations: dict[str, tuple[bool, bool, str]], routed: set[str]) -> None:
    """B. Every operation that requires a document without an active fallback must have a document route."""
    if not operations:
        fail("no registered operations could be read; the allow-list shape changed and this check is blind")
        return

    # Operation identifier -> the payload property name used in GetRequestedDocumentId.
    payload_for = {
        "DocumentSnapshotGet": "Document",
        "GeometryOperationExecute": "Geometry",
        "JewelleryOperationExecute": "Jewellery",
        "RingDesignOperationExecute": "RingDesign",
        "GemstoneOperationExecute": "Gemstone",
        "SettingOperationExecute": "Setting",
        "OrnamentOperationExecute": "Ornament",
        "WristwearOperationExecute": "Wristwear",
        "SurfaceOperationExecute": "Surface",
        "ComponentOperationExecute": "Component",
        "TextOperationExecute": "Text",
        "ValidationOperationExecute": "Validation",
        "MeasurementOperationExecute": "Measurement",
        "ViewOperationExecute": "View",
        "MaterialOperationExecute": "Material",
        "AnimationOperationExecute": "Animation",
        "RenderOperationExecute": "Render",
        "ExportOperationExecute": "Export",
        "ObjectsList": "ObjectQuery",
        "ObjectInspect": "ObjectQuery",
        "SelectionGet": "Selection",
        "SelectionSet": "Selection",
        "DocumentChangesGet": "Changes",
    }

    for operation, (requires, active, _call) in sorted(operations.items()):
        if not requires or active:
            # An operation with an active-document fallback is answered rather than refused, so a missing route is safe.
            continue

        expected = payload_for.get(operation)
        if expected is None:
            fail(
                f"the operation {operation} requires a document but this check does not know which payload names it, "
                f"so it cannot tell whether the operation is dispatchable"
            )
            continue

        if expected not in routed:
            fail(
                f"the operation {operation} is registered as requiring a document with no active-document fallback, but "
                f"GetRequestedDocumentId has no case for payload.{expected}. Every such request is refused as "
                f"'document unavailable' before it does any work: the operation is registered and can never succeed"
            )


def check_payload_constructor_parameters() -> None:
    """C. Every payload property on RhinoToolRequest has a constructor parameter, so it can actually be set."""
    path = CONTRACTS / "RhinoToolRequest.cs"
    if not path.is_file():
        fail("RhinoToolRequest.cs is missing, so the IPC payload union does not exist")
        return

    text = strip_comments(read(path))

    # The constructor is `public RhinoToolRequest(`. The class declaration is on its own line followed by the opening
    # brace, so matching `class RhinoToolRequest(` finds nothing.
    declaration = re.search(r"public RhinoToolRequest\s*\(", text)
    if not declaration:
        fail("RhinoToolRequest has no constructor this check can read, so a payload variant could exist unset")
        return

    header_end = text.find(")", declaration.end())
    header = text[declaration.end() : header_end]

    # A parameter is `Type name = default`. The name is the token before '=', taken after stripping the default - taking
    # the last token of the whole segment yields 'null', which is the default and not the name.
    parameters = set()
    for part in header.split(","):
        part = part.strip()
        if not part:
            continue
        before_default = part.split("=")[0].strip()
        bits = before_default.split()
        if len(bits) >= 2:
            parameters.add(bits[-1])

    properties = set(re.findall(r"public (Rhino\w*Request)\? (\w+) \{ get; \}", text))

    # Parameters are camelCase and properties PascalCase, which is the C# convention. Comparing them case-sensitively
    # reported all sixteen payload variants as unset when every one of them is set correctly.
    lowered = {parameter.lower() for parameter in parameters}
    for _type, name in sorted(properties):
        if name.lower() not in lowered:
            fail(
                f"RhinoToolRequest declares the payload property '{name}' but no constructor parameter of that name, so "
                f"the variant can never be set and every request carrying it is refused as a payload shape error"
            )

    # And the reverse: a property that exists but is never assigned from its parameter stays null for every request.
    assignments = set(re.findall(r"^\s{8}(\w+) = \w+;", text, flags=re.M))
    for _type, name in sorted(properties):
        if name not in assignments:
            fail(
                f"RhinoToolRequest has a payload property '{name}' that its constructor never assigns, so it is null on "
                f"every request and the variant can never be used"
            )


def main() -> int:
    types = request_types()
    if not types:
        fail("no Rhino*Request types could be found, so the payload surface is invisible to this check")
        return 1

    routed = check_payload_members_exist(types)
    if routed is not None:
        check_document_routes(registered_operations(), routed)

    check_payload_constructor_parameters()

    if FAIL:
        print(f"IPC dispatch checks: {len(FAIL)} problem(s)")
        for problem in FAIL:
            print(f"  - {problem}")
        return 1

    print(
        f"IPC dispatch checks: clean ({len(types)} request types). Every payload member read by the dispatcher exists, "
        f"every document-requiring operation has a document route, and every payload variant can be set."
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
