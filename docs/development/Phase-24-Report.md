# Phase 24 — Workshop production (in progress)

**Overall status: NOT COMPLETED.** This report records the first implementation increment, not sign-off. Starting this explicitly requested phase does not close Phases 01–23 or authorize Phase 25.

## Implemented files and boundaries

New namespace `JJ.JewelCad.Domain.Production` is separate from existing `Domain/Manufacturing`, which deals with geometry, materials and technical validation. Existing validation types are preserved.

- `ProductionJob`: immutable job-card metadata linked to actual supplied order/project objects. Requires matching project IDs, a saved-design snapshot reference/hash, recorded approval identity/time/evidence, quantity within the supplied order quantity, deadline, instructions and quality criteria. Archived projects are refused. Job creation performs NO stock issue, order transition or file write.
- `ApprovedDesignReference`: records snapshot ID, project ID, document SHA-256 and approval evidence. This validates shape only, NOT file existence, genuine customer approval or reviewer authority. An application repository must resolve the actual snapshot, verify hash/reopenability and authorize approval before accepting it. Cross-job overproduction is not yet prevented.
- `ProductionStage` and `ProductionWorkflow`: business-selected ordered stages, immutable events with actor/time/reason, chronological event IDs, no skipping downstream work, rejection/rework path, and an explicit awaiting-approval state where configured. The submission actor cannot self-approve. Identity strings are NOT authentication: authorized roles and persistent concurrency checks remain required. A completed list means only that the configured stages have recorded completion; it does not certify quality or close an order.
- `WorkshopResource` and `ProductionBooking`: explicit worker/department/workstation capacity. Workers have one concurrent slot. Half-open UTC intervals allow adjacent bookings. Capacity checking uses a sweep of concurrent slots clipped to the proposed interval, not a sum of all intersecting tasks. No assumed durations, availability windows or productivity rates. No database allocation occurs.
- `ProductionTimeEntry`: dated task interval and recorded costing rate/source/currency, decimal hours, and optional correction reference requiring a reason. Entries over 24 hours require splitting. No payroll claim, automatic rounding or conversion. No persistent duplicate/overlap/correction-chain resolution service yet.
- `MaterialReconciliation`: separate estimated requirement and actual issued/returned/consumed/recoverable-scrap/loss quantities in the inventory item's unit. Negative/over-precision quantities and outcomes exceeding issued quantity are refused. Unaccounted remainder is explicit. Pure arithmetic only; values must be backed by authorized stock records before use. This object does NOT post movements.
- `Infrastructure/Production/JobCardHtmlWriter`: real HTML serialization/file-writing implementation with encoded project metadata, no external network resources, same-directory staged write, byte comparison and non-overwriting publication. Existing files are not replaced. Only `.html` accepted; `.pdf` refused. This initial printable document explicitly lists missing metal/stone/allocation/worker/status specifications. It is not a complete job card or a PDF implementation. Output folder must be private/trusted; output/print was not run here.

All above: **IMPLEMENTED BUT NOT FULLY VERIFIED**.

## Tasks 1–10

| Task | Status and outstanding work |
|---|---|
| 1 Architecture | Domain foundation only. Production repositories, services, database schema, tenant/project authorization, attachment storage, persisted audit/DI and RLS NOT COMPLETED. |
| 2 Job cards | Partial domain and HTML export. No browser/editor/duplicate workflow, full material specifications, thumbnail/drawing resolution, PDF generator or print UI. Design evidence not resolved against actual files. |
| 3 Planning | Capacity/overlap rules only. Calendars, persistent transactional booking, availability/skills, rescheduling history, recommendations and delays UI NOT COMPLETED. |
| 4 Stages | Configurable ordered workflow and rejection/rework events implemented but untested. Attachments, assigned employees, persistent history, cross-stage rework and approval service NOT COMPLETED. |
| 5 Workers | Resource identity/capacity only. Employee/department repositories, availability, privacy policies, supervisor approvals, assignment history and UI NOT COMPLETED. |
| 6 Materials | Reconciliation arithmetic only. No order/job-scoped reservation, allocation/issue/return/substitution transaction service. No automatic deductions. |
| 7 Dashboard | NOT COMPLETED. No live status, job navigation, workload dashboard or production report repository. |
| 8 Time/cost | Immutable time/cost entry model only. Durable deduplication, supervisor review, audited correction application, cost summaries and productivity reports NOT COMPLETED. |
| 9 AI | NOT COMPLETED. No production actions exposed to AI; no invented jobs, workers or schedules. |
| 10 Audit/testing | NOT COMPLETED. Baseline checks pass; new tests unexecuted; actual production/security/PDF workflow absent. |

## Test evidence

Authored `ProductionTests`: stage skip/self-approval refusal, reject/rework history, workflow sequence enforcement, adjacent/overlapping booking, peak concurrent capacity, material reconciliation and dated decimal time-cost arithmetic/correction reason validation.

Authored `JobCardHtmlWriterTests`: explicitly TEST-labelled domain fixture, HTML escaping, missing-specification warning, actual-file write/read comparison, overwrite refusal and false-PDF-extension refusal. These C# tests HAVE NOT RUN. The fixture references no real CAD file, approval or workshop job and is not workflow verification.

`python3 tools/validate_repository.py`: PASS (21 existing Phase 01–20 validators plus foundation/cross-file checks). `git diff --check`: clean. This gate is not a compiler, a Phase 24 functional test or proof that the new classes integrate with the desktop.

No .NET SDK/compiler is installed. Prior SDK installation attempts failed at the Microsoft download hosts under the sandbox's network restrictions. No Windows/WPF or licensed Rhino runtime exists here. Complete solution/customer/owner/plugin builds, C# tests and all genuine CAD regression cases have NOT RUN. No manufacturing database selected or modified; authentication/RLS/concurrency/network-interruption tests have NOT RUN. No actual job-card PDF was generated. No stock was issued and no production job was closed.

## Storage, security and integration plan

Production persistence must resolve Phase 21 project/snapshot identity, Phase 22 business/order/customer identity and Phase 23 organization/inventory identity through an explicit tenant mapping. A GUID association is not authorization. Do not add a permissive database table merely to store mismatched identifiers.

Required schema: departments/resources and authorized memberships; immutable approved design references verified against snapshot files; jobs with unique business-scoped numbers and optimistic revision; stage definitions/events; bookings with transaction-safe resource locking; time entries with unique request IDs and correction chains; material allocations tied to item/order/job and inventory movement IDs. Enforce role checks, append-only history, cross-tenant composite foreign keys and idempotent atomic commands server-side. Revoke ALL application table privileges before granting allowed operations; RLS does not protect TRUNCATE. No service-role key in desktop code.

Actual material consumption must use a future authorized job-linked inventory transaction. The Phase 23 draft RPC does not yet support job links or order-scoped reservations. Do NOT call it automatically from domain constructors or an AI proposal. Duplicate issue prevention requires database idempotency and an audited outcome, not merely a UI button disabling itself.

Task completion, customer design approval and final quality inspection are different records. No technical geometry check, job-card render or completed stage list is a manufacturing guarantee.

## Remaining execution plan

1. Implement tenant mapping and approved-snapshot resolution/authorization; verify genuine saved `.3dm` geometry/version before production.
2. Implement production persistence and reviewed migration/RLS tests in an explicitly selected test environment; add atomic booking/assignment commands and optimistic concurrency.
3. Complete Phase 23 job/order-scoped reservations, paired transfers, issues/returns and receipt integration before enabling material actions.
4. Add job-card editor, department/worker management, calendars and dashboard with navigation into real records. Complete actual PDF generation and inspect generated pages/text/data.
5. Add durable stage/time/assignment audit, review and correction services; cost calculations retain dated assumptions and distinguish actual from estimated inputs.
6. Add typed AI proposals only after authorized services exist; require explicit approval before mutations.
7. Run supplied fourteen-step test workflow with qualified test users, CAD versions and inventory; test rework, failures, retries and rollback. Complete previous-phase feasible repairs and builds before sign-off.
