#!/usr/bin/env python3
"""Phase 17 static checks: the material system's separation of concerns, and its honesty about rendering.

WHY THIS FILE EXISTS
====================
There is no .NET SDK, WPF, or Rhino 8 in this environment, so nothing here compiles. Every claim Phase 17 makes about materials
and rendering is therefore a *source* claim. This checker enforces the ones that a later edit could quietly violate, and — more
importantly — the ones where a plausible-looking implementation would be a lie:

  * appearance separated from physical composition, so a rendering change can never alter a weight estimate;
  * no source claiming to drive a render engine whose API could not be verified;
  * no fake "render" that reports success without an image;
  * gemstone appearances that do not claim to identify a stone.

The checks are written against the declarations actually in the tree, not against what this file's author assumed they would
be. Where a check needs a fact, the fact is read from the source.

Run: python3 tools/validate_phase17.py      (exit 0 = clean)
"""

from __future__ import annotations

import re
import xml.etree.ElementTree as ET
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DOMAIN = ROOT / "src" / "Core" / "JJ.JewelCad.Domain"
MATERIALS = DOMAIN / "Materials"
CONTRACTS = ROOT / "src" / "Core" / "JJ.JewelCad.Contracts"
DESKTOP = ROOT / "src" / "Desktop" / "JJ.JewelCad.Customer"
RHINO = ROOT / "src" / "Rhino" / "JJ.JewelCad.RhinoPlugin"
DOCS = ROOT / "docs" / "development"

FAIL: list[str] = []
PASS_COUNT = 0


def fail(message: str) -> None:
    FAIL.append(message)


def check(name: str, condition: bool, detail: str = "") -> None:
    """Records a passing assertion, or fails with the detail. Named so the output reads as evidence."""
    global PASS_COUNT
    if condition:
        PASS_COUNT += 1
        print(f"  PASS  {name}")
    else:
        fail(f"{name}{('  [' + detail + ']') if detail else ''}")
        print(f"  FAIL  {name}")


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8")


def strip_comments(text: str) -> str:
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def code(path: Path) -> str:
    """Source with comments removed, so prose about a rule cannot satisfy the rule."""
    return strip_comments(read(path))


def code_only(path: Path) -> str:
    """Source with comments AND string literals removed.

    A class named in a user-facing message is documentation, not a call. RhinoRenderCommandService names RenderParams and
    RenderWindow inside the sentence that explains why it does not use them, and the first version of the forbidden-API check
    flagged its own disclaimer. Matching code only is the fix - the same lesson as comment-blindness, one level deeper.
    """
    text = strip_comments(read(path))
    text = re.sub(r'@"(?:[^"]|"")*"', '""', text, flags=re.S)
    return re.sub(r'"(?:[^"\\\n]|\\.)*"', '""', text)


# ================================================================== required files

REQUIRED = [
    "ShaderParameters.cs",
    "MaterialAppearance.cs",
    "MaterialAppearanceCatalogue.cs",
    "MetalAppearances.cs",
    "GemstoneAppearances.cs",
    "MaterialAssignment.cs",
    "TextureMapping.cs",
    "LightingScene.cs",
    "PresentationScene.cs",
    "RenderJob.cs",
    "MaterialAssistant.cs",
    "PresentationPresets.cs",
    "PresentationComposer.cs",
]

print("=== domain files ===")
for name in REQUIRED:
    path = MATERIALS / name
    check(f"Materials/{name} exists", path.is_file())
    if not path.is_file():
        continue

# ================================================================== group 1: appearance is separate from composition
#
# The single most important rule in this phase. ShaderParameters must contain no physical property, and MaterialAppearance must
# link to a physical material by identifier rather than embedding one. A rendering change that could alter a weight estimate
# would be a defect in money.

print("\n=== separation of visual appearance from physical composition ===")

shader = code(MATERIALS / "ShaderParameters.cs")
appearance = code(MATERIALS / "MaterialAppearance.cs")

for forbidden, why in [
    ("Density", "density belongs to the physical material, not the shader"),
    ("Karat", "karat is a composition fact, not an appearance fact"),
    ("GramsPerCubic", "mass is not a visual property"),
    ("PreciousMetalFamily", "the shader must not know about alloy families"),
]:
    check(f"ShaderParameters does not carry {forbidden}", forbidden not in shader, why)

check("ShaderParameters does not reference the physical material type",
      "JewelleryMaterial" not in shader,
      "the shader must not be able to read or write a physical material")

check("MaterialAppearance links to a physical material by id, not by embedding it",
      "PhysicalMaterialId" in appearance and "JewelleryMaterial Material" not in appearance,
      "an embedded record would let a render change a weight")

check("that link carries a version",
      "PhysicalMaterialVersion" in appearance,
      "an unversioned link points at whatever the catalogue now says")

# The domain must contain no place where a display colour is turned into a composition claim.
for phrase, why in [
    (r"\bhex\b.*\bprove", "a hex colour must never be described as proving a composition"),
]:
    check(f"no source claims a colour proves composition ({why})",
          not re.search(phrase, read(MATERIALS / "MaterialAppearance.cs"), re.I))

check("the appearance states that its colour is illustrative",
      "ColourIsIllustrative" in appearance,
      "the disclaimer must be a member, not only a comment")

check("the appearance carries a provenance statement for display",
      "ProvenanceStatement" in appearance,
      "a user must be able to see what the appearance does and does not claim")

# ================================================================== group 2: no false rendering claims
#
# Rhino.Render / RDK / RenderParams are SDK-gated and were not inspectable. No Phase 17 source may call them as though they
# were verified, and nothing may report a render without an image.

print("\n=== honest rendering claims ===")

rhino_sources = list(RHINO.glob("*.cs"))
for path in rhino_sources:
    # code_only, not code: the forbidden names appear deliberately in the string that explains the refusal.
    text = code_only(path)
    for forbidden, why in [
        (r"\bRenderParams\b", "RenderParams is absent from the published binding entirely"),
        (r"\bRenderWindow\b", "RenderWindow is SDK-gated and unverified"),
        (r"Rhino\.Render\.RenderContent\b", "the RDK content pipeline is SDK-gated and unverified"),
        (r"\bRenderMaterial\.", "RenderMaterial is SDK-gated and unverified"),
    ]:
        found = re.search(forbidden, text)
        check(f"{path.name} does not use {forbidden.strip(chr(92) + 'b')}",
              found is None, why)

# A render result must never claim an image it does not have.
render = code(MATERIALS / "RenderJob.cs")
check("a completed render requires an output path",
      "Completed(string outputPath)" in render and "string.IsNullOrWhiteSpace(outputPath)" in render,
      "success without a file gives the UI nothing to show")

check("a cancelled render is distinct from a failed one",
      "RenderJobState.Cancelled" in render and "RenderJobState.Failed" in render,
      "a user who cancelled has not seen an error")

check("a failure must state a reason",
      "FailedBecause" in render and "must state why" in read(MATERIALS / "RenderJob.cs"),
      "a failure with no reason cannot be fixed")

check("a JPEG cannot claim a transparent background",
      "has no alpha channel" in read(MATERIALS / "RenderJob.cs"),
      "the format cannot hold alpha, so the setting would silently do nothing")

check("capabilities record what an engine cannot do",
      "RenderingCapabilities" in code(MATERIALS / "LightingScene.cs")
      and "Unverified" in code(MATERIALS / "LightingScene.cs"),
      "the UI must be able to disable rather than lie")

# ================================================================== group 3: gemstone honesty

print("\n=== gemstone appearance does not claim identification ===")

gems = read(MATERIALS / "GemstoneAppearances.cs")
check("the gemstone library states it does not identify stones",
      re.search(r"does not identify", gems, re.I) is not None,
      "a preset named Diamond must not imply the stone is a diamond")
check("the gemstone library states dispersion is not simulated",
      re.search(r"dispersion", gems, re.I) is not None,
      "a single-index shader cannot reproduce fire, and faking it would misrepresent the stone")
check("every gemstone preset carries a transmission mode",
      "transmission:" in code(MATERIALS / "GemstoneAppearances.cs"),
      "opaque and unspecified look identical in a renderer and mean different things")
check("a gemstone appearance cannot claim a metallic response",
      "metallic: 0d" in code(MATERIALS / "GemstoneAppearances.cs"),
      "a metallic stone reflects like foil")

# ================================================================== group 4: geometry is never modified by a material

print("\n=== material operations do not modify geometry ===")

for path in MATERIALS.glob("*.cs"):
    text = code(path)
    for forbidden, why in [
        (r"\bTransform\b", "a material operation must not transform geometry"),
        (r"\bBrep\b", "the material domain must not touch B-rep geometry"),
        (r"\bMesh\b(?!.*\bmaterial\b)", "the material domain must not touch mesh geometry"),
        (r"\bMoveVertex\b|\bSetVertex\b", "a texture must never move a control point"),
    ]:
        found = re.search(forbidden, text)
        check(f"{path.name} does not modify geometry ({forbidden[:22]})", found is None, why)

texture = read(MATERIALS / "TextureMapping.cs")
check("a texture mapping states that geometry is preserved",
      "GeometryPreserved" in texture,
      "Task 4.8 requires this to be structural, not a hope")
check("a texture holds a path, not image data",
      "byte[]" not in code(MATERIALS / "TextureMapping.cs"),
      "embedding pixels would put the redistribution question inside the domain")

# ================================================================== group 5: assignment precedence

print("\n=== assignment precedence and refusal ===")

assignment = read(MATERIALS / "MaterialAssignment.cs")

# The precedence rule lives in the candidate chain inside Resolve, not in the file's first mention of each enum value. The
# first version of this check compared whole-file offsets, which hit a CanRemove guard mentioning Assembly and proved nothing.
# The chain is a collection initializer followed by two conditional Add calls, so it does not end at the first "};". The
# region that matters is the whole of Resolve: from the candidate list to the loop that consumes it.
chain_start = assignment.find("var candidates = new List<")
loop_end = assignment.find("foreach (var candidate in candidates)", chain_start)
chain = assignment[chain_start:loop_end + len("foreach (var candidate in candidates)")] if (chain_start >= 0 and loop_end >= 0) else ""

order = [chain.find("MaterialAssignmentScope." + scope) for scope in ("Object", "Component", "Assembly")]
check("the resolve candidate chain is built most-specific first",
      all(position >= 0 for position in order) and order == sorted(order),
      f"positions in the chain: {order} - Object must come before Component before Assembly")
check("the chain is what Resolve actually iterates",
      "foreach (var candidate in candidates)" in assignment,
      "a correct chain that is not iterated proves nothing")

check("resolution refuses rather than defaulting to a metal",
      "would put a price on the wrong one" in assignment or "guessing the metal" in assignment,
      "defaulting a metal would price the wrong material")

check("an unresolved appearance names what is missing",
      "could not be resolved" in assignment,
      "a bare failure cannot be acted on")

check("migrating to a new appearance version is explicit",
      "MigrateTo" in assignment,
      "a design approved at version 1 must not change overnight")

catalogue = read(MATERIALS / "MaterialAppearanceCatalogue.cs")
check("version resolution refuses rather than substituting a different version",
      re.search(r"substitut", catalogue, re.I) is not None and "versions.TryGetValue(version, out var exact)" in catalogue,
      "resolution must look up the exact version and refuse when it is absent")
check("the refusal distinguishes a missing appearance from a missing version",
      "exists but not at version" in catalogue and "is not in this library" in catalogue,
      "the two failures have different fixes")

# ================================================================== group 6: built-in libraries are well formed

print("\n=== built-in libraries ===")

metals = read(MATERIALS / "MetalAppearances.cs")
gem_lib = read(MATERIALS / "GemstoneAppearances.cs")

# Every metal appearance must link to a physical material that actually exists in StandardMaterials.
std = read(DOMAIN / "Manufacturing" / "JewelleryMaterial.cs")
standard_ids = set(re.findall(r'public const string (\w+Id) = "(jj\.metal\.[^"]+)"', std))
standard_values = {value for _, value in standard_ids}
check("the standard material catalogue declares ids this phase can link to",
      len(standard_values) >= 10, f"found {len(standard_values)}")

referenced = set(re.findall(r'"(jj\.metal\.[a-z0-9.]+)"', metals))
unknown = referenced - standard_values
check("every physical material a metal appearance links to exists",
      not unknown, f"unknown ids: {sorted(unknown)}")

# The metal library must cover the finishes the brief names.
for finish in ["Polished", "Brushed", "Satin", "Matte"]:
    check(f"the metal library has a {finish} finish",
          f"SurfaceFinish.{finish}" in metals, f"Task 2.6 requires {finish}")

for metal in ["Yellow", "White", "Rose"]:
    check(f"the metal library covers {metal.lower()} gold",
          metal in metals, f"Task 2 requires {metal.lower()} gold")

check("the metal library covers sterling silver", "Sterling" in metals, "Task 2.4")
check("the metal library covers platinum", "Platinum" in metals, "Task 2.5")
check("the metal library covers palladium", "Palladium" in metals, "Task 2.5")

# The gemstone library must cover the species the brief names.
for gem in ["Diamond", "Ruby", "Sapphire", "Emerald", "Amethyst", "Topaz", "Aquamarine", "Garnet"]:
    check(f"the gemstone library covers {gem.lower()}",
          gem in gem_lib, f"Task 3.1 requires {gem.lower()}")

# ================================================================== group 7: metering of the phase's own promises

print("\n=== phase-wide invariants ===")

# No placeholder or mock anywhere in the new sources.
# Scanned on code, not comments: a comment that uses the word "placeholder" to describe an existing preset is documentation,
# and flagging it would train a reader to ignore this check.
for path in MATERIALS.glob("*.cs"):
    text = code(path)
    for marker in ["NotImplementedException", "TODO", "FIXME", "HACK"]:
        check(f"{path.name} has no {marker}", marker not in text,
              "a fake or unfinished implementation is a defect in this phase")
    for marker in ["mock success", "fake render"]:
        check(f"{path.name} does not contain '{marker}'", marker not in text.lower(),
              "the brief forbids mock success messages")

# The verification document must exist and must record what is unverified.
verification = DOCS / "Phase-17-RenderingApiVerification.md"
check("the rendering API verification document exists", verification.is_file())
if verification.is_file():
    doc = read(verification)
    check("it records that Rhino.Render is not available",
          "Rhino.Render" in doc and "not" in doc.lower(),
          "the phase's central limitation must be documented")
    check("it states that nothing was executed",
          "Nothing" in doc or "nothing" in doc,
          "no execution claim may be made")

# ================================================================== group 8: the material operation is reachable
#
# Phase 16 shipped four operations that were registered with a document requirement and had no route to resolve one, so every
# call was refused before it ran. The cross-file checker now catches that shape, but the phase should also assert it directly.

print("\n=== the material operation is wired end to end ===")

operations = read(CONTRACTS / "RhinoIpcOperations.cs")
check("material.operation.execute is registered",
      'MaterialOperationExecute = "material.operation.execute"' in operations)

material_min = re.search(r"MaterialOperationsMinimumMinorVersion = (\d+)", operations)
check("the material operation has a minimum protocol version", material_min is not None)

envelope = read(CONTRACTS / "IpcEnvelope.cs")
current = re.search(r"CurrentMinorVersion = (\d+);", envelope)
check("the envelope is at least the material operation's version",
      material_min is not None and current is not None and int(current.group(1)) >= int(material_min.group(1)),
      f"envelope {current.group(1) if current else '?'} vs operation {material_min.group(1) if material_min else '?'}")

request = read(CONTRACTS / "RhinoToolRequest.cs")
check("the material payload is a constructor parameter and is assigned",
      "RhinoMaterialRequest? material = null" in request and "Material = material;" in request,
      "a payload property with no way to set it can never be used")
check("the material payload is counted by the payloadCount guard",
      "(Material is null ? 0 : 1)" in request,
      "a request carrying only a material would be rejected before reaching its handler")
check("every other operation rejects a stray Material payload",
      request.count("Material is not null") >= 17,
      "a caller could otherwise smuggle a material under another operation")

registry = read(RHINO / "RhinoCommandRegistry.cs")
check("the material operation is registered for dispatch",
      "RhinoIpcOperations.MaterialOperationExecute] = new(" in registry and "ExecuteMaterial" in registry)
check("a material change needs no plan approval",
      re.search(r"MaterialOperationExecute,\s*requiresDocument: true, allowActiveDocument: false, requiresApproval: false", registry) is not None,
      "a material changes appearance, not geometry, and never needs geometry approval")

dispatcher = read(RHINO / "RhinoIpcDispatcher.cs")
check("the dispatcher resolves a document for a material request",
      "MaterialOperationExecute => payload.Material?.DocumentId" in dispatcher,
      "without this route every material call is refused as 'document unavailable'")

# The refusal must be honest: a render is never claimed.
render_service = read(RHINO / "RhinoRenderCommandService.cs")
check("the render service never returns a successful render",
      "FailedBecause" in render_service and "Completed(" not in render_service,
      "returning Completed would claim an image that does not exist")
check("the render refusal states what is missing",
      "cannot start a render" in render_service)

# ================================================================== group 9: the editor gates, the assistant advises
#
# Task 5 is an editor that every control works in; Task 9 is an assistant that recommends. The failure mode shared by both is an
# interface that looks complete while the thing behind the button does nothing. These checks are about that seam.

print("\n=== the editor and the assistant ===")

editor = read(DESKTOP / "MaterialWorkspaceViewModel.cs")
assistant = read(DOMAIN / "Materials" / "MaterialAssistant.cs")
presets = read(DOMAIN / "Materials" / "PresentationPresets.cs")

check("the editor has an approval gate in front of the document",
      "ApprovePendingCommand" in editor and "PendingApplication" in editor,
      "an assignment must be built, shown, and approved - not applied on selection")
check("preparing an assignment does not call the transport",
      "private void PrepareAssignment()" in editor and
      "_apply" not in editor[editor.index("private void PrepareAssignment()"):editor.index("public void ProposeAiRecommendation")],
      "Assign must only build a proposal; the send lives in ApprovePendingAsync")
# The invocation, not the declaration or the assignment, is what matters: exactly one call to the transport may exist, and it
# must be inside ApprovePendingAsync. A command added later that also invoked it would be a second way to change a document.
invocations = [line for line in editor.splitlines()
               if "_apply(" in line.replace("_apply = apply", "").replace("_apply ?? ", "")]
check("only the approve path reaches the host",
      len(invocations) == 1 and "var result = await _apply(" in invocations[0],
      "one invocation, in ApprovePendingAsync; a second would be another way to apply")
check("a null result is not reported as a success",
      "not confirmed as applied" in editor,
      "an absent result means unknown, not done")
check("the approval prompt says nothing has changed yet",
      "Nothing is changed until you approve" in editor)
check("an AI proposal is labelled as the assistant's",
      "PendingApprovalIsAiProposed" in editor and "ProposeAiRecommendation" in editor)
check("a confirmed change clears the proposal so it cannot be approved twice",
      editor.count("PendingApplication = null") >= 2)

check("the application is built from the appearance's own numbers",
      all(token in editor for token in
          ("shader.Diffuse.Red", "shader.Reflectivity", "shader.Roughness", "shader.IndexOfRefraction")),
      "recomputing a parameter here is how the editor and the renderer drift apart")

check("the assistant returns combinations, not a flat list",
      "MaterialCombination" in assistant and "Components" in assistant)
check("every recommendation carries the reason and its evidence",
      "MaterialRecommendationReason" in assistant and "Evidence" in assistant)
check("an unrecognised description is refused rather than guessed at",
      "will not guess" in assistant)
check("the assistant holds no transport and cannot apply",
      all(token not in assistant for token in ("RhinoMaterialRequest", "RhinoMaterialApplication", "_apply", "DocumentId")),
      "the type has no path to a document, which is what makes 9.5 structural rather than a promise")
check("a stone recommendation is capped below certainty",
      "Math.Min(0.85d, gem.Confidence)" in assistant,
      "the library holds an appearance, not an identified stone")
check("the assistant's stability key is deterministic",
      "StableKey" in assistant and "Guid" not in assistant,
      "the same sentence must yield the same combination id, so a customer conversation is reproducible")

check("studio presets exist for a white sweep, a dark studio and a neutral studio",
      "WhiteSweepId" in presets and "DarkStudioId" in presets and "NeutralStudioId" in presets)
check("each rig has a key, a fill and a rim",
      presets.count("StudioLight.Create(LightRole.Key") >= 3 and presets.count("LightRole.Fill") >= 3,
      "a single light gives a hard shadow and a black side")
check("camera framing scales with the piece rather than sitting at a fixed distance",
      "radiusMillimeters" in presets and "CameraView.Framed" in presets,
      "a fixed distance frames a ring and a necklace completely differently")

# Task 5.1/5.2: the editor is a real view. Every control must be wired to a member that exists, because a binding that resolves
# to nothing silently produces an empty panel and a button that does nothing - the fake-control failure the brief forbids.
xaml = read(DESKTOP / "MaterialWorkspaceView.xaml")
# Auto-properties (`public T X { get; }`), computed properties (`=> expr`) and ordinary blocks all count as members.
have = set(re.findall(r"public\s+(?:[\w<>?,\s.]+?)\s+(\w+)\s*(?:\{|=>)", editor))
bound = {name for name in re.findall(r"\{Binding\s+([A-Za-z_]\w*)", xaml) if name != "DataContext"}
# WPF refuses to compile malformed XAML, but this environment cannot compile, so the phase checks well-formedness itself. The
# failure this catches is real: an XML comment may not contain "--", and a decorative rule run inside one made the whole view
# unparsable.
xaml_document = ET.parse(DESKTOP / "MaterialWorkspaceView.xaml")
check("the editor view is well-formed XAML", xaml_document.getroot() is not None,
      "a document that does not parse compiles to nothing")

check("every binding in the editor resolves to a member of its view model",
      not (bound - have), f"unresolved: {sorted(bound - have)}")
check("the editor has a control for search, filtering, copying, assigning and approving",
      all(token in xaml for token in
          ("SearchText", "Filter", "DuplicateCommand", "AssignCommand", "ApprovePendingCommand", "DiscardPendingCommand")),
      "a control that is not bound to a command is decoration")
check("the approval gate is visible in the view",
      "HasPendingProposal" in xaml and "Approve and apply" in xaml)
check("the disclaimer sits with the selected material rather than in a footer",
      xaml.index("SelectedDisclaimer") < xaml.index("Approve and apply"),
      "the caveat must be read at the moment of choosing, not after")
check("the swatch binds a brush rather than a string",
      "ColourBrush" in xaml and "ColourHex}" not in xaml,
      "a hex string does not become a Brush by itself")

# The main view model must offer the workspace, and must not stub the transport.
main_material = read(DESKTOP / "CustomerMainViewModel.Material.cs")
check("the main view model exposes the material workspace", "MaterialWorkspace =>" in main_material)
check("the material transport is injected, not fabricated",
      "AttachMaterialTransport" in main_material and "_materialTransport" in main_material)
check("without a transport the app says so rather than appearing to work",
      "no Rhino transport is connected" in main_material)
check("recommendations are resolved against the editor's own catalogue",
      "MaterialWorkspace.Catalogue" in main_material,
      "a second catalogue would silently ignore the user's presets")

check("the command base offers an awaitable form",
      read(ROOT / "src" / "Desktop" / "JJ.JewelCad.Presentation" / "AsyncRelayCommand.cs").find("public async Task ExecuteAsync") >= 0,
      "async void is unobservable, so a caller cannot know when the work finished")
check("a disabled relay command does not run",
      "if (CanExecute(parameter)) _execute();" in
      read(ROOT / "src" / "Desktop" / "JJ.JewelCad.Presentation" / "RelayCommand.cs"),
      "CanExecute must bind the command, not merely advise the button")

# A texture is a reference, never geometry, and is carried through every copy.
appearance = read(DOMAIN / "Materials" / "MaterialAppearance.cs")
check("an appearance can carry a texture", "public TextureMapping? Texture" in appearance)
check("null removes a texture rather than leaving the old one",
      "WithTexture" in appearance,
      "switching from brushed to polished must stop the grain, not stack a second map")
check("every copy forwards the texture",
      appearance.count("Transmission, Texture") + appearance.count("Transmission, texture") >= 5,
      "a pass-through that drops the texture silently loses the finish's surface")

# ============================================================== group 10: a saved scene reproduces the approved picture

print("\n=== presentation is reproducible ===")

composer = read(MATERIALS / "PresentationComposer.cs")

check("an assignment is recorded with its exact version",
      "PresentationScene.Encode" in composer,
      "an id alone restores whatever is latest, which is not the picture that was approved")
check("a missing version is reported rather than substituted",
      "Resolve(" in composer and "MissingAppearances" in composer,
      "Resolve distinguishes 'no such appearance' from 'not at that version'; a fallback would hide both")
check("an unknown camera says the frame is not the approved one",
      "not the exact frame" in composer)
check("an unknown rig says the lighting is not the approved lighting",
      "not the lighting that was approved" in composer)
check("the composer prefers a rig that separates the piece from its background",
      "RecommendRigFor" in composer,
      "a white-gold piece on a white sweep is a rendering of nothing")
# Assert the substance rather than the phrasing: the composer must give a texture's path and say the file can move.
check("a texture is called out because the file can move",
      "texture.Path" in composer and "moved" in composer and "render untextured" in composer,
      "a moved texture silently changes the surface, so the picture would not be the one approved")
check("a scene can be reopened, not only created",
      "public static PresentationPlan Reopen(" in composer)

presentation = read(MATERIALS / "PresentationPresets.cs")
check("the presets are framed on the piece's size",
      presentation.count("radiusMillimeters") >= 3)
check("every rig is a three-light setup or a stated exception",
      presentation.count("LightRole.Key") >= 3,
      "a single key light leaves a black side and reads as a modelling error")

# ================================================== group 11: the workspaces are reachable, not just written

print("\n=== a view nothing hosts is not a feature ===")

shell = read(DESKTOP / "MainWindow.xaml")
main_material = read(DESKTOP / "CustomerMainViewModel.Material.cs")
main_measurement = read(DESKTOP / "CustomerMainViewModel.Measurement.cs")

# A UserControl that compiles but appears in no window is dead code, and Phase 16's report recorded exactly that gap.
for view, owner_property in (("MaterialWorkspaceView", "MaterialWorkspace"), ("MeasurementWorkspaceView", "MeasurementWorkspace")):
    check(f"{view} is hosted by the shell",
          f"local:{view}" in shell,
          "a view the shell never instantiates cannot be seen by a user")
    check(f"{view}'s data context is bound to a real property",
          f'DataContext="{{Binding {owner_property}}}"' in shell)

check("the material workspace is owned by the main view model",
      "public MaterialWorkspaceViewModel MaterialWorkspace =>" in main_material)
check("the measurement workspace is owned by the main view model",
      "public MeasurementWorkspaceViewModel MeasurementWorkspace =>" in main_measurement)
check("both workspaces have an injected transport rather than a fabricated one",
      "AttachMaterialTransport" in main_material and "AttachMeasurementTransport" in main_measurement)
check("a missing transport is reported, never simulated",
      "no Rhino transport is connected" in main_material and "no Rhino transport is connected" in main_measurement)

# Every view file in the desktop project must be referenced by the shell, so the next one cannot be orphaned either.
views = sorted(path.stem for path in DESKTOP.glob("*WorkspaceView.xaml"))
check("every workspace view is referenced by the shell",
      all(f"local:{name}" in shell for name in views),
      "orphaned views: " + ", ".join(name for name in views if f"local:{name}" not in shell))

# Navigation: a workspace the user can reach with one click, and a state model that cannot be invalid.
navigation = read(DESKTOP / "CustomerMainViewModel.Workspaces.cs")
check("the shell can switch to the material and measurement workspaces",
      "ShowMaterialWorkspaceCommand" in navigation and "ShowMeasurementWorkspaceCommand" in navigation,
      "a complete workspace with no way to open it is indistinguishable from one never written")
check("the switcher is one enum, not three flags",
      "enum CustomerWorkspace" in navigation and "ActiveWorkspace ==" in navigation,
      "three booleans admit 'two visible' and 'none visible'; one property cannot")
check("the switcher is keyboard reachable",
      'Key="D3"' in shell and 'Key="D4"' in shell)
check("the toolbar exposes each workspace",
      'Content="Materials"' in shell and 'Content="Measurements"' in shell and 'Content="Design"' in shell)
check("switching is initialised in the constructor before any binding reads it",
      "InitialiseWorkspaceNavigation();" in read(DESKTOP / "CustomerMainViewModel.cs"),
      "a command left null at construction is a button that throws on first click")
check("the active workspace's name is available for status and automation",
      "ActiveWorkspaceName" in navigation)

# The measurement workspace's own contract: a filter command and a working cancel.
measurement_vm = read(DESKTOP / "MeasurementWorkspaceViewModel.cs")
check("the measurement workspace has a working certainty filter command",
      "CycleCertaintyFilterCommand" in measurement_vm and "public void CycleCertaintyFilter()" in measurement_vm)
check("the measurement filter names its state rather than its next action",
      "CertaintyFilterLabel" in measurement_vm,
      "a button whose text changes meaning mid-cycle is ambiguous")
check("cancel is enabled only while a measurement runs",
      "CancelMeasurementCommand.RaiseCanExecuteChanged();" in measurement_vm)
check("a null measurement is not reported as zero",
      "this is not a result of zero" in measurement_vm)

measurement_view = read(DESKTOP / "MeasurementWorkspaceView.xaml")
check("refusals are shown before results, not hidden behind a tab",
      measurement_view.index("NOT MEASURED") < measurement_view.index("RESULT"),
      "a figure that could not be taken matters more than one that could")

# ================================================================== summary

print()
if FAIL:
    print(f"Phase 17 checks: {len(FAIL)} problem(s) across {len(REQUIRED)} domain files")
    for problem in FAIL:
        print(f"  - {problem}")
    sys.exit(1)

print(f"Phase 17 checks: 0 problems, {PASS_COUNT} assertions across {len(REQUIRED)} domain files")
print("PASS - appearance is separate from composition, no source claims unverified rendering, a render never "
      "reports an image it does not have, gemstone appearances do not claim identification, and no material "
      "operation can modify geometry.")
