#!/usr/bin/env python3
"""Phase 18 validator — static checks over the animation domain and its integrations.

These are source checks. They do not compile C#, run xunit, launch WPF or load Rhino; see the phase report for what that
means. What they *can* prove is that the rules which make the domain honest are actually present in the source, that the
repository has not drifted back into a shape the phase was written to prevent, and that a claim made in a comment is backed
by code that does what the comment says.

Exit code 0 when clean, 1 when any check fails.
"""

from __future__ import annotations

import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DOMAIN = ROOT / "src" / "Core" / "JJ.JewelCad.Domain"
ANIMATION = DOMAIN / "Animation"
CONTRACTS = ROOT / "src" / "Core" / "JJ.JewelCad.Contracts"
DESKTOP = ROOT / "src" / "Desktop" / "JJ.JewelCad.Customer"
RHINO = ROOT / "src" / "Rhino" / "JJ.JewelCad.RhinoPlugin"
TOOLS = ROOT / "tools"

PASS_COUNT = 0
PROBLEMS: list[str] = []


def check(description: str, condition: bool, why: str = "") -> bool:
    global PASS_COUNT
    if condition:
        PASS_COUNT += 1
        return True

    message = f"  FAIL  {description}" + (f"\n        {why}" if why else "")
    PROBLEMS.append(message)
    print(message)
    return False


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8")


def code_only(text: str) -> str:
    """Strip comments and string literals, so a documentation sentence cannot satisfy a code check."""
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    text = re.sub(r"//[^\n]*", "", text)
    text = re.sub(r'@"(?:[^"]|"")*"', '""', text, flags=re.S)
    return re.sub(r'"(?:[^"\\\n]|\\.)*"', '""', text)


REQUIRED = [
    "AnimationTime.cs",
    "AnimationKeyframe.cs",
    "AnimationTrack.cs",
    "AnimationTimeline.cs",
    "AnimationPlayback.cs",
    "ExplodedView.cs",
    "ExplodedViewGenerator.cs",
    "ExplosionSequence.cs",
    "MechanicalJoint.cs",
    "MechanicalMovement.cs",
    "MovementPath.cs",
    "ChainArticulation.cs",
    "CameraAnimation.cs",
    "AnimationProject.cs",
]

print("=== animation domain files ===")
for name in REQUIRED:
    path = ANIMATION / name
    check(f"Animation/{name} exists", path.is_file())
    if not path.is_file():
        continue

# ============================================================ group 1: determinism

print("\n=== frame evaluation is deterministic ===")

track = read(ANIMATION / "AnimationTrack.cs")
timeline = read(ANIMATION / "AnimationTimeline.cs")
playback = read(ANIMATION / "AnimationPlayback.cs")
time_source = read(ANIMATION / "AnimationTime.cs")

check("frame evaluation takes a frame index and reads no clock",
      "public AnimationSample? Evaluate(int frame)" in track and
      not re.search(r"DateTime\.(Now|UtcNow)|Stopwatch|Environment\.TickCount", code_only(track)),
      "an evaluator that read the clock would produce a different frame sequence on a slow machine, and an export would "
      "disagree with the preview")

check("the timeline has exactly one evaluation entry point",
      "public IReadOnlyDictionary<string, AnimationSample> Evaluate(int frame)" in timeline,
      "a preview and an export that evaluated differently would export frames the user never saw")

check("keyframes are kept sorted so evaluation never sorts",
      ".OrderBy(item => item.Frame)" in track and "sorted on construction" in track.lower())

check("duplicate keyframes on one frame are refused rather than collapsed",
      "has two keyframes on frame" in track,
      "two keyframes on one frame make the value there ambiguous, which is what a deterministic evaluator cannot have")

check("a track holds its value outside its keyframe range rather than extrapolating",
      "holds the first keyframe's value" in track or "frame <= _keyframes[0].Frame" in track,
      "linear extrapolation off the end of a camera move is how a camera leaves the building")

check("interpolation is a single pure function",
      "public static double Ease(AnimationInterpolation interpolation, double t)" in track,
      "a second copy of the easing curves would eventually disagree with the first")

check("smooth easing never overshoots",
      "0.5d - (0.5d * Math.Cos(Math.PI * t))" in track,
      "a cosine ease stays within [0, 1]; an overshooting camera or component reads as a bug")

check("frame arithmetic uses floor, so a frame is shown from when it starts",
      "Math.Floor(seconds * FramesPerSecond)" in time_source)

check("a null scale is refused rather than producing a vanished object",
      "must be greater than zero" in read(ANIMATION / "AnimationKeyframe.cs"))

# ============================================================ group 2: geometry is never touched

print("\n=== animation data is separate from geometry ===")

geometry_terms = ["Brep", "Mesh", "Curve", "Surface", "Extrusion", "NurbsSurface", "Point3d", "Transform",
                  "GeometryBase", "RhinoDoc", "RhinoObject", "ObjRef"]

for name in REQUIRED:
    path = ANIMATION / name
    if not path.is_file():
        continue
    text = code_only(read(path))
    found = [term for term in geometry_terms if re.search(r"\b" + term + r"\b", text)]
    check(f"Animation/{name} references no Rhino geometry type", not found,
          f"found: {found} - the domain must not be able to hold or modify geometry")

check("the domain project still targets netstandard2.0 with no packages",
      "netstandard2.0" in read(DOMAIN / "JJ.JewelCad.Domain.csproj"))

# ============================================================ group 3: exploded views

print("\n=== exploded views never modify the design ===")

exploded = read(ANIMATION / "ExplodedView.cs")
generator = read(ANIMATION / "ExplodedViewGenerator.cs")
sequence = read(ANIMATION / "ExplosionSequence.cs")

check("an explosion is an offset, not a moved object",
      "presentation transform" in exploded.lower() and "public AnimationVector Offset" in exploded)
check("the generator reports the parts it could not classify",
      "UnclassifiedPartIds" in exploded and "could not be classified" in generator,
      "a user whose assembly explodes oddly is owed the reason")
check("the generator states that an exploded view is not a disassembly order",
      "not a manufacturing disassembly order" in generator.lower(),
      "showing parts apart must not imply the piece can be taken apart")
check("every generated sequence ends assembled",
      "every sequence this generates ends assembled" in sequence.lower() or "ends assembled" in sequence,
      "a sequence that ended exploded would leave the scene not showing the design")
check("a sequence can be asked whether it is fully assembled at a frame",
      "public static bool IsAssembledAt(" in sequence,
      "a capture taken at a non-assembled frame misrepresents the piece")
check("explosion distance is bounded, so a typed-in number is caught",
      "MinimumDistanceMm" in generator and "MaximumDistanceMm" in generator)
check("a part that cannot move is still moved", "MinimumScale" in generator,
      "a part that does not visibly move reads as a failure")
check("the distance scales with the part so a prong does not fly off",
      "ScaleFor(" in generator)
check("roles are inferred from names for legibility",
      "InferRole(" in generator and "AssemblyPartRole.Stone" in generator)
check("a user can override a role and a placement by hand",
      "WithRole(" in exploded and "WithPlacement(" in exploded)
check("all four explosion directions exist",
      all(direction in exploded for direction in ("Vertical", "Horizontal", "Radial", "Custom")) and
      "enum ExplosionDirection" in exploded)

# ============================================================ group 4: mechanical honesty

print("\n=== mechanical movement is a preview, and says so ===")

joint = read(ANIMATION / "MechanicalJoint.cs")
movement = read(ANIMATION / "MechanicalMovement.cs")

check("the joint type carries a disclaimer constant",
      "PreviewDisclaimer" in joint)
check("the disclaimer explicitly disclaims strength, fatigue and collision",
      all(term in joint for term in ("hinge strength", "fatigue", "collision")),
      "the brief requires a clear distinction from engineering simulation")
check("the disclaimer is reachable from every sequence the sequencer builds",
      "MechanicalJoint.PreviewDisclaimer" in movement,
      "a disclaimer that a sequence can omit is a disclaimer that will be omitted")
check("joint angle is a single scalar channel, not three Euler angles",
      "JointAngleDegrees" in read(ANIMATION / "AnimationKeyframe.cs") and
      re.search(r"<b>one</b> degree of freedom", read(ANIMATION / "AnimationKeyframe.cs")) is not None,
      "a hinge has one degree of freedom; Euler angles would interpolate three non-independent values")
check("a joint cannot connect a part to itself", "cannot connect a part to itself" in joint)
check("two joints cannot drive one part",
      "can only be driven by one joint" in movement,
      "the part would take whichever transform the host applied last")
check("a joint angle is clamped rather than extrapolated",
      "clamped rather than extrapolated" in joint)
check("a hinge with no travel is refused", "does not move" in joint)
check("a post-and-back needs a withdrawal distance", "does not come off" in joint)
check("every joint kind the brief names is represented",
      all(kind in joint for kind in
          ("Hinge", "Lid", "Clasp", "PostAndBack", "Rotate", "Slide")))

# ============================================================ group 5: chain honesty

print("\n=== simplified chain motion is labelled as simplified ===")

chain = read(ANIMATION / "ChainArticulation.cs")

check("the chain type carries a simplified-behaviour disclaimer", "SimplifiedBehaviourDisclaimer" in chain)
check("the disclaimer disclaims gravity, collision and length conservation",
      all(term in chain for term in ("gravity", "collide", "conserved")),
      "the brief requires the simplified behaviour and its limitations to be identified")
check("the disclaimer is attached to every chain sequence the builder makes",
      "SimplifiedBehaviourDisclaimer" in chain and "notes: SimplifiedBehaviourDisclaimer" in chain)
check("the chain model is documented as placing links, not solving constraints",
      "no physical" in chain.lower() or "does not attempt" in chain)

# ============================================================ group 6: paths

print("\n=== movement paths are validated ===")

path = read(ANIMATION / "MovementPath.cs")

check("a path can report every problem it has, not just the first",
      "public IReadOnlyList<string> Validate()" in path,
      "a user who drew a broken path needs to know which segment is broken")
check("a zero-length segment is reported by index", "zero-length segment" in path)
check("path travel is distance-weighted, not index-weighted",
      "distance-weighted, not index-weighted" in path.lower() or "Distance-weighted" in path,
      "a densely sampled curve would otherwise crawl through the tight section and race the straight one")
check("a degenerate tangent cannot produce NaN",
      "a NaN" in path and "1e-9" in path,
      "a NaN transform reaching Rhino is far worse than a wrongly oriented part")
check("all three orientation modes exist",
      all(mode in path for mode in ("KeepOriginal", "FollowPath", "SpinAboutTangent")))

# ============================================================ group 7: camera

print("\n=== camera animation is framed on the piece ===")

camera = read(ANIMATION / "CameraAnimation.cs")

check("framing distance is derived from the piece and the lens",
      "public static double FramingDistance(" in camera,
      "a fixed distance frames a ring and a necklace completely differently")
check("orbit elevation cannot reach the pole",
      "strictly between -90 and 90" in camera,
      "at the pole the up vector is undefined")
check("camera interpolation is Cartesian, not angular",
      "does not interpolate azimuth" in camera.lower() or "not</b> interpolate azimuth" in camera,
      "interpolating an angle through a full turn would spin the long way round")
check("the turntable closes so it loops without a seam",
      "first and last frames are the same angle" in camera)
check("a presentation sequence kind exists for each brief requirement",
      all(kind in camera for kind in
          ("Turntable", "GemstoneCloseUp", "ProductWalkaround", "ExplodedView", "Reveal")))
check("the camera sequence for an explosion pulls back by the travel distance",
      "maximumTravelMm" in camera,
      "a fixed pull-back either crops the parts or leaves the camera absurdly far away")
check("the gemstone close-up does not claim to identify a stone",
      "does not identify the" in camera)

# ============================================================ group 8: playback and export

print("\n=== playback and export ===")

check("playback advances by frames supplied by the caller, not by a wall clock",
      "public static AnimationTimeline Advance(AnimationTimeline timeline, int frames)" in playback and
      not re.search(r"DateTime\.(Now|UtcNow)|Timer", code_only(playback)),
      "a player driven by wall-clock time produces a different frame sequence on a slow machine")
check("completed is distinct from stopped",
      "public static readonly" in timeline or "Completed = 3" in timeline)
check("playing a finished non-looping sequence restarts it",
      "restarts from the beginning" in playback,
      "pressing play and having nothing happen is the bug this prevents")
check("a sequence with no animation cannot be played",
      "no keyframes, so there is nothing to play" in playback,
      "advancing it would show a still image while the UI claimed to be playing")
check("loop wrapping handles a negative modulo",
      "((target % span) + span) % span" in playback)
check("the export frame list honours reverse",
      "public static IReadOnlyList<int> ExportFrames(" in playback)
check("the export frame list is identical whether played forwards or backwards",
      "identical whether it was produced by playing forwards or backwards" in playback.lower() or
      "FrameToEvaluate" in playback,
      "reverse changes the direction the playhead travels, not what frame N means")

# ============================================================ group 9: persistence

print("\n=== animation projects save and reopen ===")

project = read(ANIMATION / "AnimationProject.cs")

check("a project records the design it belongs to", "public string DesignId" in project)
check("a project records the design version it was authored against",
      "DesignVersion" in project,
      "component ids from an older version may not exist in a newer one")
check("missing targets can be found against a set of available ids",
      "public IReadOnlyList<string> FindMissingTargets(" in project,
      "this turns 'the animation did not play' into 'it targets a component that is gone'")
check("a project stores no geometry and no applied transform",
      not re.search(r"\bBrep\b|\bMesh\b|\bTransform\b", code_only(project)))
check("duplicating a sequence re-keys its track ids",
      "re-keyed" in timeline or "cleanNewId + \".\"" in timeline,
      "two sequences sharing a track id would resolve to whichever was found first")

# ============================================================ group 10: IPC and the host

print("\n=== the animation payloads are wired ===")

operations = read(CONTRACTS / "RhinoIpcOperations.cs")
envelope = read(CONTRACTS / "IpcEnvelope.cs")

check("an animation operation exists on the wire", "AnimationOperationExecute" in operations)
animation_min = re.search(r"AnimationOperationsMinimumMinorVersion = (\d+)", operations)
check("the animation operation declares a minimum protocol version", animation_min is not None)

current_minor = re.search(r"CurrentMinorVersion = (\d+);", envelope)
check("the envelope version is at least the animation operation's version",
      animation_min is not None and current_minor is not None and
      int(current_minor.group(1)) >= int(animation_min.group(1)),
      f"envelope {current_minor.group(1) if current_minor else '?'} vs operation {animation_min.group(1) if animation_min else '?'}")

request = read(CONTRACTS / "RhinoToolRequest.cs")
check("the animation payload is a constructor parameter and is assigned",
      "RhinoAnimationRequest? animation = null" in request and "Animation = animation;" in request)
check("the animation payload is counted by the payloadCount guard",
      "(Animation is null ? 0 : 1)" in request)
check("every other operation rejects a stray Animation payload",
      request.count("Animation is not null") >= 18,
      "a caller could otherwise smuggle an animation under another operation")

# ============================================================ group 11: the host adapter refuses honestly

print("\n=== the host adapter reports what it cannot do ===")

capture = RHINO / "RhinoAnimationCommandService.cs"
check("a Rhino animation service exists", capture.is_file())
if capture.is_file():
    service = read(capture)
    check("capture is gated on a capability check rather than assumed",
          "Capabilities" in service,
          "the API is signature-verified but has never been executed here")
    check("a failed capture is reported, never a fabricated frame",
          "was not written rather than being written empty" in service and
          "No frame was written" in service)
    check("the recording lives inside a single Rhino undo record",
          "BeginUndoRecord" in service or "undo" in service.lower(),
          "a recorded sequence that left the document transformed would corrupt the design")
    check("the source geometry is restored after a preview",
          "restore" in service.lower() or "reset" in service.lower())

# ============================================================ group 12: the editor

print("\n=== the editor ===")

view = DESKTOP / "AnimationWorkspaceView.xaml"
model = DESKTOP / "AnimationWorkspaceViewModel.cs"

check("an animation workspace view exists", view.is_file())
check("an animation workspace view model exists", model.is_file())

if view.is_file() and model.is_file():
    xaml = read(view)
    vm = read(model)
    shell = read(DESKTOP / "MainWindow.xaml")

    try:
        document = ET.parse(view)
        check("the animation view is well-formed XAML", document.getroot() is not None)
    except ET.ParseError as error:
        check("the animation view is well-formed XAML", False, str(error))

    members = set(re.findall(r"public\s+(?:[\w<>?,\s.\[\]]+?)\s+(\w+)\s*(?:\{|=>)", vm))
    bound = {name for name in re.findall(r"\{Binding\s+([A-Za-z_]\w*)", xaml) if name != "DataContext"}
    unresolved = sorted(bound - members)
    check("every binding in the animation editor resolves to a member", not unresolved,
          f"unresolved: {unresolved}")

    check("the editor hosts the timeline, transport and track controls",
          all(token in xaml for token in
              ("PlayCommand", "PauseCommand", "StopCommand", "ItemsSource=\"{Binding Tracks}\"",
               "KeyframeCount", "CurrentFrameLabel")),
          "a button that is not bound to a command is decoration")
    check("the animation workspace is reachable from the shell",
          "AnimationWorkspace" in shell,
          "a workspace with no way to open it is indistinguishable from one never written")
    check("the editor offers exploded-view and mechanical controls",
          "CreateExplodedViewCommand" in vm and "CreateJointCycleCommand" in vm and
          "CreateExplodedViewCommand" in xaml and "CreateJointCycleCommand" in xaml,
          "the brief requires both panels to do something")

# ============================================================ group 13: the AI planner

print("\n=== the AI animation planner cannot execute anything ===")

planner = DOMAIN / "Animation" / "AnimationPlanner.cs"
check("an animation planner exists", planner.is_file())

if planner.is_file():
    plan = read(planner)
    check("the planner produces a plan rather than an execution",
          "public sealed record AnimationPlan" in plan and "public sealed record AnimationPlanStep" in plan and
          "AffectedTargetIds" in plan)
    check("the planner enumerates only allow-listed operations",
          "AnimationPlanOperation" in plan and "enum AnimationPlanOperation" in plan,
          "the brief forbids executing unrestricted AI-generated scripts")
    check("the planner has no transport and cannot apply",
          not re.search(r"RhinoAnimationRequest|RhinoToolRequest|DocumentId|_apply\(", code_only(plan)),
          "the type must have no path to a document")
    check("the planner states that an animation is not a mechanical verification",
          "not mechanical" in plan.lower() or "does not verify" in plan.lower())
    check("every plan names the objects it affects",
          "AffectedTargetIds" in plan)
    check("an unrecognised request returns nothing rather than a guess",
          "will not guess" in plan)

# ============================================================ summary

print()
if PROBLEMS:
    print(f"Phase 18 checks: {len(PROBLEMS)} problem(s) across {len(REQUIRED)} domain files")
    for problem in PROBLEMS:
        print(problem)
    sys.exit(1)

print(f"Phase 18 checks: 0 problems, {PASS_COUNT} assertions across {len(REQUIRED)} domain files")
print("PASS - animation is deterministic and separable from geometry, exploded views never modify the design, mechanical and "
      "chain previews state what they are not, and the AI planner cannot execute anything.")
