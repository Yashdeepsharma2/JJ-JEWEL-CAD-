# Phase 12 — Jewellery Components Library, Smart Parts & Reusable Design Assets

Branch `arena/ae1aa6b7-jj-jewel-cad`, base `c91e041`.

## What this phase is for

A reusable component library that a jeweller can search, edit and insert into a real Rhino 8 document, where every
insertable part produces genuine editable geometry. The invariant the whole phase is built around:

> **No component exists as a thumbnail.** A component is a builder plus its parameters. The preview, the reported size,
> and the geometry that lands in Rhino are produced by the same code from the same values, so the number on screen and
> the solid in the document cannot disagree.

## Verification status — read this first

| Claim | Status |
|---|---|
| Component domain, 34-part collection, binder, assembly | Implemented; behaviour measured by Python mirrors of the C# (`t_components`, `t_component_library`, `t_parametric`, `t_assembly`) |
| Library persistence, import/export, backup, restore | Implemented; measured by `t_library_store` (17 checks) including a simulated crash mid-write |
| Protocol minor 9, result invariants | Implemented; measured by `t_component_protocol` (38 checks) |
| Rhino host: conversion, staged replacement, undo, tagging | Implemented; **not executed** — no Rhino, no RhinoCommon |
| AI advisor recommendations and parameter proposals | Implemented; measured by `t_component_ai` (20 checks) against the real catalogue source |
| WPF Component Library panel | Implemented; **never rendered** — no WPF, no .NET SDK |
| C# compilation | **Not executed.** There is no .NET SDK in this environment |
| Unit tests (`dotnet test`) | **Not executed** |

Everything in the "measured" rows above is measured by a Python program that mirrors the C# logic and reads the real
catalogue out of `StandardComponentLibrary.cs`, not by a hand-copied fixture. That catches drift between the catalogue
and the code that consumes it. It does **not** catch a C# compile error, and it does not prove the C# runs.

## Task-by-task

### T01 Architecture

Layers, strictly outward: `Domain/Components` (metadata, definitions, catalogue, binder, assembly, mesh builders) →
`Application` (`ComponentLibraryService`, `ComponentBuilderRegistry`, `ComponentAiAdvisor`, transport abstraction) →
`Infrastructure` (`JsonFileComponentLibraryStore`, `NamedPipeRhinoClient.Component`) → `Desktop` (panel) and
`RhinoPlugin` (host).

The metadata model carries id, name, category, description, version, author, tags, unit, material, preview reference,
created date and scope. Five kinds: static, parametric, assembly, template, linked reference. Validation runs before a
component is registered and before it is inserted. Versioning is enforced by the catalogue, which **refuses** a
same-id/same-version change and refuses a version that moves backwards; both are the cases that would silently change
a saved design's geometry.

Ids are validated, not trusted: lowercase only, restricted alphabet, bounded length, because ids become user strings
and file names.

**Decision — components are stored as a recipe, never as triangles.** A triangle dump cannot be re-parameterised,
cannot be validated against the builders the application ships, and cannot be checked for "is this the component I
think it is". Storing `BuilderKind` + numeric parameters means an imported file is validated by *actually building
it*, so a corrupted or hostile package cannot put an unexplainable mesh into the library.

### T02 Standard collection — 34 components across all eight families

Ring: shank-plain-round, shoulder-cathedral, gallery-rail, ring-bead-run. Stone setting: prong-round, bezel-rim,
pave-bead, setting-basket, shared-prong-twin, channel-wall. Earring: earring-post, earring-butterfly,
earring-screw-back, earring-hoop, hinge-knuckle. Pendant: pendant-bail, pendant-frame, pendant-loop. Necklace:
chain-link-cable, clasp-lobster, chain-end-cap, jump-ring. Bracelet: bracelet-link, clasp-box-receiver,
safety-chain-segment, bracelet-end-piece. Bangle/kada: bangle-section, kada-hinge, kada-lock, bangle-panel. General:
tube-spacer, rivet-pin, mount-plate, ball-joint.

Ten are parametric. Each builds a closed mesh that is measured before registration; a component that is not a closed
manifold is not in the collection.

**Where the "measured" claim comes from.** `t_component_library` rebuilds every component and compares the analytic
volume against the tessellated volume of the mesh that would actually be inserted: shank 214.0036 vs 214.3477 mm³,
prong 3.2125 vs 3.2332, bezel 22.1038 vs 22.1671. The deficits are tessellation, not error.

### T03 Parametric engine

Parameters are `{Number, Length, Boolean, Text, Choice}` with optional minimum/maximum, dependencies and a formula
kind. `ComponentParameterBinder` converts validated values into builder arguments and reports the first refusal in
words the user can act on. Derived parameters are read-only in the UI because a value that is recomputed on the next
rebuild would be overwritten, and offering the edit would be a lie.

Regeneration replaces only the managed objects for that instance. Everything else in the document is untouched, because
the host deletes by user-string key, never by "all objects" or by selection.

Measured by `t_parametric`: prong length is linear; rail volume scales with the wire radius squared; widening the bore
reduces spacer volume. All three are the relationships the geometry should have, and all three would fail if a
parameter were wired to the wrong dimension.

### T04 Assembly

`ComponentAssembly` holds nodes with component references, parent transforms, origins, and named attachment points.
Anchors carry position, axis and a mating kind; compatibility is symmetric over all kind pairs (measured: 100 pairs
both ways). Collision and disconnection checks report bounding-box overlap with a tolerance rather than a bare
true/false, so a 0.05 mm report ignores a 0.04 mm touch and flags a 0.06 mm one.

Rigid transform composition is exact: the assembly harness measures 0.00e+00 error after a translate/rotate/compose
round trip.

The Rhino side resolves **and builds every node before touching the document**, composes parent transforms, and rolls
back all-or-nothing via `TryDeleteAll` if any node fails.

### T05 UI — the Component Library panel

Search over name, tags, description and id; family and kind filters; five sort orders. A detail view with the real
description, tags, creation date and version. Editable parameters with each row showing its own accepted range and its
own parse error. Eleven actions, all real:

Refresh, Save version, Duplicate, Rename, Delete, Preview, Insert, Regenerate, Inspect, Suggest, Clear.

Three deliberate behaviours:

* **Derived parameters are read-only.** See T03.
* **Built-in components cannot be renamed or deleted.** They ship inside the application and have no row in the user's
  library file; offering the action would fail at the service.
* **A failed regeneration says the document still shows the previous version.** The panel never reports success for
  an operation the host did not confirm.

`t_component_ui` (42 checks) verifies mechanically that every declared command is instantiated, bound to a handler that
exists, and that the handler reaches `ComponentLibraryService` or `IComponentInsertionService` — the "no nonfunctional
buttons" rule as a test rather than a promise. It also verifies every XAML binding resolves to a member that exists,
because a binding typo in WPF is a silently blank control, not an error.

**Removed rather than shipped:** an `InsertAssembly` button whose handler composed a status message and nothing else.
The typed assembly operation remains on the transport for a later UI; the button is gone.

### T06 Preview and insertion

A preview is a real build: same binder, same builder, same mesh the insert will send, reporting measured volume,
triangle count and bounding box. Insertion happens at origin, a point, or a plane with a normal; the plane is
constructed from an explicit X axis so a component's rotation about its own axis is defined rather than arbitrary.

Insertion requires a confirmation that names the component, the document, the revision, the measured size and the
placement. The approval id is a SHA-256 over the operation, component, document, instance and **every parameter
value** — so a confirmation for a 5 mm prong cannot authorise an 8 mm one, and one confirmation cannot authorise a
second, different insert.

The host adds one managed solid, tags it with `jjj.component.comp_id|instance_id|version|part|design_id|node_id` using
the key `jjj.component|{instanceId}|{part}`, and only after Rhino agrees it is a solid. A mesh the domain certified but
Rhino rejects becomes a refusal with an explicit warning, never a quiet insert that breaks every Boolean after it.

Units are canonical millimetres in the domain and converted at the document boundary; the document's own tolerance is
read rather than assumed.

### T07 Storage, import, export, backup

`JsonFileComponentLibraryStore` writes atomically (`File.Replace`), caps entries at 2000 and the file at 16 MB, and
**reports** a corrupted entry rather than failing the load — a single bad row must not cost the user the rest of their
library. Import validates the entire package before the live library is touched: staged, checked, then swapped, so a
bad file cannot damage what is already there. Restore takes a backup first.

Measured by `t_library_store` (17 checks):

* missing file → empty library, no error
* round trip preserves count and parameters
* 2 corrupt of 4 entries → 2 skipped and reported individually, 2 loaded
* duplicate id → first kept, both versions reported
* schema 99 refused with a reason; truncated JSON refused
* **a simulated crash before `File.Replace` leaves the live file byte-identical and still loadable** — the atomic write
  is verified, not assumed
* import: 1 new, 1 upgraded, 1 skipped; an older version never downgrades

### T08 Sharing, permissions, ownership

`ComponentScope` is customer-local / organisation-shared / published, enforced in two places:

* **Locally**, by file access: a customer-local component lives in the user's own library file and nothing else can read
  it.
* **On a trusted server**, by `supabase/migrations/20261201000100_phase12_components.sql` and
  `supabase/functions/publish-component/index.ts`.

The migration is the enforcement point and it is written to be reviewable without trusting the client:

* **RLS on all three tables**, deny-by-default, and every policy targets `authenticated`. There is no policy for `anon`
  and **no DELETE policy at all** — a component is *retired*, not deleted, so a design that references it can still
  explain itself instead of failing to resolve.
* **The database refuses a lying row.** A published component must be approved, a shared component must name an
  organisation, a published one must not, and the stored `builder_kind` must be one the application actually ships. A
  client cannot insert a row claiming a scope it is not entitled to, because the constraint is on the table and the
  insert policy only permits a private draft.
* **Identity comes from the JWT, never from the request body.** The function resolves the caller with
  `auth.getUser()`; there is no `userId` field it could be tricked with.
* **Promotion copies a version rather than editing one.** A published artefact therefore cannot be changed after
  someone has downloaded it.
* **Every outcome is audited, including refusals**, and an audit failure fails the request — an unaudited promotion is
  exactly what the policy exists to prevent.
* **`publish-component` requires `publisher` or `owner`** to share to an organisation, and only the owner may promote
  their own component. Duplicate promotion returns `409`, not a crash. Responses never echo an exception message.

A defect found while writing the checks: the organisation-insert policy referenced `p_organization_id_is_member`, and
the function was declared *further down* the migration. PostgreSQL validates a policy expression when the policy is
created, so the migration would have **failed at that statement**, not at run time. The helper is now declared above
its first use, the policy call is schema-qualified so it does not depend on `search_path` being what the session
expects, and `validate_phase12_backend.py` asserts the ordering for all three policy-referenced functions.

**This has not been deployed.** The migration has not been applied to any project, the Edge Function has not been
deployed, and no RLS policy has been exercised against a live database. What is verified is that the sources are
internally consistent and contain no privileged secret — `validate_phase12_backend.py`, 57 checks. What is *not*
verified is that sharing works. The gap list below says so again.

Auditing: every save, rename, duplicate, remove, insert and regenerate writes an `AuditEvent` through the existing
`IAuditLog`.

**The privileged-credential rule is checked, not stated.** `validate_phase12.py` scans every `.cs` file under both the
customer application and the Rhino plugin for `service_role`/`ServiceRole` and fails if either binary references it.

### T09 AI and CAD integration

`ComponentAiAdvisor` recommends components and proposes parameter values. It **cannot** insert, mutate or touch a
document: it has no transport and no store, and the validator asserts that. Every path from a proposal to real
geometry goes through an insertion request that needs a one-time approval id, which is what makes "the AI proposes, the
user disposes" a structural property rather than a convention.

Matching is deterministic keyword-and-attribute matching rather than a language model, deliberately: it can be tested,
its reasons can be shown to the user, and it cannot invent a component that is not in the library.

**Three real defects found by measuring, not by reading** (all in `t_component_ai`, 20 checks, now 0 failures):

1. Phrase search cannot see a hyphenated id, so *"a jump ring for the pendant"* never matched `jump-ring` and came back
   led by an **earring post**. Intents are now matched as whole-word runs over tokenised text.
2. Substring matching let `"ring"` match `"ea**rring**"`, so ring intent pulled in earring parts. Whole-word matching
   fixed it.
3. A generic word outranked a specific phrase: *"four claw setting"* led with `setting-basket` instead of `prong-round`.
   Specificity (word count, then length) now dominates and is applied most-specific-first, so a weaker synonym cannot
   claim an intent slot by dictionary order.

Measured after the fix: "four claw setting" → prong-round first; "lobster clasp" → clasp-lobster; "jump ring" →
jump-ring; "pave bead setting" → pave-bead; "kada hinge" → kada-hinge; "cathedral shoulder" → shoulder-cathedral; a
request with no library term returns **nothing** rather than a nearest guess.

The test parses the catalogue out of `StandardComponentLibrary.cs` rather than using a fixture, so it fails if the
catalogue and the intent table drift apart.

### A latent defect in the parameter wire, found while verifying the resolver

The component bridge carries `double` only. Two consequences were wrong, and both were silent:

1. **A choice was addressed by stringifying the number.** The host converted the wire double to `"0"`, compared it
   against the choice names, and fell back to the default when it did not match. Measured: `old_choice` returns `Round`
   for indices 0, 1 **and** 2. Every non-zero choice silently selected the first one — a bug that surfaces as "the
   wrong style inserted" long after the fact. Choices are now addressed by index into `AllowedChoices`, and an
   out-of-range index is refused.
2. **A text or choice value flattened to `0d` on the client.** That sends a value that means nothing instead of the one
   the user chose. `Flatten` now throws and the operation is refused with a reason.

Neither is reachable today: no component in the shipped collection declares a text or choice parameter. They are
latent, reachable through the template and import paths, and measured by `t_param_wire` (17 checks).

### T10 Sweep

See "Source gaps" and "Limitations" below. This is not a complete sweep and is not claimed to be.

## Source gaps — implemented elsewhere, refused here rather than faked

These are parts of T08 that need a trusted backend. The **sources** now exist (see T08 above), but none of it has been
deployed or exercised, so none of it is claimed to work:

* The migration has **not been applied** to any Supabase project. RLS, the scope constraints and the search function are
  unproven against a live database.
* `publish-component` has **not been deployed** and has never run. Its authorization branches are asserted statically,
  not tested with real JWTs.
* **No RLS negative tests** exist: anon, normal user, owner, expired token, suspended account and cross-user access are
  the cases ADR-0007 requires, and none has run.
* **No owner application UI** for publish, approve, disable or retire. The server path exists; nothing calls it.
* Version-history sync, update notifications, and syncing the shared catalogue down into the customer's local library
  are not implemented at all.
* Audit events are written locally by the desktop app. Shipping them to the trusted server is not implemented.

What **is** enforced regardless of deployment, because it is checked on every run: no privileged credential appears in
either binary (`validate_phase12.py` scans both for `service_role`), and the function reads its key from the
environment with no JWT literal anywhere in the source.

## Limitations

* **No C# was compiled.** There is no .NET SDK here. Every claim of the form "this compiles" would be false.
* **The panel has never been rendered.** WPF is unavailable. Bindings are checked statically; layout is not.
* **The Rhino host has never run.** Rhino and RhinoCommon are unavailable. `Brep.CreateFromMesh`,
  `VolumeMassProperties.Compute`, `DuplicateBrep`, `Transform.PlaneToPlane`, `BeginUndoRecord`, `ObjectAttributes` user
  strings and `ObjectEnumeratorSettings` all have precedent elsewhere in this repository, but precedent is not
  execution. `RhinoDoc.Views.ActiveView`, `ActiveViewport.ConstructionPlane()` and `Objects.GetSelectedObjects` have
  **no** precedent in this repository and are the most likely to be wrong.
* **Assemblies have no UI.** The model, mating rules, collision checks and the host-side all-or-nothing insert exist and
  are measured; only the button is missing, deliberately.
* **The linked-reference kind is declared but not usable.** No external document reference exists for it to point at.

## What was fixed in this phase that predates it

* `validate_phase11.py` pinned the literal `CurrentMinorVersion = 8`. Raising the envelope to 9 for this phase broke an
  unrelated phase's validator. It now asserts the invariant.
* `ComponentAiAdvisor` was not registered in DI at all; the application would have thrown at startup.
* `ComponentLibraryService` was registered with its `ComponentBuilderRegistry` parameter defaulted, which would have
  silently constructed a **second** copy of the standard collection.

## Files added in this phase

```
src/Core/JJ.JewelCad.Domain/Components/          ComponentMetadata, ComponentMeshBuilder, JewelleryComponentDefinition,
                                                 JewelleryComponentCatalog, StandardComponentLibrary,
                                                 ComponentParameterBinder, ComponentAssembly
src/Core/JJ.JewelCad.Application/Abstractions/   IComponentLibraryStore, IComponentInsertionService
src/Core/JJ.JewelCad.Application/Services/       ComponentLibraryService, ComponentAiAdvisor
src/Core/JJ.JewelCad.Contracts/                  RhinoComponentEnums, RhinoComponentRequest, RhinoComponentResult
src/Infrastructure/.../Files/                    JsonFileComponentLibraryStore
src/Infrastructure/.../Http/                     NamedPipeRhinoClient.Component
src/Rhino/JJ.JewelCad.RhinoPlugin/               RhinoComponentCommandService (+ ComponentGeometryResolver)
src/Desktop/JJ.JewelCad.Customer/                CustomerMainViewModel.ComponentLibrary (+ panel in MainWindow.xaml)
tools/                                           validate_phase12.py
```

## Reproducing the checks

```
python3 tools/validate_phase12.py     # 78 static checks
python3 tools/validate_repository.py  # all twelve phases + project foundation + arity + duplicates
```

The behavioural harnesses live outside the repository (they mirror C# in Python and are rebuilt per session); their
results are quoted above with the exact numbers they produced.
