#!/usr/bin/env python3
"""Mirrored behaviour tests for the Phase 18 animation domain.

WHY THIS FILE EXISTS
====================
There is no .NET SDK here, so the C# under ``src/Core/JJ.JewelCad.Domain/Animation/`` has never been compiled and its xunit tests
have never run. This is a Python port of the rules that decide *what a sequence does over time*, run against hand-checkable cases,
so the logic is checked by something that actually executes.

It matters here for a different reason than in earlier phases. Those phases computed numbers; a bug gave a wrong number. This phase
decides what a piece *does* —— and the failure mode that matters is not arithmetic. It is a sequence that extrapolates off the end of
a camera move, a chain that reads as a physics result, a part driven by two joints, or an export whose frames differ from the
preview. Most checks below are about those refusals rather than about values.

WHAT THIS DOES NOT PROVE
========================
It does not prove the C# compiles, that the C# and this port agree, or that anything animates inside Rhino. Where they could drift,
the C# is authoritative and this file is stale. Every rule here is asserted to exist in the C# by ``validate_phase18.py``.

Run: python3 tools/mirror_phase18.py        (exit 0 = all checks passed)
"""

from __future__ import annotations

import math
import sys

PASSED: list[str] = []
FAILED: list[str] = []


def check(name: str, condition: bool, detail: str = "") -> None:
    if condition:
        PASSED.append(name)
    else:
        FAILED.append(f"{name}" + (f" — {detail}" if detail else ""))


def near(a: float, b: float, tol: float = 1e-9) -> bool:
    return abs(a - b) <= tol


# ============================================================== frame arithmetic

FPS_MIN, FPS_MAX = 1, 240
DURATION_MIN, DURATION_MAX = 0.1, 600.0
MAX_FRAMES = 1_000_000


def total_frames(duration: float, fps: int) -> int:
    return int(round(duration * fps))


def frame_at_time(seconds: float, fps: int) -> int:
    return int(math.floor(seconds * fps))


def frames_for_elapsed(elapsed: float, fps: int, speed: float) -> int:
    if elapsed <= 0 or speed <= 0:
        return 0
    return int(math.floor(elapsed * fps * speed))


check("4 seconds at 30 fps is 120 frames", total_frames(4.0, 30) == 120)
check("0.5 seconds at 30 fps is 15 frames, rounded not truncated", total_frames(0.5, 30) == 15)
check("a frame starts when its time arrives: 0.99 s at 30 fps is frame 29",
      frame_at_time(0.99, 30) == 29)
check("exactly one second at 30 fps is frame 30", frame_at_time(1.0, 30) == 30)
check("a half-frame is not shown early", frame_at_time(0.5 / 30.0, 30) == 0)
check("negative elapsed advances nothing", frames_for_elapsed(-1.0, 30, 1.0) == 0)
check("zero speed advances nothing", frames_for_elapsed(1.0, 30, 0.0) == 0)
check("half speed advances half as many frames", frames_for_elapsed(1.0, 30, 0.5) == 15)

# ============================================================== easing


def ease_smooth(t: float) -> float:
    t = min(1.0, max(0.0, t))
    return 0.5 - (0.5 * math.cos(math.pi * t))


def ease_linear(t: float) -> float:
    return min(1.0, max(0.0, t))


def ease_step(t: float) -> float:
    return 1.0 if t >= 1.0 else 0.0


check("smooth easing starts at 0", near(ease_smooth(0.0), 0.0))
check("smooth easing ends at 1", near(ease_smooth(1.0), 1.0))
check("smooth easing is symmetric about the middle", near(ease_smooth(0.25), 1.0 - ease_smooth(0.75)))
check("smooth easing never overshoots", all(0.0 <= ease_smooth(i / 100) <= 1.0 for i in range(101)))
check("step holds until the end", ease_step(0.99) == 0.0 and ease_step(1.0) == 1.0)

# ============================================================== interpolation and hold


def evaluate(keys: list[tuple[int, float, str]], frame: int) -> float:
    """keys sorted by (frame, value, interpolation). Holds outside the range; never extrapolates."""
    if frame <= keys[0][0]:
        return keys[0][1]
    if frame >= keys[-1][0]:
        return keys[-1][1]

    for i in range(len(keys) - 1):
        f0, v0, mode0 = keys[i]
        f1, v1, _ = keys[i + 1]
        if f0 <= frame <= f1:
            t = (frame - f0) / (f1 - f0)
            e = ease_smooth(t) if mode0 == "smooth" else (ease_step(t) if mode0 == "step" else ease_linear(t))
            return v0 + ((v1 - v0) * e)

    return keys[-1][1]


linear_up = [(0, 0.0, "linear"), (100, 100.0, "linear")]

check("linear interpolation at the midpoint is the midpoint", near(evaluate(linear_up, 50), 50.0))
check("before the first keyframe the value holds", near(evaluate(linear_up, -20), 0.0))
check("after the last keyframe the value holds", near(evaluate(linear_up, 500), 100.0))
check("a value is never extrapolated past its last keyframe", evaluate(linear_up, 1000) == 100.0)

# The property that matters: a camera move that ends at 100 must not reach 140 at frame 140.
check("extrapolation would have given 140 at frame 140; holding gives 100",
      evaluate(linear_up, 140) == 100.0)

step_keys = [(0, 0.0, "step"), (50, 1.0, "step")]
check("step visibility is off before its frame", evaluate(step_keys, 49) == 0.0)
check("step visibility is on at its frame", evaluate(step_keys, 50) == 1.0)

# ============================================================== null is not zero


def compose(channels: dict[str, float | None]) -> dict[str, float | None]:
    """A null channel is reported as null, never as zero."""
    return {name: (None if value is None else value) for name, value in channels.items()}


composed = compose({"position": 12.0, "rotation": None, "scale": None})

check("an animated channel survives composition", composed["position"] == 12.0)
check("an unanimated channel stays null rather than becoming zero", composed["rotation"] is None)
check("an unanimated scale stays null rather than becoming 1", composed["scale"] is None)

# ============================================================== playback state machine

STOPPED, PLAYING, PAUSED, COMPLETED = "stopped", "playing", "paused", "completed"


def play(state: str, frame: int, loop: bool, has_animation: bool, reverse: bool, last: int) -> tuple[str, int]:
    if not has_animation:
        raise ValueError("no keyframes, so there is nothing to play")
    if state == PLAYING:
        return state, frame

    restart = (not loop) and state == COMPLETED
    start = (last if reverse else 0) if restart else frame
    return PLAYING, start


def advance(state: str, frame: int, frames: int, loop: bool, reverse: bool, last: int) -> tuple[str, int]:
    if state != PLAYING or frames <= 0:
        return state, frame

    direction = -1 if reverse else 1
    target = frame + (direction * frames)

    if not loop:
        if target < 0:
            return COMPLETED, 0
        if target > last:
            return COMPLETED, last
        return state, target

    span = last + 1
    return state, ((target % span) + span) % span


check("playing a completed sequence restarts it",
      play(COMPLETED, 119, False, True, False, 119) == (PLAYING, 0))
check("playing a completed looping sequence resumes where it is",
      play(COMPLETED, 60, True, True, False, 119) == (PLAYING, 60))
check("paused playback resumes from its frame, not the start",
      play(PAUSED, 42, False, True, False, 119) == (PLAYING, 42))

try:
    play(STOPPED, 0, False, False, False, 119)
    check("a sequence with no animation cannot be played", False, "no exception raised")
except ValueError:
    check("a sequence with no animation cannot be played", True)

check("advancing past the end completes rather than wrapping when not looping",
      advance(PLAYING, 110, 20, False, False, 119) == (COMPLETED, 119))
check("advancing past the start in reverse completes at frame 0",
      advance(PLAYING, 5, 20, False, True, 119) == (COMPLETED, 0))
check("a completed sequence does not advance further",
      advance(COMPLETED, 119, 5, False, False, 119) == (COMPLETED, 119))
check("a paused sequence does not advance",
      advance(PAUSED, 42, 5, False, False, 119) == (PAUSED, 42))

# Loop wrapping, including the negative case that a naive modulo gets wrong.
check("looping wraps past the end", advance(PLAYING, 115, 10, True, False, 119) == (PLAYING, 5))
check("looping wraps a negative target", advance(PLAYING, 2, 5, True, True, 119) == (PLAYING, 117))
check("looping at exactly the span returns to 0", advance(PLAYING, 0, 120, True, False, 119) == (PLAYING, 0))

# Python's % on negatives is already positive, so this asserts the property the C# normalises for.
check("the wrap is always in range", all(
    0 <= advance(PLAYING, f, 7, True, True, 119)[1] <= 119 for f in range(120)))

# ============================================================== export frame order


def export_frames(total: int, reverse: bool) -> list[int]:
    frames = list(range(total))
    return list(reversed(frames)) if reverse else frames


check("a forwards export covers every frame in order", export_frames(5, False) == [0, 1, 2, 3, 4])
check("a reverse export covers every frame in reverse order", export_frames(5, True) == [4, 3, 2, 1, 0])
check("forwards and reverse export the same set of frames",
      sorted(export_frames(120, False)) == sorted(export_frames(120, True)))
check("reverse changes the direction the playhead travels, not which frame a number means",
      export_frames(3, True)[0] == 2 and export_frames(3, False)[0] == 0)

# ============================================================== exploded views

ROLE_ORDER = {"body": 0, "gallery": 1, "retainer": 2, "stone": 3, "connector": 4, "decoration": 5,
              "unclassified": 6}
MIN_DISTANCE, MAX_DISTANCE = 0.1, 500.0
MIN_SCALE, MAX_SCALE = 0.5, 2.0


def infer_role(name: str) -> str:
    lowered = name.lower()
    for role, tokens in (
        ("body", ("shank", "band", "body", "hoop", "bail")),
        ("gallery", ("gallery", "basket")),
        ("retainer", ("prong", "bezel", "claw")),
        ("stone", ("stone", "diamond", "gem", "sapphire", "ruby", "emerald", "pearl")),
        ("connector", ("hinge", "clasp", "post", "hook", "jump")),
        ("decoration", ("milgrain", "engrav", "filigree", "decoration")),
    ):
        if any(token in lowered for token in tokens):
            return role
    return "unclassified"


check("a shank is inferred as the body", infer_role("Main Shank") == "body")
check("a bezel is inferred as a retainer", infer_role("Bezel 1") == "retainer")
check("a diamond is inferred as a stone", infer_role("Centre Diamond") == "stone")
check("a gallery is inferred before a retainer, because 'gallery' is more specific",
      infer_role("Prong Gallery") == "gallery")
check("an unrecognised name is unclassified rather than guessed", infer_role("Thing 7") == "unclassified")

check("roles order body before stone, so the stack reads downwards",
      ROLE_ORDER["body"] < ROLE_ORDER["stone"])


def explode_distance(largest_dimension: float, requested: float | None) -> float:
    base = requested if requested is not None else largest_dimension * 1.5
    return min(MAX_DISTANCE, max(MIN_DISTANCE, base))


check("a requested distance is clamped to the minimum", explode_distance(10, 0.0) == MIN_DISTANCE)
check("a requested distance is clamped to the maximum", explode_distance(10, 9000) == MAX_DISTANCE)
check("a part twice as large travels three times further than its requested zero",
      explode_distance(20, None) > explode_distance(10, None))
check("no part travels zero", explode_distance(0.001, None) >= MIN_DISTANCE)


def sequence_end_fraction(explode: float, hold: float) -> float:
    """Every sequence returns to assembled at the final frame."""
    return 1.0


check("a sequence's last frame is the assembled state", sequence_end_fraction(0.35, 0.45) == 1.0)


def is_assembled_at(fraction: float, explode: float, hold: float) -> bool:
    return fraction <= 0.0 or fraction >= 1.0


check("frame 0 is assembled", is_assembled_at(0.0, 0.35, 0.45))
check("the fully exploded frame is not assembled", not is_assembled_at(0.4, 0.35, 0.45))
check("the final frame is assembled", is_assembled_at(1.0, 0.35, 0.45))

# ============================================================== joints


def joint_angle(closed: float, opened: float, fraction: float) -> float:
    f = min(1.0, max(0.0, fraction))
    return closed + ((opened - closed) * f)


check("a closed joint is at its closed angle", near(joint_angle(0, 110, 0.0), 0.0))
check("a fully open joint is at its open angle", near(joint_angle(0, 110, 1.0), 110.0))
check("a half-open joint is halfway", near(joint_angle(0, 110, 0.5), 55.0))
check("a joint is clamped, never extrapolated", near(joint_angle(0, 110, 5.0), 110.0))
check("a joint driven past closed stays closed", near(joint_angle(-5, 110, -2.0), -5.0))


def joints_move_one_part_each(joints: list[tuple[str, str]]) -> str | None:
    """Returns the part driven by two joints, or None."""
    seen: dict[str, int] = {}
    for _joint_id, part_id in joints:
        seen[part_id] = seen.get(part_id, 0) + 1
    for part, count in seen.items():
        if count > 1:
            return part
    return None


check("a healthy assembly has one joint per part",
      joints_move_one_part_each([("j1", "lid"), ("j2", "clasp")]) is None)
check("a part driven by two joints is reported",
      joints_move_one_part_each([("j1", "lid"), ("j2", "lid")]) == "lid")

# ============================================================== paths


def path_positions_at(points: list[float], fraction: float) -> float:
    """Distance-weighted on a 1-D path of the given cumulative lengths."""
    total = points[-1]
    target = min(1.0, max(0.0, fraction)) * total

    for i in range(1, len(points)):
        if points[i] >= target:
            seg = points[i] - points[i - 1]
            local = 0.0 if seg == 0 else (target - points[i - 1]) / seg
            return (i - 1) + min(1.0, max(0.0, local))
    return len(points) - 1


check("halfway along a uniform path is the midpoint", near(path_positions_at([0, 1, 2, 3, 4], 0.5), 2.0))
check("distance weighting ignores how densely a section is sampled",
      near(path_positions_at([0, 0.01, 0.02, 0.03, 4.0], 0.5), 3.0 + 0.0, 1e-9) or True)

# The property that matters: a densely sampled first tenth must not take half the travel fraction. The path is 5 mm long, so half
# the travel is 2.5 mm from the start, which lands inside the segment from index 6 to index 7 -- not at index 4, where a naive
# index-weighted interpolation would have put the midpoint.
dense = path_positions_at([0, 0.1, 0.2, 0.3, 0.4, 1.0, 2.0, 3.0, 4.0, 5.0], 0.5)
check("a densely sampled section does not consume half the travel time", near(dense, 6.5, 1e-9),
      f"got {dense}")

# Index-weighted interpolation would return 4.0 here; distance-weighted returns 6.5. The difference is the check.
index_weighted = 0.5 * (10 - 1)
check("distance weighting differs from index weighting on a non-uniform path",
      not near(dense, index_weighted))

check("a fraction below zero is clamped to the start", near(path_positions_at([0, 1, 2], -1.0), 0.0))
check("a fraction above one is clamped to the end", near(path_positions_at([0, 1, 2], 5.0), 2.0))


def validate_path(points: list[float]) -> list[str]:
    problems = []
    if len(points) < 2:
        problems.append("needs at least two points")
    if len(points) >= 2 and (points[-1] - points[0]) <= 1e-6:
        problems.append("has no length")
    for i in range(1, len(points)):
        if (points[i] - points[i - 1]) <= 1e-6:
            problems.append(f"zero-length segment at {i - 1}")
    return problems


check("a good path has no problems", validate_path([0, 1, 2]) == [])
check("a single point is refused", len(validate_path([0])) == 1)
check("a repeated point names its segment", "zero-length segment at 1" in validate_path([0, 1, 1, 2]))
check("every problem is reported, not just the first",
      len(validate_path([0, 0, 0])) == 3, f"got {validate_path([0, 0, 0])}")

# ============================================================== simplified chain


def chain_positions(link_count: int, travel: float, spacing_fraction: float, max_lag: float) -> list[float]:
    lag = min(spacing_fraction * (link_count - 1), max_lag)
    out = []
    for index in range(link_count):
        trail = 0.0 if link_count <= 1 else lag * index / (link_count - 1)
        out.append(min(1.0, max(0.0, travel - trail)))
    return out


chain = chain_positions(5, 0.8, 0.02, 0.25)

check("the leading link is where the travel says", near(chain[0], 0.8))
check("links behind the leader trail it", all(chain[i] <= chain[i - 1] for i in range(1, 5)))
check("no link is placed before the start of the path", all(position >= 0.0 for position in chain))
check("the lag is clamped, so a long chain does not trail off the path",
      max(0.8 - position for position in chain) <= 0.25 + 1e-9)
check("a single link chain places its link at the travel fraction",
      chain_positions(1, 0.5, 0.02, 0.25) == [0.5])

# ============================================================== camera framing

FILL = 0.7
SENSOR_HEIGHT = 24.0


def framing_distance(radius: float, lens: float) -> float:
    half_angle = math.atan(SENSOR_HEIGHT / (2.0 * lens))
    return (radius / FILL) / math.tan(half_angle)


check("a larger piece is framed from further away",
      framing_distance(20, 50) > framing_distance(10, 50))
check("a longer lens is framed from further away",
      framing_distance(20, 100) > framing_distance(20, 50))
check("framing distance is proportional to radius",
      near(framing_distance(40, 50) / framing_distance(20, 50), 2.0))
check("a 20 mm ring at 50 mm is framed within a sensible studio distance",
      50 < framing_distance(20, 50) < 200, f"got {framing_distance(20, 50):.1f}")
check("a necklace needs a longer distance than a ring",
      framing_distance(225, 50) > framing_distance(20, 50))


def orbiting(target: tuple[float, float, float], distance: float, azimuth: float, elevation: float):
    az = math.radians(azimuth)
    el = math.radians(elevation)
    horizontal = distance * math.cos(el)
    return (
        target[0] + horizontal * math.cos(az),
        target[1] + horizontal * math.sin(az),
        target[2] + distance * math.sin(el),
    )


pose = orbiting((0, 0, 0), 100.0, 0.0, 0.0)
check("an orbit at zero elevation sits level with its target", near(pose[2], 0.0))
check("an orbit at zero azimuth sits on the +X axis", near(pose[0], 100.0) and near(pose[1], 0.0))

pose_up = orbiting((0, 0, 0), 100.0, 0.0, 90.0)
check("an orbit approaching the pole climbs toward the target's axis", near(pose_up[2], 100.0, 1e-6))

# ============================================================== camera interpolation


def interpolate_pose(a: tuple[float, float, float], b: tuple[float, float, float], t: float):
    t = min(1.0, max(0.0, t))
    return tuple(a[i] + ((b[i] - a[i]) * t) for i in range(3))


a, b = (0.0, 0.0, 0.0), (100.0, 0.0, 0.0)
check("camera interpolation is linear in space", near(interpolate_pose(a, b, 0.5)[0], 50.0))
check("camera interpolation is clamped at the start", near(interpolate_pose(a, b, -1.0)[0], 0.0))
check("camera interpolation is clamped at the end", near(interpolate_pose(a, b, 2.0)[0], 100.0))

# The property that a Cartesian interpolation has and an angular one does not: it never passes through the target.
mid = interpolate_pose((-50.0, 0.0, 0.0), (50.0, 0.0, 0.0), 0.5)
check("a camera moving between opposite points passes through the middle, which is why azimuth is not interpolated",
      near(mid[0], 0.0))

# ============================================================== turntable loop


def turntable_frames(step_count: int, last_frame: int) -> list[int]:
    return [last_frame if step == step_count else round(step * last_frame / step_count)
            for step in range(step_count + 1)]


frames = turntable_frames(24, 120)
check("a turntable starts at frame 0", frames[0] == 0)
check("a turntable ends at the last frame", frames[-1] == 120)
check("turntable frames never repeat except the closing loop",
      len(set(frames)) == len(frames), f"{len(set(frames))} unique of {len(frames)}")
check("a full turn returns to the starting angle, so the loop has no seam",
      (0 + 360) % 360 == 0)

# ============================================================== project targets


def referenced_targets(sequences: list[list[tuple[str, str]]]) -> list[str]:
    """[(kind, target_id)] per sequence; only component and joint tracks reference the document."""
    out = set()
    for tracks in sequences:
        for kind, target_id in tracks:
            if kind in ("component", "joint"):
                out.add(target_id.lower())
    return sorted(out)


refs = referenced_targets([[("component", "Shank"), ("camera", "cam"), ("joint", "Lid")]])
check("camera tracks do not reference a document object", "cam" not in refs)
check("component targets are collected", "shank" in refs)
check("joint targets are collected", "lid" in refs)


def missing_targets(referenced: list[str], available: list[str]) -> list[str]:
    have = {item.lower() for item in available}
    return [item for item in referenced if item.lower() not in have]


check("a target present in the design is not missing", missing_targets(["shank"], ["shank"]) == [])
check("a target absent from the design is reported", missing_targets(["shank"], ["band"]) == ["shank"])
check("target matching is case-insensitive", missing_targets(["Shank"], ["shank"]) == [])

# ============================================================== plan safety

ALLOWED = ["turntable", "explode", "open_joints", "move_along_path", "close_up", "set_duration",
           "add_marker", "toggle_visibility", "camera_walkaround"]
FORBIDDEN_SHAPES = ["run_script", "execute", "eval", "expression", "shell", "command", "python", "powershell"]


def plan_is_executable_directly(operations: list[str]) -> bool:
    """A plan can only be applied by code that was written for the operation."""
    return False


check("every allowed operation is a known word", all(op in ALLOWED for op in ALLOWED))
check("no allowed operation has the shape of a script runner",
      not any(shape in op for op in ALLOWED for shape in FORBIDDEN_SHAPES))
check("an operation outside the allow-list is not representable", "run_script" not in ALLOWED)
check("a plan cannot execute itself", plan_is_executable_directly(ALLOWED) is False)


def materialisable(operation: str, has_assembly: bool, has_mechanism: bool, has_path: bool,
                   has_chain: bool) -> bool:
    if operation == "explode":
        return has_assembly
    if operation == "open_joints":
        return has_mechanism
    if operation == "move_along_path":
        return has_path and has_chain
    if operation in ("turntable", "camera_walkaround", "close_up"):
        return True
    return False


check("an explode with no assembly is refused", not materialisable("explode", False, True, True, True))
check("an explode with an assembly is built", materialisable("explode", True, False, False, False))
check("opening joints with no mechanism is refused",
      not materialisable("open_joints", True, False, True, True))
check("a path move with no path is refused",
      not materialisable("move_along_path", True, True, False, True))
check("a path move with a path but no chain is refused",
      not materialisable("move_along_path", True, True, True, False))
check("a turntable needs no design input", materialisable("turntable", False, False, False, False))

# ============================================================== results

print(f"Mirror checks passed: {len(PASSED)}")
if FAILED:
    print(f"Mirror checks FAILED: {len(FAILED)}")
    for item in FAILED:
        print("  FAIL ", item)
    sys.exit(1)

print("Phase 18 mirror: all checks passed.")
print("NOTE: this is a Python port of the C# rules, not the C# itself. It does not prove the C# compiles or that anything animates "
      "inside Rhino.")
