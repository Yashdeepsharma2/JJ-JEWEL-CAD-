# Phases 066–070 — validation, correction and history safety

**Partial / IN PROGRESS.** Exact PDF 066.01–070.10 reviewed. User's standing dependency gate remains: **069 implementation held until 068 complete**. Earlier phase gaps remain open; this request does not certify them.

## Production changes

### 066 — Unknown evidence is not passing evidence

`ValidationMeasurement.HasValidNumericEvidence` requires an actual finite measurement, finite optional bounds and noncontradictory ranges. `IsWithinRange` is false for unknown/nonfinite/contradictory evidence. `Excess` returns NaN for unknown/invalid evidence, not misleading zero. Consumers must label this unknown; serializers must not emit NaN as a valid JSON measurement. No new report serialization path added.

`GeometryIntegrity.IsSound` now also requires no duplicate face candidates, positive finite signed volume, positive finite bounds and nonempty geometry. Existing -1 self-intersection coverage sentinel remains nonpassing and is surfaced in `Defects`; unknown checks are never inferred to be zero. Self-intersection pair budget must be explicitly within 1–2,000,000. Existing intersection algorithm is bounded crossing detection, not full coplanar/intercomponent proof. Centroid/normal duplicate detection is a candidate heuristic, not exact face equality.

### 067 — Conservative repair diagnostics

Existing `SolidRepairEngine` inspects collinear/near-zero-area triangles as degenerate, not only repeated indices. Repair validity additionally requires finite volume and zero open edges. Weld tolerance must be within (0, 0.1] mm; larger edits require separately reviewed modelling, not a hidden repair. Existing pure repair returns a new mesh, never commits host changes, refuses invented hole filling and re-inspects results. No native automatic retry, privileged evaluator, script execution or permission bypass added. Existing `IsManufacturableSolid` identifier is historical API naming; it is a limited geometric predicate, not manufacturing certification, and does not establish self-intersection freedom or stone retention.

### 068 — Preserve manual corrections

`JewelleryEditingContext` rejects self-dependent targets. `JewelleryDesignModificationPlan.RequiresFreshReview` compares actual document/revision, object/component/category, baseline values, unrelated object boundary and dependencies without adopting anything. Existing `ValidateContext` now uses that predicate and explicitly says changed proposals must be discarded/captured/reviewed again. Existing scoped native editing host already calls this guard before review and again before execution; provider cannot rebind a target through it. No blind retry, overwrite or fabricated replacement object reference added. This is conflict refusal, not a complete adopt/compare/discard UI or downstream-only replanner.

### 069 — HELD

No new model-sync payload, snapshot uploader, auto-context adoption, viewport capture or change tracker introduced. Existing snapshot/change infrastructure reviewed only. Completion of 068 and its native interaction tests remains the prerequisite. No new project/document information sent to a provider or backend by this batch.

### 070 — Read-only durable attempt review

`ExecutionJournalReview.Read(Stream)` reads existing `FilePlanExecutionGuard` JSONL attempts with byte (~2 MiB + header), line (16 KiB), event and depth limits. Duplicate record keys, unsupported schema, mismatched plan ID, decreasing completed count, inconsistent totals, truncated final line or impossible terminal-success count refuse. Existing scheduler can emit repeated terminal failures or a later OutcomeUnknown after audit failure; reviewer accepts those and does not hide later uncertainty. It supports the current writer's numeric enum JSON, not a made-up checkpoint format. Local timestamps are metadata and not trusted ordering authority.

Returned review omits document/revision, approval hash, prompt/model content and event notices; caller stream ownership remains with caller. No filesystem path accepted by reader; it does not delete markers, write files, upload, restore CAD or authorize retries. A locally recorded success is only an acknowledgement record, not independently verified host geometry. Header-only/nonterminal/failure/cancel/unknown history requires reconciliation. Malformed JSON/property types can throw parser errors; callers must treat any error as unreadable, never as empty/successful history. Current implementation is a reusable infrastructure API plus fixtures, **not a Customer history browser/export UI**. Existing file guard's admission limits and no automatic marker eviction remain. Full retention/backup/checkpoint storage is not implemented here.

## Exact task mapping and unresolved exits

All existing source below is reviewed, not newly qualified runtime evidence.

| Tasks | Foundation / changed subset | Remaining work |
| --- | --- | --- |
| 066.01–02 | GeometryIntegrityInspector, SolidRepairEngine and existing native inspection | Licensed Brep validity/naked-edge/non-manifold suite |
| 066.03–04 | WallThicknessAnalyser, StoneSettingValidator, finite/unknown evidence guard | Native measurable thickness, exact clearance/engagement qualification |
| 066.05 | Existing topology/intersection helpers; duplicate/coverage guard | Coplanar overlaps/floating components and cross-component connectivity |
| 066.06 | Existing dimensional checks/brief contracts | Approved-brief-to-native measurement integration |
| 066.07 | Existing mesh winding/closure checks, collinear face fix | Export normals/watertightness roundtrip fixture suite |
| 066.08 | Existing severity findings/coverage and disclaimer | End-to-end evidence provenance/unknown rendering and export |
| 066.09 | New numeric/integrity/collinear fixtures | Known-good/defective real native models and regression execution |
| 067.01–03 | Existing typed results, repair issue codes and execution states | Unified provider/Rhino diagnosis envelope with safe parameter/context capture |
| 067.04 | Existing bounded repair reports; tolerance refusal | Qualified risk/confidence suggestions; no fabricated confidence |
| 067.05–06 | Existing no-replay scheduler and pure mesh repair | All native idempotency/rollback/approval pathways proven |
| 067.07 | Existing execution journal and new reader | Distinct persisted repair attempt/provenance history UI |
| 067.08 | Existing repair re-inspection and stronger degeneracy checks | Native repaired geometry acceptance and complete intersection checks |
| 067.09 | New invalid-tolerance/degenerate tests | Repeated native failure/bad-suggestion/cancel/recovery suite |
| 068.01–03 | Existing scoped correction/conversation proposal and review host | Complete natural-language-to-affected-step preview integration |
| 068.04–05 | Existing manual host editing/revision guards; fresh-review predicate | Native concurrent edits/document switching acceptance |
| 068.06 | Explicit stale refusal only | Full adopt/compare/discard controls, no implicit adoption |
| 068.07 | Existing baseline/unaffected guards; self-dependency refusal | Preserved references after genuine manual replacements |
| 068.08 | Existing dependency refusal | Downstream-only assembly replan, not blanket regeneration |
| 068.09 | New stale scalar/revision fixtures | During/after-execution native user-correction tests |
| 069.01–09 | Existing source reviewed only | **HELD** pending complete 068; no new sync implementation claimed |
| 070.01 | Existing snapshots/native Undo preflight/revision comparisons | Unified project/checkpoint model and durable geometry checkpoints |
| 070.02 | Existing durable consumed attempts; new bounded reader | Complete plan versions/model provenance and log viewer |
| 070.03–04 | Existing metadata | Durable user-edit/sync events, consented thumbnails |
| 070.05 | Existing stable-GUID comparison | Native compare/highlight and unknown-correspondence UX |
| 070.06 | Existing native Undo review, not restore authority | Safe file checkpoint restoration and recovery acceptance |
| 070.07–08 | Reader returns minimized review; existing admission caps | Explicit support export consent/redaction, retention/archive/checkpoint policy |
| 070.09 | New truncation/terminal/uncertainty reader fixtures | Execute tests; native crash/branch/concurrent recovery suite |
| 066–070 .10 | Full scope review documented | **OPEN**: remaining features/build/tests/manual/security/performance/expert gates |

## Verification

`ValidationRecoveryChecks` is invoked by StartupChecks and reader source is linked explicitly. Synthetic tests cover unknown/NaN/infinite measurements, reversed bounds, duplicate/unknown integrity, collinear triangles, invalid weld/pair budgets, changed correction context, incomplete/truncated/success/late-unknown/repeated-failure/impossible-success history. They do not exercise Rhino or physical jewellery.

Local menu/theme checks, XAML XML, explicit source links, 1,000 unique tracker task IDs and whitespace checks pass. **New C# has not been compiled/executed**: no local dotnet/Windows/Rhino. Prior batch CI is not current-source evidence. Restored pre-existing checkout changes preserved; no bulk commit/push, no backend changes, no fake screenshots/measurements. 071+ not authorized in this batch.

## Closure additions / superseding evidence

The new retained-attempt reader is now connected to Customer **Review retained attempt** and **Export minimized review** controls with bounded nonlinked file loading, stale-report clearing, new-file-only export, and no restore/retry action. Importing an explicit conversation export is display-only: strict fields/count/content/attribution schema, duplicate/unknown-field refusal, explicit replace confirmation, then plan/approval/upload consent cleared. Imported attribution is not authenticated. Display text is not uploaded by BuildProviderPrompt. New conversation resets omission count. This is not a durable CAD checkpoint, branching engine or automatic project recovery.

GeometryIntegrityInspector.Apply no longer maps the -1 self-intersection coverage sentinel to numeric zero; absent measurements remain absent so rule coverage can report unknown. Regression fixture verifies this.

Source f190c5e Windows 48776517418 SUCCESS covers cumulative startup/ingestion/repair/correction/history tests and new CRC/retention/history/unknown-evidence fixtures, WPF checks, independent Customer/shared bridge, app publishes/setups/lifecycle/denial gates. This supersedes earlier uncompiled labels for those retained paths only. 069 remains HELD until full 068 feature/native acceptance, not merely a green synthetic test.

### Final verified closure source

**0b50d8b**, [Windows 48777385123 SUCCESS](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48777385123): all new/retained startup and WPF regressions, independent Customer compilation, shared net8 Rhino bridge compilation, ornament regressions, both desktop publishes, two Setup EXEs, install/upgrade/uninstall and licensing-denial checks passed. This includes the structured reference-evidence/region/confidence parser, supplied ring-size table, incremental stream preview plumbing, authoring/edit lineage, CRC/retention, unknown-not-zero inspection and history recovery code. Documentation-only follow-up does not change executable source. Backend verification/release were skipped. No live-provider inference or licensed native geometry execution was tested. Earlier uncompiled/pending labels are superseded **only for these retained compiled/synthetic paths**; feature/native/manual/security/expert gaps remain open, and 069 remains held by complete 068.
