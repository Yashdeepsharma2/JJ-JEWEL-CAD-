# Phase 10 — Advanced Bracelet, Bangles & Kada CAD Engine

**Report date:** 2026-12-01 (UTC)
**Status:** **AUTHORIZED — IMPLEMENTED AS SOURCE; NOT BUILD- OR RUNTIME-VERIFIED**
**Branch:** `arena/ae1aa6b7-jj-jewel-cad` (active)
**Repository base commit:** `c91e041` — the branch tip this work sits on. All Phase 05–10 source is present in the
working tree but was **not** committed to that base; the single Phase 10 commit that contains it is recorded in the
verification record below.

## Scope and tracking boundary

This is the **request-specific Phase 10**: a genuine CAD engine for bangles, kadas and bracelets, with opening and
closure mechanisms, decoration and size/fit validation, built on the Core/Gemstone/Setting engines from Phases
01–09 and integrated with the wire protocol, the Rhino 8 host and the WPF customer application.

It does **not** mark Phases 01–09 complete. Their host evidence is still pending — see
`docs/development/Previous-Phases-Outstanding-Work.md`. No PDF-plan status changes.

Everything below is **authored source that has never been compiled or executed in this sandbox.** There is no .NET
SDK, no Windows Desktop SDK and no Rhino 8 installation available. Build, unit-test, WPF-launch and
Rhino-execution claims are therefore absent by design. What *was* verified here is stated precisely: the geometry
was proven numerically in an independent harness before it was written in C#, and every C# file parses.

| Task | Source |
|---|---|
| T01 Domain architecture | `src/Core/JJ.JewelCad.Domain/Wristwear/` — `WristwearEnums`, `WristwearParameters`, `WristwearConfigurations`, `WristwearDefinition`, `WristwearGeneration` |
| T02 Bangle generator | `BangleGenerator` — 10 styles, 9 section profiles |
| T03 Kada generator | `KadaGenerator` — 10 styles, two-part hollow construction |
| T04 Bracelet + tennis | `BraceletGenerator` — 10 styles, `GenerateInstanced` |
| T05 Hinges | `HingeBuilder` — 6 mechanisms, knuckle stack, pin, opening sweep |
| T06 Clasps | `ClaspBuilder` — 10 mechanisms, interference check, templates |
| T07 Decoration | `DecorationBuilder` — 9 patterns, repetition, seats |
| T08 Size / fit / structure | `WristwearSizingValidator`, `WristwearSizingRules`, `WristwearSizingReport` |
| T09 WPF / Rhino / AI | `CustomerMainViewModel.Wristwear.cs`, `BANGLES · KADAS · BRACELETS` panel, `RhinoWristwearGeometryEngine`, `RhinoWristwearCommandService`, `NamedPipeRhinoClient.Wristwear.cs` |
| T10 Completeness sweep | `tools/validate_phase10.py`, this report, tracker updates |
| Automated tests | `tests/.../WristwearEngineTests.cs`, `tests/.../RhinoWristwearProtocolTests.cs` |

## Method: geometry proven numerically before it was written in C#

There is no C# compiler here, so correctness could not be established by compiling. Every primitive and every
generator composition was therefore **ported to an independent Python harness first** and proved by two measures
that a wrong winding cannot pass:

1. **Directed-edge consistency** — every edge must appear exactly once in each direction. A duplicated or missing
   directed edge means the surface is not a closed manifold and Rhino will reject it.
2. **Signed volume via the divergence theorem** — a mirror or a reversed fan flips the sign, which is invisible in
   a triangle count but fatal in a solid modeller.

The sixth harness, `t_csport.py`, is a **line-by-line port of the shipped `BandMeshBuilder.cs`**: same branches,
same order, same reversal. It exists so the C# can be compared with the proven simulator on identical input rather
than trusted. All six harnesses report `FAILURES 0`.

### What the harness caught before it reached C#

| Defect | Symptom | Resolution |
|---|---|---|
| Single-loop hollow band | Signed area 53.12 / 69.12 / 164.88 / 217.28 against a true 92.16; 42 % volume error | Hollows are **two closed solids** (outer shell + inner cavity); metal = shell − cavity |
| Inside-out knuckle | −39.755 mm³, a shell Rhino accepts and refuses to join | Re-oriented cylinders reverse their triangle winding, because swapping two axes is a reflection |
| Cap traversing its rim the same way as its strip | Duplicated directed edges; non-manifold | First ring capped reverse, last ring capped forward — asymmetric on purpose |
| Wrong-handed D-section | Negative volume (−1267.449 mm³) on a 10 × 4 band | Dome listed from −width/2 up through the outer face to +width/2 |
| Bounding-box "inner radius" | Measured 36.5 where 32.5 was expected | Measurement corrected to distance-from-axis; the construction was right |

## Verified geometry results

### Bangles — inner Ø 65 mm, width 10 mm, thickness 4 mm

| Style | Volume (mm³) | Analytic (mm³) | Error |
|---|---|---|---|
| Round | 2608.913 | 2724.011 | 4.23 % |
| Oval | 2579.804 | 2689.760 | 4.09 % |
| Flat | 6449.972 | — | — |
| Square profile | 7669.596 | 7803.716 | 1.72 % |
| Tapered (open) | 2922.852 | — | end half-width 3.000 vs mid 5.000 |
| Twisted | 6439.291 | — | — |
| Open-ended | 4636.258 | — | — |
| D-section | 4590.054 | — | — |
| Custom hexagon | 4981.549 | — | 1.72 % |

The round and oval figures are 4.2 % under the analytic tube because a 20-sided tube of a 4 mm section is a 20-gon,
not a circle; the inscribed polygon is legitimately smaller. The built circumference of a 64-segment band is
216.683 mm against an ideal 216.770 mm, 0.040 % short. **The generator reports the built circumference, not the
ideal one**, and a test asserts the inner face is at exactly `inner/2` in the mesh.

### Kadas — inner Ø 60 mm, width 26 mm, thickness 6 mm

| Style | Volume (mm³) | Note |
|---|---|---|
| Solid | 31856.5 | 1.51 % under analytic |
| Flat (30 × 3) | 18378.8 | |
| Round Ø6 section | 5679.4 | 3.12 % under analytic |
| Square | 13069.4 | |
| Wide 40 mm | 40841.7 | |
| Tapered (open) | 12373.7 | |
| Decorative | 32610.5 | 24 beads |
| Gemstone | 32099.4 | 12 seats |
| Octagonal | 18020.8 | |

**Hollow construction.** Outer shell 32322.8 mm³, cavity 13227.5 mm³, metal 19095.3 mm³ against an analytic
19102.9 mm³ — **0.04 % error**, 40.9 % lighter than the same solid kada. The wall floor is enforced as a rule:
0.5 mm rejected, 0.8 mm and 1.6 mm accepted.

### Bracelets — 180 mm, 8 mm wide

| Style | Result |
|---|---|
| Oval link | 41.489 mm³ |
| 24 links | 995.725 mm³ |
| 30 four-prong baskets (tennis) | 1164.279 mm³ |
| 36 beads | 3870.566 mm³ |
| Cuff | 1645.055 mm³ |
| 56 cable links | 525.620 mm³ |
| 3 × 30 multi-row | 844.746 mm³ |

180 mm ÷ 5 mm pitch = **36 links**. The 600-unit ceiling at 960 triangles per unit is **576,000 triangles**; the
instanced path keeps one source mesh and 480 vertices instead. This is why `GenerateInstanced` exists and why the
engine refuses to materialise a repeated bracelet.

### Hinges

| Measurement | Result |
|---|---|
| Knuckle Ø1.6 × 5 | 39.755 mm³ vs analytic 40.212 (2.55 %) |
| Pin Ø0.7 × 12 | 18.001 mm³ vs analytic 18.473 (2.55 %) |
| Knuckle axis offset | 0.000000 mm |
| Deliberate 3 mm misalignment | detected |
| Pin span | Y −6.00 … +6.00 covers knuckles −5.10 … +5.10 |
| 4-knuckle double hinge | 77.526 mm³, all knuckles on one shared axis |

## Sizing rules encoded (do not drift)

| Rule | Value |
|---|---|
| Inner diameter | (0, 200] mm |
| Band width | [0.5, 100] mm |
| Band thickness | [0.2, 40] mm |
| Oval ratio | (0.2, 1] |
| Taper ratio | (0, 1] |
| Bracelet length | [120, 300] mm |
| Fit allowance | [0, 60] mm |
| **Wrist circumference** | **length − fit allowance** |
| Hollow kada wall | ≥ 0.8 mm, and 2 × wall must leave a cavity |
| Bracelet units | 3 … 600 |
| Hinge pin | smaller than the knuckle |
| Hinge radial clearance | ≥ 0.15 mm, else a blocking error |
| Knuckle count | 1 … 8 |
| Opening angle | [0, 180]° |
| Decoration repeats | ≤ 240 |
| Decoration depth | [0.05, 6] mm |

### The wrist-versus-length distinction

The single most important thing this phase encodes: **a wrist circumference is a body measurement and a finished
bracelet length is a product dimension.** They differ by the fit allowance. A 168 mm wrist with 12 mm of ease needs
a 180 mm bracelet; a generator that uses 168 builds a bracelet that will not close.

`BraceletSizing.WristCircumferenceMillimeters => LengthMillimeters - FitAllowanceMillimeters` — the wrist figure is
**derived, never supplied**, so the UI and the host cannot hold two numbers that disagree. The wire payload carries
length and allowance and no wrist field at all, and `tools/validate_phase10.py` fails if one is added.

The workspace prints all three numbers on one line, every time:

> Wrist 168.0 mm (derived as finished 180.0 mm minus 12.0 mm allowance); ease +12.0 mm.

An oval bangle adds a **third** distinct measurement — the passage over the hand — which is decided by the knuckles
and is not described by any circumference. Both the validator and the UI say so instead of pretending otherwise.

## Honesty boundaries that are enforced, not documented

Three claims are structurally prevented rather than described:

1. **Hinge movement is not mechanical performance.** `HingeBuilder` emits `wristwear.hinge.geometric_only` on every
   hinge and a separate warning for the spring-loaded representation. The command service adds
   `wristwear.simulation.disclaimer` to every sweep, and the wire result exposes
   `CarriesMechanicalLimitationDisclosure` so a client can refuse a result that dropped the text.
2. **Clasp fit is not strength.** `ClaspBuilder` emits `wristwear.clasp.geometric_only` on every clasp, including
   the ordinary box clasp, and states that no opening load, fatigue life, spring force or security is claimed.
3. **Fit is not comfort.** `WristwearSizingValidator` never says a design is comfortable, durable or safe; the UI
   appends "these are not a comfort, durability or safety guarantee" whenever it shows a green result.

The AI surface is likewise closed: `RhinoWristwearOperationKind` has five members, and none of them takes a script,
a path or an expression. A model can only compile an intent into one of those five with typed parameters.

## Component-level regeneration and last-valid geometry

`WristwearEngine.RegenerateComponent` rebuilds **one** component and reuses the previous geometry of every other
one, so editing a clasp does not re-sweep a band. A test asserts the band's metal volume is bit-identical after a
clasp regeneration.

A failed regeneration is not allowed to blank the viewport. The engine keeps up to 20 snapshots per design and
returns `RecoveredFromVersion` with the previous parts; the Rhino service reports `wristwear.engine.recovered` and
leaves the old solids in the document; the UI says *"the previous geometry is still in the document and unchanged"*
rather than only *"failed"*. A test asserts the recovered volume equals the last good volume.

## What is verified, and what is not

**Verified in this environment**

- `python3 tools/validate_phase10.py` — 57 static contracts, 0 failures.
- `python3 tools/validate_repository.py` — all ten phase validators plus the foundation validator pass.
- Six geometry harnesses (`t_bangle`, `t_kada`, `t_hollow`, `t_bracelet`, `t_hinge`, `t_csport`) — `FAILURES 0`.
- Tree-sitter parse and undeclared-type sweeps were run during development over all 374 `.cs` files (0 syntax
  errors, every type reference declared). Those two scripts lived in the ephemeral `.scratch/` directory and were
  **lost with a workspace re-clone**, so unlike the two checkers below they cannot be re-run from this repository to
  reproduce the claim. They are recorded here as having been run, not as available evidence.
- `tools/check_csharp_duplicates.py` — no member declared twice across the six `CustomerMainViewModel` partials or
  the three `NamedPipeRhinoClient` partials. Registered in `validate_repository.py`.
- `tools/check_csharp_arity.py` — 3760 call sites checked against uniquely-named declarations; every tuple
  deconstruction whose width could be resolved matches. Registered in `validate_repository.py`.
- The XAML panel parses as well-formed XML and all 73 bindings resolve to real view-model properties.

**NOT verified — no toolchain in this sandbox**

- `dotnet build`, `dotnet test`, WPF launch, and any Rhino 8 execution. The test files are **authored, not
  executed** (not executed anywhere, by anyone, yet); both carry that statement in their own header comment so the
  claim cannot drift.
- Whether the WPF window renders correctly at any particular size.
- Whether Rhino accepts every generated Brep. Conversion goes through the same `Brep.CreateFromMesh` path Phase 09
  used, and each part is checked for `IsValid` and closed-manifold-ness before it is added, but only Rhino can
  confirm it.

## Genuine blockers

| Blocker | Effect | Plan |
|---|---|---|
| No .NET SDK | Cannot compile or run the 43 engine tests and 25 protocol tests | Run `dotnet test` on a machine with the SDK; the tests are written against real signatures |
| No Windows Desktop SDK | WPF workspace cannot be launched or visually checked | Build on Windows; the bindings are statically verified against the view model |
| No Rhino 8 | No Brep creation, no document write, no opening sweep in a real viewport | Load the plugin in Rhino 8 and run the T10 execution list |
| No CI toolchain | The workflow cannot be exercised end to end | Enable the existing workflow once a runner with the SDK is available |

## Previously outstanding Phase 01–09 work resolved here

- **The protocol minor version is now 7.** Phase 08's validator had pinned `CurrentMinorVersion = 6`, so it failed
  the moment Phase 10 legitimately bumped the protocol. That is a validator testing the wrong thing; it now asserts
  a **floor** (`>= 5`) and the helper `require_min_minor_version` is available to later phases.
- **`SettingMesh` could not detect an inside-out solid.** `VolumeCubicMillimeters()` takes the absolute value, so a
  mirrored mesh looked identical to a correct one. `SignedVolumeCubicMillimeters()` and `IsOutwardWound()` were
  added and every wristwear generator calls them before returning.
- **`OutlineShapes` only had `Circle`.** `Hexagonal` and `Octagonal` were added, which is what the `CustomProfile`
  and `Custom` style defaults needed and what Phase 09's `CustomProfile` path was silently missing.
- **`membercheck` did not exist.** It was rebuilt: it parses unambiguous *type* positions only, so it reports
  missing types rather than member names, and it now catches the class of error (`WristwearPartKind` used but never
  declared) that tree-sitter cannot see.
- **`RhinoToolRequest`/`RhinoToolResponse` unions and all twelve payload guards** now exclude the wristwear variant
  the same way they exclude every other, so a wristwear request cannot be smuggled through another operation.

## Defects found only after the first draft of this report

The first draft of this report claimed the source was complete. Three checks written after it proved otherwise. All
three defects are fixed, and each fix is demonstrated by reintroducing the bug and watching the check fail.

### 1. A duplicate member that per-file parsing cannot see (CS0111)

`CustomerMainViewModel` is split over six partial files. `Ornament` and `Wristwear` both declared
`private bool ReadNumber(string, string, out double)`. Every file parsed cleanly; the build would have refused.
The wristwear copy is now `ReadWristwearNumber`, and `.scratch/bin/dupmember.py` sweeps every partial type for the
same mistake. Reintroducing the duplicate makes it report exactly one finding at exactly the right two files.

### 2. A five-element tuple deconstructed into three variables (CS8132)

```csharp
IReadOnlyList<(WristwearPart, Mesh, Brep, Transform, int)> instanced;
foreach (var (part, _, brep) in instanced)   // wrong: three slots for five elements
```

The instanced-bracelet path returns the placement transform and instance index as well as the part, because the
Rhino host needs them to place each solid. The deconstruction silently ignored that; it now binds all five.

### 3. A constructor called with twelve arguments where it takes eleven (CS1729)

`RhinoNecklaceParameters` has eleven parameters. Two asserts in `RhinoOrnamentProtocolTests` passed a stray
`false` between the clasp style and the bead count. That is **Phase 09 source**, not Phase 10 — it survived Phase
09's own validators because nothing checked argument counts. This is exactly the "unfinished prior-phase work" the
task requires be swept, and it was found by the sweep rather than by a report claiming completeness.

### The other single-argument exception calls

`sweep` also surfaced sixteen `throw new DomainValidationException("...")` call sites with no parameter name, in
`OrnamentMeshPrimitives`, `SettingMeshPrimitives` and eight wristwear builders. Rather than pass a misleading
parameter name to satisfy the compiler, the exception gained the message-only constructor that .NET's own
`ArgumentException` family has. These are genuine whole-solid failures — "the swept band is not a closed
manifold" is not the fault of one input.

### What this says about the evidence standard

A per-file syntax check, a type-existence check and a phase validator all passed while the tree contained three
compile errors. That is worth stating plainly rather than hiding: **static checks of the kind this repository can
run in a sandbox do not establish that C# compiles.** They narrow the search. Only `dotnet build` closes it, and
that has still not run. The three new checkers are therefore recorded as search tools, not as passing evidence of a
working build.

## Exact next steps for Phase 11

Phase 11 must not start until the T10 execution list below has actually run.

1. **Build.** `dotnet build JJ-Jewel-CAD.sln -c Release` on Windows with the .NET 8 SDK. Release treats warnings as
   errors, so expect the first pass to surface nullable or analyzer complaints that cannot be seen here.
2. **Test.** `dotnet test` for all five test projects. The two new suites are
   `WristwearEngineTests` (43 cases) and `RhinoWristwearProtocolTests` (25 cases). Fix any that fail *without*
   weakening the assertion: they were written against the shipped signatures.
3. **Load in Rhino 8.** Install the plugin, confirm the hello handshake negotiates minor 7, and run the T10 list:
   - a closed round bangle, an oval bangle, a tapered open bangle, a twisted bangle;
   - a solid kada and a hollow kada (verify the cavity is a separate object and the metal volume is the
     difference);
   - a 36-link bracelet and a 30-basket tennis bracelet (verify 36 and 30 separately editable solids);
   - a hinged kada with a hidden hinge and a safety clasp; open it in both states and confirm the halves do not
     intersect;
   - regenerate one component and confirm the others do not change;
   - save the Rhino file, reopen it, and confirm the design is inspectable from its user strings;
   - feed an invalid parameter and confirm the previous geometry survives.
4. **Verify dimensions in Rhino.** Measure the inner diameter of the round bangle — it must read exactly the value
   that was typed, because the centreline is derived from the inner face. Measure a hollow kada's wall.
5. **Then and only then**, start Phase 11. If any of steps 1–4 fails, fix it in Phase 10 and update this report;
   do not carry an unverified claim forward.

---

## Verification record

| Command | Result |
|---|---|
| `python3 tools/validate_phase10.py` | 57 checks passed, 0 failures |
| `python3 tools/validate_repository.py` | PASS — 10 phase validators (phase01–phase10) |
| `python3 tools/validate_phase08.py` | PASS — 46 file contracts (after the minor-version pin was corrected) |
| `python3 tools/validate_phase09.py` | PASS — 58 file contracts |
| `python3 .scratch/simset/t_bangle.py` | FAILURES 0 |
| `python3 .scratch/simset/t_kada.py` | FAILURES 0 |
| `python3 .scratch/simset/t_hollow.py` | FAILURES 0 |
| `python3 .scratch/simset/t_bracelet.py` | FAILURES 0 |
| `python3 .scratch/simset/t_hinge.py` | FAILURES 0 |
| `python3 .scratch/simset/t_csport.py` | FAILURES 0 — 19 checks |
| tree-sitter parse sweep (script since lost) | 374 files, 0 syntax errors — **not reproducible from the repository** |
| undeclared-type sweep (script since lost) | every type reference declared — **not reproducible from the repository** |
| `python3 tools/check_csharp_duplicates.py` | no duplicate member across partial-class parts (CS0111) |
| `python3 tools/check_csharp_arity.py` | 3760 call sites, no arity mismatch (CS1729); tuple widths agree (CS8132) |
| `python3 .scratch/simset/t_*.py` | six harnesses, all parts closed, positive and consistent |
| `dotnet build` | **not run — no .NET SDK** |
| `dotnet test` | **not run — no .NET SDK** |
| Rhino 8 execution | **not run — no Rhino installation** |
