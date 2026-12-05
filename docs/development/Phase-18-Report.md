# Phase 18 — Jewellery animation, exploded views, mechanical movement, product presentation

**Status: partially verified.** Ten tasks, every one worked on. No task is marked `COMPLETED AND VERIFIED` for the reason set out
in §1, and none is marked complete by implication elsewhere in this document.

**Headline honest statement.** The animation system is built, wired end to end through IPC, reachable from the shell, and checked
by 112 static assertions. It has never been compiled, because this environment has no .NET SDK, and it has never animated anything
inside Rhino, because there is no Rhino. Every status below reflects that, and the statuses are the point of this report.

---

## 1. Why nothing is `COMPLETED AND VERIFIED`

The task brief defines `COMPLETED AND VERIFIED` as working software that has been checked. This environment cannot check working
software: there is no .NET SDK, no WPF host, no Rhino and no Windows. A static sweep can prove that a rule is present in the source;
it cannot prove the source compiles.

Applying the brief's own rule — *never report an untested feature as verified* — the honest ceiling here is
`IMPLEMENTED BUT NOT FULLY VERIFIED` for anything whose correctness depends on running. Where a piece of work cannot work at all
without a dependency this environment lacks, it is `BLOCKED BY EXTERNAL DEPENDENCY`.

The distinction is applied per task below, not blanket.

---

## 2. Task-by-task status

### Task 1 — Animation architecture and timeline engine

**Status: `IMPLEMENTED BUT NOT FULLY VERIFIED`.**

Built in `src/Core/JJ.JewelCad.Domain/Animation/`:

- `AnimationTime` — frame rate and duration as a value, frames as integers. `TotalFrames = round(duration × fps)`. Frame rate
  bounded to [1, 240], duration to [0.1, 600] s, total frames to 1,000,000.
- `AnimationKeyframe`, `AnimationVector` — a keyframe holds only the channels it animates; a null channel means "not animated".
- `AnimationTrack` — position, rotation, uniform scale, visibility, joint angle. Keyframes held sorted; duplicates on one frame
  refused; values **hold** outside the keyframe range and are never extrapolated.
- `AnimationTimeline` — tracks, markers, named sequences, playback state, loop and reverse.
- `AnimationPlayback` — the state machine: Stopped, Playing, Paused, **Completed** as four distinct states.

**Why a null is not a zero.** A camera track that animates only position must not write a rotation of `(0,0,0)` over the pose a preset
set. Every channel is nullable and composition only takes channels a track actually animates. This is the single most consequential
design decision in the phase and it is the one most likely to be reported as a bug by someone who expects `0`.

**Verified here:** 112 static assertions, including that the evaluator reads no clock and that a timeline has exactly one
evaluation entry point, so an export and a preview cannot disagree.

**Not verified:** compilation, and behaviour under playback.

### Task 2 — Exploded view and assembly animation

**Status: `IMPLEMENTED BUT NOT FULLY VERIFIED`.**

`ExplodedView`, `ExplodedViewGenerator`, `ExplosionSequence`.

- Roles: Body, Gallery, Retainer, Stone, Connector, Decoration, Unclassified. A part's role decides its place in the stack;
  position is the fallback when the name gives nothing away.
- Directions: Vertical, Horizontal, Radial, Custom. Custom with no per-part directions falls back to Vertical **with a note** rather
  than silently doing something else.
- Explosion distance scales with the part's own size, bounded to [0.1, 500] mm, so a prong does not fly away from a stone.
- Unclassified parts are returned in `UnclassifiedPartIds` — a user whose assembly explodes oddly is owed the reason.
- Manual adjustment: `WithRole`, `WithPlacement`.
- **The output is a presentation offset. Source geometry is never touched.**
- Every generated sequence ends assembled, and `IsAssembledAt` lets a caller check before capturing a frame.

The generator states in its own documentation that an exploded view is **not a manufacturing disassembly order**. Showing parts apart
must not imply the piece can be taken apart.

**Not done:** the desktop's "Exploded view" button does not generate one. It cannot: the view model has no assembly parts, and it
says so rather than inventing them. The generator exists and is tested statically; the UI path to it requires the assembly panel,
which is not built.

### Task 3 — Mechanical movement and kinematic preview

**Status: `IMPLEMENTED BUT NOT FULLY VERIFIED`.**

`MechanicalJoint`, `MechanicalAssembly`, `MechanicalMovementSequencer`.

- Joint kinds: Hinge, Lid, Clasp, PostAndBack, Rotate, Slide.
- Each joint carries a pivot, an axis, closed and open angles, and travel limits.
- A joint cannot connect a part to itself. A part cannot be driven by two joints — that would make its position depend on the order
  the host applied them, which is the definition of non-deterministic.
- A hinge with no travel is refused. A post-and-back without a withdrawal distance is refused, because the post would not come off.
- `MechanicalJoint.PreviewDisclaimer` is a `const` on the type, so no UI can show a joint without it: *visual preview only; no
  strength, fatigue, spring, collision or manufacturing-safety claim.*

**The joint-angle channel.** A hinge has one degree of freedom. Representing it as three Euler angles would interpolate three values
that are not independent, and for any hinge not aligned to a world axis the result is a different rotation from the one intended.
`AnimationKeyframe.JointAngleDegrees` is therefore a single scalar, applied by the host as an axis-angle rotation about the joint's
own pivot and axis.

**Not verified:** whether the rotation direction matches the modelled hinge — a sign error would show as a lid opening the wrong way,
and that is the first thing to check on a machine with Rhino.

### Task 4 — Keyframe and transform system

**Status: `IMPLEMENTED BUT NOT FULLY VERIFIED`.**

Position, rotation, uniform scale, visibility and joint angle are supported, with inheritance through track targeting, linear / smooth /
step interpolation, loop and reverse, and duplication.

- **Only uniform scale is representable.** Non-uniform scale is refused as a geometry lie: an animation that squashed a ring would
  be showing a design that is not the design.
- Duplicate keyframes on one frame are refused rather than collapsed.
- Duplication re-keys track ids so two copies never share one; a preview resolving by id would otherwise find one of each.
- **CAD objects are protected structurally**, not by care: the domain references no Rhino geometry type at all (asserted for all 14
  files), so a timeline cannot hold or modify a Brep.

`AnimationSample.Compose` merges several tracks' samples for one target, and null channels are skipped rather than zeroed.

### Task 5 — Path-based movement

**Status: `IMPLEMENTED BUT NOT FULLY VERIFIED`; the simplified-chain requirement is met and labelled.**

`MovementPath`, `ChainArticulation`.

- Paths are polylines of `PathPoint`, with optional per-point tangents for accuracy on tight curves.
- Travel is **distance-weighted, not index-weighted**: a densely sampled curve would otherwise crawl through the tight section and
  race along the straight one, which reads as a stutter.
- `MovementPath.Validate()` returns **every** problem with the segment index, not the first. A user who drew a broken path needs to
  know which segment.
- A degenerate tangent returns up rather than NaN — a NaN transform reaching Rhino is far worse than a wrongly oriented part.

**The chain, and what it is not.** `ChainArticulation.SimplifiedBehaviourDisclaimer` is a constant on the type: the links are placed
along the path with a cosmetic lag and swing; no constraint is solved, the chain does not hang under gravity, links do not collide,
and length is not conserved. Those are properties of a physical simulation and claiming them from keyframe interpolation would be
exactly the false assurance this project forbids. It is attached to every chain sequence the builder produces.

**Not done:** the desktop offers no path-drawing UI. The domain and its validation exist; the authoring surface does not.

### Task 6 — Camera animation and presentation

**Status: `IMPLEMENTED BUT NOT FULLY VERIFIED`. Preview in a genuine Rhino viewport is `BLOCKED BY EXTERNAL DEPENDENCY`.**

`CameraPose`, `CameraAnimation`.

- Turntable (seamless loop: the first and last frames are the same angle), product walkaround, gemstone close-up, exploded view,
  and reveal.
- **Framing is derived from the piece's radius and the lens**, so a 20 mm ring and a 450 mm necklace are both framed filling about
  the same fraction of the frame. A fixed distance would frame one and lose the other.
- Orbit elevation is bounded strictly inside (−90°, 90°): at the pole the up vector is undefined and the view would be degenerate.
- Camera interpolation is Cartesian. Interpolating an azimuth angle through a full turn would spin the camera the long way round,
  because an angle does not know which way the user meant.

**Camera in the real viewport.** `RhinoViewport.SetCameraLocation`, `SetCameraTarget` and `SetCameraLocations` are signature-verified
(see `Phase-18-Rhino-Animation-Api.md`). They are **not** wired into the desktop: the animation request carries object poses, and a
camera channel has no place on the wire yet. The sequences build camera tracks in the domain; nothing applies them.
This is recorded as `BLOCKED BY EXTERNAL DEPENDENCY` for the "preview in a genuine Rhino 8 viewport" requirement specifically —
the desktop half exists and the host half is signature-verified but not executed.

### Task 7 — WPF timeline editor

**Status: `IMPLEMENTED BUT NOT FULLY VERIFIED`.**

`AnimationWorkspaceView.xaml`, `AnimationWorkspaceViewModel`, `AnimationWorkspaceView.xaml.cs`,
`CustomerMainViewModel.Animation.cs`.

- Reachable: nav button "Animation", Ctrl+6, and the view is hosted in the shell's centre column.
- Bound controls: play, pause, stop, step forward, step back, show frame in Rhino, reset the design, create turntable, duplicate
  track, delete track, choose output directory, export sequence, check capture support.
- MVVM throughout; the code-behind owns exactly one thing, the playback clock, and stops it on unload. A timer inside a view model
  keeps firing after the window closes.
- The existing design system's brushes are used exclusively; verified that all eight dynamic resource keys resolve.
- **Three controls do not do what their labels might suggest, and say so:** "Exploded view" and "Joint cycle" refuse with a
  sentence naming what is missing, and a turntable states that it used a nominal 20 mm framing radius. These are the honest
  versions of buttons that would otherwise be decoration.

**What is missing:** a keyframe editor. There is no curve view, no drag-to-move keyframe, and no per-channel easing edit, because the
domain does not yet expose per-channel editing. The tracks panel is read-only apart from select, duplicate and delete. This is
recorded as a gap, not presented as a finished editor.

### Task 8 — Playback and export

**Status: `IMPLEMENTED BUT NOT FULLY VERIFIED`. Video export: `NOT COMPLETED`, deliberately.**

- `RhinoAnimationCommandService` applies poses through `ObjectAttributes.SetObjectFrame` — **not** `RhinoDoc.Transform`, which
  deletes and recreates the object and would change its identity every frame.
- Every preview runs in one undo record, is named so the user can find it in Rhino's undo list, and restores on demand.
- Capture uses the verified `RhinoView.CaptureToBitmap(Size)`. **A failure is a refusal with a reason; an empty PNG is never
  written.** A blank frame in a sequence looks like a frame that rendered and came out empty, which is worse than a missing one.
- `AnimationFrameRenderer` produces a numbered PNG sequence with progress and cooperative cancellation. Frames already written on
  cancel are kept — they are complete frames, and deleting a user's finished work because they stopped early would be hostile.
- A missing frame **stops** the render rather than leaving a hole: a gap plays as a stutter that looks like a performance problem.
- `ExportFrames` honours reverse and the sequence is identical whether played forwards or backwards.

**Video: not implemented, and the SDK has no API for it.** Investigated as the brief required; the finding and the reasoning are in
`Phase-18-Rhino-Animation-Api.md` §3. There is no video button. Video is not claimed anywhere in the product, the documentation, or
this report.

**Not verified:** whether `CaptureToBitmap` succeeds on a real viewport, and whether object frames appear in the captured image. Both
are recorded in the API document with how the code behaves when they fail.

### Task 9 — AI animation workspace

**Status: `PARTIALLY IMPLEMENTED`, `IMPLEMENTED BUT NOT FULLY VERIFIED` for what exists.**

`AnimationPlanner.cs`, `AnimationPlanApplication.cs`.

- `AnimationPlanOperation` is the entire allow-list. There is no "run this script" member, no expression evaluator, and no operation
  decided at runtime. A plan is a sequence of typed steps holding resolved numbers.
- `AnimationPlan` has **no reference to a document, a host, a transport or a dispatcher**. It cannot apply itself even if a caller
  wanted it to. This is structural, not policy.
- `AnimationPlan.PhysicalClaimRefusal` travels with the plan and with the timeline it produces: an animation shows how a design moves
  and does not verify it.
- `AnimationPlanBuilder.Reconcile` checks every target against the components that actually exist, so a hallucinated part id becomes
  "these parts are not in this design" rather than a sequence that animates nothing.
- An unrecognised request produces an empty plan and says *"I will not guess at a sequence you did not ask for."*
- `AnimationPlanApplication.Apply` is the only place a plan becomes motion, with one hand-written branch per operation. Data the plan
  needs and the design does not have (an assembly, a mechanism, a path) is refused with a sentence naming what is missing.

**What is not built:** there is no natural-language entry point wired to a model, and no approval dialog in the workspace. The types
and the reconciliation exist; the conversation surface does not. This is the largest gap in the phase and is not dressed up as a
finished feature.

### Task 10 — Audit, verification, documentation

**Status: this document.**

- `tools/validate_phase18.py` — 112 assertions across 14 domain files.
- Full repository sweep passes: 18 phase validators, the project-foundation validators, and four cross-file C# checks.
- `check_csharp_arity.py` found and I fixed one real defect (a five-argument call to a six-parameter constructor).
- `check_command_handlers.py`: 75 handlers, every one reaching work beyond its own status text.

---

## 3. Defects this phase found in its own work

Recorded because the counting matters more than the claim of care.

| Defect | How it was found |
|---|---|
| `GeometryBase.SetUserTransform` invented; does not exist | Reference sweep against declarations |
| `RhinoDoc.Transform` deletes and recreates objects | Reading the method's own documentation while checking the call |
| `AnimationPlayback.Start` invented; type is static | Reference sweep |
| `ExplodedView.Distance` wrong name; `Build` takes no distance | Reference sweep and signature read |
| `AnimationSample` called with 5 args to a 6-parameter constructor | `check_csharp_arity.py` |
| A no-op `Degrees(joint, angle)` helper | Reading back the file that had just been written |
| An `AnimationVector.Uniform(110)` used for a hinge | Reading the call and realising Uniform means all three axes |

Four of these were invented members. That is the pattern worth reporting: **invention, not logic, is the failure mode in a phase
built without a compiler**, and the only defence is checking every reference against a declaration.

---

## 4. What a machine with Rhino would check first

In order, because the first three would change the design if they failed.

1. **Does `CaptureToBitmap` return a usable bitmap, and does it contain the posed objects?** If not, the export path is a refusal
   forever and the capability report is what the user sees.
2. **Does `Transform.Rotation(angle, axis, pivot)` turn a lid the way the hinge was modelled?** A sign error here is a locket
   opening through its own body.
3. **Does `ObjectAttributes.SetObjectFrame` survive a redraw before a capture?** If the frame is dropped by `Redraw`, capture must
   follow the pose without an intervening redraw.
4. **Does `ObjectFrame()` return `Plane.Unset` for an untouched object?** If it returns world XY instead, `HasCustomFrame` still
   reports correctly, but a reset would list objects that did not move.
5. **Do the camera sequences frame the piece?** `FramingDistance` is a derived approximation, not Rhino's own fit; it is documented
   as an approximation and should be compared against `Viewport.ZoomExtents`.

---

## 5. Honest closing summary

Animation data is deterministic, separable from geometry, and validated where it can be. Exploded views never modify a design.
Mechanical and chain previews state what they are not, in constants the types carry so no screen can omit them. The AI planner
cannot execute anything, structurally. The export path captures frames through a verified API and refuses honestly when it cannot,
and it does not offer video because the SDK has no video encoder.

None of it has been compiled or run. The phase status is `IMPLEMENTED BUT NOT FULLY VERIFIED` on that basis, and the pieces that
need a Rhino session to exist at all are `BLOCKED BY EXTERNAL DEPENDENCY`.
