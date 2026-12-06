





# Phase29 executable native command registry and capability map

All entries below are SOURCE CODE ONLY, not runtime verified. A defined handler does not prove that a tool builds/executes successfully. Only these four new ring actions are registered for parameterised native execution; unsupported tools are **not** registered with fake success handlers.

| Native Rhino command | Typed identifier | UI entry | Input schema | Existing handler / engine |
|---|---|---|---|---|
| JJFLATSHANK | CreateFlatShank | Jewellery Properties → Create Flat Shank | RhinoRingBandParameters, Flat | RhinoJewelleryCommandService → RhinoRingBandGeometryEngine |
| JJROUNDEDSHANK | CreateRoundedShank | Jewellery Properties → Create Rounded Shank | same, Rounded | same |
| JJTAPEREDPROFILE | CreateTaperedProfileBand | Jewellery Properties → Create Tapered-Profile Band | same, Tapered + ratio | same |
| JJEDITRING | EditRingDimensions | Jewellery Properties → Edit Ring Dimensions | same; existing managed Flat/Rounded/Tapered component | same, RegenerateRingBand |

`JJTAPEREDPROFILE` tapers the band cross-section. It is **not** the requested professional circumferential tapered-shank tool. Rounded is not labelled comfort-fit; no comfort-fit geometry claim is made.

Input schema: inner diameter / width / radial thickness, declared length unit, supported profile, profile ID, display name, parameter version, taper ratio. Native editor displays millimetres and converts existing recipe units; ranges 10–45mm diameter, 0.5–20mm width, 0.3–12mm thickness, taper 0–0.89. It refuses existing values outside this envelope rather than clamping them. Actual host tolerance/solid validation is still performed by the reused service. No geometry live-preview is offered; review is numeric only.

Discovery: `NativeRingCommandRegistry.Commands` is immutable and unique; `Get` rejects unknown IDs. Contracts project is netstandard2.0, available to net8 Rhino and net10 companion without moving service dependencies. Definitions carry explicit profile/selection capability. `Compile` produces only the existing closed typed ring request; it does not approve or execute it.

```text
Native Rhino command OR right-panel action
 -> NativeRingTool (capture active doc + revision + selected managed identity)
 -> numeric form -> domain + wire validation -> explicit review/approval
 -> recheck active doc/revision -> one-time approval -> shared registry.Compile
 -> envelope validation -> existing RhinoJewelleryCommandService
 -> existing engine -> staged add/replace + undo -> actual result

AI versioned spec -> explicit CompileShankOnly -> SAME registry.Compile
  [pure request proposal only; no provider/UI/approval/host execution bridge yet]
```

Edit guard verifies persisted schema/version/fingerprint using the existing reader, rebuilds the stored recipe with the existing engine and requires Rhino GeometryBase.GeometryEquals against the selected solid. Transformed/manual geometry fails closed; this is not arbitrary geometry reverse engineering. Existing design/component identity retained, parameter version incremented. Underlying service again checks document revision/identity and ambiguous geometry before mutation. Preserving arbitrary transformed components remains unimplemented; strict geometry equality may conservatively reject otherwise editable solids and needs host tests.

Approval is explicitly manual here; AI cannot obtain authority from CompileShankOnly's caller-supplied approval string. The full approval provenance/plan store bridge is still missing. No new remote IPC command or arbitrary script surface is exposed. Cancellation works through form/review Cancel before execution, plus token guard at host service entry; no mid-kernel interactive cancellation claim.

The original IPC registry (`RhinoCommandRegistry.cs`) and Phase28 workspace read/viewport actions remain separate existing scopes. The new ring registry is a bounded subset, not yet the requested universal registry for all jewellery engines. No top menus/RUI are delivered by these panel buttons/native commands.

## Remaining intended commands
The complete engine mapping is Engine-Audit-and-Plan.md. Create full ring/head, true tapered/split/cathedral/comfort-fit shanks, gemstone shape/dimension/orientation/position editing, all setting/prong/seat UI, earrings/pendants/necklace/wristwear/components/text/pattern native parameter editors are **NOT IMPLEMENTED in this new command layer**, even where underlying services exist. They remain visibly unavailable in the Phase28 general category catalogue. Existing companion studios/IPC routes are preserved, not falsely counted as native integrated tools.

## Latest bounded assembly/family native additions (source-only)

| Native command | Typed catalog ID | Input / shared handler |
|---|---|---|
| JJCONNECTEDRING | CreateConnectedRing | NativeRingAssemblyCommand + strict spec + explicit supports -> RhinoRingAssemblyService |
| JJEDITASSEMBLY | EditRingAssembly | Same command with bounded edit target; selected ConnectedRingAssembly required |
| JJSTUD | CreateStud | NativeOrnamentDimensions -> EarringGenerator / RhinoOrnamentCommandService |
| JJDROPEARRING | CreateDropEarring | NativeOrnamentDimensions -> EarringGenerator / RhinoOrnamentCommandService |
| JJGEOMETRICPENDANT | CreateGeometricPendant | NativeOrnamentDimensions -> PendantGenerator / RhinoOrnamentCommandService |
| JJCABLENECKLACE | CreateCableNecklace | Explicit link dimensions, no clasp, <=500 links -> NecklaceGenerator / existing ornament service |
| JJLINKBRACELET | CreateLinkBracelet | NativeBraceletDimensions, no clasp/hinge/stones -> BraceletGenerator / existing wristwear service |

These seven bring the previous 11 handlers to 18. RUI includes those 18 + 3 workspace routes = 21. No arbitrary script/command gateway. All newly added routes require mm document, parameter validation, separate approval and current document/revision; edit service independently verifies persisted identities/baseline. See assembly-pass/Progress.md for supported bounds, unverified runtime and remaining unregistered workflows.

## Latest typed-tools source checkpoint
Typed-tools pass: 28 native handlers / 31 fixed RUI routes, closed finishing AI proposals with local target/revision/approval checks, native emboss/nameplate/variant picker, bounded world-Z cylindrical text mapping. This supersedes earlier source counts/coverage only. No compile/test/live acceptance. Associative patterns, general mapped relief, universal edit/recovery and manufacturing acceptance remain unfinished.
