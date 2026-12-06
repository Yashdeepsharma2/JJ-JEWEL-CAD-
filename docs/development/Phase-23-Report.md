# Phase 23 — Physical inventory (first increment)

**Overall: NOT COMPLETED.** No Phase 24 progression or sign-off. Existing Phase 21–22 changes remain preserved.

## Architecture and trust boundary

Physical inventory lives in `Domain/Inventory`; reusable Phase 12 CAD recipes remain digital assets. A `StockItem` may reference a digital component ID, but that reference neither proves compatibility nor adds stock. Metal, diamond, gemstone, physical component, scrap and custom categories share unit/precision validation.

C# domain code provides pure rules, not a concurrent inventory database. `IInventoryMovementService` and `SupabaseInventoryMovementService` post allow-listed commands to a single fixed RPC with the current user's existing authenticated Supabase client. DI registration is added. No service-role credential is used by the client. No WPF or AI mutation controls are exposed yet.

The new migration is **draft, NOT DEPLOYED**. It provides:

- Dedicated inventory memberships: viewer, stockkeeper, manager. Component publishing roles are NOT treated as stock authority. Membership provisioning requires a trusted administrator; no self-enrolment.
- Items scoped by organization, category, unit, precision and location, with nonnegative on-hand/reserved invariants.
- Movement rows with opening/closing quantities, actor from `auth.uid()`, timestamp, reason and organization-scoped request ID.
- Read policies requiring membership. Application roles have SELECT only; ALL other table privileges (including TRUNCATE, which bypasses RLS) are explicitly revoked.
- A fixed-search-path security-definer RPC with live membership checks, membership share lock, item row lock, idempotency advisory lock, nonnegative available-stock enforcement, precision validation and atomic audit/balance writes.
- Sensitive adjustments/loss/damage/scrap require manager authority. A separate second-person approval workflow is NOT implemented.
- Retry the SAME request ID after an unknown network outcome. Same-key/same-command returns the recorded movement ID; a changed actor/payload is refused. Actor revocation still blocks retries. No desktop durable retry queue exists yet.

Database administrators/service role remain trusted. Privileged direct writes can bypass the application ledger; no claim is made that this schema prevents a database owner changing history. Schema grants, ownership and function security need isolated runtime review before production.

## Task-by-task status

| Task | Status | Evidence / remaining work |
|---|---|---|
| 1 Architecture | IMPLEMENTED BUT NOT FULLY VERIFIED | Stock domain, posting abstraction/adapter, DI and draft RLS schema. Repository reads, item CRUD, hierarchy, location catalogue, UI, tenant mapping and audit export remain. |
| 2 Metal | IMPLEMENTED BUT NOT FULLY VERIFIED | Configurable metal name, gross/net grams, mass-fraction purity, karat conversion, fine weight; separate acquisition vs estimated value. Full batches/supplier/rates forms and persistence remain. |
| 3 Stones | IMPLEMENTED BUT NOT FULLY VERIFIED | Evidence-tagged attributes support supplier/independent/user-recorded values without default certificates or grades. Structured individual stone/batch/set records, certificates, validated dimension/carat fields and UI NOT COMPLETED. |
| 4 Components | IMPLEMENTED BUT NOT FULLY VERIFIED | Physical category, unit precision and optional digital reference. Library resolution, compatibility, thumbnails and full component attributes NOT COMPLETED. |
| 5 Movements | IMPLEMENTED BUT NOT FULLY VERIFIED | Receive/return/issue/adjustment/damage/lost/scrap RPC draft. Aggregate reserve/release/consume arithmetic exists ONLY in domain; reservation records, transactional order-scoped posting, transfer pairs and reconciliation workflows NOT COMPLETED. |
| 6 Purchases | NOT COMPLETED | Partial-delivery arithmetic only; no supplier repository, PO persistence, approval, pricing/tax, receipt-to-stock atomic posting, invoices or purchase UI. |
| 7 Reporting | NOT COMPLETED | Available balance, low-stock predicate and dated valuation value object only. No FIFO/weighted-average accounting, ageing, summaries, cost allocation or report export. |
| 8 Synchronization | NOT COMPLETED | No CAD/order integration or stock deductions on design changes. Requires verified business/organization mapping and confirmed-order reservation records. |
| 9 AI | NOT COMPLETED | No inventory actions exposed, generated stock or scripted mutation. |
| 10 Verification | NOT COMPLETED | Existing static gate passes; new C# tests unexecuted; no database/security/runtime workflow verified. |

## Units, metal and valuation assumptions

- Mass conversions: 1000 mg = 1 g; 1 carat = 0.2 g. Pieces cannot convert to mass.
- Fine metal = NET METAL grams × documented purity fraction. Karat fraction = K/24; this is nominal arithmetic, not assay certification. Actual documented fineness may differ. No market rate, grade, origin or certificate is invented.
- Piece stock has precision zero; other units allow 0–6 decimals. RPC refuses over-precision rather than silently rounding before storage.
- Valuation stores quantity, unit, currency, basis, source and effective time. Historical acquisition and recorded market estimate are different records. Creating a market record cannot mutate historical input. Currency codes are format-checked only, not a complete currency registry. No conversion or tax/accounting compliance claim.
- Damaged/lost/scrap RPC postings remove unreserved usable stock. They do NOT create a recoverable scrap holding; that requires a future paired transfer/reclassification transaction.
- `PurchaseReceiptBalance` separates ordered, received and backordered quantities and rejects overdelivery. It is not a goods-received record or a stock post.

## Verification evidence and blockers

Authored `InventoryTests`: 24K/18K/14K arithmetic; net-vs-gross fine weight; mg/carat conversion; partial delivery/reservation/consumption/release arithmetic; overdelivery, insufficient unreserved quantity, overrelease and precision refusal; piece validation and historical-vs-market separation. TEST values only. These are pure rule tests, NOT a verified supplier/PO/database workflow.

Existing `python3 tools/validate_repository.py`: PASS, 21 existing phase validators (01–20), foundation and cross-file checks. It does not establish Phase 21–23 feature completeness. `git diff --check`: clean.

PostgreSQL `pglast` parser accepted 23 top-level statements in the new migration. This does NOT compile the PL/pgSQL string, execute RLS, resolve privileges or test concurrency. Parser dependency is scratch tooling, not a product dependency.

.NET SDK is absent. Earlier installation attempts to Microsoft's installer/download hosts failed under sandbox network restrictions; no cached SDK/package exists. Therefore full solution, customer, owner, plugin builds and all new C# tests remain NOT RUN. Windows/WPF and licensed Rhino runtime verification also require a qualified external host. No database selected or modified; authentication, RLS, concurrent updates, rollback, duplicate submissions and network-interruption tests remain NOT RUN. No real supplier/customer data was inserted.

## Previous-phase audit coverage

Scanned canonical Phase 01–22 reports for unresolved statuses, reviewed existing outstanding-work ledger and Phase 21/22 reports, inspected the Phase 12 membership/schema conventions and existing authenticated PostgREST client/DI. Phase 02 and 14 lack canonical `Phase-NN-Report.md` files; alternate documentation/tracker requires further review. All prior unverified statuses remain unchanged. A document scan is NOT a full source/geometry/runtime audit.

Security issue avoided during this increment: revoking only INSERT/UPDATE/DELETE would leave a possible default TRUNCATE grant, which RLS does not protect. Migration now revokes ALL from application roles before granting SELECT. This needs runtime permission tests, not just source inspection.

## Remaining execution plan

1. Provision an explicitly selected isolated Supabase test environment and reviewed test memberships. Apply migration; verify cross-organization reads, viewer writes, nonmanager adjustments, key replay/conflicts, concurrent issues and rollback using authenticated test users. No privileged credentials in desktop.
2. Implement purchase/supplier records and atomic partial-receipt posting. Preserve cost layers and choose documented valuation accounting before totals.
3. Implement order-scoped reservations with per-order release/consume validation and paired location transfers; do not enable aggregate-only reservation RPCs.
4. Add inventory browser, physical stone/component editors, reporting, persistent audit views and approved typed AI proposals.
5. Finish tenant/project/customer mapping and previous-phase feasible repairs. Run C# builds/tests and genuine CAD regressions on a qualified host.
6. Run the supplied 18K-gold purchase-to-reservation-to-consumption example and a gemstone workflow against actual test database records; preserve complete audit evidence before sign-off.
