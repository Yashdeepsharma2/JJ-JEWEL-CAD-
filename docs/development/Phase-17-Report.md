# Phase 17 — Jewellery materials, appearances and presentation

**Report date:** 2026-12-01 (UTC)
**Branch:** `arena/8e830bad-jj-jewel-cad`
**Status:** **In progress — not signed off.** See §5.

---

## 1. What this phase was asked to deliver

Ten tasks: a layered material architecture; a precious-metal appearance library; a gemstone appearance engine; textures and
surface detail; an advanced material editor with a preset library; lighting and studio environments; camera and presentation
work; a photorealistic rendering engine with output management; an AI material assistant with Rhino sync; and a completeness
sweep across Phases 01–17.

## 2. What was built

| Task | Delivered | Where |
|---|---|---|
| 1. Architecture | Appearance (how a material looks) is a separate type from composition (what it is made of), joined only by an id-and-version pair that must be present on both sides or neither | `Materials/ShaderParameters.cs`, `MaterialAppearance.cs`, `MaterialAssignment.cs` |
| 2. Metals | 23 appearances: 13 gold (yellow, white, rose; polished, brushed, satin, matte, hammered; 14 kt; rhodium-plated), 5 silver (sterling, fine; polished, brushed, satin, oxidised), 3 platinum, 2 palladium | `MetalAppearances.cs` |
| 3. Gemstones | 16 appearances with a real refractive index and an explicit source for it; dispersion for the stones that have it; a preset with no known index is presented at IOR 1 rather than given an invented number | `GemstoneAppearances.cs` |
| 4. Textures | Diffuse, bump and transparency slots; surface-UV, planar, cylindrical and box projections; scale, rotation, repeat and strength. A texture is a **path** — no image data is stored and no geometry can be affected | `TextureMapping.cs` |
| 5. Editor | A WPF editor over the library: search, category filter, copy, and an **approval gate** in front of the document | `MaterialWorkspaceView.xaml`, `MaterialWorkspaceViewModel.cs` |
| 6. Lighting | Four rigs (white sweep, dark studio, neutral studio, soft tent), each a key/fill/rim setup, plus background kind and ground plane | `LightingScene.cs`, `PresentationPresets.cs` |
| 7. Presentation | Camera framing that scales with the piece; scenes stored as `appearanceId@vN` and resolved at that exact version, with a fallback that says the frame or the lighting is not the one that was approved | `PresentationScene.cs`, `PresentationComposer.cs` |
| 8. Rendering | Job model, formats, quality, cancellation semantics, output-path requirement and a render history | `RenderJob.cs` |
| 9. AI assistant | A deterministic interpreter of a jeweller's description: metal, colour, finish, stone and enamel, returning coordinated combinations with the words that prompted them quoted as evidence | `MaterialAssistant.cs` |
| 10. Sweep | Phases 01–17 reviewed; one Phase 16 defect found and closed, one Phase 17 defect of my own found and swept for structurally | §4 |

## 3. The decisions worth arguing about

**Photorealistic rendering is refused, not faked.** `Rhino.Render`, `RenderParams` and a live render job are not in the
inspectable binding. `RhinoRenderCommandService` therefore validates a job completely — a transparent JPEG, a JPEG quality on a
PNG, a resolution past the engine ceiling — and then returns a failure that names what a verified engine interface would have to
provide. The alternative was to attach a fabricated image to a design version, which is the one thing the brief forbids
outright. This is the single largest gap in the phase and it is recorded as a gap.

**The assistant is rules, not a model.** The vocabulary is small and closed (a metal, a colour, a finish, a stone), a customer
conversation has to be reproducible, and a rule that can be read and disagreed with is worth more here than a call that cannot.
It is behind a service seam so a model-backed implementation can replace it without changing a caller. It cannot apply
anything: the type has no field that could reach a document, and a test asserts that structurally.

**Appearance and composition are only ever joined by id *and* version, both or neither.** A metal appearance carries no
composition claim; an appearance linked to a physical material carries the exact version it was validated against. This is what
keeps "looks like 18 kt gold" from silently becoming "is 18 kt gold".

**A metal's index of refraction is exactly 1.** A metal has no meaningful dielectric IOR, and the rule is enforced on the wire as
well as in the domain, so a caller cannot smuggle one in.

## 4. Defects found in this phase

Recorded in full in `Previous-Phases-Outstanding-Work.md` § "Defects found and fixed during the Phase 17 sweep". Six of the nine
were mine and are worth naming here because they are the pattern, not the exception:

| Mine | What it would have done |
|---|---|
| A `SelectCommand` whose whole body wrote a status line | A button that enabled, responded, reported success, and changed nothing |
| `MaterialAppearance` had no texture field | Task 4's finishes could never have reached the renderer |
| `Duplicate` on a user's own preset | `DuplicateAsUserPreset` refuses a non-built-in source, so copying a copy would have failed |
| `--` inside an XAML comment | The view would not parse |
| A swatch bound to a hex string | `Background` would not have been the material's colour |
| A branch reset left five commits only on the remote | `git push` failed as non-fast-forward; the local tree looked complete and was not |

The first of those is now caught mechanically: `tools/check_command_handlers.py` finds any handler reachable from a command whose
body is status-assignment and nothing else. It was verified by injecting an inert handler and watching it fail.

## 5. Phase exit decision

**Phase 17 is not complete and is not signed off.**

What is genuinely done: the appearance model and its separation from composition; the metal, gemstone and enamel libraries; the
texture model; the lighting rigs and camera framing; reproducible presentation scenes; the material IPC operation at protocol
minor 14 with a real Rhino adapter; the editor with an approval gate; the material assistant; the workspace switcher that makes
the editor and the measurement workspace reachable; and a validator of 398 assertions plus a 110-check executing mirror.

What blocks sign-off, in order:

1. **No compile, no test run.** There is no .NET SDK, MSBuild, WPF or Rhino in this environment. Every C# claim in this report is
   a source claim, and the Python mirror proves the *rules*, not the *code*. Three API errors were caught this phase by reading
   signatures first (a get-only `Material.Index`, a `Metallic` that is a `double`, a run model that exposes `All` rather than
   `Measurements`); a compiler would have caught them in seconds, and a dozen more may remain.
2. **Photorealistic rendering does not exist.** Blocked on an unverified engine interface. The phase refuses rather than
   pretends, which is the correct behaviour but is not the deliverable.
3. **`PhysicallyBasedMaterial` is authored and untouched.** Its declaration has not been read, so it is not used. A build on a
   machine with Rhino 8 installed would settle it.

## 6. Evidence

| Check | Result |
|---|---|
| `tools/validate_phase17.py` | 398 assertions across 13 domain files, 0 problems |
| `tools/mirror_phase17.py` | 110 checks, 110 passed, 0 failed |
| `tools/check_command_handlers.py` | 62 handlers, clean; verified to fail on an injected inert handler |
| `tools/check_ipc_dispatch.py` | Clean, 19 request types |
| `tools/validate_repository.py` | 18 phase validators and 4 cross-file checks PASS |
| Mutation testing | A real `new Rhino.Render.RenderParams()` injected into the render service is caught by the validator; the same words inside the refusal *string* are not |
| Behavioural mirrors | Assistant matching rules (9 cases), presentation resolution (7 checks), workspace visibility (all 3 states) — each executed in Python against the real library constants |

The honest summary of that table: it is a lot of static and mirrored evidence, and none of it is a build.
