# Phase 13 — Jewellery Design Templates, Presets & Professional Design Workflow

Status: **in progress.** T01 and the template/preset/rendering core of T02–T05 have source. T06–T09 have not been
started. T10 is not complete. Nothing in this phase has been compiled, executed, rendered or loaded into Rhino.

This report records what exists, how it was measured, what the measurements do not prove, and what remains. It is
deliberately specific about the last two, because the whole point of the phase is that a template must not be a static
picture pretending to be a design.

---

## 1. The central decision: a template is a recipe, not geometry

The repository already contained three uncoordinated template mechanisms before this phase:

* Phase 06 — `RingDesignTemplate` with `RingDesignTemplateLibrary` and `JsonFileRingDesignTemplateStore`;
* Phase 09 — `OrnamentTemplate` and `OrnamentTemplateLibrary`;
* Phase 12 — the component catalogue.

Adding a fourth would have meant four places to fix a bug and four ways for a saved design to reopen differently from how
it was saved. Instead the phase introduces one template record, `JewelleryTemplate`, which holds:

* a validated `TemplateMetadata` (identity, name, category, kind, engine, version, author, tags, styles, created date);
* a validated `TemplateConfiguration` (typed parameters with declared ranges and choices);
* declared dependencies and optional workflow steps;
* **no geometry of any kind.**

Geometry is produced only by a renderer, on demand, from the configuration. Three consequences follow, and each is
asserted by the validator:

1. A preview cannot be an image, because the only way to construct a `TemplatePreview` is from a `TemplateRenderResult`.
2. A failed render cannot destroy existing geometry, because a failed `TemplateRenderResult` carries zero parts — there
   is nothing a caller could mistake for a replacement.
3. The template layer names no RhinoCommon type, so every template can be built and measured without Rhino installed.

### Why a template names its engine

The four modelling families do not share a generation path. Rings are built as Breps inside the plugin; ornaments,
wristwear and settings are built as closed meshes in the domain and are refused unless every part is a closed manifold.
A single "generate" entry point that guessed the family from the category would send a pendant's parameters to the ring
builder and produce a plausible-looking refusal or, worse, a plausible-looking wrong object. `TemplateMetadata.Engine`
makes the dispatch explicit, and `TemplateRendererRegistry` is the single map that turns it into a renderer.

`GemstoneSetting` templates share the `Ornament` engine value but get their own renderer through a category override,
because a setting is not an ornament: it is a stone plus the metal that grips it, and the Phase 07 setting engine models
exactly that.

---

## 2. What was built

### 2.1 Domain (`src/Core/JJ.JewelCad.Domain/Templates/`)

| File | Responsibility |
|---|---|
| `TemplateEnums.cs` | Kinds, engines, categories, styles, parameter groups, compatibility levels |
| `TemplateMetadata.cs` | Validated identity and descriptive data |
| `TemplateParameterSchema.cs` | One parameter: kind, group, default, range, choices, description |
| `TemplateConfiguration.cs` | All-or-nothing typed parameter set, fingerprint, modified-set |
| `JewelleryTemplate.cs` | Metadata + configuration + dependencies + workflow; never geometry |
| `TemplateCompatibilityChecker.cs` | Ordered verdict against real host capabilities |
| `JewelleryTemplateCatalog.cs` | Registration, discovery, search, versions, lifecycle |
| `TemplateMigration.cs` | Rename/introduce/retire/rescale steps and a gap-refusing chain |
| `TemplateRender.cs` | `ITemplateRenderer`, `TemplateRenderResult`, `TemplatePart` |
| `TemplateParameters.cs` | Fluent schema builders so a preset reads as a description |
| `TemplatePreview.cs` | `BuiltInTemplates` (manifest), `TemplateRendererRegistry`, `TemplatePreview`, `TemplatePreviewService` |

### 2.2 Renderers — all four drive real engines

| Renderer | Builds | Drives |
|---|---|---|
| `RingTemplateRenderer` | Swept band, head, stone seat, accent rows | `SettingMeshPrimitives`, verified geometry |
| `OrnamentTemplateRenderer` | `OrnamentComponent` from typed configuration | `OrnamentEngine.Generate` |
| `WristwearTemplateRenderer` | `WristwearDesign` sized from the wrist | `WristwearEngine.Generate` |
| `SettingTemplateRenderer` | `SettingDefinition` from typed configuration | `SettingEngine.Generate` |

The ring renderer is the only one that builds geometry itself, and it does so for a specific reason: the plugin's ring
path works in Brep and cannot run in this environment, but the preview volume shown to a user and the volume that
finally lands in Rhino must come from the same numbers. Building the band here means the figure on screen is measured
from the mesh, not estimated from the parameters.

### 2.3 The built-in catalogue — 68 templates, 8 families

| Family | Count | Examples |
|---|---:|---|
| Ring | 15 | solitaire, halo, double halo, three/five/seven-stone, eternity, half-eternity, wedding band, cathedral, knife-edge, twisted, split-shank, bypass, tapered |
| Earring | 8 | stud, hoop, huggie, drop, dangle, chandelier, jhumka, ear cuff |
| Pendant | 5 | solitaire, halo, heart, locket, initial |
| Necklace | 6 | cable, box, rope, curb, figaro, bead |
| Bangle | 8 | round, oval, flat, square, tapered, open, pavé, multi-row |
| Kada | 4 | solid, hollow, hinged, decorative |
| Bracelet | 4 | tennis, chain, cuff, link |
| Setting | 18 | 4/6/8-prong, shared, claw, V-prong, bezel, half-bezel, channel, pavé, micro-pavé, flush, tension, basket, three halo variants |

`BuiltInTemplates.Manifest` lists all 68 ids, and `VerifyManifest` asserts the manifest against the catalogue that was
actually built. A template written but never added to a family's `All()` therefore fails rather than silently not
existing — which is the commonest way a template "goes missing".

---

## 3. How it was measured

### 3.1 Static validation — `tools/validate_phase13.py`, 316 assertions

Wired into `validate_repository.py` alongside the thirteen earlier phase validators and the two cross-file C# checks.
It proves, among other things:

* every `TemplateCategory` has at least one real template;
* every required family from the brief exists, by id;
* every choice list a template offers is a subset of the real engine enum or of a declared shared array;
* every parameter a template declares is read by its renderer (no dead controls);
* every parameter a renderer reads is declared by some template (no hidden magic values);
* template ids are unique, lower-case, dotted slugs namespaced by family, and every preset id matches the manifest;
* every renderer is constructed **and** registered by a live, uncommented call, and actually invokes its engine;
* no template or preset file holds a geometry type, an image extension or a RhinoCommon reference.

### 3.2 The validator is itself tested

A validator that passes on broken input is worse than none, so eleven defect classes were injected one at a time:

| Injected defect | Caught |
|---|---|
| A declared control the renderer never reads | yes |
| An invalid enum member in an inline choice list | yes |
| An invalid enum member in a shared choice array | yes |
| An invalid backing style | yes |
| An invalid bangle style | yes |
| A geometry type stored on a template | yes |
| An image used as a preview | yes |
| A manifest listing an id nothing builds | yes |
| A commented-out renderer registration | yes |
| A renderer declared but never instantiated | yes |
| A renderer that never invokes its engine | yes |

Two of these initially **were not** caught, and the validator was fixed rather than the test. The registration check was
strengthened to look for a live call resolving each renderer to its local instance, and the engine check to require an
actual `Generate(` invocation rather than a mention of the type name.

### 3.3 What the validator found

Twenty-plus real defects, all fixed in this phase:

* **Four broken choice lists.** `EarringBackStyle` has no `Hinged`, `Clip`, `Threaded` or `Hook`; `PendantStyle` has no
  `Heart`, `Bezel` or `Cluster`; `NecklaceStyle` has no `Bead` or `Bar`; `ClaspStyle` has no `S` or `Screw`. Every one of
  these would have thrown at catalogue load, taking the whole application down on first start.
* **Twenty invalid style and profile names** across `KadaStyle`, `BraceletStyle` and `BandProfile`, found the same way.
* **An empty Bracelet category.** Every wristwear preset declared `TemplateCategory.Bangle`, so bracelets were filed as
  bangles and would have been generated as closed circular bands.
* **Seventeen dead controls** on the setting presets. The setting templates declared prong count, girdle clearance, halo
  rows and more, and the ornament renderer read none of them. This is the failure the requirement forbids — a control
  that looks like it does something — and it was fixed by writing a real `SettingTemplateRenderer` rather than by
  deleting the controls.
* **Four more dead controls** on the ring presets (`accentStoneCount`, `haloSpread`, `splitDistance`, `stoneSeat`),
  fixed by wiring them into the band, head stand-off and stone-seat aspect.
* **An inside-out ring band.** The tapered band closed into a perfect manifold, measured the right volume to within the
  tessellation deficit, and was wound inward. It would have survived every visual check and failed the first time someone
  tried to cut or boolean it.

### 3.4 Behaviour mirrors — 64 checks, 0 failures

`t_templates.py` (38 checks) mirrors the branching domain logic:

* catalogue registration refuses different content under one identity and refuses a version that moves backwards, and
  each rule fires for its own reason;
* resolution reports explicitly when it fell back to a different version than the one recorded;
* compatibility is ordered — invalid before incompatible, missing document as a warning rather than a refusal, unit
  mismatch and missing required component as refusals, missing optional component as a warning only;
* migration chains apply in order, refuse a gap, refuse to run backwards, never mutate the input, and never return a
  partially migrated configuration;
* every preset's default value lies inside its own declared range;
* the manifest and the set of ids the presets actually build agree exactly, 68 in 8 families.

`t_template_ring.py` (26 checks) measures the ring geometry:

* the band is a closed manifold (2 304 vertices, 4 608 triangles) with outward winding;
* its volume matches the analytic elliptical torus to within the predicted inscribed-polygon deficit — 1.209 % measured
  at 24 section segments against 1.138 % predicted, converging monotonically to 0.14 % at 96;
* a 0.5 shoulder taper produces a volume ratio of exactly 0.750, which is the cosine taper and not a uniform widening;
* the section half-width measured at 12 o'clock is the full width and at 6 o'clock exactly `taper x width`;
* a flat superellipse section is heavier than a round one (ratio 1.142), as squaring off a section must be;
* the head cone matches the analytic frustum volume;
* elongating a stone seat 1.75× scales its volume by exactly 1.750;
* the full refusal matrix for inner diameter, shank thickness, taper and degenerate dimensions.

---

## 4. What none of this proves

No .NET SDK, WPF runtime or Rhino 8 installation exists in this environment. Therefore:

* **nothing has been compiled.** Not one of the thirteen new C# files has been through a compiler. Type errors, missing
  `using` directives and arity mismatches at overloaded call sites remain possible; `check_csharp_arity.py` resolves only
  uniquely-named declarations and reports 6 098 ambiguous call sites it cannot judge.
* **no C# test has run.** The behaviour evidence in §3.4 is a Python mirror of the domain rules, which proves the rules
  are self-consistent and that the ring maths produces correct geometry — it does not prove the C# expresses those rules
  correctly.
* **no WPF has been rendered**, so T06 and T07 have no UI at all yet.
* **nothing has been generated in Rhino.** No template has produced a real editable Rhino object.

The assumed-API risk was reduced by grepping every external member the new code uses — `OrnamentDimensions` takes five
arguments not three, `OrnamentComponentRole` has no `Earring`/`Pendant`/`Necklace`, `BezelStyle.Full` is not `FullBezel`,
`PaveStyle.Micro` is not `MicroPave`, `GemstoneCut.RoundBrilliant` is not `Brilliant`, and `Length.FromMillimeters` does
not exist. All were corrected before commit. That process is exactly what a compiler would have done for free, which is
the honest measure of the remaining risk.

---

## 5. Remaining work

| Task | State | What is left |
|---:|---|---|
| T02 | partial | Adapter from template configuration to `RingDesignParameters` so the plugin's Brep path is driven by the same template; verify in a live Rhino document |
| T03 | partial | Paired left/right generation as one action with independent editing; chain-length and connector integration in a document |
| T04 | partial | Closure/fit/collision assertions exercised through the assembly layer rather than only the engine |
| T05 | partial | Wire the setting renderer to the live gemstone database rather than a derived stone; stone-seat relationship checks |
| T06 | not started | Unified parameter editor, live preview, defaults restore, cancellation, undo, recovery |
| T07 | not started | WPF template browser, details page, start screen, favourites, recently used, my templates |
| T08 | not started | Save a selection as a template, import/export, validation of imported packages, backup/restore |
| T09 | not started | Natural-language recommendations, approval gate, assembly proposal from templates plus components |
| T10 | not complete | Verify all families; build customer, owner and plugin; record actual results |

---

## 6. Blockers and resolution plans

**No toolchain.** The only genuine blocker. Everything else in §5 is work that can be written but not verified.

Plan: with a Windows host and the .NET 8 SDK plus Rhino 8, run `dotnet build` on the solution, then `dotnet test`, then
the plugin under Rhino. The contract risk is concentrated in the four renderers and the eight domain files they call;
those are the first to compile.
