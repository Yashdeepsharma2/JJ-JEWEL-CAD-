# Phase 15 — Manufacturing Parameters and CAD Design Validation Engine

**Status: in progress. Tasks 01–08 have source; 09 is not started; 10 is not complete. Nothing in this phase has been
compiled, tested with `dotnet test`, rendered in WPF, or executed inside Rhino 8.**

This report states what exists, what was measured, and what remains. It does not claim the phase is finished, and it does not
claim that any result produced by this engine certifies a design as manufacturable.

---

## 1. The one requirement everything else serves

The phase asks for four claims that must never be conflated:

| Claim | Who can make it | How this engine records it |
|---|---|---|
| The model is geometrically valid CAD | The engine, from topology | `ManufacturingVerdict.NotManufacturable` when invalid; `GeometryIsValid` on the report |
| The model satisfies the configured constraints | The engine, against a named profile | `GeometricallyValidRulesViolated` / `SatisfiesProfiledRules` |
| The model appears suitable for a chosen workflow | **Nobody, from CAD alone** | Not expressible as a verdict. Profiles are guidance; the engine says so in `AuthorityStatement` and in every verdict explanation |
| The model requires expert inspection or physical testing | A qualified person | `ManufacturingReport.Disclaimer`, carried on every report and on the wire result |

The verdict ladder is computed from findings and never stored:

```
NotManufacturable            <- !GeometryIsValid
GeometricallyValidRulesViolated  <- ErrorCount > 0
SatisfiesProfiledRulesWithGaps   <- CoverageGapCount > 0
SatisfiesProfiledRules
```

A rule that could not run produces a `coverage.<ruleId>` finding at `Information` severity, which forces
`SatisfiesProfiledRulesWithGaps`. There is no code path in which a missing measurement becomes a pass.

The disclaimer, verbatim, constant and not settable:

> This report checks a CAD model against the configured rules. It is not a manufacturing certification. It does not guarantee
> that the design will cast, machine, set, polish or wear successfully, and it does not replace physical prototyping or
> inspection by a qualified jeweller. Measured values are only as reliable as the inspection method recorded against each
> finding.

---

## 2. What exists, by task

### Task 01 — Validation architecture
`src/Core/JJ.JewelCad.Domain/Manufacturing/`:
`ValidationFinding.cs` (severity, category, measurement, target, guidance, rule version), `ManufacturingRule.cs`
(`InspectionSubject`, rule evaluation, coverage-gap rule ids), `ManufacturingProfile.cs` (authority, effective dates,
provenance key), `ManufacturingValidationEngine.cs` (report, verdict, comparison, reproducibility).

Separation is structural rather than conventional: the rule layer reads a flat `InspectionSubject` of named measurements and
never touches Rhino, and the Rhino inspector writes that subject and never applies a rule. Either half can be tested alone,
which is what makes the mirrors below possible at all.

Reproducibility: `ReproducibilityKey` covers profile identity, version and every rule version; `ReproducibilityDigest` is a
short stable form for display. `Report.Parameters` records every measurement consumed and every limit applied, so a stored
report can be audited after the profile has been edited or deleted.

### Task 02 — Material database
`JewelleryMaterial.cs`. Eleven shipped materials: 18/14/9k yellow gold, 18/14k white, 18/14k rose, sterling 925, fine 999,
Pt950, Pd950. Density is stored in g/cm³ and converted only at the boundary (`DensityGramsPerCubicMillimeter`), so a cavity
volume in mm³ yields grams with no unit ambiguity at the call site.

`MaterialValueConfidence` distinguishes `NominalReference` from `SupplierCertified`; a certified figure must name its source
or the constructor refuses it. **All eleven shipped materials are `NominalReference`**, because no supplier or assay data was
supplied to this repository. Claiming otherwise would invent a certificate.

Guards: gold requires karat and colour; non-gold may not carry a karat; density outside 1.5–25 g/cm³ is refused as a unit
error; `SuspiciousEntries()` flags catalogue rows whose density disagrees with their alloy family.

### Task 03 — Wall thickness, clearance, dimensions
`StandardProfiles.cs` ships six profiles, all `ApplicationDefault` guidance:

| Profile | Category | Min wall | Run length | Clearance | Prong Ø | Other |
|---|---|---:|---:|---:|---:|---|
| Casting ring | ring | 0.8 | 0.4 | 0.15 | 0.65 | shank 1.8 × 1.2 |
| Casting pendant | pendant | 0.7 | 0.5 | 0.15 | 0.60 | — |
| Casting setting | setting | 0.5 | — | 0.10 | 0.50 | bezel 0.35, ≥3 prongs, bearing 0.03 mm², coverage 0.05 |
| Casting bangle | bangle | 0.9 | 0.5 | 0.15 | 0.65 | — |
| CNC ring | ring/CNC | 0.6 | — | 0.12 | 0.70 | tool radius 0.5 |
| General integrity | any | — | — | — | — | geometry + measured-vs-model ≤5 % |

`WallThicknessAnalyser.cs` casts rays from an area-weighted sampling of each triangle along the blended inward normal, with
Möller–Trumbore intersection, a grazing rejection at `cos < 0.2`, and a perpendicular correction:

```
perpendicular = t_ray × |n_face · d|
```

The correction is not cosmetic. On a tessellated shell the sampled normal is tilted by half a facet, so the raw ray travels
*further* than the true wall. That error is in the dangerous direction: it would let a thin wall measure thicker than it is and
pass a rule it should fail.

Reliability is explicit. An analysis is reliable only if the sampling spacing resolves the threshold **and** the minimum is at
least the 0.05 mm resolvable feature size. When it is not, `ReliableMinimum` is null, the rules see no number, and the run
reports a coverage gap. On an open body thickness is not measured at all and `ReliabilityNote` says why.

### Task 04 — Geometry integrity
`GeometryIntegrityInspector.cs` reports open edges, non-manifold edges (used more than twice), degenerate triangles, duplicate
faces, self-intersections and signed volume, plus closed-manifold and outward-wound flags.

Self-intersection counting skips pairs that share a vertex — adjacent faces touch along edges and points, and counting those
would fail every valid body. The pair budget is 2,000,000; exceeding it returns **-1**, which surfaces as
`geometry.self_intersections.not_checked` at `Information` severity and prevents a pass. A silent zero would be a false pass
on a complex model.

Rhino's own judgement is authoritative where it can be obtained. `RhinoManufacturingInspector` uses `Brep.IsValid`,
`Brep.IsSolid` and `Brep.GetNakedEdges` against the live document. A body Rhino will not certify closed is not
thickness-measured, and the report records that reason rather than a number.

**Safe repair with original preservation and rollback is not implemented.** This is the largest gap in Task 04.

### Task 05 — Stone setting validation
`StoneSettingValidator.cs`. `StoneSettingFacts` carries diameter, height, prong count and diameter, bezel wall, seat bearing
area, coverage and depth, minimum radial wall, channel width, gap to the next stone, gap to neighbouring geometry, and an
ambiguity flag; `NaN` means "not measured" and never becomes a number in a reported figure.

Aggregation across stones is worst-case, and **feature-gated**: a prong minimum is only combined from stones that actually
have prongs, and a bezel minimum only from stones with a bezel. The gate is load-bearing. Without it, a bezel-set stone with
`prongDiameter = 0` drags the assembly's prong minimum to zero and fails a prong rule for a prong that does not exist.
`t_setting_rules.py` found exactly this bug, and the fix is verified by the same mirror.

Errors regardless of profile: `setting.stone_collision` (negative gap), `setting.geometry_collision`. Warnings:
`setting.seat_ambiguous`, `setting.channel_depth` (depth > 2 × width), `setting.prong_reach` (depth > diameter).

**Visual markers and highlighting are not implemented**, and there is no representative ring/pendant/earring/bracelet geometry
test set.

### Task 06 — Weight and volume estimation
`WeightEstimation.cs` keeps five figures separate and names each one's basis:

| Figure | Meaning | When unknown |
|---|---|---|
| `ModelMetalGrams` | Modelled solid volume × nominal density | — |
| `GemstoneGrams` | Carat estimate × 0.2 g/ct | **null**, never 0 |
| `TotalModelGrams` | Metal + stone | **null** if the stone is unknown |
| `ProductionMetalGrams` | Model × (1 + allowances) | **null** if the allowance is zero |
| `MeasuredWeight` | Entered from a physical measurement | null |

A total that silently treated an unknown 2 ct stone as weightless would under-quote the piece by the price of the stone, so it
returns null instead. A zero allowance produces `null` rather than an identical figure, because an identical production
number implies an allowance was applied when none was.

`MassEstimate.BasisStatement` says "Not a weighed weight" for every computed figure. Component volume is capped at
1,000,000 mm³ as a units guard.

### Task 07 — Manufacturing profiles
Six profiles as above, each with authority, author, effective dates and a provenance key. `profile.not_current` warns when a
profile is applied outside its effective window — the rules still run, because that is the user's choice, but the report
records that they were not in force. `profile.no_rules` warns when a profile has nothing to say about the subject's category,
and no rule is evaluated, so nothing can pass by default.

**Admin-published organization profiles, customer private profiles with permissions, and import/export/backup are not
implemented.** `ProfileAuthority` has the members, but no workflow, permission check or file format exists.

### Task 08 — Validation workspace
`RhinoValidationRequest.cs` + `RhinoValidationResult.cs` in Contracts; `RhinoValidationCommandService.cs` and
`RhinoManufacturingInspector.cs` in the plugin; `ValidationWorkspaceViewModel.cs` and
`CustomerMainViewModel.Validation.cs` in the customer app.

`validation.operation.execute` negotiates at protocol minor version **11**, gated on both the host and the client, so an old
plugin produces "update the plugin" rather than "unsupported operation".

The service refuses rather than guesses:
- an unknown profile is an error, not a fallback to the default;
- a target id that is no longer in the document fails the whole request;
- a run that inspected nothing returns a failure — an empty pass is the one outcome a validation service must never produce;
- inspection errors are marked on the subject *before* the rules run, so a body the inspector rejected cannot score a clean
  rule result.

The workspace holds no rules and computes no verdict. Every label, count and disclaimer it shows came from the host's result.
A null result leaves the previous run on screen and says nothing is known. A run with no findings at all is labelled a gap to
investigate. Filters narrow rows and never change the counts.

**Locate-in-Rhino and marker/highlighting are not implemented**, and the workspace has never been rendered.

### Task 09 — AI-assisted corrections
**Not started.** No explanation, proposal, approval, revalidation or undo flow exists.

### Task 10 — Sweep
See §4. Not complete.

---

## 3. What was actually measured

No .NET toolchain, WPF, or Rhino 8 exists in this environment. Everything below is a Python port of the C# logic or a static
check over the source. **No C# was compiled and no C# test was executed.**

### Mirrored behaviour — `tools/mirror_phase15.py`, 53 checks, 0 failures

| Group | Checks | What it measures |
|---|---:|---|
| Wall thickness | 10 | 96-segment shells at 2/4/16 mm height; a 0.3 mm wall; open-body refusal; determinism; the defect below |
| Geometry integrity | 13 | Closed cube, missing face, inverted winding, degenerate triangle, non-manifold fin, two disjoint solids |
| Stone setting | 19 | Feature gating, worst-case aggregation, collisions, channel depth, prong reach, seat ambiguity, narrow-link detection |
| Profile files | 11 | Round trip, format-version refusal, wrong-kind naming, self-passing rules refused, unsupported units, inverted ranges |

**These harnesses were nearly lost.** They originally lived in a gitignored `.scratch/` directory, and an environment reset
erased it, silently destroying the only behavioural evidence this phase had. They are now `tools/mirror_phase15.py`, committed
and executed by `validate_repository.py` on every run. A measurement that cannot be re-run is not a measurement.

### A real defect, found while rebuilding the harness and then fixed

Rebuilding the mirror from scratch — rather than trusting numbers recorded from the lost version — exposed a genuine flaw
in `WallThicknessAnalyser`. On the reference shell the reported minimum **changed when only the height changed**, which does
not alter the wall at all:

| Shell height | True wall | Reported minimum (before) |
|---|---:|---:|
| 2 mm | 1.500 mm | 1.499196 mm |
| 4 mm | 1.500 mm | 0.999364 mm |

The figure tracked the **cap** thickness, not the wall. Samples were cast along a blend of the face normal and the smoothed
vertex normal. That looks reasonable — it smooths across a facet edge — but on a flat face the two disagree by up to half a
facet: a cap's outward normal is vertical while the smoothed normal beside a rounded edge leans toward the axis. The blended
ray travelled down the body instead of across the wall, and the perpendicular correction against the opposite flat face
turned the long path into a small number.

The earlier note that the analyser "recovers 1.500000 mm on a 96-segment shell" was true only for a shell short enough that
the cap artefact did not win. On a more typical body it did.

**Fixed** by casting along the face's own normal. The reported wall is now 1.499196 mm at every height from 2 mm to 16 mm —
height-independent, as the geometry requires, and asserted as such. The 0.0008 mm shortfall from 1.5 is the inscribed inner
polygon: the tessellated wall genuinely is that thin at the facet mid-points, and it errs toward less metal, never more.

Three checks now guard it: the mirror asserts height-independence *and* recovery within 1 %, and the static validator asserts
the sampler uses the face normal and rejects a reintroduced blend. Reintroducing the defect fails two named mirror checks and
two named validator checks.

### A second defect of the same class, found by the fixtures

The representative settings Task 05 asks for — a six-and-a-half solitaire with a pavé row, a bezel pendant, a matched earring
pair, a tennis bracelet — were written to prove the aggregation works on real jewellery. They found that it did not.

`StoneSettingFacts.ApplyTo` writes plain values for the first stone and `Math.Min` for later ones, but only for a fixed list
of features. **Channel width and seat depth were recorded for the first stone and never revised.** A tennis bracelet whose
channel narrowed in the middle reported the first link's channel: 1.1 mm where the run contained a 0.7 mm link.

The failure was order-dependent, which is the worst kind: a run whose narrow link happened to come first looked correct, and
a check written against that run would have endorsed the bug.

**Fixed** by aggregating both. Four mirror checks now cover it, including one that moves the narrow link to first, middle and
last position, and the static validator derives the required aggregation set from the single-stone code path rather than
from a hand-written list — so a feature added later and not aggregated is caught without anyone remembering to update a table.

### Profile import and export

Closes the Task 07 gap. A profile can be exported to a versioned JSON file and imported back.

The split between layers was forced rather than chosen: the Domain project is `netstandard2.0` with no package references, so
`System.Text.Json` does not exist there. Rule semantics — is a rule well formed, are a profile's numbers consistent — stay in
the domain as `ProfileConsistency`; the file format lives in Infrastructure as `ManufacturingProfileFile`, beside the
application's other JSON stores. My first attempt put both in the domain and would not have compiled.

A file format nobody can load is not a feature, so an imported profile is made reachable end to end:
`ManufacturingProfileRegistry` holds imported profiles beside the shipped ones, and the host resolves through a delegate
rather than a reference to the store — so the Rhino plugin keeps depending only on the domain and never links the
application's persistence layer. Shipped profiles win both at import and in the search order, because reports cite profiles
by id and version and a shadowed id would change what an old citation means. Registration is in memory only: persisting on
import would make a profile the shop's rules the moment someone opened it to look at.

The refusals carry most of the value. A newer `formatVersion` is refused rather than guessed at, because reading a newer
format by inferring its meaning could apply the wrong limits to someone's work. A wrong `kind` marker names the wrong file
rather than reporting a parse error. Every refusal names a field, and an unknown enum lists the accepted values.

### Static validation — `validate_phase15.py`

Roughly 140 checks over the eleven domain files, the wire path, the profile file layer, the registry and the workspace: claim
separation, no silent passes,
guidance-only authority, material provenance, weight-basis naming, disclaimer phrases, verdict computation, thickness
arithmetic, integrity honesty, feature-gated aggregation, payload counting, version gates, and the presence of the specific
tests that prove each claim.

Wired into `validate_repository.py`, which runs sixteen phase validators plus the cross-file arity and duplicate checks. All
pass.

### Mutation testing — 10 of 10 caught

A consolidated sweep (`/tmp/mutation_sweep.py`, reproducible) injects ten defect classes one at a time. All ten are caught.
Getting to 10/10 exposed three faults **in the guards themselves**, not in the code they were meant to protect:

1. The shell-winding check encoded the *old, wrong* pattern, so reverting the fix still passed. It now asserts the correct
   winding directly.
2. The unavailable-transport check matched a phrase that also appears in a different method, so gutting the command into a
   silent no-op still passed. It is now scoped to the command body.
3. A mutation script whose replacement produced uncompilable code rather than wrong code made a working check look broken.

### Bug found in an earlier phase

`RhinoToolRequest.ValidateForOperation` counts its typed payloads to enforce "exactly one". The count stopped at `Surface`:
`Component` and `Text` were declared and matched in their own cases but never counted, so **every component and text request
was rejected before reaching its handler**. Neither Phase 12's nor Phase 14's validator caught it, because each checked the
case and the guard and not the arithmetic between them. Fixed; the counted set now equals the declared set (15 of 15), and
the validator asserts that equality.

---

## 4. What is not done

Ordered by what most limits the phase's usefulness.

| Gap | Consequence |
|---|---|
| **Nothing compiled or run** — no `dotnet build`, no `dotnet test`, no WPF render, no Rhino execution | Every C# file in this phase is authored and statically checked only. 85 tests are written and never run |
| **Safe repair with rollback** (Task 04) | The engine can report a defect but cannot fix one |
| **AI-assisted corrections** (Task 09) | Not started at all |
| **Locate-in-Rhino and visual markers** (Task 05, 08) | A finding cannot be pointed at in the viewport |
| **Profile permissions, publishing, import/export** (Task 07) | Organization and private profiles exist as a type, not a workflow |
| **Representative test geometry** (Task 05) | No ring/pendant/earring/bracelet fixtures |
| **Three RhinoCommon APIs unverified** | `Brep.GetNakedEdges`, `Mesh.CreateFromBrep`, `MeshingParameters(double,double,double)`. No repository precedent and no inspected SDK snapshot; recorded as unverified in `RhinoApiSupportMatrix.md` with the host check each needs |
| **Phase 14 gaps still open** | Engrave is planar-only; `ImportLogo` is refused; no WPF text workspace; no Phase-14 report |

The Rhino API gap deserves emphasis: four plausible-looking calls were removed during this phase precisely because they could
not be verified (`BrepEdge.AdjacentFaces`, `Mesh.DuplicateMesh`, `Mesh.Vertices.CombineIdentical`, `MeshFace.IsTriangle`), and
one invented member (`Objects.Find`) was caught only by grepping the codebase for the real name (`Objects.FindId`). The three
that remain are marked as unverified rather than presented as working.

---

## 5. Phase exit decision

**Phase 15 is not complete.** Tasks 01–08 have source with static and mirrored evidence; Task 09 is not started; Task 10
requires a toolchain that this environment does not have.

What can honestly be said: the architecture keeps the four claims separate and cannot silently report an unevaluated rule as a
pass; the thickness, integrity and setting logic has been measured against known-answer bodies in Python and behaves correctly,
including at the boundaries where a lazy implementation would produce a false pass; and every profile ships labelled as
guidance with a disclaimer that names what it is not.

What cannot be said: that any of it compiles, runs, or has ever seen Rhino.

Phase 16 must not begin until the toolchain-dependent items above are resolved.
