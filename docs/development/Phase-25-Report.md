# Phase 25 — Quality control (first increment)

**Overall: NOT COMPLETED.** This is initial source implementation, not Phase 25 sign-off or authorization to progress to Phase 26. Phases 01–24 retain their existing unfinished/unverified status.

## Architecture and implemented scope

`Domain/Quality` is separate from technical geometry validation (`Domain/Manufacturing`) and workshop execution (`Domain/Production`). No claim is made that a geometric check certifies a physical product.

- `InspectionChecklist`: immutable ID/version, jewellery category and explicit CAD vs physical scope. User-configured acceptance criteria, areas, required flags and per-item N/A permission. Supports all existing eight jewellery categories; engagement/wedding subcategories need a future configurable subtype catalogue. At least one required item; distinct IDs; bounded 500 items.
- `InspectionAnswer`: explicit Pass/Fail/NotApplicable, source reference and comments. Fail/N/A require a reason. No implicit pass default.
- `InspectionRecord`: completed immutable inspection linked to supplied production job/order/project/saved-design identity and document hash. Rejects missing required answers, unknown/duplicate items, disallowed N/A and entirely N/A inspections. Any recorded failed answer fails the record. Optional unanswered items remain explicitly uninspected in export. Inspector strings are recorded identity, not authentication.
- Reinspection creates a NEW record referencing an earlier failed inspection of the same business/job/project/snapshot/hash/scope; chronology enforced. The original failure object is unchanged. Persistence must enforce immutable history and bind actual rework/correction records; this constructor does not certify that rework happened.
- `DimensionalCheck`: finite, nonnegative supplied length measurements and configured asymmetric tolerances converted through existing `LengthUnitConverter`. Inclusive comparison in millimetres without display rounding or hidden tolerance enlargement. Supplied source and CAD/physical scope retained. NOT a Rhino adapter, approved-file geometry comparison or instrument integration. No density/weight inference.
- `DefectRecord` / `DefectReview`: area, severity, location, observation, identity/time, source and human-vs-AI provenance. Optional confidence is a supplied value, not model performance evidence. AI suspicion remains immutable and separate from human confirmation/rejection. No image-processing model is installed or invoked.
- `ReworkAssignment`: references a failed inspection, job/business, worker/department, responsible assigner, deadline and instructions. No stock or payroll side effects. Department/worker membership and corrective completion must be checked by future services.
- `FinalInspectionApproval`: validates a passed physical inspection, subsequent timestamp, separate supervisor identity and evidence reference. It is an approval RECORD SHAPE ONLY: there is no authenticated supervisor service, latest-inspection/open-defect check or dispatch integration. Constructing it must not be used to mark a real job approved.
- `Infrastructure/Quality/InspectionReportFile`: explicit JSON report serialization containing checklist criteria/version, all answers and uninspected items, source/scope, design IDs/hash and reinspection link. New-file-only staged write with byte comparison before rename. It accepts `.json`, not `.pdf`. Private/trusted output directory required. Report is not a final approval or full history repository. C# execution has not verified actual output.

All above source components: **IMPLEMENTED BUT NOT FULLY VERIFIED**.

## Tasks 1–10 status

| Task | Current status and remaining work |
|---|---|
| 1 QC architecture | Domain foundation only. Authenticated services/repositories, database schema/RLS, inspector/supervisor directory, attachments and durable audit NOT COMPLETED. |
| 2 Checklists | Versioned criteria and completed answer rules implemented, untested. Template persistence/editor/category subtypes and physical photo upload NOT COMPLETED. |
| 3 CAD dimensions | Supplied-value unit-aware comparison only. Actual Rhino measurement, approved-file comparison, object highlighting, missing-component/solid/thickness checks and reporting adapter NOT COMPLETED. |
| 4 Stones/settings | Generic checklist/defect provenance supports recording criteria. Dedicated per-stone records, actual design comparison, individual certificates/photos and gemstone reports NOT COMPLETED. No gemological certification claimed. |
| 5 Physical | Generic human-observation/defect records only. Actual records UI, photos, equipment, customizable classification catalogue and corrective workflow services NOT COMPLETED. |
| 6 Images/analysis | NOT COMPLETED: source references and AI-vs-human record distinction only. No image upload/storage/annotation, CV model, recurrence analysis or automatic detection. |
| 7 Rework/approval | Failed-result references, assignment and separate approval value objects only. Full persisted 12-state workflow, authorized transitions, corrections, time/material links and audit NOT COMPLETED. |
| 8 Dashboard/reports | JSON serializer/writer only. Dashboard, searches/charts, PDF/print and production/dispatch gating NOT COMPLETED. |
| 9 AI | NOT COMPLETED. No QC actions or image analysis exposed in the right-side workspace. No automated certification. |
| 10 Audit/sign-off | NOT COMPLETED. Baseline static gate passes; C# tests, database security, actual geometry and complete workflow remain unexecuted. |

## Verification evidence

Authored `QualityTests` for missing/all-N/A refusal, preservation of failed inspection through reinspection, rework linkage, separate final reviewer, CAD-pass exclusion from physical approval, mm/cm conversion and tolerance failure, NaN refusal, AI suspicion/review separation and prior-phase category mismatch regression.

Authored `InspectionReportFileTests` for serialized failure/uninspected values, IDs, staged new-file output, overwrite refusal and PDF-extension refusal. Test fixtures are labelled TEST, use no real customer data, and reference no actual CAD file or approval. These tests HAVE NOT RUN and are not the requested fourteen-step real QC verification.

Existing `python3 tools/validate_repository.py`: PASS (21 Phase 01–20 validators plus foundation and four cross-file checks). `git diff --check`: clean. This does not compile the new source or verify Phase 21–25 features.

`command -v dotnet msbuild csc mono`: no compiler/toolchain. Earlier SDK-install attempts failed against Microsoft download hosts due to outbound-network restrictions. No Windows/WPF or licensed Rhino execution environment. Solution/customer/owner/plugin builds, C# tests, live geometry checks, UI testing and PDF output have NOT RUN. No database selected or modified; authentication, RLS, attachments, concurrency, failed-record deletion protection and audit security tests have NOT RUN.

## Previous-phase audit and repair

Inventoried canonical reports for Phases 01–24 (02 and 14 missing under the canonical name). Existing Phase-24-Previous-Phase-Audit and outstanding-work ledger remain applicable. Inspected Phase 24 production job association and Phase 05 length/Phase 16 measurement boundaries. This is partial source/static/document review, NOT the required exhaustive Task 10 audit.

**Fixed Phase 24 defect:** `ProductionJob` previously accepted a ring order paired with a pendant project if IDs matched. It now refuses order/project category mismatch. Regression test added; unexecuted until toolchain is available. Existing saved records will need validation at load time when the repository is implemented.

Previous gaps remain, including Phase 21 live snapshot/recovery, Phase 22 persisted order approval, Phase 23 job-linked stock movements/reservations and Phase 24 durable production state. None can be declared working through a QC value object.

## Security and integration contract still to implement

QC persistence must map business/order/project/job identity consistently before deploying tables. Inspector and supervisor authorization must derive from server-managed membership and authenticated identity, not supplied strings. Use append-only completed inspections, versioned criteria, separate reinspection links, transactional latest-state approval checks and unique request IDs/optimistic revisions. A stale passed inspection must not authorize dispatch after a newer failure. Resolve all confirmed blocking defects and open rework before approval. Private attachment buckets require object ownership policies and short-lived access; no public photograph URLs by default. Failed records must not be deletable by ordinary application roles. Revoke TRUNCATE as well as DML; RLS alone does not protect it. Privileged credentials remain server-side.

Do not connect `FinalInspectionApproval` directly to dispatch eligibility. A future authenticated service must verify production completion, correct design version, physical checklist completion, latest inspection/rework state and supervisor permission atomically, retaining every old failure and approval event.

## Remaining execution plan

1. Finish tenant mapping, approved-version resolution and production state services. Add reviewed QC schema, private attachment policies and append-only transaction functions; execute isolated RLS tests with test identities.
2. Add genuine Rhino read-only measurement adapter and approved-snapshot/object comparison using verified Rhino 8 APIs; preserve reference design and distinguish unsupported checks.
3. Build checklist/inspection/defect/photo UI and authorized rework/final-approval workflow; link actual production/material/time records without automatic stock deductions.
4. Add actual PDF generation/dashboard and secure export; inspect produced report data and layout independently.
5. Add typed AI proposals only after authorized services exist. No AI finding becomes a confirmed physical defect or final approval without human review.
6. Execute supplied fourteen-step ring workflow, C# and database suites, prior-phase regressions and exhaustive Phase 01–25 audit before sign-off.
