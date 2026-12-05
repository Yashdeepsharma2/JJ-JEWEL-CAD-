# Phase 19 — Jewellery rendering, photorealistic studio scenes and product visualization

**Branch:** `arena/8e830bad-jj-jewel-cad` · **Validator:** `tools/validate_phase19.py` (135 checks) · **Mirror:** `tools/mirror_phase19.py` (73 checks)

---

## 1. Why nothing is `COMPLETED AND VERIFIED`

No C# in this repository has ever been compiled. There is no .NET SDK, no WPF runtime and no Rhino in the environment this phase was
built in. Every check in this phase is either a static read of the source or a Python port of its arithmetic; neither compiles the C#,
launches a window, loads the plugin, or produces a single pixel.

That matters more in this phase than in any before it, because the deliverable is a **file**. A feature that draws a bezier and gets a
tangent slightly wrong is wrong; a rendering feature that reports success and writes nothing has produced a lie that a customer could
put in a catalogue.

So the phase takes a different posture from Phase 18. Instead of proving it works, it is built so that it cannot claim more than it has:
the capture path writes a file, reads it back, checks the dimensions, and refuses to report a path it did not verify. The workspace
distinguishes "the host says it can capture" from "a capture has succeeded in this session". Where the SDK has nothing, the control does
not exist.

---

## 2. Task-by-task status

### Task 1 — Rendering architecture · `IMPLEMENTED BUT NOT FULLY VERIFIED`

A new `JJ.JewelCad.Domain.Rendering` namespace separates scene description from the host's execution. Phase 17's `Domain/Materials/` is
extended, never duplicated: a scene references appearance ids, and the metal and stone presets remain where they were.

| Component | File | What it does |
|---|---|---|
| Scene model | `RenderScene.cs` | Immutable, versioned. ≤24 lights, ≤500 overrides. `ReadinessProblems()` names why a scene cannot render. Every edit returns a new scene at the next version. |
| Lighting | `StudioLightDefinition.cs` | Polar placement relative to the piece, so a scene is independent of the design's absolute size. |
| Environment | `StudioEnvironment.cs` | Backdrop, floor, ambient. Independent of geometry. |
| Camera | `CameraComposition.cs` | Nine compositions, 24 mm sensor arithmetic, named refusal for a degenerate piece. |
| Presets | `StudioPresets.cs` | Nine category rigs and six environments, each with the photographic reasoning in its `Note`. |
| Library | `RenderSceneLibrary.cs` | ≤200 scenes, ≤50 versions each. `Save` requires version + 1. `Restore` edits forward. |
| Queue | `RenderQueue.cs` | One running job. A `Completed` job must name a file; a `Failed` one must carry a reason. Duplicate output paths refused. |
| Output | `RenderOutput.cs` | Format, tier, dimensions, transparency. Refuses what the writer cannot produce. |
| AI plan | `RenderPlan.cs` | Eight typed operations. `RenderPlanApplication.Apply` is the only applier. |

**Why it is not fully verified.** Nothing compiles, and the host service has never run.

### Task 2 — Precious metal rendering · `IMPLEMENTED BUT NOT FULLY VERIFIED`

The seven metals and six finishes already existed in Phase 17 (27 polished, 12 brushed, 10 satin, 2 matte, 2 hammered, 2 oxidised,
2 rhodium). Phase 19 adds what was missing: **two-tone and three-tone schemes**, in `MetalToneSchemes.cs`.

A two-tone ring is not one surface with a gradient. It is one alloy throughout the body and another in the setting, joined mechanically.
Modelling it as a blend would produce a picture of a ring that cannot be made. So a scheme is a set of `ToneAssignment`s, each naming a
region and a catalogue appearance id, and each resolving to its own shader **and its own physical material record**:

| Scheme | Regions |
|---|---|
| Yellow gold body, white gold setting | body: 18 kt yellow polished · setting: white gold rhodium |
| White gold body, yellow gold setting | body: white gold polished · setting: 18 kt yellow polished |
| Rose gold body, white gold setting | body: rose gold polished · setting: white gold rhodium |
| Platinum body, yellow gold trim | body and setting: platinum · trim: yellow gold |
| Three-tone: yellow, white and rose | body: yellow · setting: white gold rhodium · accent: rose |
| Three-tone brushed | all three, brushed |

The last one exists for a reason worth recording: three mirror-polished metals side by side compete for highlights and read as one
mottled surface. A brushed finish scatters the highlight and separates them. That is a real photographic problem, not a decorative
variation.

**Shader stays separate from alloy.** The scheme names both, so a manufacturing list can say "18 kt yellow body, 18 kt white setting"
and a render can shade them, without either inferring the other.

### Task 3 — Diamond and gemstone rendering · `IMPLEMENTED BUT NOT FULLY VERIFIED`

Gemstone appearances already covered all eight species the brief names plus six more, each with a real refractive index (diamond 2.417,
corundum 1.765, beryl 1.575, quartz 1.548). The twelve cut names are geometry, handled by the existing gemstone domain, not by shading.

What Phase 19 adds is **per-stone lighting**, in `GemstoneSceneSettings.cs` and `GemstoneLighting.cs`. A setting says how bright a
stone's sparkle source is, how close it sits and how hard its shadow falls — separate from what the stone is made of, so the same ruby
appearance serves a hero shot and a technical view.

| Stone class | Sparkle | Distance | Shadow | Reasoning |
|---|---|---|---|---|
| Diamond | 1.45 | 0.40 r | 0.08 | Small hard source close to the stone, dark surround for contrast. Near-zero shadow: a clear stone throws a caustic, not a shadow, and a cast shadow reads as a dark stone. |
| Corundum (ruby, sapphire) | 1.20 | 0.50 r | 0.30 | Broader key, visible shadow; the body colour is what is being photographed. |
| Beryl (emerald, aquamarine, tourmaline) | 0.95 | 0.65 r | 0.25 | Softer and more distant. A hard highlight on an emerald is often a visible flaw. |
| Quartz, topaz, garnet | 1.00 | 0.60 r | 0.35 | The general case. A garnet's dark body reads nearly black in shadow, which is accurate. |
| Opaque (opal, pearl, turquoise) | 0 | 1.20 r | 0.40 | No dedicated source. A point highlight on a pearl reads as a scratch. |

Sparkle light ids derive from the component id, so applying a stone plan twice replaces its lights rather than doubling the stone
brightness — the picture would otherwise drift brighter with every press.

**The appearance claim.** No combination of these settings establishes a stone's identity, quality grade, origin, or certification.
That sentence is in the type, in the plan, and on the screen.

### Task 4 — Lighting studio · `IMPLEMENTED BUT NOT FULLY VERIFIED`

Nine category rigs (gold ring, diamond ring, engagement, earrings, pendant, necklace, bracelet, bangle, kada) and six environments.
Each rig's `Note` states its reasoning — the diamond rigs use small sparkle sources against a dark surround, the gold rigs a large
softbox, for the photographic reasons those choices are made.

Light kinds are softbox, strip, area, directional, point and spot; positions are polar and piece-relative; intensity, colour, size,
distance, shadow casting and shadow hardness are all adjustable. Presets can be applied and reset.

**Only what the engine supports.** These map to `Geometry.Light` styles that were read from McNeel's published source
(`opennurbs_defines.cs`): `WorldRectangular`, `WorldLinear`, `WorldDirectional`, `WorldPoint`, `WorldSpot`, `Ambient`. What is *not*
exposed is per-light throw masking, because no such member was found in the inspected surface.

### Task 5 — Backgrounds, floors and studio environments · `IMPLEMENTED BUT NOT FULLY VERIFIED`

White, grey, black velvet, luxury gradient, marble and reflective black. A floor is `None`, `Matte` or `ShadowCatching`; the last uses
`RenderSettings.GroundPlane.ShadowOnly` so the piece floats on a shadow with no visible floor, which is the standard product-photography
look.

**Independent of geometry.** A backdrop is a colour or an environment id; a floor is a kind and an altitude. No scene type holds a mesh,
a curve or a point cloud. `validate_phase19.py` asserts the domain never references Rhino types or the wire contracts.

### Task 6 — Camera and composition · `IMPLEMENTED BUT NOT FULLY VERIFIED`

Nine compositions: top, front, side, three-quarter, macro gemstone, hero, earring pair, necklace, bracelet. Each carries a 35 mm lens
length, an azimuth and elevation, a target height fraction and a margin. The host sets `Camera35mmLensLength` and calls
`ChangeToPerspectiveProjection`, both verified.

**What is refused.** Depth of field. `RhinoViewport` in the inspected binding declares no focal distance or aperture member. A DOF
control would be a number nothing reads, so it does not exist and the report says why.

**Phase 18 integration.** `CameraPose` and `CameraAnimation` remain the animation layer's types; a composition is the still-frame
equivalent of a keyframed camera. Both feed the same viewport, which is the same thing that gets captured.

### Task 7 — Presets and scene manager · `IMPLEMENTED BUT NOT FULLY VERIFIED`

`RenderSceneLibrary` holds up to 200 scenes with 50 versions each, in-session. Operations: create from preset, duplicate, add
variations, restore a previous version, record the current configuration.

**The WPF scene browser** is `RenderingWorkspaceView.xaml`, reached from the shell toolbar and Ctrl+7. It lists scenes with their
category, version, light count and readiness; the selected one can be applied, re-framed, duplicated, varied or restored.

**Restore is an edit forward.** The library rebuilds the old configuration at the next version rather than rewinding the history, so a
user can always see what they restored from. `Save` refuses any version that is not exactly current + 1, which is what catches a save
path that constructed a new scene without advancing it.

**Scene operations preserve the CAD design.** A scene holds component ids and material ids, never geometry. Applying a scene adds lights
and sets a ground plane inside a single undo record; resetting removes only the lights this session created.

### Task 8 — High-resolution rendering, export and queue · `IMPLEMENTED BUT NOT FULLY VERIFIED`

| Capability | Status |
|---|---|
| Draft / Preview / Standard / High tiers | Resolution scaling only. High captures at 2× and downscales bicubically. |
| Resolution presets, custom dimensions | 64–16384 per side, ≤ 8192² total, and the High tier's doubled capture is checked against the same ceiling. |
| PNG | `System.Drawing`, 8 bits per channel. Verified in the sense that the encoder is standard and was declared; never executed here. |
| JPEG | Quality 1–100 via `Encoder.Quality`. Cannot carry alpha; a transparent JPEG is refused at construction. |
| TIFF | Written where `System.Drawing` supports it. **Unverified at runtime** — see §4. |
| BMP | Offered because the encoder supports it, though it is not a useful catalogue format. |
| Transparent background | PNG only, refused elsewhere. |
| Queue | One running job, progress, cancellation, per-job error, output folder, naming with scene and version. |
| Sample count, denoising, EXR, WebP, HDR, video | **Not offered.** None is on the inspected capture path. |

**How a failure is handled.** The writer saves, then reads the file back and checks that it exists, is not zero bytes, and has the
dimensions the output asked for. The service reports the path only after that check passes. A result with no path is a failure, and the
view model treats it as one even if the host says otherwise.

**A defect this phase found in its own work.** `RenderResolution` originally clamped the High tier's doubled size to the per-side
maximum. That looked defensive and was the opposite: a legal 6000 × 6000 output would have attempted a 12000 × 12000 capture — 144
million pixels, more than twice the ceiling — and exhausted memory after a user had already waited. Construction now refuses a
High-tier output whose doubled size passes the ceiling. The mirror test found this; it was not visible by reading.

**Test exported files by opening them.** Nothing here has opened one. §4 records it as the first thing to check on a machine with Rhino.

### Task 9 — AI rendering assistant · `IMPLEMENTED BUT NOT FULLY VERIFIED`

`RenderingAssistant.Interpret` turns a request into a `RenderPlan`. It recognises metals, stones, studio rigs, environments, cameras,
output sizes and the words that mean variations, queue or save.

**Deterministic, not model-backed, deliberately.** A rendering request's vocabulary is small and closed, so exact matching against the
shipped catalogue is reproducible, testable and auditable, and needs no network. The object it produces is the same shape a hosted model
would have to produce, so a model can be layered on later and validated by the same code — this is the validation floor, not a
competitor to one.

**What it cannot do.** It cannot emit a document edit, a script, or an operation outside the plan's eight. A word it does not understand
is listed as `unrecognised` rather than dropped. A request with nothing recognisable produces a plan with no work in it rather than a
guess, because a guessed plan looks like the software understood.

**Multiple providers.** Phase 17's `IAiProviderService` remains the abstraction for design plans. This assistant sits beside it as the
rendering-specific interpreter, and a provider that produced rendering proposals would be validated by `RenderPlanApplication` and
nothing else.

**Persisted user settings.** A proposal is a proposal: the plan is shown with its matches and warnings, applying it is a separate
command, and a user rejecting it changes nothing.

### Task 10 — Audit, build, test, sign-off · `IMPLEMENTED BUT NOT FULLY VERIFIED`

| Check | Result |
|---|---|
| `validate_repository.py` | **PASS** — 20 phase validators, 4 cross-file C# checks, 92 command handlers clean. |
| `validate_phase19.py` | **PASS** — 135 checks. |
| `mirror_phase19.py` | **PASS** — 73 executable checks. |
| `validate_phase13.py` | 317 PASS (`netstandard2.0` sweep; no `Math.Clamp`). |
| Build the solution, customer, owner, plugin | **NOT RUN.** No .NET SDK. |
| Automated tests, rendering integration, regression | **NOT RUN.** No test host. |
| Actual renders of a ring, engagement ring, pendant, earrings, bangle | **NOT DONE.** No Rhino. This is the phase's central unmet requirement. |
| Documentation | This report, the corrected `Phase-17-RenderingApiVerification.md`, and an updated tracker. |

**Earlier-phase audit carried into this phase.** Phase 17's `RhinoRenderCommandService` refused all rendering on the premise that no
part of Rhino's rendering configuration was inspectable. Two parts were: `RhinoDoc.RenderSettings` and `RhinoDoc.Lights`. The service
still refuses, and now says precisely what it refuses — a sample-counted render-engine job, for which no callable completion member was
found — rather than implying nothing can render. `Phase-17-RenderingApiVerification.md` carries a Phase 19 correction section listing
each superseded claim with its evidence and each genuinely absent one with its consequence.

---

## 3. Defects this phase found in its own work

Recorded because the pattern matters more than the count.

| # | Defect | How it was found |
|---|---|---|
| 1 | `Lights.FindId` does not exist. `LightTable.Find(Guid, bool)` returns an index; `FindIndex(int)` returns the object. | Reading the declaration again, immediately before use. |
| 2 | `RenderResolution` clamped the High tier's doubled capture instead of refusing it, turning an impossible request into a silently oversized one. | The mirror test, which executed the arithmetic. |
| 3 | Sixteen catalogue names were invented: `GoldRingRigId` for `GoldRingId`, `MacroGemstoneId` for `MacroId`, `BlackEnvironmentId` for `ReflectiveBlackId`, `SilverPolishedId` for `SterlingSilverPolishedId`, and twelve more. | The validator's constant-resolution check. |
| 4 | `AsyncRelayCommand` takes a `CancellationToken`-aware delegate; every async command signature had to change. | Reading the class before wiring it. |
| 5 | A save button that only wrote a status message. Rebuilt as restore-previous, which is a real operation the library supports. | The command-handler sweep, and the brief's own rule. |
| 6 | A scene row held its scene in a get-only property, so an edit would leave the row showing a stale configuration under a new version. | Wiring the edit path. |
| 7 | `BoolToVisibilityConverter` inverts via a parameter, not a constructor flag. | Reading the converter. |
| 8 | The stone-settings disclaimer never mentioned certification. | `validate_phase19.py`, which checks for the specific claim words. |

Two of the eight were found by executable tests rather than by reading, which is the argument for the mirror files.

---

## 4. What a machine with Rhino would check first, in order

1. **Does a capture write a file?** Apply a scene to a real ring model, capture at 640 × 480, and open the PNG. If it does not exist,
   everything downstream in this phase is moot.
2. **Do the lights appear?** `RhinoDoc.Lights.Count` before and after `ApplyScene`. Then look at the viewport: are the lights where the
   polar arithmetic says they should be, at the right intensity?
3. **Does the ground plane behave?** `ShadowOnly` should show a shadow with no visible floor. If it shows the floor, the material
   instance assignment is wrong.
4. **Does a reset remove only what it added?** Add a designer's own light by hand, apply a scene, reset, and confirm the hand-made one
   survives.
5. **Do the five required pieces render?** A gold ring, a diamond engagement ring, a gemstone pendant, earrings, a bangle. Check for
   existence, correct opening, the intended objects in frame, and no black frame.
6. **Are the exported files what they claim?** Open each in a separate viewer, confirm the dimensions match, the format matches the
   extension, and a transparent PNG has actual transparency.
7. **Does the High tier downscale?** Render 1200 × 800 at High and confirm the file is 1200 × 800, not 2400 × 1600.
8. **Does TIFF write?** This is the least certain format in the list and the first candidate for removal if it fails.

---

## 5. Honest closing summary

Phase 19 delivers a complete rendering domain: scenes that are immutable and versioned, lighting and environments that are independent
of geometry, cameras with real lens arithmetic, a queue that cannot silently lose a job, an output type that refuses what the writer
cannot produce, and an AI interpreter that produces typed plans against the shipped catalogue and cannot emit anything else.

It delivers the host side too: a service that adds lights through the verified `LightTable`, sets the ground plane and skylight through
the verified `RenderSettings`, captures through the verified `ViewCapture`, writes the file itself, and reads it back before claiming it
exists.

What it does not deliver is a rendered image. There is no Rhino here, so not one picture has been produced, opened or checked. The brief
asks for real output from real jewellery CAD models for a gold ring, a diamond engagement ring, a gemstone pendant, earrings and a
bracelet. That requirement is **NOT COMPLETED**, and no amount of static checking substitutes for it.

The distinction the phase insists on, and which the UI and the reports both carry: this is a **viewport capture** of real geometry,
materials and lights at a chosen resolution — not a Rhino Render or Raytraced engine render. Both are useful. Only one was verifiable
from the published SDK, and a user handed the other one is entitled to know which they have.

**Status: `IMPLEMENTED BUT NOT FULLY VERIFIED`.** Every task has real code behind it and none has been executed. The first machine with
Rhino should run §4 before relying on any of it.
