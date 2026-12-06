# Phase 21 — Project management (in progress)

## Status

Phase 21 is **NOT COMPLETED**. This is the first implementation increment, not sign-off.
No progression to Phase 22 is authorized by this report.

| Task | Status | Current evidence / remaining work |
|---|---|---|
| 1 Architecture | IMPLEMENTED BUT NOT FULLY VERIFIED | Immutable `Projects/CadProject`, native document link, file-backed asset links, owner, timestamps, categories, tags, client/collection, metadata I/O. Management orchestration, permissions integration and live document association pending. |
| 2 Browser | NOT COMPLETED | Metadata query supports owner scope, text/category/tag/date filters and sorting. No WPF browser, thumbnails, navigation or CRUD controls yet. |
| 3 Rhino documents | NOT COMPLETED | No new host integration yet. Must verify exact Rhino 8 API signatures and document-thread lifecycle before implementation. |
| 4 Auto-save | NOT COMPLETED | Staged storage is a prerequisite, NOT an auto-save service. Scheduling, unsafe-operation coordination, shutdown, disk monitoring and real interrupted-save recovery pending. |
| 5 History | IMPLEMENTED BUT NOT FULLY VERIFIED | Validated entry model, typed operations, IDs/metadata and explicit non-undo notice. Event capture, durable journal, UI and export pending. |
| 6 Versions | IMPLEMENTED BUT NOT FULLY VERIFIED | File-backed snapshot creation, hash verification and restore-to-new-folder primitive. No version browser, live document capture, geometry comparison or retention service. |
| 7 Backups | NOT COMPLETED | Snapshot copy primitive is reusable, but no scheduled backup, destinations UI, permissions, cleanup policy or cloud implementation. |
| 8 Organization | IMPLEMENTED BUT NOT FULLY VERIFIED | Metadata and query foundations only. Personal preferences, recents, favourites, pinned state, thumbnail capture and editing pending. |
| 9 AI | NOT COMPLETED | No project actions exposed to AI. Typed approval-bound orchestration and right-panel integration pending. |
| 10 Audit/testing | NOT COMPLETED | Existing repository static gate passed. New C# tests authored but not run; full previous-phase source audit and qualified-host verification remain open. |

## Storage contract, first increment

- Geometry remains a native `.3dm` file, referenced by a relative path. JSON is metadata, not a geometry format.
- `project.jjproject.json` schema 1 records project identity, owner and asset inventory.
- Asset files must be supplied by their existing subsystems; references do not serialize live scenes, materials or animations automatically.
- Portable paths reject traversal, rooted paths, Windows device names and ambiguous segments. Snapshot I/O rejects observed symlinks/reparse points. Filesystem TOCTOU races remain possible: use private user-owned folders, not attacker-writable shared directories.
- `ProjectMetadataFile.Create` publishes a NEW file using a same-directory staging file, disk flush and non-overwriting move. Concurrent editing/update is deliberately not exposed yet.
- `ProjectSnapshotStore.Create` copies the referenced `.3dm` and ALL declared assets (including optional links, conservatively), serializes project metadata, hashes every file and verifies the inventory before publishing a unique destination directory.
- Snapshot callers must provide CLOSED or externally quiesced files. File sharing restrictions help on Windows but do not establish a transaction across all source assets. This is NOT live-document autosave.
- `snapshot.json` schema 1 stores project/snapshot IDs, name, timestamp, document path, lengths and SHA-256 hashes. Hashes detect accidental byte changes; they are not authentication and do not prove that Rhino can reopen geometry.
- Restore verifies project identity and every listed file, copies to a NEW staging folder, verifies again, then publishes a NEW destination. It never replaces an open/current project. User approval and reopening through Rhino are not yet wired.
- Failed/interrupted `.jj-stage-*` directories remain quarantined. No automatic recursive deletion or scanning UI exists. These folders may contain sensitive project data: keep storage private. No retention/disk-quota guarantees yet.
- Same-parent rename is used for publication. Power-loss durability and network filesystem semantics are not verified. No claim of universal atomicity.
- Cloud backup is not implemented or advertised. No privileged backend credentials are used.

## Tests and current environment

Authored `ProjectDomainTests` and `ProjectSnapshotStoreTests`: portable path rejection, document/asset collision, owner-scoped search, non-reversible history, copy/restore byte equality, overwrite refusal, corrupt-file refusal, missing asset refusal and wrong-project refusal.

The file fixtures explicitly contain TEST BYTES, not Rhino geometry. These tests do NOT satisfy the five jewellery-model recovery cases.

`command -v dotnet msbuild csc mono` found no toolchain. Complete solution, customer, owner, plugin builds and C# test execution have NOT RUN. Windows/WPF and licensed Rhino 8 are unavailable here. No genuine model was saved, opened, backed up or recovered.

The existing `tools/validate_repository.py` gate passed after this increment: 21 existing phase validators (01–20), project-foundation checks, and four cross-file checks. This is a baseline regression check; it is not Phase 21 functional verification.

## Previous-phase audit coverage

Read `Previous-Phases-Outstanding-Work.md` and ran the repository gate covering Phases 01–20. Reviewed persistence patterns in component/gemstone/template stores, local exchange and settings; reviewed existing CAD session and metadata types and animation project semantics. This is an initial audit, not the requested exhaustive source/completeness sweep.

No previous phase is promoted to verified. The existing outstanding-work ledger remains applicable. In particular, Phase 20's report/previous response overstate completion: UI transport registration, plan execution, production-package orchestration and real export evidence require direct inspection, repair and testing. A passing static gate alone does not close those gaps.

## Required next work

1. Verify save/copy/open/new/modified APIs against Rhino 8 C# source or installed RhinoCommon, including events, threading, cancellation and failure behavior. Earlier inspection of the 9.x source is not sufficient evidence for exact Rhino 8 compatibility.
2. Add project management application interfaces, host document adapter and DI/IPC routing; integrate existing assets without duplicating their domain models.
3. Implement persistent browser, metadata updates with concurrency control, guarded CRUD and personal preferences.
4. Add coordinated auto-save, recovery enumeration, scheduling, disk monitoring, notifications and safe retention.
5. Wire real operation events into history and typed AI proposals into the approval workflow.
6. Execute actual interrupted-save, corruption, version and backup restoration tests with ring, engagement ring, earrings, pendant and bracelet/bangle `.3dm` projects on Windows/Rhino 8.
7. Finish Phase 01–21 completeness sweep and fix feasible findings; record exact build/runtime evidence before sign-off.
