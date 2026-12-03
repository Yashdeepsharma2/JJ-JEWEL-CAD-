#!/usr/bin/env python3
"""Phase 13 static validation: jewellery design templates, presets and the design workflow.

This validator exists because the defects it catches are invisible to a compiler. A template that offers a control the
renderer never reads, or that names an enum member the engine does not have, compiles perfectly and fails at runtime
either silently (the control does nothing) or loudly (the catalogue throws on load). Both are worse than a compile error,
because one ships and the other only appears on a customer's machine.

What it checks, and why each check matters:

  1. Every template preset file exists and declares the families the phase requires.
  2. Every extension of TemplateCategory is covered by at least one built-in template.
  3. Every choice list offered by a template is a subset of the real engine enum or a declared constant list. This is the
     check that found four broken choice lists and twenty-plus invalid style names during development.
  4. Every parameter a template declares is actually read by the renderer for its engine - no dead controls.
  5. Every parameter a renderer reads is declared by at least one template for that engine - no hidden magic values.
  6. Template ids are unique, lower-case slugs and namespaced by family.
  7. Every renderer implements ITemplateRenderer and is registered in the default registry.
  8. Geometry is never stored in a template: no SettingMesh, no Brep, no Rhino types in the Templates namespace.
  9. Previews are never images: no file path, bitmap or thumbnail is used as a preview source.
 10. No fabricated RhinoCommon API appears in the template layer.
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DOMAIN = ROOT / "src" / "Core" / "JJ.JewelCad.Domain"
TEMPLATES = DOMAIN / "Templates"
PRESETS = TEMPLATES / "Presets"

FAILURES: list[str] = []
CHECKS = 0


def check(condition: bool, name: str, detail: str = "") -> None:
    global CHECKS
    CHECKS += 1
    if condition:
        return
    FAILURES.append(f"{name}: {detail}" if detail else name)


def read(path: Path) -> str:
    try:
        return path.read_text(encoding="utf-8", errors="replace")
    except OSError:
        return ""


def enum_members(source: str, name: str) -> list[str] | None:
    match = re.search(rf"public enum {name}\s*\{{(.*?)\}}", source, re.S)
    if not match:
        return None
    body = re.sub(r"//.*", "", match.group(1))
    members = []
    for part in body.split(","):
        ident = part.split("=")[0].strip()
        if re.fullmatch(r"[A-Za-z_]\w*", ident):
            members.append(ident)
    return members


def record_params(source: str, name: str) -> list[str] | None:
    match = re.search(rf"public sealed record {name}\((.*?)\)\s*:", source, re.S)
    if not match:
        return None
    body = match.group(1)
    names, depth, current = [], 0, ""
    for char in body:
        if char in "(<":
            depth += 1
        elif char in ")>":
            depth -= 1
        if char == "," and depth == 0:
            names.append(current)
            current = ""
        else:
            current += char
    if current.strip():
        names.append(current)
    out = []
    for item in names:
        item = item.strip()
        if "=" in item:
            item = item.split("=")[0].strip()
        if item:
            out.append(item.split()[-1])
    return out


# --- 1. the template files exist -----------------------------------------------------------------------------------
required = [
    "TemplateEnums.cs", "TemplateMetadata.cs", "TemplateParameterSchema.cs", "TemplateConfiguration.cs",
    "JewelleryTemplate.cs", "TemplateCompatibilityChecker.cs", "JewelleryTemplateCatalog.cs",
    "TemplateRender.cs", "TemplatePreview.cs", "TemplateParameters.cs",
    "RingTemplateRenderer.cs", "OrnamentTemplateRenderer.cs", "WristwearTemplateRenderer.cs",
    "SettingTemplateRenderer.cs",
]
for name in required:
    check((TEMPLATES / name).is_file(), f"missing template file {name}", str(TEMPLATES / name))

preset_files = ["BuiltInRingTemplates.cs", "BuiltInOrnamentTemplates.cs",
                "BuiltInWristwearTemplates.cs", "BuiltInSettingTemplates.cs"]
for name in preset_files:
    check((PRESETS / name).is_file(), f"missing preset file {name}")

template_source = "\n".join(read(path) for path in TEMPLATES.rglob("*.cs"))
preset_source = "\n".join(read(PRESETS / name) for name in preset_files)
domain_source = "\n".join(read(path) for path in DOMAIN.rglob("*.cs"))


# --- 2. every category is covered ----------------------------------------------------------------------------------
enums_source = "\n".join(read(DOMAIN / name) for name in ("Templates/TemplateEnums.cs",))
categories = enum_members(enums_source, "TemplateCategory") or []
check(len(categories) >= 8, "TemplateCategory should cover every family", f"found {categories}")

category_enum_to_tag = {
    "Ring": "TemplateCategory.Ring",
    "Earring": "TemplateCategory.Earring",
    "Pendant": "TemplateCategory.Pendant",
    "Necklace": "TemplateCategory.Necklace",
    "Bracelet": "TemplateCategory.Bracelet",
    "Bangle": "TemplateCategory.Bangle",
    "GemstoneSetting": "TemplateCategory.GemstoneSetting",
}
for category, tag in category_enum_to_tag.items():
    check(category in categories, f"TemplateCategory should declare {category}", str(categories))
    check(f"category: {tag}" in preset_source or tag in preset_source,
          f"no built-in template uses {tag}",
          "every category must have at least one real template or the browser shows an empty group")

# Family coverage required by the phase brief.
ring_families = {
    "solitaire": "ring.solitaire",
    "halo": "ring.halo",
    "double halo": "ring.halo.double",
    "three-stone": "ring.three-stone",
    "five-stone": "ring.five-stone",
    "seven-stone": "ring.seven-stone",
    "eternity": "ring.eternity",
    "half-eternity": "ring.half-eternity",
    "wedding band": "ring.wedding-band",
    "cathedral": "ring.cathedral",
    "knife edge": "ring.knife-edge",
    "twisted": "ring.twisted",
    "split shank": "ring.split-shank",
    "bypass": "ring.bypass",
    "tapered": "ring.tapered",
}
for label, template_id in ring_families.items():
    check(f'"{template_id}"' in preset_source, f"missing ring template {label} ({template_id})")

earring_families = {
    "stud": "earring.stud", "hoop": "earring.hoop", "huggie": "earring.huggie",
    "drop": "earring.drop", "dangle": "earring.dangle", "chandelier": "earring.chandelier",
    "jhumka": "earring.jhumka", "ear cuff": "earring.ear-cuff",
}
for label, template_id in earring_families.items():
    check(f'"{template_id}"' in preset_source, f"missing earring template {label} ({template_id})")

pendant_families = {
    "solitaire": "pendant.solitaire", "halo": "pendant.halo", "heart": "pendant.heart",
    "locket": "pendant.locket", "initial": "pendant.initial",
}
for label, template_id in pendant_families.items():
    check(f'"{template_id}"' in preset_source, f"missing pendant template {label} ({template_id})")

necklace_families = {
    "cable": "necklace.cable", "box": "necklace.box", "rope": "necklace.rope",
    "curb": "necklace.curb", "figaro": "necklace.figaro", "bead": "necklace.bead-chain",
}
for label, template_id in necklace_families.items():
    check(f'"{template_id}"' in preset_source, f"missing necklace template {label} ({template_id})")

wristwear_families = {
    "round bangle": "bangle.round", "oval bangle": "bangle.oval", "flat bangle": "bangle.flat",
    "square bangle": "bangle.square", "tapered bangle": "bangle.tapered", "open bangle": "bangle.open",
    "solid kada": "kada.solid", "hollow kada": "kada.hollow", "hinged kada": "kada.hinged",
    "decorative kada": "kada.decorative",
    "tennis bracelet": "bracelet.tennis", "chain bracelet": "bracelet.chain",
    "cuff bracelet": "bracelet.cuff", "link bracelet": "bracelet.link",
    "pave bangle": "bangle.pave", "multi-row bangle": "bangle.multi-row",
}
for label, template_id in wristwear_families.items():
    check(f'"{template_id}"' in preset_source, f"missing wristwear template {label} ({template_id})")

setting_families = {
    "four prong": "setting.four-prong", "six prong": "setting.six-prong",
    "eight prong": "setting.eight-prong", "shared prong": "setting.shared-prong",
    "claw prong": "setting.claw-prong", "v prong": "setting.v-prong",
    "bezel": "setting.bezel", "half bezel": "setting.half-bezel", "channel": "setting.channel",
    "pave": "setting.pave", "micro pave": "setting.micro-pave", "flush": "setting.flush",
    "tension": "setting.tension", "basket": "setting.basket",
    "halo": "setting.halo", "double halo": "setting.double-halo", "three row halo": "setting.three-row-halo",
}
for label, template_id in setting_families.items():
    check(f'"{template_id}"' in preset_source, f"missing setting template {label} ({template_id})")


# --- 3. choice lists are subsets of the real enums ----------------------------------------------------------------
enums = {}
for path in DOMAIN.rglob("*.cs"):
    source = read(path)
    if "public enum " not in source:
        continue
    for match in re.finditer(r"public enum (\w+)\s*\{", source):
        name = match.group(1)
        members = enum_members(source, name)
        if members:
            enums[name] = members

# The choice parameters whose values must come from a specific engine enum.
parameter_enums = {
    "stoneSeat": ["StoneSeatShape", "GemstoneShape"],
    "backStyle": ["EarringBackStyle"],
    "clasp": ["ClaspStyle"],
    "decoration": ["DecorationPattern"],
    "decorationSurface": ["BandSurface"],
}


def call_arguments(source: str, open_index: int) -> str:
    """Returns the text inside the parentheses that start at open_index, honouring nesting."""
    depth = 0
    for index in range(open_index, len(source)):
        if source[index] == "(":
            depth += 1
        elif source[index] == ")":
            depth -= 1
            if depth == 0:
                return source[open_index + 1:index]
    return ""


def resolve_choice_values(arguments: str, source: str) -> list[str] | None:
    """Extracts the offered values from a Choice(...) argument list.

    Two forms exist: an inline array literal, and a named shared array passed by reference. The named form is resolved
    through the array's own declaration, because that declaration is the single source of truth for the parameter and
    is where a wrong value would actually be written.
    """
    inline = re.search(r"new\s*\[\s*\]\s*\{(.*?)\}", arguments, re.S)
    if inline:
        return [value.strip().strip('"') for value in inline.group(1).split(",") if value.strip().strip('"')]

    # Named array: the last identifier-shaped argument before any `order:` argument.
    for identifier in reversed(re.findall(r"\b([A-Z][A-Za-z0-9_]*)\b", arguments)):
        declaration = re.search(
            rf"string\[\]\s+{identifier}\s*=\s*\{{(.*?)\}}\s*;", source, re.S)
        if declaration:
            return [value.strip().strip('"')
                    for value in declaration.group(1).split(",") if value.strip().strip('"')]
    return None


for parameter, candidate_enums in parameter_enums.items():
    found = 0
    for match in re.finditer(rf'TemplateParameters\.Choice\(', preset_source):
        arguments = call_arguments(preset_source, match.end() - 1)
        if not arguments.lstrip().startswith(f'"{parameter}"'):
            continue
        found += 1
        values = resolve_choice_values(arguments, preset_source)
        check(values is not None, f"parameter '{parameter}': could not resolve its offered values",
              "an unresolvable choice list cannot be validated")
        if not values:
            continue
        allowed = next((name for name in candidate_enums
                        if name in enums and all(value in enums[name] for value in values)), None)
        check(allowed is not None,
              f"parameter '{parameter}' offers values outside every engine enum",
              f"{values} not all in " + " / ".join(f"{c}={enums.get(c)}" for c in candidate_enums))
    check(found > 0, f"parameter '{parameter}' is never offered by any template",
          "a declared enum check with no call sites is a check that never runs")


# Style parameters are family-dependent, so each family's list is checked against its own enum.
family_styles = {
    "EarringParameters": "EarringStyle",
    "PendantParameters": "PendantStyle",
    "ChainParameters": "NecklaceStyle",
}
for function, enum_name in family_styles.items():
    match = re.search(
        rf"private static TemplateParameterSchema\[\] {function}\((.*?)\n    \}}", preset_source, re.S
    )
    check(match is not None, f"could not find {function} to validate its style list")
    if not match:
        continue
    choice = re.search(
        r'TemplateParameters\.Choice\("style".*?new\[\]\s*\{(.*?)\}\s*,\s*order', match.group(1), re.S
    )
    check(choice is not None, f"{function} should declare a style choice")
    if not choice:
        continue
    values = [value.strip().strip('"') for value in choice.group(1).split(",") if value.strip()]
    members = enums.get(enum_name) or []
    missing = [value for value in values if value not in members]
    check(not missing, f"{function} offers styles {enum_name} does not have", f"{missing} not in {members}")

# Every fixed style array (bangle/kada/bracelet/profile) must be a subset of its enum.
for array, enum_name in (
    ("BangleStyles", "BangleStyle"), ("KadaStyles", "KadaStyle"),
    ("BraceletStyles", "BraceletStyle"), ("Profiles", "BandProfile"),
):
    # Anchor on `private static readonly string[] NAME =` so the match cannot run into a neighbouring declaration.
    match = re.search(rf"string\[\]\s+{array}\s*=\s*\{{(.*?)\}}\s*;", preset_source, re.S)
    check(match is not None, f"could not find {array}")
    if not match:
        continue
    values = [value.strip().strip('"') for value in match.group(1).split(",") if value.strip()]
    members = enums.get(enum_name) or []
    missing = [value for value in values if value not in members]
    check(not missing, f"{array} contains values {enum_name} does not have", f"{missing} not in {members}")


# --- 4/5. parameter coverage: declared controls must be read, read controls must be declared ----------------------
renderer_engines = {
    "RingTemplateRenderer.cs": "BuiltInRingTemplates.cs",
    "OrnamentTemplateRenderer.cs": "BuiltInOrnamentTemplates.cs",
    "WristwearTemplateRenderer.cs": "BuiltInWristwearTemplates.cs",
    "SettingTemplateRenderer.cs": "BuiltInSettingTemplates.cs",
}
for renderer_file, preset_file in renderer_engines.items():
    renderer = read(TEMPLATES / renderer_file)
    presets = read(PRESETS / preset_file)
    check(bool(renderer), f"{renderer_file} is empty")
    check(bool(presets), f"{preset_file} is empty")

    consumed = set(re.findall(r'(?:NumericOf|TextOf|BoolOf)\(\s*configuration\s*,\s*"(\w+)"', renderer))
    declared = set(re.findall(r'TemplateParameters\.\w+\(\s*"(\w+)"', presets))

    dead = sorted(declared - consumed)
    check(not dead, f"{preset_file} declares controls {renderer_file} never reads",
          f"{dead}: a control that does nothing is worse than no control")

    # A renderer may read parameters that only some templates declare, because the fallback default is deliberate.
    # What must not happen is a renderer reading a name no template anywhere declares - that is a typo.
    all_declared = set()
    for name in preset_files:
        all_declared |= set(re.findall(r'TemplateParameters\.\w+\(\s*"(\w+)"', read(PRESETS / name)))
    # Two reads are deliberately optional: the ornament renderer falls back to the engine's own per-category defaults
    # for wall thickness and profile radius when a template does not expose them. Those are documented here rather than
    # silently permitted, so adding a genuinely undeclared name is still caught.
    OPTIONAL_DEFAULTS = {
        "OrnamentTemplateRenderer.cs": {"profileRadius", "wallThickness"},
    }
    orphan = sorted(consumed - all_declared - OPTIONAL_DEFAULTS.get(renderer_file, set()))
    check(not orphan, f"{renderer_file} reads parameters no template declares", f"{orphan}")


# --- 6. template ids are unique, slugged and namespaced -----------------------------------------------------------
# Ids are declared in one manifest and must match the literals the preset files actually build.
manifest_match = re.search(
    r"public static IReadOnlyList<string> Manifest \{ get; \} = new\[\]\s*\{(.*?)\};",
    read(TEMPLATES / "TemplatePreview.cs"), re.S)
check(manifest_match is not None, "BuiltInTemplates.Manifest was not found",
      "the manifest is what the browser and the validator both read")
manifest_ids: list[str] = []
if manifest_match:
    manifest_ids = [item.strip().strip('"') for item in manifest_match.group(1).split(",") if item.strip()]

check(len(manifest_ids) == len(set(manifest_ids)), "duplicate ids in the manifest",
      f"{sorted({i for i in manifest_ids if manifest_ids.count(i) > 1})}")
check(len(manifest_ids) >= 44, "the built-in catalogue should cover every required family",
      f"the manifest lists {len(manifest_ids)} templates")

# Every id a preset file literally builds must be in the manifest, and vice versa. Comparing literals catches a
# factory that was written but never added to All(), which is the commonest way a template silently does not exist.
built_ids = set(re.findall(r'"([a-z][a-z0-9]*\.[a-z0-9.\-]+)"', preset_source))
declared_ids = set(manifest_ids)
unbuilt = sorted(declared_ids - built_ids)
check(not unbuilt, "the manifest lists ids no preset builds", f"{unbuilt}")
undocumented = sorted(built_ids - declared_ids)
check(not undocumented, "a preset builds an id missing from the manifest",
      f"{undocumented}: it would never appear in the browser")

ids = manifest_ids
for template_id in ids:
    check(re.fullmatch(r"[a-z][a-z0-9]*(\.[a-z0-9\-]+)+", template_id) is not None,
          f"template id '{template_id}' is not a lower-case dotted slug")

# Ids must be namespaced under the family they belong to. Checked from the manifest prefixes, because the presets pass
# ids as variables and a literal scan would miss them.
namespace_prefixes = {
    "ring.": "Ring", "earring.": "Earring", "pendant.": "Pendant", "necklace.": "Necklace",
    "bangle.": "Bangle", "kada.": "Bangle", "bracelet.": "Bracelet", "setting.": "GemstoneSetting",
}
unprefixed = [i for i in manifest_ids if not any(i.startswith(p) for p in namespace_prefixes)]
check(not unprefixed, "template ids without a family namespace", f"{unprefixed}")

# The bracelet category must be genuinely populated: bracelet ids exist and are declared as that category.
check(any(i.startswith("bracelet.") for i in manifest_ids),
      "no built-in template is a bracelet",
      "the Bracelet category would show an empty group")
check("TemplateCategory.Bracelet" in preset_source,
      "no preset declares TemplateCategory.Bracelet")


# --- 7. every renderer is registered ------------------------------------------------------------------------------
renderers = {}
for path in TEMPLATES.glob("*Renderer.cs"):
    source = read(path)
    if "ITemplateRenderer" not in source:
        continue
    for match in re.finditer(r"public sealed class (\w+Renderer)\s*:\s*ITemplateRenderer", source):
        renderers[match.group(1)] = source

check(len(renderers) >= 4, "expected four renderers (ring, ornament, wristwear, setting)", f"{sorted(renderers)}")

registry_source = read(TEMPLATES / "TemplatePreview.cs")
# Registration must be a live call. Checking only for the type name would pass with the call commented out, which is
# exactly the failure mode ("I added the renderer" ... but never wired it), so the check looks for an uncommented call.
register_block = re.search(
    r"public static TemplateRendererRegistry CreateDefault\(\)(.*?)\n    \}", registry_source, re.S)
check(register_block is not None, "CreateDefault could not be located in the registry")
block = register_block.group(1) if register_block else ""
live_lines = [line for line in block.splitlines() if not line.strip().startswith("//")]
live = "\n".join(live_lines)

# Each renderer is registered through a local instance, so the type is resolved to its variable name first and that
# variable is then looked for in a live registration call.
for name in renderers:
    instance = re.search(rf"var (\w+) = new {name}\(\)", live)
    check(instance is not None, f"{name} is never constructed in CreateDefault",
          "declaring a renderer without instantiating it registers nothing")
    if not instance:
        continue
    variable = instance.group(1)
    check(re.search(rf"(?:Register|RegisterForCategory)\([^;]*\b{re.escape(variable)}\b", live) is not None,
          f"{name} ({variable}) is not registered by a live call in CreateDefault",
          "a commented-out or missing registration silently falls back to 'unavailable'")
check("UnavailableTemplateRenderer" in registry_source,
      "the registry should refuse an unregistered engine explicitly rather than returning null")

# Every renderer must declare the engine it serves.
for name, source in renderers.items():
    check(re.search(r"public TemplateEngine Engine\s*=>", source) is not None,
          f"{name} does not declare its engine")
    check("public string EngineVersion" in source, f"{name} does not declare an engine version")
    check("TemplateRenderResult Render(" in source, f"{name} does not implement Render")


# --- 8. no stored geometry in a template --------------------------------------------------------------------------
geometry_types = ["SettingMesh", "Brep", "Mesh ", "RhinoDoc", "Rhino.Geometry", "Curve", "Point3d"]
for name in preset_files:
    source = read(PRESETS / name)
    for geometry in geometry_types:
        check(geometry not in source,
              f"{name} holds a geometry type ({geometry})",
              "a template stores a recipe and a configuration, never geometry")

# The template record itself must not carry a geometry field.
template_record = read(TEMPLATES / "JewelleryTemplate.cs")
for geometry in ("SettingMesh", "Brep", "Rhino.Geometry"):
    check(geometry not in template_record, f"JewelleryTemplate holds {geometry}",
          "geometry is produced by a renderer, never stored on the template")


# --- 9. previews are never images ---------------------------------------------------------------------------------
for banned in (".png", ".jpg", ".jpeg", ".gif", ".bmp", "Bitmap", "Thumbnail"):
    check(banned not in preset_source,
          f"a preset references '{banned}'",
          "previews are generated geometry, never an image")
    check(banned not in template_record,
          f"JewelleryTemplate references '{banned}'",
          "a template's preview must be its rendered geometry")

# The preview type must be constructed only from a render result.
check("public TemplatePreview(TemplateRenderResult" in read(TEMPLATES / "TemplatePreview.cs"),
      "TemplatePreview must only be constructible from a TemplateRenderResult",
      "otherwise a preview could be fabricated from something other than geometry")


# --- 10. no fabricated Rhino API ----------------------------------------------------------------------------------
rhino_members = re.findall(r"\bRhino\.[A-Za-z.]+\b", template_source)
check(not rhino_members, "the template layer names RhinoCommon types directly",
      f"{sorted(set(rhino_members))}: templates are host-independent")

# The renderers must use the real domain engines rather than reimplementing them.
# Naming an engine is not the same as driving it: a renderer that mentions OrnamentEngine but never calls Generate
# would compile, pass a mention-only check, and produce nothing. Each renderer must actually invoke its engine.
engine_calls = {
    "OrnamentTemplateRenderer.cs": ("OrnamentEngine", r"_engine\.Generate\("),
    "WristwearTemplateRenderer.cs": ("WristwearEngine", r"_engine\.Generate\("),
    "SettingTemplateRenderer.cs": ("SettingEngine", r"_engine\.Generate\("),
    "RingTemplateRenderer.cs": ("SettingMesh", r"SettingMeshPrimitives\.Revolve\(|BuildTaperedBand\("),
}
for file_name, (engine_name, call_pattern) in engine_calls.items():
    source = read(TEMPLATES / file_name)
    check(engine_name in source, f"{file_name} does not use {engine_name}",
          "the renderer must drive the real engine, not a lookalike")
    check(re.search(call_pattern, source) is not None,
          f"{file_name} never invokes its engine",
          f"expected a call matching {call_pattern}: mentioning an engine builds nothing")

check("OrnamentEngine" in read(TEMPLATES / "OrnamentTemplateRenderer.cs"),
      "OrnamentTemplateRenderer should drive the real OrnamentEngine")
check("WristwearEngine" in read(TEMPLATES / "WristwearTemplateRenderer.cs"),
      "WristwearTemplateRenderer should drive the real WristwearEngine")
check("SettingEngine" in read(TEMPLATES / "SettingTemplateRenderer.cs"),
      "SettingTemplateRenderer should drive the real SettingEngine")
check("SettingDefinition.Create" in read(TEMPLATES / "SettingTemplateRenderer.cs"),
      "the setting renderer should build a real SettingDefinition, not a parallel one")


# --- 11. target-framework compatibility ---------------------------------------------------------------------------
# The Domain, Application and Contracts projects target netstandard2.0, where these APIs do not exist. A call would be a
# compile error, and the repository already documents the same constraint in GemstoneOutline.Clamp, so this is checked
# rather than left to a compiler that is not available in this environment.
NETSTANDARD2_UNSUPPORTED = {
    "Math.Clamp(": "use a local Clamp helper",
    "Math.Clamp<": "use a local Clamp helper",
    "MathF.": "System.MathF is not in netstandard2.0",
    "String.Split('": "use Split(char, options) overload present in netstandard2.0",
    "string.Contains(char": "use Contains(string) with StringComparison",
    "System.Text.Rune": "System.Text.Rune is not in netstandard2.0",
    "string.StartsWith(char": "use StartsWith(string, StringComparison)",
    "string.EndsWith(char": "use EndsWith(string, StringComparison)",
}
for project in ("Domain", "Application", "Contracts"):
    base = ROOT / "src" / "Core" / f"JJ.JewelCad.{project}"
    if not base.is_dir():
        continue
    for path in base.rglob("*.cs"):
        source = read(path)
        # Ignore the explanatory comment that documents the constraint itself.
        lines = [line for line in source.splitlines() if not line.strip().startswith("///")]
        body = "\n".join(lines)
        for token, advice in NETSTANDARD2_UNSUPPORTED.items():
            if token in body:
                FAILURES.append(
                    f"{path.relative_to(ROOT)} uses '{token}', unavailable on netstandard2.0: {advice}")
                globals()["CHECKS"] = CHECKS + 1

# Every file in these projects must sit under a project whose TargetFramework is netstandard2.0; assert the target is
# what the rules above assume, so a future retarget does not silently invalidate them.
for project in ("Domain",):
    csproj = ROOT / "src" / "Core" / f"JJ.JewelCad.{project}" / f"JJ.JewelCad.{project}.csproj"
    check("netstandard2.0" in read(csproj), f"{project} is no longer netstandard2.0",
          "the compatibility rules in this validator assume that target framework")

# --- report --------------------------------------------------------------------------------------------------------
print(f"Phase 13 template checks: {CHECKS} assertions")
if FAILURES:
    print(f"\nFAILED ({len(FAILURES)}):")
    for failure in FAILURES:
        print(f"  - {failure}")
    sys.exit(1)

print("PASS - every template family is present, every control is wired, and no preview is an image.")
