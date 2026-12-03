# Phase 12 — Jewellery Components Library, Smart Parts & Reusable Design Assets

**Started:** 2026-12-01 (UTC)
**Protocol minor version raised to:** 9 (`component.operation.execute`)
**Status at start:** IN PROGRESS

## Purpose and the rule this phase is written under

The user's standing rule is that Phase 12 starts immediately and that outstanding work from Phases 01–11 is completed
alongside it, rather than being blocked on. That rule is honoured here. This document is written to be read by someone
who has to check the claims later, so nothing is marked complete without saying exactly what evidence exists and what
does not.

The one thing this sandbox cannot do is compile C# or run Rhino. There is no .NET SDK, no Windows targeting pack, no
`RhinoCommon.dll` and no Rhino 8. Every claim below is therefore one of three kinds, and each is labelled:

- **Measured** — produced by a Python harness in `.scratch/simset/` that mirrors the production algorithm numerically and
  reports FAILURES 0. These are real numbers, but they are the Python mirror's numbers, not the C# code's.
- **Static** — produced by a repository validator (`tools/validate_*.py`), the arity checker or the duplicate checker.
- **Authored, not executed** — C# that exists and satisfies the static checks, which has never been run.

## Scope

A reusable jewellery component library with real geometry, not a thumbnail gallery. Six new layers:

| Layer | Project | Responsibility |
|---|---|---|
| Domain | `JJ.JewelCad.Domain/Components` | Component metadata, catalogue, validation, assemblies, connection geometry |
| Application | `JJ.JewelCad.Application` | Library service, search, insert/regenerate orchestration, import/export |
| Contracts | `JJ.JewelCad.Contracts` | Protocol minor 9 typed payloads |
| Infrastructure | `JJ.JewelCad.Infrastructure` | JSON library store, atomic writes, backup/restore |
| Rhino host | `JJ.JewelCad.RhinoPlugin` | `RhinoComponentCommandService` — real Breps and user strings |
| Desktop | `JJ.JewelCad.Customer` | Library panel, detail view, insert/edit actions |

## Task map

| Task | Target | Notes |
|---|---|---|
| T01 Architecture | Domain + Application + Infrastructure skeleton | Metadata model, types, registry, validation, versioning, dependencies, interfaces |
| T02 Standard collection | 8 families of real components | Every component must produce a closed, wound, non-zero-volume mesh |
| T03 Smart parametric engine | Reuse `ParametricDesignModel` | Parameter edits, regeneration, identity preserved, failure recovery |
| T04 Assembly & connection | `ComponentAssembly` | Attachment points, mating rules, parent-child, collision and disconnection detection |
| T05 Library UI | WPF panel | Search, categories, tags, sort, detail view, insert/edit/duplicate/rename/delete |
| T06 Preview & insertion | Deterministic preview projection | Previews derived from the same mesh that is inserted |
| T07 Storage, import/export, backup | `JsonFileComponentLibraryStore` | Atomic, bounded, validated, corrupt-safe |
| T08 Sharing & permissions | Supabase scopes + owner tools | Service-role keys never in EXE or plugin |
| T09 AI workspace integration | Typed allow-listed operations | Search, recommend, propose parameters, confirm before change |
| T10 Sweep, build, sign-off | Earlier-phase sweeps + this phase | Honest blockers recorded |

## What "real geometry" means here

A component is only accepted into the library when its mesh is closed, consistently wound, has no degenerate
triangles, and has non-zero volume. That check runs on the *domain mesh* at construction time, so an empty or
open component cannot be catalogued in the first place. The Rhino host then converts the same mesh into a Brep and
refuses the insert if `Brep.IsSolid` is false, reporting the discrepancy rather than adding a broken object.

## Progress log

Entries are appended as work lands. Anything not listed here has not been done.

### Domain foundation
- `ComponentMetadata`, `JewelleryComponentDefinition`, `ComponentCategory`, `ComponentKind`
- `ComponentMeshBuilder` — real primitives with closure, winding and volume measurement

### Outstanding, tracked honestly
- Everything in T05–T09 is unstarted at the time this file was created.
