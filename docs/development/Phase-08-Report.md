# Phase 08 — Advanced Gemstone Setting & Prong Modelling Engine

**Report date:** 2026-12-01 (UTC)
**Status:** **AUTHORIZED — IMPLEMENTED AS SOURCE; NOT BUILD- OR RUNTIME-VERIFIED**
**Branch:** `arena/ae1aa6b7-jj-jewel-cad` (active)
**Base commit:** `66c16af495f4cc331e785239e0306f27891e0912` (Phase 07 tip on this branch)

## Scope and tracking boundary

This is the user-requested **request-specific Phase 08**: a gemstone-setting engine (prong, bezel, channel, pavé and
advanced families) built around the real gemstone models from Phase 07, integrated with the ring-design engine, the
wire protocol and the WPF workspace.

It does **not** mark Phases 01–07 complete. Their host evidence is still pending — see
`docs/development/Previous-Phases-Outstanding-Work.md`. No PDF-plan status changes. **Phase 09 is not started** and may
not start until the outstanding work in this report's *Remaining work* section is resolved or explicitly waived.

Everything below is **authored source that has never been compiled or executed in this sandbox.** There is no .NET SDK,
no Windows Desktop SDK and no Rhino 8 installation available (see *Verification record*). Build, test and Rhino-execution
claims are therefore absent by design.

| Brief item | Source |
|---|---|
| (01) Setting domain module | `src/Core/JJ.JewelCad.Domain/Settings/` — `SettingEnums`, `SettingDimensionParameters` (`SettingDimensions`, `ProngDimensions`, `StoneSeatParameters`), `SettingStoneReference`, `SettingConfigurations` (5 family records + `ISettingConfiguration`), `SettingDefinition`, `SettingGenerationResult`, `ISettingGenerator`/`ISettingEngine`, `SettingEngine` |
| (02) Prong generator | `ProngSettingGenerator` — 2/3/4/6/8 prongs, double, shared, V, claw, round, custom; tip and base shapes; per-stone angular placement from the stone's own outline radius |
| (03) Bezel generator | `BezelSettingGenerator` + `SettingOutlineSampler` — full, half, partial, open, raised, low-profile, decorative, custom; walls traced around the true outline (not a circle); rim, bearing shelf, real milgrain beads |
| (04) Channel generator | `ChannelSettingGenerator` + `ChannelStoneRun` — straight, curved, tapered, shared-wall, individual-seat; walls, floor, end walls, decorative rim, real seats |
| (05) Pavé / micro-pavé generator | `PaveSettingGenerator` + `PaveFieldLayout` — standard, micro, shared-prong, bead, bright-cut, French, scattered, single/double/multi-row; brick layout, curved-surface wrapping, bead/prong geometry, collision checks |
| (06) Advanced families | `AdvancedSettingGenerator` + `TensionLimits` — flush, gypsy, tension, bar, shared-prong, cluster, basket, gallery, peg-head, custom; explicit tension structural-limits report with no safety claim |
| (07) Seat / cutout / clearance engine | `StoneSeatEngine`, `StoneEnvelope`, `SettingPlacement` — signed distance to the real stone surface, bearing analysis, interferometry, material-thickness checks, diagnostics |
| (08) Regeneration & component management | `SettingComponentManager`, `SettingPersistence`, `SettingEngine` — stable ids, gemstone/component links, revision + history, stale-geometry detection, scoped regeneration, undo, save/restore, operation log |
| (09) WPF workspace + typed commands | `CustomerMainViewModel.Setting.cs` + `SETTING DESIGN` panel in `MainWindow.xaml`; `ISettingModellingService`, `SettingDesignService`; typed minor-5 wire surface |
| (10) Rhino integration | `RhinoSettingGeometryEngine`, `RhinoSettingCommandService`, dispatcher/registry/plugin wiring, `NamedPipeRhinoClient.Setting.cs` |
| (11) Automated tests | `tests/JJ.JewelCad.Application.Tests/SettingEngineTests.cs`, `tests/JJ.JewelCad.Infrastructure.Tests/RhinoSettingProtocolTests.cs` |
| (12) Static validation | `tools/validate_phase08.py`, registered in `tools/validate_repository.py` |
| (13) Geometry primitives | `SettingMesh`, `SettingMeshPrimitives` (loft, revolve, annulus prism, extrude, prong, bead, torus arc) |

## What was actually built

### Geometry primitives — proven before porting

The five generator families all emit metal through one primitive library. Because no C# toolchain exists here, every
primitive's **winding convention and closure** was proven first in an independent numerical harness (signed volume via
the divergence theorem, plus directed-edge consistency: every edge must appear exactly once in each direction):

| Primitive | Independent result |
|---|---|
| Revolved annulus band, 64 sides | closed; 45.1663 mm³ vs 45.2389 mm³ analytic (0.16 % tessellation error) |
| Oval bezel wall (ellipse outer/inner) | closed; 56.4579 mm³ vs 56.4579 mm³ analytic (0.000 %) |
| Stacked-ring prong (rounded tip) | closed; positive volume; flat, balled and V tips all closed |
| Bead (spheroid on a flat base) | closed; positive volume |
| Extruded outline (channel wall, ribbon, end cap) | closed; volume equals area × height exactly |
| Full-turn torus rail | **first attempt was wrong** — capping a 360° sweep duplicated the seam; fixed by reconnecting the seam instead of capping. Closed afterwards. |
| Partial bezel wall / rim (ring-sector ribbon) | closed; matches area × height |

Two real bugs were found and fixed this way before any C# was written: the torus seam, and an arc-ribbon construction
that would have produced an open surface for half and partial bezels.

### Stone-envelope maths — verified against brute force

`StoneEnvelope.SignedClearance` must be correct or every clearance claim in the phase is meaningless. The first
implementation (a cone-slope approximation) **under-reported** clearance near the girdle rim by up to 0.73 mm — a
false "safe" verdict. It was replaced with exact 2-D segment distance in the meridian plane (girdle side, pavilion
slope, culet plane) and verified against brute-force surface sampling:

| Probe point (r, z) mm | Signed clearance | Brute force | Error |
|---|---|---|---|
| (3.60, −1.50) | 1.3333 | 1.3333 | 0.00000 |
| (4.40, −1.00) | 1.5240 | 1.5240 | 0.00000 |
| (6.00, −0.20) | 2.7573 | 2.7573 | 0.00000 |
| (3.40, −0.01) | 0.1503 | 0.1503 | 0.00000 |
| (0.50, −2.90) | 0.2328 | 0.2328 | 0.00000 |
| (3.20, +0.50) | −0.0500 | 0.0500 (inside) | 0.00000 |

Worst absolute error across the matrix: **3.0 × 10⁻⁷ mm**.

### Prong placement — the first design was physically wrong

The initial prong generator placed prongs at "girdle radius + grip". Numerical simulation showed every prong's base
sitting **0.26–0.62 mm inside the pavilion** for round 4 mm, round 6.5 mm, 8 mm and marquise stones — a model that
looks correct from above and is unmakeable. The fix is `SettingPlacement.ProngRadialPosition`: a prong must clear the
stone's half-width at the height where the prong *starts*, not at the girdle.

| Configuration | Below-girdle clearance after the fix |
|---|---|
| 6.5 mm, 4 prongs (defaults) | +0.003 → +0.06 mm (with the 1.25× base allowance) |
| 6.5 mm, 3 / 6 prongs | +0.06 mm |
| 6.5 mm, 8 prongs | +0.065 mm |
| 4 mm, 4 prongs | +0.072 mm |
| 10 × 5 mm marquise, 4 prongs | +0.081 mm |
| 8 mm, 6 prongs | +0.093 mm |

The same rule is applied to bezel and channel walls (`WallRadialPosition`) and to the seat engine's bearing shelf.

### Clearance semantics — an explicit design decision

Above the girdle, a prong **must** overlap the crown volume: that overlap *is* the holding pad. Treating it as an
interference error would reject every correct prong setting. `SettingPlacement.MeasureBelowGirdleClearance` therefore
measures only sub-girdle vertices, and every generator reports that figure as `StoneClearanceMillimeters`. This is
documented in code, in the report and in the acceptance notes because it is the one place where "clearance" is
intentionally one-sided.

### Domain model

`SettingDefinition` is an immutable record carrying a stable id, a **snapshot** of the real gemstone (id, shape, cut,
length/width/height, girdle height, pavilion depth, the actual outline, and a signature), the family configuration, the
seat parameters, the shared dimensions, the parent component link, revision and generated-revision counters, and a
bounded modification history. Snapshots (not just ids) mean a setting can still be validated, serialized and reasoned
about when the catalogue entry is missing or the Rhino object is gone — and the signature lets `IsStoneOutdated` detect
a changed stone without storing geometry.

Storage is a hand-rolled, line-oriented, culture-invariant text format (`jjjcad-setting/1`) because the domain targets
`netstandard2.0` with no JSON dependency. Escaping covers `\`, newlines and `=`. `Deserialize` returns `null` for any
malformed payload and never throws.

### Seat engine

`StoneSeatEngine.Analyse` computes bearing pads from the stone's own outline: per-angle girdle radius, bearing area,
girdle coverage fraction, remaining radial metal and seat depth, then reports:
`setting.seat.bearing_area` (minimum 0.05 mm²), `setting.seat.coverage` (warns under 5 % of the girdle perimeter),
`setting.seat.depth` (refuses a seat deeper than 80 % of the pavilion), `setting.seat.interference` (bearing shelf
inside the pavilion) and `setting.seat.pavilion` (warns on a flat-backed stone with no usable pavilion).

An earlier iteration produced bearing pads that straddled the girdle and therefore interpenetrated the pavilion by
0.09–0.17 mm on every tested stone. The shelf was moved to start **at** the girdle edge and run outward, and
`BuildSeatGeometry` now re-measures each emitted bearing and drops any that fails.

### Generators

- **Prong** — resolves style-specific angular stations (V pairs face across the stone, claws sit between the standard
  positions), places each prong with the pavilion-aware rule, builds tapered prongs with rounded/flat/V tips, adds
  double-prong pairs, optional basket and gallery rail, and runs an O(n²) prong-collision check along the girdle arc.
- **Bezel** — resamples the stone outline to 48 points and builds an annulus wall traced around it, so ovals, cushions,
  pears and marquises get a true bezel. Half/partial bezels sweep a closed ribbon sector over the requested arc; the rim
  is a real inward lip; milgrain is emitted as individual bead solids, never as decoration.
- **Channel** — lays stones along a straight or arc path (`ChannelStoneRun`, arc-length spacing, taper support, layout
  rejected when the run overruns the declared arc), then builds two walls, a floor, optional end walls and optional
  individual seats. Curved channels sweep the walls along the same arc as the stones.
- **Pavé** — lays the field with a brick offset on a flat plane or wrapped around a cylinder (row rotation, spacing and
  curvature all change real 3-D positions), runs stone–stone and bead–stone collision checks, emits a base plate, one
  annular seat per stone, and real bead or shared-prong solids between neighbours. No decorative dots.
- **Advanced** — flush/gypsy bearing rings with a floor plate, tension arms plus a manufactured band and the structural
  limits report, crossed bars, shared prongs, cluster arms with a hub, a basket with a rail, an open gallery with real
  piers, and a peg head with a seat.

### Component management

`SettingComponentManager` owns the design's settings: add/replace (invalid edits rejected, previous definition kept),
scoped regeneration (`RegenerateForStone` touches only settings linked to the changed gemstone), move to component,
template creation and instancing, delete, a bounded 32-deep undo stack, a 500-entry operation history, and save/restore
that reports skipped entries instead of dropping them silently.

`SettingEngine` keeps the last valid result **and** the exact definition that produced it, so
`SettingRegenerationOutcome.PreviousModelPreserved` is always meaningful and `LastValidDefinition` is the recovery point.

### Protocol minor 5

`IpcEnvelope.CurrentMinorVersion` is now **5**. `RhinoIpcOperations.SettingOperationExecute =
"setting.operation.execute"` with `SettingOperationsMinimumMinorVersion = 5`. The payload is a closed union
(`RhinoToolRequest.Setting`) exclusive of every other variant. `RhinoSettingParameters` carries exactly one family block
and is rejected if the category does not match it. `RhinoSettingRequest.Validate` requires a bounded document id, GUID
design/component ids, a stable 32-hex setting id, a 64-hex approval id for mutations and no approval for inspection.
`RhinoSettingResult.Validate` rejects success-with-errors, failure-without-a-code, out-of-range volumes and — for tension
models — a missing structural-limits notice.

### Rhino host layer

`RhinoSettingGeometryEngine` converts wire → domain (reconstructing the outline and the seat), runs generation through
`ISettingEngine` (so last-valid bookkeeping applies), converts each part mesh to a Rhino `Mesh`, then
`Brep.CreateFromMesh(mesh, false)`, and rejects the whole set if any Brep is null or invalid.

`RhinoSettingCommandService` mirrors the established gemstone/ring-design guarantees: document and revision binding,
identity-conflict detection, one-time approval replay cache (1024 FIFO, SHA-256 fingerprint over request/correlation/
operation/setting/document/revision), staged multi-part creation with rollback of already-added parts, undo record,
post-condition verification, and distinct failure codes (`setting.geometry.add_failed`,
`setting.regeneration.replace_failed`, `setting.regeneration.partial_failure`, `setting.operation.state_uncertain`,
`setting.cancellation.partial_failure`). Each part stores the setting id, gemstone id, design/component ids, the full
parameter JSON, a parameter fingerprint, part index/label and measured volume as user strings, so inspection and
regeneration can find a setting again after a session restart.

The `IsValidEditableSolid` predicate uses the same expression the existing services use
(`item.IsSelectable() && item.Geometry is Brep brep && brep.IsValid && brep.IsSolid`); an earlier draft used
`BrepObject.BrepGeometry` and `IsHidden`/`IsLocked`, which are not used anywhere else in this repository and could not be
verified — they were removed.

### WPF workspace

`CustomerMainViewModel.Setting.cs` adds a full SETTING DESIGN panel: design/component identity, stone selection from the
catalogue, family selection, prong style/count/tip/diameter/base/height/angle, bezel style/wall/arc, channel
style/wall/height, pavé style/rows/stones-per-row/bead, advanced style/wall/height, seat depth, bearing width, clearance,
tolerance, base thickness, a live geometry readout, a validation summary, an explicit approval checkbox, and a confirmed
generate-in-Rhino flow that writes audit events and the operation history. The preview runs the **real** engine locally,
so every control change produces genuine part counts, volumes and measured clearance without Rhino.

## Defects found and fixed during this phase

1. **Cone-slope clearance approximation** under-reported clearance by up to 0.73 mm → replaced with exact segment distance.
2. **Prong placement** put every prong base inside the pavilion → replaced with the pavilion-aware radial rule.
3. **Seat bearing shelf** straddled the girdle and interpenetrated the pavilion → moved outward, now re-measured.
4. **Torus rail** capped a 360° sweep and duplicated its seam → seam now reconnects.
5. **Partial bezel wall/rim** was a four-corner extrusion (an open, wrong-shaped solid) → full ring-sector ribbon.
6. **Curved channel** originally emitted a diagnostic instead of geometry → real swept walls, floor and end caps added.
7. **`NamedPipeRhinoClient` could not implement a new interface from a second file** (only one part declared the
   interface) → the part now declares `partial` and the interface list, the new file holds only the methods.
8. **`_settings` field name clash** in the view-model partial (already used for `IApplicationSettingsService`) →
   renamed to `_settingHost`.
9. **Pre-existing duplicate members in the Phase 06/07 view-models** — `MaximumRingDimensionCharacters`,
   `MaximumRingDisplayNameCharacters`, `TryParseRingIds`, `TryParseRingNumber` were declared in both
   `CustomerMainViewModel.RingBand.cs` and `CustomerMainViewModel.RingDesign.cs`, which cannot compile → renamed per
   family. This bug pre-dates Phase 08 and was never caught because nothing has been compiled.

## Verification record

Performed here:

| Check | Result |
|---|---|
| `tools/validate_repository.py` | **PASS** — “Phase 01–08 and project-foundation static validators” |
| `tools/validate_phase08.py` | **PASS** — 46 file/contract checks |
| C# syntax (tree-sitter, all changed files) | 25/25 files, **0 parse errors** |
| Duplicate type names across namespaces | only intentional `partial`/nested duplicates |
| Member-name collisions in the view-model partials | new clashes resolved (see defect 8) |
| Primitive closure/volume proofs | 8/8 primitives closed, volumes match analytic values |
| Envelope clearance vs brute force | worst error 3.0 × 10⁻⁷ mm |
| Prong placement across 6 stone/shape cases | all below-girdle clearances positive |
| Pavé layout collision matrices | 0 collisions for the default and tested configurations |
| Marquise bezel outline spread | 2.750 mm (assertion in the test suite requires > 0.5 mm) |

**Not performed — no toolchain exists in this sandbox:**

- `dotnet build` of the solution, the customer app, the owner app or the Rhino plugin.
- `dotnet test` of any suite (`SettingEngineTests`, `RhinoSettingProtocolTests` and all earlier suites).
- Generation of any setting in a genuine Rhino 8 host; `Brep.CreateFromMesh` behaviour for the new meshes.
- WPF launch, MVVM binding validation, or any end-to-end WPF → Rhino test.

Toolchain evidence:

```
$ command -v dotnet msbuild csc mono
NONE FOUND
$ dotnet --info
bash: dotnet: command not found
```

## Explicit non-claims

- No setting has ever been generated in Rhino. Every "genuine Rhino solid" statement in this report describes the
  code path, not an executed result.
- The unit and protocol tests are **authored, not executed**, and are not evidence of passing.
- Geometric validation is not manufacturing or structural certification. Tension settings in particular carry an
  explicit warning: no force, fatigue, work-hardening, stone toughness or interference-fit analysis is performed, and
  the generated geometry is nominal (no pre-load).
- Clearance figures are measured between the generated metal and the analytic stone envelope, which models the crown as
  a girdle-silhouette extrusion. That is a deliberate over-estimate (safe direction) and is not a metrology result.
- Milgrain, bright-cut and French pavé beads are real solids, but the *cut* surfaces require Rhino boolean/cutting steps
  that are not simulated here.

## Remaining work and acceptance

To close Phase 08, a qualified Windows host must:

1. `dotnet build` the solution; fix any compile errors (the highest-risk sites are listed below).
2. `dotnet test` — `SettingEngineTests` (16 cases), `RhinoSettingProtocolTests` (13 cases) and every earlier suite.
3. Generate one setting of each family in Rhino 8; confirm closed solids, measured volumes and stored parameters.
4. Edit a prong count, bezel style, channel style and pavé row count; confirm regeneration replaces only the affected
   setting and that the stone↔setting link survives.
5. Force an invalid configuration and confirm the last valid model is preserved and reported.
6. Save and restore a design; confirm stable ids and that restore reports skipped entries.
7. Attempt a delete of a Rhino object outside JJ-JEWEL-CAD and confirm the missing-geometry path reports cleanly.

**Highest-risk unverified sites** (checked by inspection only):

- `RhinoObject.IsSelectable()` / `item.Geometry is Brep` cast — mirrored from two existing services, not compiled here.
- `Brep.CreateFromMesh(mesh, false)` on a mesh with many small faces (the milgrain bead path can add dozens of parts).
- `document.Objects.AddBrep` for a part whose Brep is valid but not a solid — the service checks parts before adding, but
  the Rhino-side `IsSolid` behaviour after `CreateFromMesh` is unverified.
- `SettingMesh` construction limits (200,000 vertices / 400,000 triangles) versus the largest pavé field
  (8 × 60 = 480 stones × ~128 triangles per seat), which stays well inside the bound but has never been executed.

## Files touched

Domain (new): `Settings/SettingEnums.cs`, `SettingDimensionParameters.cs`, `SettingStoneReference.cs`,
`SettingConfigurations.cs`, `SettingDefinition.cs`, `SettingGenerationResult.cs`, `ISettingGenerator.cs`,
`SettingEngine.cs`, `SettingComponentManager.cs`, `SettingPersistence.cs`, `StoneEnvelope.cs`, `StoneSeatEngine.cs`,
`SettingPlacement.cs`, `OutlineGeometry.cs`, `SettingMesh.cs`, `SettingMeshPrimitives.cs`, `ProngSettingGenerator.cs`,
`BezelSettingGenerator.cs`, `ChannelSettingGenerator.cs`, `ChannelStoneRun.cs`, `PaveSettingGenerator.cs`,
`PaveFieldLayout.cs`, `AdvancedSettingGenerator.cs`, `TensionLimits.cs`.

Application (new): `Abstractions/ISettingModellingService.cs`, `Services/SettingDesignService.cs`.

Contracts (new): `RhinoSettingEnums.cs`, `RhinoSettingParameters.cs`, `RhinoSettingRequest.cs`, `RhinoSettingResult.cs`.
Contracts (changed): `IpcEnvelope.cs` (minor 5), `RhinoIpcOperations.cs`, `RhinoToolRequest.cs`, `RhinoToolResponse.cs`.

Rhino plugin (new): `RhinoSettingGeometryEngine.cs`, `RhinoSettingCommandService.cs`, `SettingCommandContext.cs`.
Rhino plugin (changed): `RhinoIpcDispatcher.cs`, `RhinoCommandRegistry.cs`, `JJJewelCadPlugin.cs`.

Infrastructure: `Http/NamedPipeRhinoClient.Setting.cs` (new), `Http/NamedPipeRhinoClient.cs` (partial + interface),
`Configuration/ConfigurationServiceCollectionExtensions.cs`.

Desktop: `CustomerMainViewModel.Setting.cs` (new), `CustomerMainViewModel.cs` (ctor + init),
`MainWindow.xaml` (SETTING DESIGN panel), `CustomerMainViewModel.RingBand.cs` and
`CustomerMainViewModel.RingDesign.cs` (duplicate-member fix).

Tests: `tests/JJ.JewelCad.Application.Tests/SettingEngineTests.cs`,
`tests/JJ.JewelCad.Infrastructure.Tests/RhinoSettingProtocolTests.cs`.

Tooling/docs: `tools/validate_phase08.py` (new), `tools/validate_repository.py` (registers Phase 08),
`tools/validate_phase05.py`, `tools/validate_phase06.py`, `tools/validate_phase07.py` (minor-version assertions no longer
pin a specific number), this report.
