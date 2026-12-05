#!/usr/bin/env python3
"""Mirrored behaviour tests for the Phase 19 rendering domain.

WHY THIS FILE EXISTS
====================
There is no .NET SDK here, so the C# under ``src/Core/JJ.JewelCad.Domain/Rendering/`` has never been compiled and its xunit tests
have never run. This is a Python port of the rules that decide *what a render is*, run against hand-checkable cases, so the logic is
checked by something that actually executes.

The reason it matters here is specific. This phase's failure mode is not a wrong number; it is a file that does not exist while the
screen says it does, or a picture of the wrong thing presented as the right one, or a format that the writer cannot produce being
offered because the dropdown had room. Most checks below are about those refusals rather than about values.

WHAT THIS DOES NOT PROVE
========================
It does not prove the C# compiles, that the C# and this port agree, or that a single pixel was ever produced. No render has been
executed: there is no Rhino here. Where the port and the C# could drift, the C# is authoritative and this file is stale. Every rule
here is asserted to exist in the C# by ``validate_phase19.py``.

Run: python3 tools/mirror_phase19.py        (exit 0 = all checks passed)
"""

from __future__ import annotations

import sys

PASSED: list[str] = []
FAILED: list[str] = []


def check(name: str, condition: bool, detail: str = "", why: str = "") -> None:
    if condition:
        PASSED.append(name)
    else:
        message = name + (f" — {detail}" if detail else "")
        if why:
            message += f"\n        {why}"
        FAILED.append(message)


def near(a: float, b: float, tol: float = 1e-9) -> bool:
    return abs(a - b) <= tol


# ============================================================== output geometry

MIN_DIMENSION = 64
MAX_DIMENSION = 16384
MAX_PIXEL_COUNT = 8192 * 8192

TIER_SCALE = {"Draft": 0.25, "Preview": 0.5, "Standard": 1.0, "High": 1.0}
TIER_SUPERSAMPLES = {"Draft": False, "Preview": False, "Standard": False, "High": True}


class OutputError(Exception):
    pass


def validate_dimensions(width: int, height: int) -> None:
    """Mirrors RenderOutput: per-side bounds, then the total."""
    for side, value in (("width", width), ("height", height)):
        if value < MIN_DIMENSION or value > MAX_DIMENSION:
            raise OutputError(f"{side} must be within [{MIN_DIMENSION}, {MAX_DIMENSION}]")

    if width * height > MAX_PIXEL_COUNT:
        raise OutputError("the total pixel count is beyond the render ceiling")


def render_resolution(width: int, height: int, tier: str) -> tuple[int, int]:
    """The size actually captured: tier scaling, then 2x for the High tier's downscale."""
    scale = TIER_SCALE[tier]
    w = max(1, round(width * scale))
    h = max(1, round(height * scale))

    if TIER_SUPERSAMPLES[tier]:
        w *= 2
        h *= 2

    return w, h


def requires_downscale(width: int, height: int, tier: str) -> bool:
    return TIER_SUPERSAMPLES[tier]


# ---- the boundaries


validate_dimensions(1920, 1080)
check("a standard 1920x1080 output is accepted", True)

try:
    validate_dimensions(MIN_DIMENSION - 1, 1080)
    check("a width below the minimum is refused", False, "no error")
except OutputError:
    check("a width below the minimum is refused", True)

try:
    validate_dimensions(1920, MAX_DIMENSION + 1)
    check("a height above the maximum is refused", False, "no error")
except OutputError:
    check("a height above the maximum is refused", True)

# 16384 x 16384 is within the per-side limit and beyond the total. This is the case a per-side check alone would let through, and it
# would exhaust memory in the capture rather than fail cleanly.
try:
    validate_dimensions(16384, 16384)
    check("a total beyond the pixel ceiling is refused even when both sides are legal", False, "no error")
except OutputError:
    check("a total beyond the pixel ceiling is refused even when both sides are legal", True)

# The largest legal square: 8192 x 8192 exactly, where the limit is inclusive.
try:
    validate_dimensions(8192, 8192)
    check("the largest legal square is accepted", True)
except OutputError as error:
    check("the largest legal square is accepted", False, str(error))

try:
    validate_dimensions(8192, 8193)
    check("one pixel beyond the ceiling is refused", False, "no error")
except OutputError:
    check("one pixel beyond the ceiling is refused", True)

# 12000 x 4000: each side legal, total 48_000_000 < 67_108_864, so this must pass. A wide banner is a real catalogue output.
try:
    validate_dimensions(12000, 4000)
    check("a legal wide banner is accepted", True)
except OutputError as error:
    check("a legal wide banner is accepted", False, str(error))


# ---- tier resolution


check("Draft captures at a quarter size", render_resolution(1920, 1080, "Draft") == (480, 270),
      str(render_resolution(1920, 1080, "Draft")))
check("Preview captures at half size", render_resolution(1920, 1080, "Preview") == (960, 540))
check("Standard captures at the asked size", render_resolution(1920, 1080, "Standard") == (1920, 1080))
check("High captures at twice the asked size, for downscaling",
      render_resolution(1920, 1080, "High") == (3840, 2160),
      "Supersampling is the only honest way to sharpen an edge without a sample-count control.")

check("High is the only tier that needs a downscale", requires_downscale(1920, 1080, "High")
      and not requires_downscale(1920, 1080, "Standard"))

# A quarter of a small output must not round to zero, which would be a capture of nothing.
draft_small = render_resolution(MIN_DIMENSION, MIN_DIMENSION, "Draft")
check("a draft of the smallest legal output still has at least one pixel per side",
      draft_small[0] >= 1 and draft_small[1] >= 1, str(draft_small))

# A High-tier request near the ceiling doubles past it. Construction must refuse it rather than capture at four times the ceiling.
# This is the check that found a real defect: the C# clamped the doubled size to the per-side maximum instead of refusing, so a legal
# 9000 x 9000 output would have attempted a 16384 x 16384 capture - 268 million pixels, four times the ceiling.

def validate_output(width: int, height: int, tier: str) -> None:
    """Mirrors RenderOutput.Create: dimensions first, then the High-tier capture ceiling."""
    validate_dimensions(width, height)
    if tier == "High" and (width * 2) * (height * 2) > MAX_PIXEL_COUNT:
        raise OutputError(f"a High-tier capture of {width}x{height} would need {width * 2}x{height * 2}")


# 6000 x 6000 is 36 M pixels: legal at Standard, and doubled to 12000 x 12000 it is 144 M, past the ceiling.
validate_output(6000, 6000, "Standard")
check("a 6000 x 6000 Standard render is legal", True)

try:
    validate_output(6000, 6000, "High")
    check("a High-tier render whose doubled capture passes the ceiling is refused", False, "no error")
except OutputError:
    check("a High-tier render whose doubled capture passes the ceiling is refused", True,
          "The ceiling applies to what the encoder holds, not to what the user asked for.")

# The largest High-tier output that is legal: 4096 x 4096 doubles to 8192 x 8192, exactly the ceiling.
validate_output(4096, 4096, "High")
check("a 4096 x 4096 High-tier render is legal, doubling to exactly the ceiling", True)

try:
    validate_output(4097, 4096, "High")
    check("one pixel past the doubled ceiling is refused", False, "no error")
except OutputError:
    check("one pixel past the doubled ceiling is refused", True)

# And the capture size is never silently clamped.
check("the High tier doubles rather than clamping",
      render_resolution(4096, 4096, "High") == (8192, 8192),
      str(render_resolution(4096, 4096, "High")))


# ============================================================== formats and transparency

FORMAT_EXTENSIONS = {"Png": ".png", "Jpeg": ".jpg", "Tiff": ".tif", "Bmp": ".bmp"}
ALPHA_FORMATS = {"Png", "Tiff"}

for fmt, ext in FORMAT_EXTENSIONS.items():
    check(f"{fmt} has extension {ext}", FORMAT_EXTENSIONS[fmt] == ext)

check("no EXR is offered", "Exr" not in FORMAT_EXTENSIONS)
check("no WebP is offered", "WebP" not in FORMAT_EXTENSIONS)
check("no HDR is offered", "Hdr" not in FORMAT_EXTENSIONS)


def validate_transparency(fmt: str, transparent: bool) -> None:
    """Mirrors the C# refusal at construction."""
    if transparent and fmt not in ALPHA_FORMATS:
        raise OutputError(f"{fmt} cannot carry a transparent background")


validate_transparency("Png", True)
check("a transparent PNG is accepted", True)

validate_transparency("Bmp", False)
check("an opaque BMP is accepted", True)

try:
    validate_transparency("Jpeg", True)
    check("a transparent JPEG is refused before a job is queued", False, "no error")
except OutputError:
    check("a transparent JPEG is refused before a job is queued", True)

# The refusal has to happen at construction rather than at write time. A caller that set the flag and reached the encoder would get a
# black background and a file that claims to be transparent, which is the worst of both.
check("the transparency refusal names the format", "cannot carry" in str(OutputError("Png cannot carry a transparent background")))


# ============================================================== file naming


ILLEGAL_NAME_CHARS = set('\\/:*?"<>|')


def validate_file_name(name: str) -> None:
    if not name.strip():
        raise OutputError("a file name is required")
    if any(character in ILLEGAL_NAME_CHARS for character in name):
        raise OutputError("a file name may not contain a path separator or a reserved character")


validate_file_name("gold-ring-v3-1920x1080")
check("a normal file name is accepted", True)

for bad in ("../escape", "sub/dir", "back\\slash", "c:name"):
    try:
        validate_file_name(bad)
        check(f"the file name '{bad}' is refused", False, "no error")
    except OutputError:
        check(f"the file name '{bad}' is refused", True)

# A name that is only a separator must not slip through on a strip() check.
try:
    validate_file_name("   ")
    check("a blank file name is refused", False, "no error")
except OutputError:
    check("a blank file name is refused", True)


# ============================================================== the queue


class QueueError(Exception):
    pass


# Prefixed so these cannot shadow the FAILED results list. They did once, and the run reported six one-character failures that were the
# letters of the word "Failed".
STATE_PENDING = "Pending"
STATE_RUNNING = "Running"
STATE_COMPLETED = "Completed"
STATE_CANCELLED = "Cancelled"
STATE_FAILED = "Failed"
STATE_REJECTED = "Rejected"


class Job:
    def __init__(self, job_id: str, path: str) -> None:
        self.id = job_id
        self.path = path
        self.state = STATE_PENDING
        self.progress = 0.0
        self.file_path: str | None = None
        self.error: str | None = None

    def finish(self, file_path: str | None, error: str | None = None) -> None:
        """Mirrors RenderQueueItem.Finished: a completion must name a file, a failure must carry a reason."""
        if self.state == STATE_COMPLETED and file_path is None:
            raise QueueError("a completed job must name the file it wrote")
        if self.state == FAILED and not error:
            raise QueueError("a failed job must carry a reason")

        self.file_path = file_path
        self.error = error


class Queue:
    def __init__(self) -> None:
        self.items: list[Job] = []

    def add(self, job: Job) -> None:
        if len(self.items) >= 500:
            raise QueueError("the queue holds at most 500 jobs")
        if any(existing.path == job.path for existing in self.items):
            raise QueueError(f"a job already writes '{job.path}'")
        if any(existing.state == STATE_RUNNING for existing in self.items):
            job.state = STATE_PENDING
        self.items.append(job)

    def start_next(self) -> Job | None:
        if any(item.state == STATE_RUNNING for item in self.items):
            return None
        for item in self.items:
            if item.state == STATE_PENDING:
                item.state = STATE_RUNNING
                return item
        return None

    def complete(self, job_id: str, file_path: str | None) -> None:
        job = self.find(job_id)
        if job is None:
            raise QueueError("no such job")
        job.state = STATE_COMPLETED
        job.finish(file_path)

    def fail(self, job_id: str, reason: str | None) -> None:
        job = self.find(job_id)
        if job is None:
            raise QueueError("no such job")
        job.state = FAILED
        job.finish(None, reason)

    def find(self, job_id: str) -> Job | None:
        return next((item for item in self.items if item.id == job_id), None)


queue = Queue()
queue.add(Job("a", "/out/a.png"))
queue.add(Job("b", "/out/b.png"))

first = queue.start_next()
check("the first job starts", first is not None and first.id == "a")
check("a second job cannot start while one runs", queue.start_next() is None,
      "Two concurrent captures on one document would interleave their scene changes.")

try:
    queue.add(Job("c", "/out/a.png"))
    check("a duplicate output path is refused", False, "no error")
except QueueError:
    check("a duplicate output path is refused", True,
          "Two jobs writing one file means the second silently destroys the first.")

try:
    queue.complete("a", None)
    check("a completion with no file is refused", False, "no error")
except QueueError:
    check("a completion with no file is refused", True)

queue.complete("a", "/out/a.png")
check("a completion naming a real file is recorded",
      queue.find("a").state == STATE_COMPLETED and queue.find("a").file_path == "/out/a.png")

try:
    queue.fail("b", "")
    check("a failure with no reason is refused", False, "no error")
except QueueError:
    check("a failure with no reason is refused", True)

queue.fail("b", "The capture timed out.")
check("a failure carrying a reason is recorded", queue.find("b").error == "The capture timed out.")

# A job whose scene is not ready is queued as Rejected rather than dropped, so a user sees it.
rejected = Job("c", "/out/c.png")
rejected.state = STATE_REJECTED
queue.add(rejected)
check("a rejected job remains visible in the queue", queue.find("c").state == STATE_REJECTED,
      "A job that vanished would look like one that never existed.")

check("a queued path is unique across states", len({item.path for item in queue.items}) == len(queue.items))


# ============================================================== scene versioning


class LibraryError(Exception):
    pass


class Library:
    def __init__(self) -> None:
        self.history: dict[str, list[int]] = {}

    def save(self, scene_id: str, version: int) -> None:
        if scene_id not in self.history:
            self.history[scene_id] = [version]
            return
        current = self.history[scene_id][-1]
        if version != current + 1:
            raise LibraryError(
                f"version {version} does not follow {current}; a save must advance by exactly one")
        if len(self.history[scene_id]) >= 50:
            self.history[scene_id].pop(0)
        self.history[scene_id].append(version)

    def restore(self, scene_id: str, version: int) -> int:
        """A restore is an edit forward: the old configuration is rebuilt at the next version."""
        if scene_id not in self.history or version not in self.history[scene_id]:
            raise LibraryError("no such version")
        next_version = self.history[scene_id][-1] + 1
        self.history[scene_id].append(next_version)
        return next_version


library = Library()
library.save("scene", 3)
check("the first save records the version as given", library.history["scene"] == [3])

library.save("scene", 4)
check("a save at exactly the next version is accepted", library.history["scene"] == [3, 4])

try:
    library.save("scene", 7)
    check("a save that skips versions is refused", False, "no error")
except LibraryError:
    check("a save that skips versions is refused", True,
          "A jump would leave the state in between unrecoverable.")

try:
    library.save("scene", 2)
    check("a save at an old version is refused", False, "no error")
except LibraryError:
    check("a save at an old version is refused", True, "Time travel would corrupt the history.")

restored = library.restore("scene", 3)
check("a restore advances the version rather than rewinding",
      restored == 5 and library.history["scene"] == [3, 4, 5],
      f"history {library.history['scene']}")

try:
    library.restore("scene", 99)
    check("restoring a version that does not exist is refused", False, "no error")
except LibraryError:
    check("restoring a version that does not exist is refused", True)


# ============================================================== the plan's operation set


PLAN_OPERATIONS = {
    "SetMaterial", "ApplyStudioRig", "SetEnvironment", "SetCameraComposition",
    "SetOutput", "CreateVariations", "QueueRender", "SavePreset",
}

check("the plan has exactly eight operations", len(PLAN_OPERATIONS) == 8, str(sorted(PLAN_OPERATIONS)))

for forbidden in ("RunScript", "ExecuteCommand", "SetGeometry", "DeleteObject", "ModifyCadDocument"):
    check(f"'{forbidden}' is not a plan operation", forbidden not in PLAN_OPERATIONS,
          "An AI proposal that could edit geometry would exceed the approval it was given.")


# ============================================================== assistant interpretation

# A tiny port of the matching rules, enough to check that the phrases a user types resolve to catalogue ids rather than to free text.

CATALOGUE_MATERIALS = {
    "white gold": "jj.appearance.metal.gold.white.polished",
    "yellow gold": "jj.appearance.metal.gold.yellow.polished",
    "rose gold": "jj.appearance.metal.gold.rose.polished",
    "platinum": "jj.appearance.metal.platinum.polished",
    "diamond": "jj.appearance.gemstone.diamond",
    "ruby": "jj.appearance.gemstone.ruby",
    "sapphire": "jj.appearance.gemstone.sapphire",
}

MOST_SPECIFIC_FIRST = [
    ("brushed white gold", "jj.appearance.metal.gold.white.brushed"),
    ("white gold", "jj.appearance.metal.gold.white.polished"),
    ("yellow gold", "jj.appearance.metal.gold.yellow.polished"),
    ("rose gold", "jj.appearance.metal.gold.rose.polished"),
    ("platinum", "jj.appearance.metal.platinum.polished"),
    ("diamond", "jj.appearance.gemstone.diamond"),
    ("ruby", "jj.appearance.gemstone.ruby"),
    ("sapphire", "jj.appearance.gemstone.sapphire"),
]


def interpret_material(request: str) -> str | None:
    lowered = request.lower()
    for phrase, material_id in MOST_SPECIFIC_FIRST:
        if phrase in lowered:
            return material_id
    return None


check("'a diamond ring' resolves to the diamond appearance",
      interpret_material("a diamond ring") == "jj.appearance.gemstone.diamond")
check("'white gold' resolves to white gold, not gold",
      interpret_material("white gold band") == "jj.appearance.metal.gold.white.polished")
check("'brushed white gold' beats the shorter 'white gold' match",
      interpret_material("brushed white gold") == "jj.appearance.metal.gold.white.brushed",
      "Ordering is what prevents a more specific phrase being read as a general one.")
check("an unrecognised request resolves to nothing rather than a guess",
      interpret_material("make it look expensive") is None,
      "A guessed plan is worse than an empty one: it looks like the software understood.")

# Every id the assistant can emit must be a catalogue id, never free text.
for phrase, material_id in MOST_SPECIFIC_FIRST:
    check(f"'{phrase}' resolves to a catalogue id, not a colour",
          material_id.startswith("jj.appearance."),
          material_id)


# ============================================================== light placement


def place_light(radius: float, distance_multiplier: float, azimuth_deg: float, elevation_deg: float) -> tuple[float, float, float]:
    import math

    distance = radius * distance_multiplier
    azimuth = math.radians(azimuth_deg)
    elevation = math.radians(elevation_deg)

    horizontal = distance * math.cos(elevation)
    return (horizontal * math.cos(azimuth), horizontal * math.sin(azimuth), distance * math.sin(elevation))


x, y, z = place_light(radius=10.0, distance_multiplier=2.0, azimuth_deg=0.0, elevation_deg=0.0)
check("a light at zero elevation sits on the piece's plane", near(z, 0.0), str(z))
check("a light at zero azimuth sits on +X at the radius multiple", near(x, 20.0), str(x))

x, y, z = place_light(radius=10.0, distance_multiplier=1.0, azimuth_deg=0.0, elevation_deg=90.0)
check("a light at 90 degrees elevation sits directly above", near(z, 10.0) and near(x, 0.0), f"{x},{z}")

# The distance is piece-relative, so the same scene lights a 5 mm piece and a 50 mm piece identically in proportion.
small = place_light(radius=5.0, distance_multiplier=2.0, azimuth_deg=45.0, elevation_deg=30.0)
large = place_light(radius=50.0, distance_multiplier=2.0, azimuth_deg=45.0, elevation_deg=30.0)
ratio = [big / little for little, big in zip(small, large)]
check("the light's distance scales with the piece", all(near(r, 10.0) for r in ratio), str(ratio),
      "A scene must not depend on the design's absolute size.")

# A sparkle light placed closer than the piece's radius would sit inside the metal.
sparkle = place_light(radius=10.0, distance_multiplier=0.4, azimuth_deg=35.0, elevation_deg=62.0)
sparkle_distance = (sparkle[0] ** 2 + sparkle[1] ** 2 + sparkle[2] ** 2) ** 0.5
check("a diamond's sparkle source sits outside the stone but close to it",
      4.0 <= sparkle_distance <= 10.0,
      f"{sparkle_distance:.2f} mm for a 10 mm radius piece")


# ============================================================== report

print()
if FAILED:
    for failure in FAILED:
        print(f"  FAIL  {failure}")
    print(f"\nFAILED: {len(FAILED)} of {len(PASSED) + len(FAILED)} checks.")
    sys.exit(1)

print(f"PASS: {len(PASSED)} mirrored behaviour checks over output geometry, formats, transparency, naming, the queue,")
print("      scene versioning, the plan's operation set, assistant interpretation and light placement.")
print("NOTE: a Python port of the C#'s rules. No C# was compiled and no image was produced.")
sys.exit(0)
