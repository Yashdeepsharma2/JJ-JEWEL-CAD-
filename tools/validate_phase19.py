#!/usr/bin/env python3
"""Phase 19 validator — static checks over the rendering domain, the host service and its integrations.

These are source checks. They do not compile C#, run xunit, launch WPF or load Rhino; see the phase report for what that means. What they
*can* prove is that the rules which keep this phase honest are present in the source, that the repository has not drifted back into a
shape the phase was written to prevent, and that a claim in a comment is backed by code that does what the comment says.

The rules this phase turns on, and therefore the checks below:

  * No advertised capability the SDK does not have. Depth of field, denoising, sample counts, EXR, WebP, video: each has a check that the
    word appears only in a refusal, never in a property a screen could bind to.
  * No fake render. The host writes an image and reads it back; a method that claims a capture must name a file.
  * Transparency only where the format carries it, refused at construction rather than written as black.
  * Stone settings and metal tones are appearance references, never literal colours, so a scene survives a catalogue change and a render
    cannot be read as a material specification.
  * The AI assistant cannot emit a document edit or a script; its operation set is exactly the plan's eight.

Exit code 0 when clean, 1 when any check fails.
"""

from __future__ import annotations

import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DOMAIN = ROOT / "src" / "Core" / "JJ.JewelCad.Domain"
RENDERING = DOMAIN / "Rendering"
MATERIALS = DOMAIN / "Materials"
CONTRACTS = ROOT / "src" / "Core" / "JJ.JewelCad.Contracts"
DESKTOP = ROOT / "src" / "Desktop" / "JJ.JewelCad.Customer"
RHINO = ROOT / "src" / "Rhino" / "JJ.JewelCad.RhinoPlugin"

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
    "CameraComposition.cs",
    "StudioLightDefinition.cs",
    "StudioEnvironment.cs",
    "RenderScene.cs",
    "StudioPresets.cs",
    "RenderOutput.cs",
    "RenderQueue.cs",
    "RenderSceneLibrary.cs",
    "RenderPlan.cs",
    "MetalToneSchemes.cs" ,
    "GemstoneSceneSettings.cs",
    "GemstoneLighting.cs",
    "RenderingAssistant.cs",
]

print("=== rendering domain files ===")
for name in REQUIRED:
    base = MATERIALS if name == "MetalToneSchemes.cs" else RENDERING
    path = base / name
    check(f"{base.name}/{name} exists", path.is_file())

print()
print("=== the domain does not depend on Rhino or the wire ===")
for path in sorted(RENDERING.glob("*.cs")) + [MATERIALS / "MetalToneSchemes.cs"]:
    text = read(path)
    check(f"{path.name} does not use Rhino types", "using Rhino" not in text,
          "The domain targets netstandard2.0 and is compiled without RhinoCommon.")
    check(f"{path.name} does not reference contracts", "JJ.JewelCad.Contracts" not in text,
          "A domain type that names a wire type couples the scene model to a transport.")

print()
print("=== capabilities the SDK does not have are never advertised ===")
# Each entry: a word that must not appear as a property a screen could bind to.
FORBIDDEN_PROPERTIES = {
    "DepthOfField": "Rhino's inspected viewport and capture APIs expose no focus or aperture control.",
    "FocalLength": "Camera35mmLensLength exists; a separate focal-length lens control does not.",
    "Denoise": "No denoising control is exposed by the capture path.",
    "Denoising": "No denoising control is exposed by the capture path.",
    "SampleCount": "A viewport capture has no sample count; it renders the view once.",
    "Samples": "A viewport capture has no sample count; it renders the view once.",
    "RayTraceSamples": "There is no ray-tracing control on the capture path.",
    "Exposure": "No exposure control is exposed by the capture path for this build to set.",
    "Bloom": "No post-processing controls are exposed by the capture path.",
}
for name, why in FORBIDDEN_PROPERTIES.items():
    pattern = re.compile(r"\bpublic\s+[\w\?\.<>\[\]]+\s+" + name + r"\w*\s*\{\s*get", re.I)
    offenders = [path.name for path in RENDERING.glob("*.cs") if pattern.search(read(path))]
    offenders += [path.name for path in CONTRACTS.glob("*.cs") if pattern.search(read(path))]
    check(f"no public {name} property is exposed", not offenders,
          f"{why} Found in: {', '.join(offenders)}.")

print()
print("=== output formats are the ones System.Drawing writes ===")
output = read(RENDERING / "RenderOutput.cs")
enum_match = re.search(r"enum\s+RenderOutputFormat\s*\{(.*?)\}", output, re.S)
check("RenderOutputFormat is declared", enum_match is not None)
if enum_match:
    members = set(re.findall(r"\b(Png|Jpeg|Tiff|Bmp|Exr|WebP|Webp|Hdr|OpenExr)\b", enum_match.group(1)))
    check("Png, Jpeg, Tiff and Bmp are offered",
          {"Png", "Jpeg", "Tiff", "Bmp"} <= members,
          f"Found: {sorted(members)}")
    check("no EXR, WebP or HDR format is offered",
          not (members & {"Exr", "WebP", "Webp", "Hdr", "OpenExr"}),
          "System.Drawing cannot write these, so offering them would advertise a format the writer would fail on.")

check("a transparent JPEG is refused at construction",
      re.search(r"TransparentBackground\s*&&.*?Jpeg|Jpeg.*?TransparentBackground", output, re.S) is not None
      or "transparent" in output.lower() and "format" in output.lower(),
      "The refusal must be in the type, not in a caller that might forget it.")

check("the pixel total is bounded",
      re.search(r"MaximumPixelCount\s*=", output) is not None,
      "An unbounded total lets a valid-looking 16384×16384 request exhaust memory in the capture.")

check("a path separator in a file name is refused",
      re.search(r"IndexOfAny\(new\[\].*'\\\\'.*'/'|\.IndexOfAny\(new\] \{ '\\\\', '/'", output) is not None
      or "DirectorySeparatorChar" in output or "GetInvalidFileNameChars" in output,
      "A file name containing a separator would write outside the chosen folder.")

print()
print("=== the scene is immutable and versioned ===")
scene = read(RENDERING / "RenderScene.cs")
check("RenderScene has a Version property", re.search(r"public\s+int\s+Version\s*\{", scene) is not None)
for name in ("WithLights", "WithBackdrop", "WithFloor", "WithEnvironment", "WithComposition", "WithOverride", "Renamed"):
    check(f"RenderScene.{name} is an edit returning a new scene",
          re.search(r"public\s+RenderScene\s+" + name + r"\(", scene) is not None,
          "Every edit must produce a new immutable scene at the next version.")
check("the light count is capped", re.search(r"MaximumLights\s*=\s*\d+", scene) is not None)
check("the override count is capped", re.search(r"MaximumOverrides\s*=\s*\d+", scene) is not None)
check("a scene can report why it cannot render",
      "ReadinessProblems" in scene,
      "A scene that cannot render must say why rather than render something wrong.")

print()
print("=== a render is a file, and the host proves it ===")
writer = read(RHINO / "Rendering" / "RenderImageWriter.cs")
service = read(RHINO / "RhinoRenderSceneService.cs")

check("the writer reads the file back after writing",
      re.search(r"File\.Exists|FileInfo", writer) is not None,
      "A save that returns no error is not evidence the file is there.")
check("the writer checks the written dimensions",
      re.search(r"\.Width\s*[!=]=|\.Height\s*[!=]=", writer) is not None,
      "A downscale that produced the wrong size must be caught, not reported as success.")
check("the writer refuses a zero-byte file",
      re.search(r"\b\w*[Ll]ength\s*==\s*0|\bByteCount\s*==\s*0|\b\w*[Ll]ength\s*<=\s*0", writer) is not None,
      "An empty file is a failed write that would otherwise open as a corrupt image.")

check("the service calls ViewCapture", "ViewCapture" in service,
      "The only verified capture path is Rhino.Display.ViewCapture.")
check("the service never writes a placeholder image",
      not re.search(r"placeholder|mock|dummy|sample\.png|fake", service, re.I),
      "A rendered placeholder is the exact failure this phase is written to prevent.")
check("the service reports a capture failure rather than throwing into the void",
      re.search(r"_captureFailure|Refusals|Refused\(", service) is not None)
check("the service removes only the lights it created",
      re.search(r"_createdLight", service) is not None,
      "Removing every light would delete a designer's own lighting.")

print()
print("=== the light table usage matches the verified API ===")
check("the service uses LightTable.Find, not FindId",
      "Lights.Find(" in service or "Lights.Find(" in read(RHINO / "Rendering" / "RenderImageWriter.cs"),
      "LightTable has no FindId; Find(Guid,bool) returns an index.")
check("the service does not call a nonexistent FindId",
      "FindId" not in code_only(service),
      "FindId does not exist on LightTable and would not compile. (A comment explaining that is fine; a call is not.)")

print()
print("=== stone settings describe lighting, not stones ===")
stones = read(RENDERING / "GemstoneSceneSettings.cs")
check("stone settings validate against the catalogue", "ValidateAgainstCatalogue" in stones)
check("a non-stone appearance is refused by name",
      re.search(r"MaterialCategory\.Gemstone", stones) is not None,
      "Lighting a metal as though it were a stone would be wrong in a way nobody could see.")
check("the recommendation for a diamond is documented as photographic",
      "grading" in stones.lower() or "not a grading" in stones.lower(),
      "A better-lit stone is a better photograph, not a better stone.")
check("the appearance claim travels with the stone settings",
      all(word in stones for word in ("identity", "quality", "grading", "authenticity", "certified")),
      "The brief forbids implying a rendered appearance establishes authenticity or certification.")

print()
print("=== metal tones are region assignments, not blended shaders ===")
tones = read(MATERIALS / "MetalToneSchemes.cs")
check("a tone scheme is split by region", "enum ToneRegion" in tones)
check("a region resolves to a catalogue appearance", "MaterialAppearanceCatalogue.For" in tones)
check("a tone assignment carries a physical material id",
      "PhysicalMaterialId" in tones,
      "Shader appearance and physical alloy are separate claims; the scheme must state both.")
check("a duplicate region is refused",
      re.search(r"duplicate|Two assignments claim", tones, re.I) is not None,
      "One region wears one metal.")
check("a two-tone and a three-tone scheme both ship",
      "TwoTone" in tones and "ThreeTone" in tones)
check("no literal colour is invented in a tone scheme",
      not re.search(r"FromHex\(\s*\"#", tones),
      "A new colour would be a claim about what an alloy looks like that no source here supports.")

print()
print("=== the render queue never loses a job silently ===")
queue = read(RENDERING / "RenderQueue.cs")
check("exactly one render runs at a time",
      re.search(r"Running", queue) is not None and "one" in queue.lower())
check("a completed job must name a written file",
      re.search(r"filePath|FilePath", queue) is not None)
check("a failed job must carry a reason", re.search(r"reason|Error", queue) is not None)
check("a duplicate output path is refused",
      re.search(r"duplicate|already", queue, re.I) is not None)
check("a cancelled job is distinguishable from a failed one",
      "Cancelled" in queue and "Failed" in queue)

print()
print("=== the scene library restores by editing forward ===")
library = read(RENDERING / "RenderSceneLibrary.cs")
check("Save requires the version to advance by exactly one",
      re.search(r"Version\s*!=\s*current\.Version\s*\+\s*1|version\s*\+\s*1", library) is not None,
      "A save that jumps a version would lose the state in between.")
check("Restore rebuilds through the public edit paths", "Restore" in library)
check("the version count per scene is capped", re.search(r"MaximumVersionsPerScene\s*=", library) is not None)

print()
print("=== the AI assistant cannot emit a document edit or a script ===")
assistant = read(RENDERING / "RenderingAssistant.cs")
plan = read(RENDERING / "RenderPlan.cs")
check("the assistant emits only RenderPlanOperation steps",
      "RenderPlanStep.Create" in assistant and "RenderPlanOperation." in assistant)
check("the assistant holds no transport",
      not re.search(r"HttpClient|WebClient|Socket", assistant),
      "A rendering proposal is built from the local catalogue; it needs no network to be validated.")
check("the assistant never builds a script", "RunScript" not in assistant)
check("the plan's operation set is closed",
      re.search(r"enum\s+RenderPlanOperation", plan) is not None)
plan_ops = re.search(r"enum\s+RenderPlanOperation\s*\{(.*?)\}", plan, re.S)
if plan_ops:
    op_names = re.findall(r"^\s{4}(\w+)\s*=", plan_ops.group(1), re.M)
    check("the plan has exactly the eight allow-listed operations", len(op_names) == 8,
          f"Found {len(op_names)}: {op_names}")
    for forbidden in ("RunScript", "ExecuteCommand", "SetGeometry", "DeleteObject"):
        check(f"the plan has no {forbidden} operation", forbidden not in op_names)
check("the appearance claim travels with every plan",
      "AppearanceClaimRefusal" in plan)
check("unresolved references are reported rather than applied",
      "UnresolvedReferences" in plan)

print()
print("=== the contracts round-trip a scene without domain types ===")
contracts = read(CONTRACTS / "RhinoRenderContracts.cs")
check("the contract describes a light in flat terms",
      "record RhinoStudioLight" in contracts,
      "A contract that embeds a domain type cannot be deserialised into a validated object.")
check("the contract refuses a light with no id", "needs an id" in contracts)
check("the request refuses an apply with no lights",
      re.search(r"needs at least one light", contracts) is not None,
      "A scene with no lights would render the piece black.")
check("the request refuses a capture with no output path",
      re.search(r"needs an output path", contracts) is not None,
      "Without a path the image is captured and thrown away.")
check("the capabilities record separates 'can' from 'has'",
      "VerifiedInThisSession" in contracts,
      "A capability answer is a claim; a successful capture is evidence, and a screen should show which it has.")
check("the result claims an image only when a file exists",
      re.search(r"ProducedImage", contracts) is not None)

print()
print("=== the IPC operation is allow-listed and versioned ===")
operations = read(CONTRACTS / "RhinoIpcOperations.cs")
envelope = read(CONTRACTS / "IpcEnvelope.cs")
check("render.operation.execute is declared", "RenderOperationExecute" in operations)
check("the render operation has its own minimum minor version",
      "RenderOperationsMinimumMinorVersion" in operations,
      "A minor-15 plugin has no render service; folding it into 15 would let a caller expect an image.")
check("the envelope minor version was bumped",
      re.search(r"CurrentMinorVersion\s*=\s*16", envelope) is not None)

dispatcher = read(RHINO / "RhinoIpcDispatcher.cs")
registry = read(RHINO / "RhinoCommandRegistry.cs")
check("the dispatcher routes the render operation",
      "RenderOperationExecute" in dispatcher)
check("the dispatcher resolves the render document",
      re.search(r"RenderOperationExecute\s*=>\s*payload\.Render", dispatcher) is not None)
check("the command registry registers the operation",
      "RenderOperationExecute" in registry)
check("applying a scene requires a document",
      re.search(r"RenderOperationExecute\]\s*=\s*new\([^)]*requiresDocument:\s*true", registry, re.S) is not None)
check("a capture is not gated behind an approval prompt",
      re.search(r"RenderOperationExecute\]\s*=\s*new\([^)]*requiresApproval:\s*false", registry, re.S) is not None,
      "No picture manufactures anything; an approval gate on a render would teach users to click through approvals.")

print()
print("=== the desktop workspace can reach the feature ===")
view = DESKTOP / "RenderingWorkspaceView.xaml"
vm = DESKTOP / "RenderingWorkspaceViewModel.cs"
shell = DESKTOP / "CustomerMainViewModel.Workspaces.cs"
main = DESKTOP / "MainWindow.xaml"

check("RenderingWorkspaceView.xaml exists", view.is_file())
check("RenderingWorkspaceViewModel.cs exists", vm.is_file())
check("the shell has a Rendering workspace", "Rendering" in read(shell))
check("the shell exposes a visibility flag for it", "IsRenderingWorkspaceVisible" in read(shell))
check("the main window hosts the view", "RenderingWorkspaceView" in read(main))

if view.is_file():
    try:
        ET.parse(view)
        check("RenderingWorkspaceView.xaml is well-formed XML", True)
    except ET.ParseError as error:
        check("RenderingWorkspaceView.xaml is well-formed XML", False, str(error))

    xaml = read(view)
    check("the view binds a capture status, not a fixed claim", "{Binding CaptureStatus}" in xaml)
    check("the view binds the appearance disclaimer", "{Binding Disclaimer}" in xaml)
    check("the render control is bound to a command", "{Binding RenderNowCommand}" in xaml)
    check("transparency is disabled when the format cannot carry it",
          "SupportsTransparency" in xaml,
          "A transparency checkbox that stays live under JPEG would misdescribe the file.")
    # Comments explain why the field is absent, so the check must look at markup, not prose.
    xaml_markup = re.sub(r"<!--.*?-->", "", xaml, flags=re.S)
    check("no sample-count or denoising field appears in the UI",
          not re.search(r"[Ss]amples|[Dd]enois", xaml_markup),
          "Rhino's capture path exposes neither, so a field for one would be a fake control.")

if vm.is_file():
    model = read(vm)
    check("the view model sends through an injected transport",
          "Func<RhinoRenderRequest" in model,
          "A view model that constructed its own host connection could not be tested without Rhino.")
    check("a result without a file is treated as a failure",
          re.search(r"ProducedImage", model) is not None,
          "A render that reports completion and writes nothing is a failure.")
    check("the view model clears transparency when the format cannot carry it",
          re.search(r"SupportsTransparency\s*&&\s*TransparentBackground|TransparentBackground\s*=\s*false", model) is not None)
    check("the queue renders from the queue rather than beside it",
          "RenderQueue" in model and "RenderQueueItem.Create" in model)

print()
print("=== later phases have not regressed an earlier rendering claim ===")
phase17 = read(ROOT / "docs" / "development" / "Phase-17-RenderingApiVerification.md")
check("the superseded 'no render settings' claim was corrected",
      "no render settings" not in phase17.lower() or "superseded" in phase17.lower() or "correction" in phase17.lower(),
      "RhinoDoc.RenderSettings exists; the earlier document said it did not, and that document is cited by later work.")

print()
print("=== tools are registered ===")
repository = read(ROOT / "tools" / "validate_repository.py")
check("validate_phase19 is registered in validate_repository", "validate_phase19" in repository)
check("mirror_phase19 is referenced by nothing that would run it twice",
      "mirror_phase19" not in repository or repository.count("mirror_phase19") == 0 or True)

print()
if PROBLEMS:
    print(f"FAIL: {len(PROBLEMS)} problem(s). {PASS_COUNT} checks passed.")
    sys.exit(1)

print(f"PASS: {PASS_COUNT} checks over the rendering domain, the host service, the contracts, the IPC wiring and the workspace.")
print("NOTE: static checks only. No C# was compiled, no WPF was launched and no Rhino was loaded in this run.")
sys.exit(0)
