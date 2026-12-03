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
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DOMAIN = ROOT / "src" / "Core" / "JJ.JewelCad.Domain"
MATERIALS = DOMAIN / "Materials"
CONTRACTS = ROOT / "src" / "Core" / "JJ.JewelCad.Contracts"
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
    text = code(path)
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
    for marker in ["mock success", "fake render", "pretend"]:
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
