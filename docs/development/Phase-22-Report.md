# Phase 22 — CRM, orders and quotations (in progress)

**Overall status: NOT COMPLETED.** This is an initial domain increment. It is not a business workflow sign-off or permission to progress to Phase 23.

## Implemented scope

- `Domain/Business/CustomerRecord`: business-scoped ID, validated contacts, address/category/notes, timestamps, project references. Distinct from application login profiles. No actual customer data seeded.
- `JewelleryOrder`: customer/business identity, optional project association checked against customer references, quantity, jewellery category, description and delivery date. Number uniqueness must be enforced by future transactional persistence; GUID identity alone is not a sequential business numbering service.
- `OrderWorkflow`: configurable, validated transition graph; standard 13-status sequence with cancellation from nonterminal states. Delivered/cancelled are terminal. No automatic completion, authorization or inferred customer approval. This graph does not persist order state or history yet.
- `QuotationCharge`: bounded decimal quantity/rate with unit, pricing component, dated source and evidence type. Prices are supplied inputs, not hardcoded market rates. All charges in a quotation are denominated in its currency; no conversion service exists.
- `QuotationPricing`: explicit precision and midpoint rule, rounded line extension, fixed discount, then one non-compounding exclusive tax. Unsupported: inclusive/compound taxes, exemptions, multi-tax allocation, withholding, cash rounding and exchange rates. Tax jurisdiction/source/effective timestamp are required. Tax compliance has not been certified.
- `QuotationRevision`: immutable inputs/totals, order/customer/business links, issue/expiry, revision number and reason. Refuses future-effective inputs. Existing objects do not reread mutable rate catalogues. Persistence, revision-chain validation, uniqueness, authorization and audit capture remain pending.
- `MaterialWeightEstimate`: net closed-solid mm³ × specified alloy g/cm³ / 1000. Refuses invalid/open input. This is not a Rhino volume adapter and does not certify manufactured weight or density. Hollow volume must already exclude cavities.

All above: **IMPLEMENTED BUT NOT FULLY VERIFIED**.

## Ten-task status

| Task | Status / remaining requirements |
|---|---|
| 1 CRM | Domain foundation only; editing/preferences/search services, backend schema, tenant roles, RLS and API integration NOT COMPLETED. |
| 2 Orders | Domain association only; persistence, numbering, priorities, attachments, duplication, search and UI NOT COMPLETED. |
| 3 Workflow | Transition validator only; persisted atomic transitions, approval evidence, assignments, timestamps/history, dashboard/alerts NOT COMPLETED. |
| 4 Quotations | Calculation/revision types only; repository, rate override audit, unit/currency catalogue, quote lifecycle NOT COMPLETED. |
| 5 CAD costs | Unit conversion formula only; real Rhino closed-volume integration, material catalogue links, purity, wastage and uncertainty capture NOT COMPLETED. |
| 6 Documents | NOT COMPLETED: no editor, PDF generator, print, branding or actual generated PDF. |
| 7 Business settings | NOT COMPLETED: no workspace, persistent dated catalogue, imports or external feeds. |
| 8 Communications | NOT COMPLETED: nothing sent, no sharing links or delivery claims. Approval and provider receipt required before implementation is exposed. |
| 9 AI | NOT COMPLETED: no business actions exposed to AI or unrestricted scripts. |
| 10 Audit/sign-off | NOT COMPLETED: baseline static regression only; complete audit and actual business/security/build tests pending. |

## Security and database

Reviewed existing Phase 12 migration conventions: desktop uses authenticated user JWT/public key; authorization must be enforced in backend policies, never by UI or client-supplied role. Connected Supabase tool discovery succeeded, but no database was selected or modified. No credentials were requested or written. No migration, authentication, RLS or isolation test has run for Phase 22.

Required database design: business memberships with server-managed roles; composite business/customer/order/project relationships; immutable quote revisions and charge snapshots; append-only audits; atomic idempotent command functions; optimistic concurrency; policies preventing cross-business reads/writes and unauthorized financial updates. A client-controlled customer/business ID is not authorization. Project ownership currently uses a separate Phase 21 identity model, so a verified tenant mapping must precede server deployment.

## Verification and previous-phase audit

`BusinessPricingTests` authored for dated-input arithmetic, line rounding, discount refusal, invalid geometry refusal and workflow skip/terminal refusal. Test rates are explicitly fictional TEST inputs. Tests have NOT RUN.

No `dotnet`/MSBuild/compiler, Windows/WPF or Rhino execution environment is installed. Thus full solution/customer/owner/plugin builds, all C# tests, genuine geometry-cost integration, real PDF output and the end-to-end customer-to-order example have NOT RUN. No product feature is marked COMPLETED AND VERIFIED.

Existing `validate_repository.py` passes all 21 existing phase validators (01–20) plus foundation/cross-file checks. This does not validate Phase 21/22 completeness. Previous outstanding-work ledger and Phase 21 report reviewed; unfinished previous work remains unfinished, including live save/recovery, export wiring and runtime validation. Exhaustive Phase 01–22 source audit is still open. Phase 21 files are preserved, not overwritten or removed.

## Next implementation steps

1. Resolve project-to-business authorization mapping and implement transactional CRM/order/quote repositories and reviewed SQL migrations with isolated database tests.
2. Add real customer/order/quotation UI, persistent settings and approved typed business actions.
3. Integrate validated Rhino volume/material inputs; retain assumptions and approval evidence.
4. Select a maintained PDF implementation, generate actual documents and independently inspect text, totals, page layout and branding.
5. Execute test-user RLS/financial-permission/idempotency/network-failure suites and the supplied end-to-end engagement-ring scenario.
6. Complete previous-phase feasible repairs and Phase 22 completeness sweep before sign-off.
