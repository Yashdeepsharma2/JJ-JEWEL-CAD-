# Phases 071–075 — provider controls, eligibility and bounded requests

**Partial / IN PROGRESS.** Exact PDF tasks 071.01–075.10 reviewed. Earlier phase gaps and the 068→069 gate remain. No new external dependency, public-source adoption, paid/live request, backend change or credential access was needed.

## 071 — Configuration/Customer controls

Existing provider/model selection, masked PasswordBox, OS secret-store flow, model discovery consent and endpoint validators remain. New shared secret-reference validation rejects obvious credential/URL/whitespace references and covers disabled entries in options validation too. This is structural reference validation, NOT a way to detect arbitrary opaque raw secret bytes; applications must still write actual credentials only through the secret store. Reserved/custom-header policy remains independent.

Customer gains a reviewed-free-hosted-only filter. Toggling rebuilds visible models, clears upload consent/approval and selects only an eligible listed choice (or none); a blank list does not silently select a paid model. `AiPlanRequest.FreeOnly` carries the preference into the actual planning request, and `AiProviderModelSelection.Resolve` rechecks dated eligibility before accessing secrets/sending. Legacy manual primary selection cannot bypass this flag. Other vision/native routes do not yet expose this filter; do not interpret the planning UI filter as a global paid-service ban.

## 072 — Dated free API evidence, not “free weights” inference

`FreeAccessReview` separates FreeHosted, TrialCredits, OpenWeights, SelfHosted, Paid and Unknown. It requires bounded explicit conditions and HTTPS source without embedded credentials/query/fragment. Only FreeHosted with API access included and a fresh, nonfuture timestamp qualifies. `AiModelRegistration.FreeAccess` is optional, so older Free metadata alone no longer passes free-only routing. Capability/cost review must also remain fresh. Licence/commercial permission remains a separate policy, never inferred from free access. Existing registry discovery cannot grant this review.

Catalogue filters and task router use this policy. Source conditions are operator-reviewed declarations, not a current account quota probe, legally qualified free-tier database or guarantee of zero billing. No real provider free claim was added. Trial credits and self-hosted compute costs are not disguised as free inference. GPU/prerequisite UI and provider-terms monitoring remain open.

## 073 — Shared, bounded inference request path

`AiProviderWireProtocol.SendTextAsync` now uses `AiRequestAdmission.Shared` across the generic provider wire path: at most two admitted active requests and ten pending identities total (two active plus eight waiting). Exact pending request duplicates refuse; requests are not replayed, coalesced or secretly sent to backups. Waiters honor cancellation; service-level timeouts remain in force. No FIFO guarantee. This is process-local and does not limit separate processes, all model discovery/3D adapters or a provider account globally.

Fingerprint uses provider/URI/method/serialized body SHA-256, held only while pending, not stored/exported. Credentials/headers are not part of the hash. App-created JSON is bounded to 24 MiB before fingerprint buffering; serialized temporary copy is zeroed. Buffered request still contains private text for transmission; this is not secure erasure of all managed memory or an OS sandbox. Cross-account identical pending payloads may conservatively refuse within the same process. Request object/endpoint must be fixed before admission, and callers retain required upload consent/endpoint validation.

Process counters record admitted/completed/failed-or-canceled/pending/active only, and Customer displays a refresh after plan completion/failure. “Completed” means transport text extraction finished, NOT that typed plan parsing/CAD execution succeeded. Queued cancellation before admission is not billed/count-inferred as an admitted provider call. Tokens, prices, monetary totals, account quota and project/user budgets remain **unknown/unimplemented**; no fake zero-cost estimate. Cancellation may still incur provider charges.

Chat payloads now send configured `MaximumOutputTokens` as `max_tokens`; already bounded by endpoint validation. A model rejecting that field fails explicitly; no retry or parameter-dropping fallback. Existing Claude/native adapters keep their separate mappings. `HttpApiException.RetryAfter` carries only bounded numeric/date guidance up to 24 hours; rate-limit response bodies stay omitted. Customer shows safe seconds guidance. Guidance does not schedule an automatic retry/cooldown or promise future availability. Existing paid POST requests have no automatic retry/idempotency grant added.

## 074 — Transparent routing, not an implemented agent swarm

Existing `AiModelTaskRouter` checks task capabilities, approval, freshness, observed availability, cost/licence filters and explicit backup consent. New free-access policy applies equally to primary/backup. Actual provider selection continues to use an explicit model; these changes do not enable autonomous fallback/agent hops or transmit context between agents. Closed typed output parsers and CAD approval still apply. No hidden paid fallback, new CAD coder execution, role loop, fabricated model provenance or synthesized reviewer agreement. Multi-agent roles/hop budgets/conflict resolution and complete per-plan authoring provenance remain open.

## 075 — Opt-in complete-only SSE transport and honest retention

`StreamTextResponses` defaults false; endpoint validation permits it only for generic OpenAI chat protocol. Request uses `stream:true`. A configured stream must return `text/event-stream`; no JSON/protocol fallback. `OpenAiTextStream` bounds line length (32 Ki characters), total decoded input (6 Mi characters), record count (20,000), depth and final text (caller max <=256,000). UTF-8 decoding is strict. It supports one choice/index0, data lines, blank separators and comments. It refuses duplicate JSON keys, tool/function calls, refusal, non-stop finish reasons, errors, missing DONE, leftover truncated lines or nonempty records after DONE. Optional trailing usage packet before DONE is not adopted as verified billing data. General multi-line SSE events and other providers' event dialects are not supported.

The reader returns text only after stop+DONE+clean EOF/cancellation check. Existing typed parser validates full JSON afterwards; partial streamed content is never a plan or execution approval. It has **no per-token Customer progress callback yet**; this is streaming network ingestion, not a claim of completed responsive token-by-token chat UX. Existing Stop cancels the calling request, not necessarily provider computation/billing. Existing selected provider/model attribution and separate structured-plan/execution UI remain. Provider prose/code remains data; no evaluator added.

Customer's bounded display eviction now counts omitted messages, warns visibly and records that count/notice in explicit history export. Export cannot recover evicted messages. Existing session-only conversation memory remains, not durable history/recovery. Character truncation is explicitly labelled; no silent tokenizer/context-window or AI-summary claims. Complete retention before interruption and accessible live streaming/edit/regenerate UX remain open.

## Task mapping and open acceptance

| Tasks | Source subset / reviewed foundation | Remaining gates |
| --- | --- | --- |
| 071.01–04 | Existing provider/model/secret/endpoint controls; all-entry secret-reference validation | Full enable/edit/custom endpoint configuration UI and persistence qualification |
| 071.05 | Existing consented metadata refresh | Real connection-test clarity and no-inference policy acceptance |
| 071.06–07 | Existing model router/registry, new free filter | Complete explicit default/backup/per-task settings UI |
| 071.08–09 | New request-only usage display, safe Retry-After, opaque reference fixtures | Real quota metadata/persistence/secret lifetime/manual tests |
| 072.01–05 | New access classifications, dated source/conditions, API-specific eligibility; existing separate licence policy | Real current provider quota/licence review coverage |
| 072.06 | Existing generation readiness/requirements source | Complete GPU/local prerequisites discovery UI |
| 072.07 | New Customer planning filter plus pre-send recheck | Filter persistence and all task-route integration |
| 072.08–09 | Stale/future refusal and synthetic stale/trial/weights tests | Terms-change notification/live qualification and test execution |
| 073.01–02 | Actual request counts; no token/cost inference | Provider usage extraction and sourced pricing accounting |
| 073.03–04 | Existing explicit upload consent; output cap | Project/user monetary reservations, paid-3D/high-cost warning UX |
| 073.05–07 | Retry-After guidance, bounded queue/concurrency/pending duplicates/cancel | Account-wide rate coordination and all service routes |
| 073.08–09 | Session counts shown, queued-cancel fixtures | Durable usage history/export, quota exhaustion and pricing tests |
| 074.01–03 | Existing task enum/router and explicit context sends reviewed | Specialist orchestration, explicit necessary-context handoffs |
| 074.04–05 | Existing closed parsers/refusals | Multi-reviewer conflict/uncertainty UI, no invented consensus |
| 074.06–07 | No autonomous loops enabled; output/request caps | Per-task agent/token/hop budgets and loop fixtures |
| 074.08–09 | Existing attributed responses; new backup consent/free tests | Durable full plan authoring provenance/outage/conflict suites |
| 075.01 | New opt-in bounded SSE network reader | Live incremental Customer rendering/progress |
| 075.02–05 | Existing stop/explicit requests/plain text/attribution/status; complete-only output adoption | General safe chat rendering/retry and partial-error UX qualification |
| 075.06–08 | Existing export/context compaction; visible omission counter/export notice | Complete edit/regenerate/durable network-interruption preservation |
| 075.09 | New malformed/interrupted/unsafe SSE and cancel fixtures | Execute tests, accessibility/latency/manual streaming acceptance |
| 071–075 .10 | Full scope review and explicit gaps | **OPEN**, no phase completion claimed |

## Verification state

`ProviderControlChecks.RunAsync` is invoked by StartupChecks. Fixtures cover dated/future/stale/API-vs-web/trial/weights/self-hosted classification, bare Free refusal, primary/backup consent, invalid secret references, duplicate/concurrent/waiter cancellation/count cleanup, complete/incomplete/truncated/tool-call/oversized SSE. Existing synthetic model fixtures now include an explicitly synthetic free API review. New source is linked into startup checks and net8 Rhino bridge where shared wire code requires it.

Local menu/theme, XAML XML, explicit shared source links, tracker IDs and diff whitespace checks passed. **New C# is uncompiled/unexecuted** in this environment (no dotnet/Windows/Rhino). Historical CI is not current evidence. Actual provider protocol compatibility, WPF/native behavior, billing and security acceptance remain open. Restored prior work preserved; no bulk commit/push. 076+ outside this request.

## Closure additions / superseding evidence

Streaming ingestion is now wired through AiPlanRequest.ResponseProgress into a read-only, explicitly untrusted **Provider text stream** Customer expander. Model/provider attribution is captured at request time. Preview is capped at 16,000 display characters and separated from plan approval/execution. Late queued chunks after completion/cancel/new request are ignored by request identity. Errors/cancel retain an incomplete/unapproved label, and full response still must satisfy stop/DONE/EOF and typed parsing before CurrentPlan exists. It remains a typed-plan response, not a fabricated free-form chat. Unsupported provider protocols still refuse opt-in streaming.

The planning free-only preference is also checked immediately before Customer image upload; native/other entry points still need their own explicit task policy. No global paid ban or monetary budget is claimed. Exact provider/model/response hash and user-edit lineage now persist with generic plans (see planning-execution.md); no full multi-agent orchestration claim.

Source f190c5e Windows 48776517418 SUCCESS compiles/tests the retained request admission/free-access/strict SSE safeguards along with startup/WPF/shared bridge/publish/installers/lifecycle/denial. The newer live-preview wiring, structured evidence and lineage source require final current CI evidence. Monetary accounting/reservations, editable provider endpoint/policy settings UI, durable project history, multi-agent conflicts/hops and live-provider/accessibility/latency qualifications remain open.

### Final verified closure source

**0b50d8b**, [Windows 48777385123 SUCCESS](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48777385123): all new/retained startup and WPF regressions, independent Customer compilation, shared net8 Rhino bridge compilation, ornament regressions, both desktop publishes, two Setup EXEs, install/upgrade/uninstall and licensing-denial checks passed. This includes the structured reference-evidence/region/confidence parser, supplied ring-size table, incremental stream preview plumbing, authoring/edit lineage, CRC/retention, unknown-not-zero inspection and history recovery code. Documentation-only follow-up does not change executable source. Backend verification/release were skipped. No live-provider inference or licensed native geometry execution was tested. Earlier uncompiled/pending labels are superseded **only for these retained compiled/synthetic paths**; feature/native/manual/security/expert gaps remain open, and 069 remains held by complete 068.
