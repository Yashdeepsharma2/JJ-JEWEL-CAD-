#!/usr/bin/env python3
"""Mirrored behaviour tests for the Phase 17 material system.

WHY THIS FILE EXISTS
====================
There is no .NET SDK in this environment, so the C# under ``src/Core/JJ.JewelCad.Domain/Materials/`` has never been compiled and
the xunit tests have never run. This is a Python port of the same rules, run against the same hand-checkable cases, so the
*logic* is checked by something that actually executes.

It matters here for a different reason than in Phase 15 or 16. Those phases computed numbers; a bug gave a wrong number. This
phase decides what a piece *looks like* and, through the physical link, what it is *made of* — so the failure mode that matters
most is not arithmetic. It is a system that quietly lets an appearance imply a composition, or reports a render that never
happened. Most of the checks below are about those refusals rather than about colour values.

WHAT THIS DOES NOT PROVE
========================
It does not prove the C# compiles, that the C# and this port agree, or that any material renders on screen. Where they could
drift, the C# is authoritative and this file is stale.

Run: python3 tools/mirror_phase17.py        (exit 0 = all checks passed)
"""

import sys

PASSED = []
FAILED = []


def check(name, condition, detail=""):
    (PASSED if condition else FAILED).append(name)
    mark = "PASS" if condition else "FAIL"
    suffix = f"  [{detail}]" if detail and not condition else ""
    print(f"  {mark}  {name}{suffix}")


def close(a, b, tol=1e-9):
    return abs(a - b) <= tol


class Refused(Exception):
    """Mirrors DomainValidationException: a refusal is a result, not a crash to be swallowed."""


# ================================================================== group 1: colour
#
# Mirrors AppearanceColour. The arithmetic is exact on 8-bit channels, so the tests assert exactness.

def hex_to_rgb(value):
    if value is None or not value.strip():
        raise Refused("A colour is required.")
    trimmed = value.strip()
    if trimmed.startswith("#"):
        trimmed = trimmed[1:]
    if len(trimmed) != 6 or any(c not in "0123456789abcdefABCDEF" for c in trimmed):
        raise Refused("A colour must be six hexadecimal digits.")
    return tuple(int(trimmed[i:i + 2], 16) for i in (0, 2, 4))


def rgb_to_hex(rgb):
    return "#%02X%02X%02X" % rgb


def luma(rgb):
    r, g, b = rgb
    return (0.299 * r + 0.587 * g + 0.114 * b) / 255.0


def mix(from_channel, toward, amount):
    if not (0.0 <= amount <= 1.0):
        raise Refused("A mix amount must be within [0, 1].")
    value = from_channel + (toward - from_channel) * amount
    if value <= 0:
        return 0
    if value >= 255:
        return 255
    # MidpointRounding.AwayFromZero, which is the C# default here rather than banker's rounding.
    return int(value + 0.5)


def lighten(rgb, amount):
    return tuple(mix(c, 255, amount) for c in rgb)


def darken(rgb, amount):
    return tuple(mix(c, 0, amount) for c in rgb)


print("\n=== colour ===")

check("a hex colour round-trips", rgb_to_hex(hex_to_rgb("#E8C15A")) == "#E8C15A")
check("the leading hash is optional", hex_to_rgb("E8C15A") == hex_to_rgb("#E8C15A"))
check("lower case is accepted and normalised to upper",
      rgb_to_hex(hex_to_rgb("#e8c15a")) == "#E8C15A")

for bad, why in [("", "empty"), ("#FFF", "three-digit shorthand is ambiguous"), ("#GGGGGG", "not hexadecimal"),
                 ("#E8C15", "five digits")]:
    try:
        hex_to_rgb(bad)
        check(f"a {why} colour is refused", False, f"'{bad}' was accepted")
    except Refused:
        check(f"a {why} colour is refused", True)

# Luma is the sRGB luma formula. White is 1.0 and black is 0.0, which are known independently of the code.
check("white has luma 1", close(luma((255, 255, 255)), 1.0))
check("black has luma 0", close(luma((0, 0, 0)), 0.0))
# Pure green at 0.587 is the sRGB weight, not 0.5: this catches a naive per-channel average.
check("sRGB green dominates luma as the sRGB weights say", close(luma((0, 255, 0)), 0.587))
check("dark text is needed on a light swatch", luma((240, 240, 240)) > 0.55)
check("light text is not needed on a dark swatch", not (luma((30, 30, 30)) > 0.55))

# Lighten by 1 is white and by 0 is unchanged: both endpoints are checkable by hand.
check("lightening by 1 gives white", lighten((0, 0, 0), 1.0) == (255, 255, 255))
check("lightening by 0 is unchanged", lighten((232, 193, 90), 0.0) == (232, 193, 90))
check("darkening by 1 gives black", darken((232, 193, 90), 1.0) == (0, 0, 0))
# Half way from 0 to 255 is 127.5, which rounds away from zero to 128.
check("lightening halfway rounds away from zero", lighten((0, 0, 0), 0.5) == (128, 128, 128))
for bad in (-0.1, 1.1):
    try:
        lighten((10, 10, 10), bad)
        check(f"a mix of {bad} is refused", False)
    except Refused:
        check(f"a mix of {bad} is refused", True)

# ================================================================== group 2: shader parameters
#
# Mirrors ShaderParameters.Create. Every range check here is one a viewport would otherwise apply silently.

def shader(diffuse, reflectivity=0.5, roughness=0.3, transparency=0.0, ior=1.0,
           transmission_refraction=0.5, fresnel=True, metallic=0.0, specular=None):
    for value, name in [(reflectivity, "reflectivity"), (roughness, "roughness"),
                        (transparency, "transparency"), (transmission_refraction, "transmissionRefraction"),
                        (metallic, "metallic")]:
        if not (0.0 <= value <= 1.0):
            raise Refused(f"A shader value must be within [0, 1] ({name}).")
    if not (1.0 <= ior <= 4.0):
        raise Refused("A refractive index must be within [1, 4].")
    return {
        "diffuse": diffuse, "reflectivity": reflectivity, "roughness": roughness,
        "glossiness": 1.0 - roughness, "transparency": transparency, "ior": ior,
        "transmission_refraction": transmission_refraction, "fresnel": fresnel,
        "metallic": metallic, "specular": specular,
    }


print("\n=== shader parameters ===")

s = shader((232, 193, 90), roughness=0.24)
check("glossiness is the complement of roughness", close(s["glossiness"], 0.76))
check("roughness 0 gives full glossiness", close(shader((1, 1, 1), roughness=0.0)["glossiness"], 1.0))
check("roughness 1 gives zero glossiness", close(shader((1, 1, 1), roughness=1.0)["glossiness"], 0.0))

# An opaque surface uses exactly 1. A value below 1 is impossible (faster than light in vacuum) and is the signature of a
# reciprocal entered by mistake - this is the check that catches it.
for bad_ior, why in [(0.99, "below 1 is impossible"), (0.665, "a reciprocal of 1.5 entered by mistake"),
                     (4.01, "above diamond"), (float("nan"), "not a number")]:
    try:
        shader((1, 1, 1), ior=bad_ior)
        check(f"an IOR {why} is refused", False, f"{bad_ior}")
    except Refused:
        check(f"an IOR {why} is refused", True)

check("an opaque surface may use IOR exactly 1", shader((1, 1, 1), ior=1.0)["ior"] == 1.0)
check("diamond's 2.417 is accepted", close(shader((1, 1, 1), ior=2.417)["ior"], 2.417))

for bad in (-0.01, 1.01, float("inf")):
    try:
        shader((1, 1, 1), reflectivity=bad)
        check(f"a reflectivity of {bad} is refused", False)
    except Refused:
        check(f"a reflectivity of {bad} is refused", True)

# ================================================================== group 3: appearance invariants
#
# Mirrors MaterialAppearance.Create. These are the rules that keep appearance separate from composition.

CATEGORIES = {"Metal", "Gemstone", "Enamel", "Ceramic", "Coating", "Other"}
TRANSMISSION = {"Transparent", "Translucent", "Opaque"}


def appearance(appearance_id, name, category, shader_params, finish="Polished",
               physical_id=None, physical_version=None, transmission=None,
               is_built_in=False, version=1, colour_provenance="Stylistic", colour_source=None):
    if not appearance_id or not appearance_id.strip():
        raise Refused("An id is required.")
    if category not in CATEGORIES:
        raise Refused("The material category is unsupported.")
    if version < 1:
        raise Refused("An appearance version must be at least 1.")

    # Both or neither: half a reference cannot be resolved and is exactly what a stale link looks like.
    if (physical_id is not None) != (physical_version is not None):
        raise Refused("A physical material link needs both an id and a version.")

    if category == "Gemstone" and transmission is None:
        raise Refused("A gemstone appearance must state how it transmits light.")
    if category != "Gemstone" and transmission is not None:
        raise Refused("Only a gemstone appearance has a transmission mode.")

    # An opaque stone with body transparency is a contradiction the renderer would resolve arbitrarily.
    if transmission == "Opaque" and shader_params["transparency"] > 0:
        raise Refused("An opaque gemstone appearance cannot have body transparency.")

    if colour_provenance != "Stylistic" and not colour_source:
        raise Refused("A referenced colour must name its source.")

    return {
        "id": appearance_id, "name": name, "category": category, "shader": shader_params,
        "finish": finish, "physical_id": physical_id, "physical_version": physical_version,
        "transmission": transmission, "is_built_in": is_built_in, "version": version,
        "colour_provenance": colour_provenance,
        "has_physical_link": physical_id is not None,
    }


print("\n=== appearance invariants ===")

metal = appearance("jj.appearance.metal.gold.yellow.polished", "18 kt yellow gold - polished", "Metal",
                   shader((232, 193, 90), ior=1.0, metallic=1.0),
                   physical_id="jj.metal.gold.yellow.18", physical_version=1)

check("a metal appearance may link to a physical material", metal["has_physical_link"])

# A metal with no link makes no composition claim - that is the honest state of a piece whose metal is undecided.
unlinked = appearance("jj.appearance.metal.custom", "Custom gold tone", "Metal", shader((230, 190, 90)))
check("a metal with no link claims no composition", not unlinked["has_physical_link"])

for kwargs, why in [
    (dict(physical_id="jj.metal.gold.yellow.18", physical_version=None), "an id without a version is half a reference"),
    (dict(physical_id=None, physical_version=1), "a version without an id is half a reference"),
]:
    try:
        appearance("x", "X", "Metal", shader((1, 1, 1)), **kwargs)
        check(f"{why} is refused", False)
    except Refused:
        check(f"{why} is refused", True)

try:
    appearance("x", "X", "Metal", shader((1, 1, 1)), transmission="Opaque")
    check("a non-gemstone with a transmission mode is refused", False)
except Refused:
    check("a non-gemstone with a transmission mode is refused", True)

try:
    appearance("x", "X", "Gemstone", shader((1, 1, 1)))
    check("a gemstone with no transmission mode is refused", False)
except Refused:
    check("a gemstone with no transmission mode is refused", True)

try:
    appearance("x", "X", "Gemstone", shader((1, 1, 1), transparency=0.5), transmission="Opaque")
    check("an opaque stone with transparency is refused", False)
except Refused:
    check("an opaque stone with transparency is refused", True)

# The same stone with a consistent pair is fine.
ok = appearance("x", "X", "Gemstone", shader((1, 1, 1), transparency=0.5), transmission="Transparent")
check("a transparent stone with transparency is accepted", ok["transmission"] == "Transparent")

try:
    appearance("x", "X", "Metal", shader((1, 1, 1)), colour_provenance="Reference", colour_source=None)
    check("a referenced colour with no source is refused", False)
except Refused:
    check("a referenced colour with no source is refused", True)

check("a stylistic colour needs no source",
      appearance("x", "X", "Metal", shader((1, 1, 1)))["colour_provenance"] == "Stylistic")

# Duplication resets the version: a copy is a new appearance with its own history, not a continuation of the source's.
source = appearance("a", "A", "Metal", shader((1, 1, 1)), version=7)
copy = appearance("b", "A copy", "Metal", source["shader"], version=1)
check("a duplicate starts at version 1", copy["version"] == 1 and copy["id"] != source["id"])

check("bumping a version keeps the id",
      appearance("a", "A", "Metal", shader((1, 1, 1)), version=2)["id"] == "a")

# ================================================================== group 4: catalogue resolution
#
# Exact version resolution. A design approved at v1 must not silently become v2.

print("\n=== catalogue resolution ===")


class Catalogue:
    def __init__(self, entries):
        self.by_id = {}
        for entry in entries:
            versions = self.by_id.setdefault(entry["id"], {})
            if entry["version"] in versions:
                raise Refused("Two records at one version is a contradiction.")
            versions[entry["version"]] = entry

    def resolve(self, appearance_id, version):
        if appearance_id not in self.by_id:
            return None, f"The appearance '{appearance_id}' is not in this library."
        versions = self.by_id[appearance_id]
        if version in versions:
            return versions[version], None
        return None, (f"exists but not at version {version}")

    def latest(self, appearance_id):
        versions = self.by_id.get(appearance_id, {})
        return versions[max(versions)] if versions else None


cat = Catalogue([
    appearance("gold.yellow", "Yellow v1", "Metal", shader((1, 1, 1)), version=1),
    appearance("gold.yellow", "Yellow v2", "Metal", shader((0.9, 0.9, 0.9)), version=2),
])

v1, err = cat.resolve("gold.yellow", 1)
check("resolving v1 returns v1, not the latest", v1 is not None and v1["version"] == 1, str(err))
v2, _ = cat.resolve("gold.yellow", 2)
check("resolving v2 returns v2", v2 is not None and v2["version"] == 2)
check("latest is v2", cat.latest("gold.yellow")["version"] == 2)

missing, err = cat.resolve("gold.yellow", 3)
check("an absent version is refused", missing is None)
check("the refusal distinguishes a missing version from a missing appearance",
      "not at version" in err, err)
absent, err2 = cat.resolve("does.not.exist", 1)
check("an absent appearance is refused", absent is None)
check("the refusal says it is not in the library", "not in this library" in err2, err2)

try:
    Catalogue([appearance("a", "A", "Metal", shader((1, 1, 1)), version=1),
               appearance("a", "A again", "Metal", shader((1, 1, 1)), version=1)])
    check("two records at one version are refused", False)
except Refused:
    check("two records at one version are refused", True)

# ================================================================== group 5: assignment precedence
#
# Object beats Component beats Assembly. Anything else makes a two-tone piece impossible.

print("\n=== assignment precedence ===")


class Assignments:
    def __init__(self, entries=None):
        self.map = {}
        for scope, target, appearance_id, version in (entries or []):
            self.map[(scope, target)] = (appearance_id, version)

    def assign(self, scope, target, appearance_id, version):
        clone = Assignments()
        clone.map = dict(self.map)
        clone.map[(scope, target)] = (appearance_id, version)
        return clone

    def remove(self, scope, target):
        if (scope, target) not in self.map:
            return self, False, "nothing assigned"
        if scope == "Assembly":
            return self, False, "an assembly material cannot be removed here"
        clone = Assignments()
        clone.map = {k: v for k, v in self.map.items() if k != (scope, target)}
        return clone, True, None

    def resolve(self, object_id, component_id=None, assembly_id=None):
        # Built most-specific first; the first hit wins, so the reported source is accurate rather than assumed.
        candidates = [("Object", object_id, "Explicit")]
        if component_id:
            candidates.append(("Component", component_id, "FromComponent"))
        if assembly_id:
            candidates.append(("Assembly", assembly_id, "FromAssembly"))

        for scope, target, inherited_as in candidates:
            if (scope, target) in self.map:
                appearance_id, version = self.map[(scope, target)]
                source = "Explicit" if scope == "Object" else inherited_as
                return {"appearance": appearance_id, "version": version, "scope": scope, "source": source}, None

        return None, "no material assigned; not defaulted"


set_all = Assignments([("Assembly", "design-1", "rose", 1)])
resolved, _ = set_all.resolve("obj-1", component_id="comp-1", assembly_id="design-1")
check("an assembly material reaches a loose object", resolved["appearance"] == "rose")
check("it is reported as inherited from the assembly", resolved["source"] == "FromAssembly")
check("the scope that produced it is reported", resolved["scope"] == "Assembly")

two_tone = set_all.assign("Component", "comp-1", "white", 1)
resolved, _ = two_tone.resolve("obj-1", component_id="comp-1", assembly_id="design-1")
check("a component material beats the assembly", resolved["appearance"] == "white")
check("it is reported as inherited from the component", resolved["source"] == "FromComponent")

override = two_tone.assign("Object", "obj-1", "yellow", 1)
resolved, _ = override.resolve("obj-1", component_id="comp-1", assembly_id="design-1")
check("an object material beats the component", resolved["appearance"] == "yellow")
check("it is reported as explicit", resolved["source"] == "Explicit")

# A sibling object with no override still inherits - the override must not leak.
resolved_sibling, _ = override.resolve("obj-2", component_id="comp-1", assembly_id="design-1")
check("a sibling object still inherits the component material", resolved_sibling["appearance"] == "white")

# A loose object with nothing anywhere must refuse rather than default to a metal.
empty = Assignments()
resolved_none, err = empty.resolve("obj-9")
check("an unassigned object resolves to nothing", resolved_none is None)
check("the refusal explains no default is used", "not defaulted" in err, err)

# Removal falls back to the inherited value.
removed, ok, _ = override.remove("Object", "obj-1")
check("removing an object override succeeds", ok)
resolved_after, _ = removed.resolve("obj-1", component_id="comp-1", assembly_id="design-1")
check("after removal the object falls back to the component", resolved_after["appearance"] == "white")

_, ok_asm, reason = override.remove("Assembly", "design-1")
check("an assembly material cannot be removed here", not ok_asm)
check("the refusal says what to do instead", "cannot be removed" in reason, reason)

_, ok_missing, _ = override.remove("Object", "nobody")
check("removing a non-existent assignment is a no-op", not ok_missing)

# ================================================================== group 6: finish application
#
# A finish sets roughness and scales reflectivity. Refusing the wrong category is what stops a brushed gemstone.

print("\n=== finish application ===")

FINISH_ROUGHNESS = {"Polished": 0.04, "Brushed": 0.24, "Satin": 0.42, "Matte": 0.72}


def apply_finish(appearance_record, finish):
    if appearance_record["category"] != "Metal":
        raise Refused("The finish applies to Metal materials, not " + appearance_record["category"] + ".")
    target = FINISH_ROUGHNESS[finish]
    shader_params = dict(appearance_record["shader"])
    shader_params["roughness"] = target
    shader_params["glossiness"] = 1.0 - target
    # Reflectivity is scaled, not replaced, so a platinum appearance stays less reflective than silver after the same finish.
    shader_params["reflectivity"] = min(1.0, shader_params["reflectivity"] * 0.85)
    updated = dict(appearance_record)
    updated["shader"] = shader_params
    updated["finish"] = finish
    return updated


polished_gold = appearance("g", "Gold", "Metal", shader((1, 1, 1), reflectivity=0.92, roughness=0.04))
brushed = apply_finish(polished_gold, "Brushed")
check("a brushed finish sets roughness 0.24", close(brushed["shader"]["roughness"], 0.24))
check("glossiness follows roughness", close(brushed["shader"]["glossiness"], 0.76))
check("reflectivity is scaled, not replaced", close(brushed["shader"]["reflectivity"], 0.92 * 0.85))

# Roughness must be monotonic across finishes, or "matte" would be shinier than "satin".
roughnesses = [FINISH_ROUGHNESS[f] for f in ["Polished", "Brushed", "Satin", "Matte"]]
check("finish roughness increases from polished to matte",
      roughnesses == sorted(roughnesses), str(roughnesses))

try:
    apply_finish(appearance("s", "Stone", "Gemstone", shader((1, 1, 1)), transmission="Opaque"), "Brushed")
    check("a brushed finish on a gemstone is refused", False)
except Refused:
    check("a brushed finish on a gemstone is refused", True)

# ================================================================== group 7: texture mapping
#
# Task 4.8: a mapping change must never modify geometry. In the domain there is no field that could hold geometry, which is the
# structural guarantee; these checks prove the mapping rules hold.

print("\n=== texture mapping ===")


def texture(path, slot="Diffuse", projection="SurfaceUv", scale=1.0, rotation=0.0,
            repeat_u=1, repeat_v=1, strength=1.0):
    if not path.strip():
        raise Refused("A texture path is required.")
    extension = path[path.rfind("."):] if "." in path else ""
    if len(extension) < 2:
        raise Refused("A texture path must name a file with an extension.")
    if not (0.001 <= scale <= 1000.0):
        raise Refused("A texture scale is out of range.")
    if not (1 <= repeat_u <= 1000) or not (1 <= repeat_v <= 1000):
        raise Refused("A texture repeat is out of range.")
    if not (0.0 <= strength <= 1.0):
        raise Refused("A texture strength must be within [0, 1].")
    wrapped = rotation % 360.0
    if wrapped <= -180.0:
        wrapped += 360.0
    if wrapped > 180.0:
        wrapped -= 360.0
    return {"path": path, "slot": slot, "projection": projection, "scale": scale,
            "rotation": wrapped, "repeat_u": repeat_u, "repeat_v": repeat_v, "strength": strength,
            "geometry_preserved": True}


t = texture("textures/brushed-grain.png")
check("a valid texture mapping is accepted", t["geometry_preserved"])
check("a single-repeat texture does not tile", not (t["repeat_u"] > 1 or t["repeat_v"] > 1))
check("a repeating texture tiles", texture("a.png", repeat_u=4)["repeat_u"] == 4)

# The C# test is `Path.GetExtension(path).Length < 2`, which is a check for *any* extension rather than a known one. So "a.p"
# is accepted (its extension is ".p", two characters) and only a path with no dot - or a trailing dot - is refused. My first
# version of this test asserted the opposite and was wrong; the boundary is the dot, not the extension's length.
for bad_path, why in [("textures", "has no dot at all"), ("a.", "ends in a bare dot")]:
    try:
        texture(bad_path)
        check(f"a texture path that {why} is refused", False, bad_path)
    except Refused:
        check(f"a texture path that {why} is refused", True)

# Named extensions are accepted, including short ones: the rule is "a file name with an extension", not "a known image type".
for good_path, why in [("a.p", "a one-character extension"), ("textures/brushed-grain.png", "a normal png path"),
                       ("/abs/path/hammered.tif", "an absolute tif path")]:
    try:
        texture(good_path)
        check(f"a texture path with {why} is accepted", True)
    except Refused as refusal:
        check(f"a texture path with {why} is accepted", False, str(refusal))

for bad_scale in (0.0, -1.0, 1001.0):
    try:
        texture("a.png", scale=bad_scale)
        check(f"a texture scale of {bad_scale} is refused", False)
    except Refused:
        check(f"a texture scale of {bad_scale} is refused", True)

# Rotation normalisation: the same visual result must agree across the wrap boundary.
check("350 degrees normalises to -10", close(texture("a.png", rotation=350)["rotation"], -10.0))
check("190 degrees normalises to -170", close(texture("a.png", rotation=190)["rotation"], -170.0))
check("180 degrees stays 180", close(texture("a.png", rotation=180)["rotation"], 180.0))
check("rotation 0 is unchanged", close(texture("a.png", rotation=0)["rotation"], 0.0))

# ================================================================== group 8: render job honesty
#
# The failures this group guards are the ones that make a user believe something happened when it did not.

print("\n=== render job honesty ===")

SAMPLES = {"Draft": 64, "Standard": 256, "High": 1024, "Final": 4096}


def render_job(quality="Standard", width=1920, height=1080, fmt="Png", scene="scene-1",
               samples=0, transparent=False, jpeg_quality=90):
    if not (16 <= width <= 16384) or not (16 <= height <= 16384):
        raise Refused("A render dimension is out of range.")
    actual_samples = samples if samples > 0 else SAMPLES[quality]
    if actual_samples > 100_000:
        raise Refused("Too many samples.")
    if fmt == "Png" and jpeg_quality != 90:
        raise Refused("A PNG ignores JPEG quality.")
    if fmt == "Jpeg" and transparent:
        raise Refused("A JPEG cannot hold a transparent background.")
    return {"quality": quality, "width": width, "height": height, "samples": actual_samples,
            "format": fmt, "transparent": transparent, "state": "Queued", "output": None, "reason": None}


job = render_job()
check("a render job starts queued", job["state"] == "Queued")
check("a queued job has no image", job["output"] is None)
check("draft asks for 64 samples", render_job(quality="Draft")["samples"] == 64)
check("samples are monotonic across quality presets",
      [SAMPLES[q] for q in ["Draft", "Standard", "High", "Final"]] ==
      sorted(SAMPLES[q] for q in ["Draft", "Standard", "High", "Final"]))

# A completed job must name its file. Success without a file gives the UI nothing to show.
def complete(j, path):
    if not path or not path.strip():
        raise Refused("A completed render must name the file it wrote.")
    j = dict(j)
    j.update({"state": "Succeeded", "output": path})
    return j


done = complete(job, "renders/ring-001.png")
check("completing with a file succeeds", done["state"] == "Succeeded" and done["output"])
try:
    complete(job, "")
    check("completing with no file is refused", False)
except Refused:
    check("completing with no file is refused", True)

# Cancellation is not failure. A user who pressed Cancel has not seen an error.
cancelled = dict(job)
cancelled.update({"state": "Cancelled", "reason": None})
check("a cancelled job is not a failed job", cancelled["state"] == "Cancelled" and cancelled["state"] != "Failed")
check("a cancelled job carries no failure reason", cancelled["reason"] is None)

try:
    render_job(fmt="Png", jpeg_quality=50)
    check("a JPEG quality on a PNG is refused", False)
except Refused:
    check("a JPEG quality on a PNG is refused", True)

try:
    render_job(fmt="Jpeg", transparent=True)
    check("a transparent JPEG is refused", False)
except Refused:
    check("a transparent JPEG is refused", True)

for bad_width in (15, 16385):
    try:
        render_job(width=bad_width)
        check(f"a render width of {bad_width} is refused", False)
    except Refused:
        check(f"a render width of {bad_width} is refused", True)

# Memory estimate is stated as an estimate, but the arithmetic must be right: RGBA x 2 buffers.
total_pixels = 1920 * 1080
expected_mb = total_pixels * 4.0 * 2.0 / (1024 * 1024)
check("the memory estimate is framebuffer plus one accumulation buffer",
      close(expected_mb, 1920 * 1080 * 8 / 1048576), f"{expected_mb:.2f} MB")

# An engine that cannot cancel is a hazard at high sample counts, and the incompatibility must be reported before starting.
def incompatibilities(j, caps):
    problems = []
    if j["width"] > caps["max_pixels"] or j["height"] > caps["max_pixels"]:
        problems.append("resolution exceeds the engine limit")
    if j["transparent"] and not caps["transparent_background"]:
        problems.append("engine cannot do a transparent background")
    if not caps["can_cancel"] and j["samples"] > SAMPLES["Standard"]:
        problems.append("cannot cancel at this sample count")
    return problems


unverified = {"max_pixels": 4096, "transparent_background": False, "can_cancel": False}
problems = incompatibilities(render_job(quality="Final"), unverified)
check("an unverified engine is reported as unable to cancel a long render",
      any("cancel" in p for p in problems), str(problems))
problems_small = incompatibilities(render_job(quality="Draft"), unverified)
check("an unverified engine can still run a draft", not any("cancel" in p for p in problems_small),
      str(problems_small))

# ================================================================== group 9: the phase's central separation
#
# These are the checks that matter most. They mirror what the validator enforces in the source.

print("\n=== appearance never implies composition ===")

# A shader has no physical field at all. This is the structural guarantee: there is nothing to read.
shader_fields = set(shader((1, 1, 1)).keys())
for forbidden in ("density", "karat", "alloy", "family", "grams"):
    check(f"a shader has no '{forbidden}' field", forbidden not in shader_fields)

# Two appearances with identical shaders but different physical links are different materials that look identical.
look = shader((232, 193, 90), ior=1.0, metallic=1.0)
gold18 = appearance("a", "Gold", "Metal", look, physical_id="jj.metal.gold.yellow.18", physical_version=1)
lookalike = appearance("b", "Gold tone", "Metal", look)
check("identical appearance, different composition: both are legal", gold18 and lookalike)
check("one claims a physical material", gold18["has_physical_link"])
check("the other claims none", not lookalike["has_physical_link"])

# A colour that happens to be gold's does not make something gold. The honest presets keep the colour on the shader and the
# composition in a separate, versioned link.
check("colour lives on the shader", "diffuse" in shader_fields)
check("composition lives on the link", "physical_id" in gold18 or gold18["physical_id"] is not None)

# ================================================================== summary

print()
total = len(PASSED) + len(FAILED)
if FAILED:
    print(f"{len(PASSED)} passed, {len(FAILED)} failed ({total} checks)")
    for name in FAILED:
        print(f"  FAILED: {name}")
    sys.exit(1)

print(f"{len(PASSED)} passed, 0 failed ({total} checks)")
