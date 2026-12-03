# Phase 07 — Gemstone Database & Advanced Stone Modelling Engine

**Report date:** 2026-12-01 (UTC)
**Status:** **AUTHORIZED (request-specific) — IN PROGRESS; NOT BUILD- OR RUNTIME-VERIFIED**
**Branch:** `arena/ae1aa6b7-jj-jewel-cad` (active)
**Base commit:** `c91e041f0fc8fd63b11808b9ea902b5f4460d3a3` (main, after the merged Phases 01–06 pull request)

## Scope and tracking boundary

This is the user-requested **request-specific Phase 07**: a gemstone database plus a parametric stone
modelling engine layered on the Phase 05/06 jewellery and Rhino stack.

It does **not** mark request-specific Phases 01–06 complete (their host evidence is still pending, see
`docs/development/Phase-06-Report.md` and `Previous-Phases-Outstanding-Work.md`), it does not change any
PDF-plan status (P001 gate, P004, P009, P021, P022), and **Phase 08 is not authorized and has not started**.

Everything below is **authored source that has never been compiled or executed**. There is no .NET SDK,
no Windows Desktop SDK, and no Rhino 8 installation in this sandbox.

| Brief item | Source |
|---|---|
| (01) Domain gemstone model | `src/Core/JJ.JewelCad.Domain/Gemstones/` — `GemstoneShape`, `GemstoneCut`, `GemstoneCategory`, `GemstoneReferenceData`, `GemstoneOutline`, `GemstoneDimensions`, `GemstoneCutParameters` (+ `GemstoneCutProfile`/`GemstoneCutProfiles`/`FacetArrangement`), `GemstoneDefinition`, `GemstoneMesh` |
| (02) Carat/weight mathematics | `GemstoneCaratCalculator` (geometry-volume, dimension-formula, and recorded-weight methods), `GemstoneCaratEstimate` with method, density provenance, approximation flags, and explicit non-certification warnings |
| (03) Topology / facet engine | `src/Core/JJ.JewelCad.Application/Geometry/GemstoneMeshBuilder.cs` — shape outline → arc-length resample → girdle band → per-cut crown tiers → table/apex cap → per-cut pavilion tiers → culet/base cap; closure, degenerate-triangle, and volume gates |
| (04) Gemstone database (catalogue) | `GemstoneCatalogueEntry` (domain), `GemstoneCatalogue` (application service: save/get/rename/duplicate/remove/search/filter/duplicate detection/import/export), `IGemstoneCatalogueStore`, `JsonFileGemstoneCatalogueStore` (versioned, bounded, atomic, corruption-tolerant) |
| (05) Material / appearance presets | `GemstoneMaterialPreset` + `GemstoneMaterialPresets` (species presets with illustrative colour hints, transparency/gloss/metallic render hints, and sourced reference refractive indices) |
| (06) Typed IPC at protocol minor 4 | `RhinoIpcOperations.GemstoneOperationExecute`, `GemstoneOperationsMinimumMinorVersion = 4`, `IpcEnvelope.CurrentMinorVersion = 4`, `RhinoGemstoneEnums`, `RhinoGemstoneDefinitionParameters` (used for the tree cut parameters), `RhinoGemstoneRequest`, `RhinoGemstoneResult`, `RhinoToolRequest.Gemstone` + `ForGemstone`, `RhinoToolResponse.GemstoneResult` |
| (07) Rhino gemstone engine and command service | `RhinoGemstoneGeometryEngine` (domain mesh → Rhino `Mesh` → welded closed mesh → `Brep.CreateFromMesh` → `IsValid && IsSolid`), `RhinoGemstoneCommandService` (document/revision binding, approval replay cache, staged replacement with rollback, undo record, post-condition check, measured volume persistence) |
| (08) Client transport | `NamedPipeRhinoClient` implements `IGemstoneModellingService`, pre-gates minor 4 with `ipc.feature.unavailable`, maps domain ↔ wire both ways, and distinguishes confirmed failure from `OutcomeKnown = false` |
| (09) WPF gemstone workspace | `CustomerMainViewModel.Gemstone.cs` partial + “GEMSTONE STUDIO” panel in `MainWindow.xaml` + `Gemstones` tool-library category |
| (10) Verification assets | `tools/validate_phase07.py`, `tests/JJ.JewelCad.Application.Tests/GemstoneMeshBuilderTests.cs`, `tests/JJ.JewelCad.Application.Tests/GemstoneCatalogueTests.cs`, updated `RhinoIpcProtocolTests`, this report |

## What was actually built this effort

- **Gemstone domain module.** Immutable, unit-normalized definitions: shape family (14 built-in shapes plus a
  validated custom outline), cut family (round brilliant, step, mixed, rose, single, cabochon), species
  category, millimetre dimensions, and a cut-parameter set with per-cut envelopes. `GemstoneDefinition.Validate()`
  returns cause-attributed `GeometryValidationIssue`s (severity-classified) rather than throwing; derived depth
  comes from the cut envelope so the stored height cannot contradict the geometry.
- **Outline generator.** Every shape has its own silhouette family (parametric arcs, Bézier-tapered marquise/pear,
  the parametric heart, clipped-corner and stepped rectangles, superellipse cushions, rounded regular polygons).
  Outlines are closed, centred, sized to the requested extents, validated for area/self-intersection, and wound
  counter-clockwise.
- **Host-independent topology engine.** `GemstoneMeshBuilder` produces a closed, outward-wound triangle mesh:
  consistent girder sampling (facet-count aware, 12–192 samples), cut-specific crown and pavilion tier ladders,
  apex or facet caps, and hard gates on closedness, degenerate triangles, and positive volume. A Python
  re-implementation of the same topology was used during authoring to confirm that all six cut families close and
  enclose positive volume; the C# engine itself has **not** been executed.
- **Carat mathematics.** 1 metric carat = 0.2 g exactly. Estimates are always flagged (`IsApproximation`,
  method, density source); user-supplied density requires a recorded source; recorded certificate weights are
  stored verbatim and never re-derived. Every estimate carries a “not a gemological certification” warning.
- **Local gemstone catalogue.** Reusable library with stable identifiers, version field, species/shape/cut
  metadata, recorded colour/transparency/refractive index with provenance, density with source, search and
  filtering, near-duplicate detection (same species/shape/cut and dimensions within 0.05 mm), rename, duplicate,
  remove, and corruption-tolerant load that reports skipped entries instead of failing.
- **JSON store.** Schema-versioned (`schemaVersion: 1`), 8 MB hard cap, 2,000 entry cap, atomic write through a
  fresh temporary file plus `File.Move` overwrite, per-entry validation with skip-and-report, corrupt files moved
  aside as `*.corrupt-<timestamp>`, explicit refusal to export onto the live catalogue file, and merge/replace
  import modes with duplicate-fingerprint skipping.
- **Typed IPC at protocol minor 4.** New `gemstone.operation.execute` operation with a closed payload union:
  enums for species/shape/cut, finite bounded dimensions, percentage/angle cut values, integer facet counts, and
  outline arrays only for the Custom shape. Create/regenerate require a 64-hex one-time approval; inspection must
  not carry one. Results carry measured volume plus an advisory carat estimate with method and density source.
  Both endpoints gate pre-minor-4 requests with `ipc.feature.unavailable`; the dispatcher adds an explicit typed
  approval gate as defense in depth.
- **Rhino gemstone engine.** Converts the topology mesh into a Rhino `Mesh` (one shared vertex per mesh vertex),
  computes normals, compacts, welds within a document-scaled tolerance, requires `IsClosed`, converts with
  `Brep.CreateFromMesh`, and requires a valid solid. Volume is measured from the closed mesh by the divergence
  theorem, so carat estimates derive from the actual solid rather than a bounding box.
- **Rhino gemstone command service.** Mirrors the ring-design service guarantees: document/revision binding,
  `AdvancedGemstone` managed category, identity-conflict and ambiguity refusals, one-time approval replay cache
  (1,024 entries, SHA-256 fingerprints over operation/document/revision/kind/ids/canonical parameters), undo
  record per operation, staged add-then-swap with rollback, `gemstone.operation.state_uncertain` post-condition
  reporting, and user-string persistence of schema version, parameter version, parameter JSON, fingerprint, and
  measured volume. Failures are returned inside a successful IPC envelope (`Succeeded = false`) exactly like the
  ring-design path, so callers must consult `gemstoneResult.Succeeded`.
- **Client transport.** `NamedPipeRhinoClient` implements `IGemstoneModellingService`, pre-gates the operation,
  sends a 30 s bounded request, distinguishes confirmed failures from uncertain transport, validates successful
  results before mapping them, and rebuilds the advised definition from persisted wire parameters.
- **Customer workspace.** New “GEMSTONE STUDIO” panel: identity generation, species/shape/cut selectors,
  per-cut parameter defaults, material preset selection, invariant-culture numeric parsing with per-field
  messages, a live readout (derived depth, estimate, density source, outline area), Create/Regenerate/Inspect
  commands with an explicit confirmation dialog and audit events (`gemstone.approved/completed/failed`), plus the
  local catalogue browser (search, load, save, delete, refresh). Carat numbers in the UI are always labelled as
  estimates.
- **Protocol version bump.** `IpcEnvelope.CurrentMinorVersion` moves 3 → 4. `RhinoIpcProtocolTests` now asserts
  minor 4 and `GemstoneOperationsMinimumMinorVersion = 4`; range-based negotiation needs no code change because
  older peers simply select their own maximum minor and are then refused per-operation.

## Explicit non-claims

- **Carat figures are estimates, never certification.** They combine a measured or formula-derived volume with a
  published density midpoint. No gemological grade, colour, clarity, cut grade, origin, treatment, or value is
  claimed, computed, or stored.
- **Reference data are midpoints of published ranges**, labelled as such, with the source recorded next to every
  density and refractive index. They are not measurements of any specific stone.
- **Material presets are render hints only.** Colours, transparency, gloss, and metallic values are illustrative;
  there is no optical, dispersion, or lighting simulation, and changing a preset never rebuilds geometry.
- **Facet geometry is a design abstraction.** Tier ladders approximate real cut proportions; the result is not a
  manufacturing specification, and stone-setting security, prong engagement, and seat integrity are out of scope.
- **No Meshy/AI geometry, no third-party design assets.** Every mesh is generated deterministically from
  user-supplied parameters inside this repository.

## Verification record

| Check | Current result | Evidence / limitation |
|---|---|---|
| `python3 tools/validate_phase07.py` | PASS | Static text/inventory checks for Phase 07 modules, gating, wiring, and authored tests. |
| `python3 tools/validate_repository.py` | PASS | Phases 01–06 validators still pass with the minor-4 envelope. |
| C# static syntax parse (tree-sitter) | PASS for every touched file | 0 syntax errors across all Gemstones domain files, the topology engine, catalogue service/store, all new contract files, the dispatcher/registry/plugin, the client, the WPF partial and XAML panel. This is **not** a compiler: no type, overload, generic-variance, or RhinoCommon symbol resolution happens. |
| XAML/XML parsing | PASS | `MainWindow.xaml` and every `.csproj` parse as XML after the gemstone panel was added. |
| Topology sanity (Python replica) | PASS as a design check | A faithful Python port of the C# tier/winding logic produced closed manifolds with positive signed volume for round brilliant, step, single, rose, and cabochon cut families (48-sample girdle). This validates the algorithm, not the C# source. |
| `dotnet` / MSBuild build | **Not run — toolchain absent** | `dotnet --info` still exits 127 (`command not found`) on this Debian sandbox; no Windows Desktop SDK, no RhinoCommon. |
| C# unit tests (xunit) | **Not run — toolchain absent** | The Phase 07 test files are authored but have never been compiled or executed. |
| Rhino 8 plugin load, mesh→Brep conversion, volume measurement, undo, staged replacement | **Not run — qualified host unavailable** | Requires Windows + installed Rhino 8 + matching `RhinoCommon.dll`. |
| WPF gemstone workspace, DPI/keyboard/screen-reader behaviour | **Not run — qualified host unavailable** | Requires a Windows desktop session. |

## Known compile-risk sites (unverified, to be resolved on a qualified host)

1. `Brep.CreateFromMesh(Mesh, bool trimmedTriangles)` is called from `RhinoGemstoneGeometryEngine`; its
   existence was confirmed against the published RhinoCommon source, but the overload and solid-ness behaviour
   are unverified. The mesh is welded at the document's own `RhinoDoc.ModelAbsoluteTolerance` (no
   `RhinoMath` helper is assumed).
2. `Mesh.Normals.ComputeNormals()`, `Mesh.Compact()`, `Mesh.Weld(double)`, `Mesh.Vertices.Count`,
   `Mesh.Faces.Count` are used in the same file and are unchecked against a real assembly.
3. `Transform.Scale(Point3d, double)` is used for document-unit scaling of the built Brep.
4. WPF: the new panel binds `GemstoneCatalogueEntries`, `SelectedGemstoneCatalogueEntry`,
   `GemstoneMaterialOptions` (`DisplayMemberPath="Name"` on the record type), and the five gemstone commands;
   binding paths are unchecked without a running XAML compiler.
5. `GemstoneCatalogueEntry` is a positional record used as a WPF list item; the panel binds
   `Definition.Name/Category/Shape/Cut` inside the item template, which requires those members to be public
   (they are) but is unverified at runtime.
6. The new wire payload is `RhinoGemstoneDefinitionParameters` precisely because the name
   `RhinoGemstoneParameters` already denotes the Phase 06 stone-sizing DTO consumed by
   `RhinoStoneArrangementParameters`. `tools/validate_phase07.py` now asserts that the sizing DTO keeps its
   `RhinoStoneCutKind`/diameter/width/height shape so a future rename cannot silently break ring design.

## Remaining work and acceptance

1. Compile the solution on a qualified host and resolve the compile-risk sites above.
2. Run `dotnet test`; execute the topology and catalogue suites and record exit codes.
3. Load the plugin, negotiate minor 4, and verify create/regenerate/inspect, mesh→Brep conversion, volume
   measurement against a reference solid, replay refusal, cancellation rollback, tampered-fingerprint refusal, and
   persistence across save/reopen.
4. Exercise the gemstone workspace on DPI 100–200 %, keyboard-only, and with a screen reader.
5. Add ring-integration of gemstone components (stone seats, setting placement) once Phase 08 is authorized; this
   phase deliberately stops at free-standing stones plus the catalogue.
6. Keep `Previous-Phases-Outstanding-Work.md` honest about Phases 01–06 host evidence.
