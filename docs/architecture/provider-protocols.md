# Provider protocols — Phase 028–030

Status: implemented bounded request/response paths; live qualification, streaming and discovery remain pending. A configured provider/model is not a verified account, free tier or healthy service.

## Closed wire protocols

`AiProviders:Providers` entries now carry `WireProtocol`:

- `OpenAIChatCompletions` (default): HTTPS chat-completions-compatible endpoint, bearer header, text or existing validated inline-image messages. Applies to OpenAI chat and separately qualified compatible hosted endpoints. The newer OpenAI Responses API is not implemented by calling it a chat endpoint.
- `GeminiGenerateContent`: official `generativelanguage.googleapis.com`, `/v1/models/<model>:generateContent` or `/v1beta/models/<model>:generateContent`, matching the exact configured bare model ID. Authentication is `x-goog-api-key`, never `?key=`. System instruction, user parts and JSON MIME request are mapped explicitly. Existing decoded PNG references become inline data; remote URL retrieval and arbitrary file upload are not added.

Use the app's secure credential controls/DPAPI secret reference; never put an API key in JSON or a URL. Example **disabled** configuration (model is a placeholder, not a verified available model):

```json
{
  "Id": "google-reviewed",
  "DisplayName": "Google — operator reviewed",
  "WireProtocol": "GeminiGenerateContent",
  "Endpoint": "https://generativelanguage.googleapis.com/v1beta/models/YOUR_VERIFIED_MODEL:generateContent",
  "Model": "YOUR_VERIFIED_MODEL",
  "SecretReference": "provider-google-reviewed",
  "Enabled": false,
  "MaximumInputTokens": null,
  "StructuredOutputVerified": false,
  "VisionEnabled": false,
  "VisionDocumentationUrl": ""
}
```

Enable only after checking that exact model's API access, account billing/quotas, JSON support and modality/data terms. `MaximumInputTokens=null` means unknown; no universal 128k token budget or structured-output support is inferred anymore. `StructuredOutputVerified` and existing vision flags are operator-reviewed metadata, not live discovery. API/model names are never guessed from a marketing name.

Gemma is **not automatically a Gemini service**. Use a separately reviewed HTTPS OpenAI-compatible hosted deployment only when its operator documents that protocol and model identity; local HTTP/loopback deployment, Vertex/IAM, Gemma-specific automatic discovery and account eligibility checks remain unsupported in this increment. No claim that arbitrary Gemma deployments support vision, JSON mode or tools.

## Boundaries

Both `AiPlanService` and `JewelleryProposalService` use the protocol adapter. Explicit consent, existing model selection, typed schema parsing and local approval remain required. No provider can choose a target, grant approval or authorize code execution.

The AI named HTTP client disables redirects and automatic retries. The adapter bounds the complete response to 6 MiB (streamed byte count, not just Content-Length), JSON depth to 32, and extracted content to the call-specific character limit. The proposal path retains its single-pending request gate/45-second deadline; the plan request now has a 45-second network deadline. User cancellation propagates. No automatic paid retries or provider fallback.

One complete candidate is required. OpenAI truncation/refusal/tool-call finish states and Gemini blocked/safety/incomplete/function-call parts are refused rather than adopted as plans. Raw HTTP error bodies and JSON paths are not exposed in adapter errors. HTTP status categories including 401/403/429/5xx remain available through `HttpApiException`, without asserting quota, billing or free-tier eligibility. Endpoint validation forbids user-info/query/fragment and loopback URLs; it is not DNS/process attestation or a claim to prevent every private-network configuration.

Not implemented: streaming/tool-call round trips, arbitrary custom headers, file APIs, current remote model discovery, provider credential test/health dashboard, refreshed billing/free eligibility or live end-to-end geometry. Default-compatible transport is not full support for every provider feature.

## Official-source review, not live evidence

Reviewed pinned official source via GitHub on 2026-12-01:

- [Google python-genai README](https://github.com/googleapis/python-genai/blob/cbe29ec383215774d20d4aa3d48421eccb4aa7f7/README.md) and [models.py](https://github.com/googleapis/python-genai/blob/cbe29ec383215774d20d4aa3d48421eccb4aa7f7/google/genai/models.py): generateContent path, systemInstruction and inlineData mappings. The README calls generate_content legacy and recommends newer APIs for new integrations; this increment explicitly implements the compatible generateContent subset, not the newer API.
- [OpenAI .NET SDK README](https://github.com/openai/openai-dotnet/blob/eea51b8cb99a525765b478fe9ba4587a02197d60/README.md): dedicated supported client/API families. This does not validate account access or every current model's capabilities.

`ProviderProtocolChecks` uses production wire/HTTP code with a mock handler to test auth placement, both text envelopes, truncation/safety/malformed responses, 429 no-retry and cancellation. These fixtures are not live API calls. Native/provider opt-in verification needs separately authorized credentials and environment; no credential was requested or used here.


## Verification result

Source `7c6b157` passed [Windows run 48712451828](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48712451828):
production-linked mocked provider/library regressions, both desktop publishes, setup compilation,
shell startup/install/reinstall/uninstall and licensing-denial checks. This is not live provider,
streaming, Gemini image-account eligibility, Gemma deployment or native jewellery-library evidence.
No application secret or paid API request was used by these protocol fixtures.

## Phase 031–035: additional hosted protocols

The same consent, secret-store, deadline, response-size, typed-proposal and human approval boundaries now apply to the following **non-streaming subsets**. No entry is automatically enabled and no model name is inferred. Existing model selectors use explicitly configured IDs; a configured route is not live model discovery.

| WireProtocol | Supported route/input | Explicit limits |
| --- | --- | --- |
| `AnthropicMessages` | `https://api.anthropic.com/v1/messages`; separate system field, user text or locally validated inline PNG blocks; bounded `max_tokens` | Bearer authentication and `anthropic-version: 2026-10-21` match the reviewed SDK snapshot. Only `end_turn` text blocks adopted. Thinking, refusal, tool-use and incomplete output refuse; no beta tools enabled. |
| `DeepSeekChat` | `https://api.deepseek.com/v1/chat/completions` or `/chat/completions`; text-only compatible chat | Normal final content only. `reasoning_content` is not a CAD proposal and is never used as fallback when final content is absent. Separate reasoning-mode parameter controls remain unsupported. |
| `XaiChat` | `https://api.x.ai/v1/chat/completions`; compatible chat/text and existing reviewed inline-image input | Native xAI SDK/gRPC, Responses API, hosted tools and model-specific reasoning controls are not implemented by this compatible route. Model/modality qualification still required. |
| `OpenRouterChat` | `https://openrouter.ai/api/v1/chat/completions`; compatible chat | `PinnedProvider` is required. Request has one upstream order entry, `allow_fallbacks=false`, `require_parameters=true`, `data_collection=deny`, `zdr=true`. Unavailable compliant routing fails instead of relaxing privacy/routing. No model-fallback list or price-sort is sent. |
| `CloudflareWorkersAi` | `https://api.cloudflare.com/client/v4/accounts/<AccountId>/ai/run/<Model>`; text-generating run-model subset | `AccountId` must be the exact configured 32-hex account. Model path must match; token is in bearer header, not body/URL. Native messages/max_tokens body and success/result.response envelope only. Arbitrary image/audio/binary/task models are unsupported. |

`MaximumOutputTokens` is a requested output budget (default 4096, range 1–65536), **not** a verified model limit; native Claude/Workers AI bodies use it. Compatible chat routes retain provider-default output budgets. Do not enable unsupported budgets based only on this application's range. Cloudflare model envelopes may lack a completion/finish reason; receiving a response is not evidence of untruncated semantic completeness. Typed schema validation remains mandatory. Tool-call outputs from any route refuse rather than execute.

For OpenRouter, `PinnedProvider` is an operator-reviewed upstream slug, not a model name or invented ID. The route is pinned in the request; the application does not yet retrieve/display authenticated routing receipts or refreshed upstream metadata. ZDR/data-collection request constraints are not an independent legal/privacy certification. No price, free-tier, account balance, context limit, model availability or current capability is inferred from endpoint/model names.

### Reviewed official-source evidence

Pinned GitHub source inspected on 2026-12-01 (signature/schema documentation, not live tests):

- [Anthropic Python SDK README](https://github.com/anthropics/anthropic-sdk-python/blob/aa42e66e3bee28e1786f4dc652973fd5d3689765/README.md), [_client.py](https://github.com/anthropics/anthropic-sdk-python/blob/aa42e66e3bee28e1786f4dc652973fd5d3689765/src/anthropic/_client.py) and [_constants.py](https://github.com/anthropics/anthropic-sdk-python/blob/aa42e66e3bee28e1786f4dc652973fd5d3689765/src/anthropic/_constants.py): Messages request, bearer credential placement and pinned API version. Earlier `x-api-key` examples are not silently substituted for this reviewed snapshot. Model catalogue and live account acceptance remain unverified.
- [DeepSeek-V3 README](https://github.com/deepseek-ai/DeepSeek-V3/blob/9b4e9788e4a3a731f7567338ed15d3ec549ce03b/README.md): official compatible API offering. Exact current per-model reasoning/structured-output documentation still needs qualification; no particular model ID is enabled here.
- [xAI Python SDK README](https://github.com/xai-org/xai-sdk-python/blob/884ba42c74408c37eddcc8092e0299dbd8dd38ac/README.md): distinct chat/SDK capabilities, not a blanket claim that SDK-native features exist in a chat-compatible adapter. Current REST/model-specific qualification remains a gate.
- [OpenRouter SDK README](https://github.com/OpenRouterTeam/typescript-sdk/blob/e72960d825082e12588080aa61dc753cc93c7977/README.md) and [provider routing preferences](https://github.com/OpenRouterTeam/typescript-sdk/blob/e72960d825082e12588080aa61dc753cc93c7977/docs/models/providerpreferences.mdx): provider ordering/fallback/data-collection/ZDR controls. No catalogue response or price was fabricated.
- [Cloudflare AI resource](https://github.com/cloudflare/cloudflare-typescript/blob/a676afa514671711518f0d45421f65f9091d26a2/src/resources/ai/ai.ts): account/model run path, model-specific body, result.response/tool_calls shape. Account/token permission, deployment/region, model task compatibility and billing must be reviewed before enabling.

### Remaining exit gates

All five phases remain partial: streaming; structured tool-use round trips; complete usage/token/context/rate-limit metadata; real health diagnostics; refreshed model/capability catalogues; OpenRouter upstream/cost UI; model-specific Workers AI multimodal tasks and quota UI; opt-in live invalid-key/outage/normal/multimodal tests. Claude thinking-mode requests and DeepSeek reasoning controls are not enabled implicitly. Credentials stay in the existing DPAPI flow; no privileged account token is shipped. Live tests require separately authorized operator setup and are not performed by mock fixtures.

`HostedProviderChecks` exercises the production request and bounded HTTP response adapters with mocks for all five routes, Claude stop/tool/thinking handling, DeepSeek final-versus-reasoning content, Grok tool refusal, OpenRouter pin/privacy payload, Cloudflare account/result/error envelopes, official endpoint mismatches and 401/403/429/503 error-body redaction. Native CAD approval and safety gates are unchanged. Mock adapter checks are not provider health, account access, pricing or geometry evidence.

### Windows verification for this increment

Source `0a5b06c` passed [Windows run 48727264843](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48727264843). GitHub reports successful regression build/run, Customer/Owner publish, both Inno Setup installers, install/upgrade/uninstall checks and licensing-denial checks. Backend verification and release were skipped. Direct log archive retrieval was blocked by the sandbox network, so this statement is based on the authenticated GitHub run/step status, not a claimed locally inspected log. No live provider/native Rhino/streaming claim follows from this run.

## Follow-up pending-work integration

Generic plans now parse through `AiPlanJson` rather than permissive DTO numeric defaults. Every coordinate, operation field and dependency list is explicit; unknown document units refuse before upload and prompts identify actual supported document units. Duplicate envelope fields refuse for all protocols. Native bridge project now explicitly compiles both production protocol partials; ordinary Windows CI builds this SDK-only bridge without Rhino or provider requests. The native configuration dialog source offers all seven protocols with Cloudflare account and required OpenRouter upstream pin, and displays protocol/upstream alongside the endpoint. This corrects the prior native-primary UI's chat-only configuration limitation; actual Eto/native interaction remains unverified.

The native bridge's extra response handler still imposes a smaller 256,000-byte cap than the common adapter's 6 MiB cap. Smaller limits take precedence; exceeding either refuses rather than truncating. No streaming, usage/cost/discovery UI or live model qualification is implied by configuration support.

Verification: source **767a9a1**, Windows [48732797452](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48732797452) SUCCESS, including the newly explicit shared native AI bridge compilation, retained/new production-linked mocked regressions and standard desktop/installer checks. This bridge build has no Rhino SDK/runtime dependency and does not compile or interact with the Eto plugin UI. Protected full native composition compilation remains 403-blocked. Backend/release skipped; no live API request performed.

## Phase 036–040: HF, custom/local endpoints, registry/router and mesh jobs

### 036 — Hugging Face subset

`HuggingFaceChat` supports `https://router.huggingface.co/v1/chat/completions` and operator-managed HTTPS deployments under `*.endpoints.huggingface.cloud/v1/chat/completions`. Configure the real exact model/deployment identity and secure token reference. Router requests require an explicit `PinnedProvider` slug; the client sends `model:provider` per the reviewed SDK documentation instead of implicitly choosing an upstream. Dedicated deployments send the model without this suffix. This is not a guarantee about upstream-internal routing or a current provider/model availability claim. Do not put an already-suffixed ID in `Model` for the router.

The Customer **Review / refresh model metadata** button asks before any metadata connection. For HF, it fetches only the configured model's public `https://huggingface.co/api/models/<namespace>/<model>` metadata, bounded to 1 MiB/depth 24/20 seconds. It does not copy the inference credential to the Hub host. `pipeline_tag`, `cardData.license` and `gated` are untrusted observed tags, not automatic capability, GPU fit, licence clearance or commercial permission. Gated/private metadata can legitimately return 403. No weights are downloaded, environment installed, deployment provisioned or inference paid for by refresh. Hardware/task filtering, provider-mapping discovery, actual endpoint loading/cold-start diagnostics and live qualification remain open.

### 037 — Generic and local endpoint policy

- Existing `OpenAIChatCompletions` retains a full configurable completion URL and exact model ID. HTTPS is mandatory remotely. Exact `localhost`, `127.0.0.1` or `::1` chat can use HTTP/HTTPS only with explicit `AllowLoopbackHttp=true`; default is off. This means the installed Windows application's own loopback service, **not** the user's browser accessing a sandbox localhost URL. The application does not start a model server or waive model/hardware/licence prerequisites.
- `AuthenticationRequired=false` is permitted only for that explicitly opted-in loopback route. The credential-free path is connected through descriptor, Customer credential checks and both production AI service request paths; no dummy key is generated. Secure custom headers can still be required independently. Remote unauthenticated routes and literal private/link-local/multicast/unspecified addresses refuse. LAN inference is not enabled in this subset. DNS names/certificates are not network attestation; trusted operator configuration/OS egress policy is required to prevent DNS rebinding/private resolution.
- `HeaderSecretReferences` maps at most eight unique `X-` header names to **opaque OS-secret references**, never literal credential values. Authorization/host/cookie/content/transfer/protocol/correlation/forwarding/method-override/routing headers cannot be replaced. Custom headers are generic-chat-only, resolved after endpoint validation, bounded to 4096 UTF-8 bytes, rejected on control/invalid encoding, and byte arrays zeroed after use. Immutable managed strings cannot be guaranteed erased from memory.
- Opt-in compatible metadata refresh derives the same-origin `/models` route only from a configured generic URL ending `/chat/completions`. It sends GET with no prompt/image/body, configured credentials and no automatic retry. A bounded `{data:[{id:...}]}` response proves only catalogue/schema observation, not successful inference, health, capabilities, billing or access to each model. Other protocol discovery URLs are not guessed. Requests remain non-streaming with existing consent/deadline/no-redirect/no-retry boundaries.
- Windows DPAPI is still required for actual secret storage. No raw custom-header credential entry UI or LAN trust override is added; provision secret references through the existing secure-store boundary. Native primary UI now includes HF; advanced local/header settings remain deliberate operator configuration rather than permissive defaults.

### 038–039 — Reviewed registry and task routing

`AiModelRegistration` schema 1 carries exact provider/model/version/display identity, capability flags, nullable context size, unknown/free/paid cost status, nullable commercial permission, licence/source URLs and review/observation timestamps. Claims require dated sources; unknowns stay unknown. Metadata is operator-reviewed, not independently verified scientific/legal/account evidence. Registry capacity is 1000; per-provider configured `ReviewedModels` capacity is 100. Provider/model identities are case-sensitive and provider-scoped. Unsupported schemas, duplicate discovery IDs and oversized snapshots refuse before replacement.

`AiModelRegistry` supports registration/replacement, bounded discovery observations, catalogue-removal state, search, capability filters, favourites and per-task defaults. Automatic compatible discovery adds **unapproved, unknown-capability/context/cost/licence** entries; it does not modify provider configuration or silently populate the model selector. Registry/favourites/default state is currently in-memory; explicit reviewed models persist via application configuration. Durable registry-file history/migrations and full search/preferences UI remain open.

Configured reviewed additional models appear in `AiModelCatalog`; stale review labels are shown. Both actual plan/proposal paths resolve these models through the task router before reading credentials. Reviewed selections require current capability and catalogue/availability metadata (24-hour configured-path policy); source/context/vision/structured fields come from the review, never model-name guesses. The manually configured legacy primary remains explicit direct selection, **not** an automatically routed capability-qualified model; this preserves existing routes without fabricating metadata. Native bridge methods still restrict primary identity; additional-model native UI selection is not claimed.

`AiModelTaskRouter` handles vision/reasoning/planning/coding/text-to-3D/image-to-3D, stale/unknown/unavailable metadata, required capabilities, free-only and commercial-use filters, and an explicitly consented backup. Unknown price/licence never satisfies free/commercial-only requirements. A routing decision explains rejection/selection and is **not upload, paid retry, CAD execution or approval authority**. No automatic provider fallback or performance score/benchmark is invented. Full persistent routing-rule/editor/performance telemetry UI is pending.

### 040 — Async 3D-generation framework, not a fabricated provider

`IMeshGenerationAdapter` supplies explicit provider/model identity, submit/poll/cancel and reviewed result-host allowlists. `MeshGenerationCoordinator` is registered but **no real external generation adapter is enabled by default**; no undocumented universal job API is invented. Text prompts are bounded to 16000 characters; image jobs accept up to four existing locally validated/normalized PNG reference objects. Exact task/commercial capability review and upload consent are required before submission.

The coordinator provides a zero-queue concurrency gate, one submission without retries, bounded asynchronous polling (1000 polls, 1-second–15-minute caller timeout), cancellation, identity/state/progress checks and bounded best-effort remote cancellation. Late/orphaned jobs and billing cannot be assumed stopped if a provider ignores cancellation or submission fails before returning a job ID. Full durable resume/job history and per-provider quota/error schemas await concrete reviewed adapters.

Results download through **a separate no-logger, no-cookie, no-auth, no-correlation, no-redirect/no-retry HTTP client**. HTTPS/default-port/exact reviewed DNS host required; IP/loopback/credentials/fragments are rejected. Signed query strings are allowed for approved result hosts but are omitted from progress/provenance/errors. No inference headers are copied to result/CDN hosts. Bounded 16 MiB downloads feed a strict UTF-8 **untextured positive-index triangular OBJ subset** (250000 vertices/500000 faces, finite coordinates, existing indices, no repeated-index or zero-area triangles). External materials/links/scripts, arbitrary formats, normals/textures, negative indices and polygons refuse, not silently strip. These framework budgets are not product capacity/performance qualification.

A normalized candidate is written to an owned GUID temporary directory with source/normalized SHA-256, provider/model/version/job/time provenance and **units unknown**. Disposal cleans that owned candidate; disk/permission failures can prevent cleanup and must be reported rather than claimed erased. The framework never imports the candidate into Rhino, assigns millimetre scale, certifies watertightness/solid closure, editable jewellery semantics, strength/material, wearability or manufacturing fitness. GLB/STL/textured normalisation, concrete provider adapters, opt-in real jobs/interrupted-transfer acceptance and native consented-import integration remain open (provider-specific phases 041+ are not implemented implicitly).

### Official source review — connected batch of five repositories

Protocol documentation/schema review only; no upstream code or model weights copied, no commercial model rights inferred:

- [huggingface/huggingface_hub inference client](https://github.com/huggingface/huggingface_hub/blob/f8fbfe8c852dacaaeb731ddc329008c459b3ef80/src/huggingface_hub/inference/_client.py), [HF inference provider](https://github.com/huggingface/huggingface_hub/blob/f8fbfe8c852dacaaeb731ddc329008c459b3ef80/src/huggingface_hub/inference/_providers/hf_inference.py), and [Hub API/model metadata](https://github.com/huggingface/huggingface_hub/blob/f8fbfe8c852dacaaeb731ddc329008c459b3ef80/src/huggingface_hub/hf_api.py): dedicated base URLs/completion paths and metadata fields.
- [huggingface/huggingface.js inference README](https://github.com/huggingface/huggingface.js/blob/90a5d65372c763567a58b42a03777a98b429b118/packages/inference/README.md): current router endpoint/provider-suffixed model selection; chat routing documented separately from other inference tasks. No other-task support is inferred from chat compatibility.
- [ggml-org/llama.cpp server README](https://github.com/ggml-org/llama.cpp/blob/2fff9e6bad31c9f8aaa1473424705a5ee62fd831/tools/server/README.md): local compatible server, optional API keys and multimodal capability caveats. No local inference environment was installed/launched or model licence cleared.
- [vllm-project/vllm compatible server documentation](https://github.com/vllm-project/vllm/blob/a7d961e7eba26bb21a67a33eaa3b4acca3989d61/docs/serving/online_serving/openai_compatible_server.md): compatible API routes depend on task/chat templates; not every parameter or modality is universal. Initial old docs path lookup failed; current path reviewed at this pin.
- [openai/openai-python models resource](https://github.com/openai/openai-python/blob/cdf455a50c579c4a5ee279d627a138828e1db2b3/src/openai/resources/models.py): list resource shape/path; catalogue presence is not a current pricing/capability/commercial-use claim.

`ModelFrameworkChecks` uses production code for mocked HF routing/card/gating/statuses, custom-header policies/secrets, discovery/registry/task refusal, real local TCP loopback-compatible HTTP, synthetic async jobs/download/OBJ refusal/provenance/cleanup/cancellation. All metadata, licence strings and generated triangle fixtures are explicitly synthetic, not hosted/live/model-quality evidence. Full five phase exits remain open for the missing functionality/UI/legal/live/native acceptance listed here.

### Phase 036–040 verification state

- Initial Windows source `881c871` failed the explicit-interface-accessibility analyzer; access modifiers corrected without suppressing analyzers.
- Source `2b29c33`/`3b2ee6f` compiled shared bridge/regression harness but failed the synthetic metadata test because its mock provider was disabled. The fixture now explicitly opts in (`Enabled=true`); production disabled-provider refusal remains unchanged. Synthetic-only bounded CI annotations expose assertions when signed log archives cannot be fetched from this sandbox.
- Latest source `5202d26`: [Windows run 48743828838](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48743828838) was **IN PROGRESS at recording**, still at shared native AI bridge compilation after bounded waits. No green result/installer/native/live inference claim is made for this source. Earlier green runs do not certify these changes. Run `48743663745` covers the preceding `ff86758` source and was also pending.
- Offline inspector run `48742544279` SUCCESS for `881c871` is only offline inspector/static evidence, not C# or model framework acceptance. Local explicit project-link/XML/XAML, native-menu/configuration structural guards, primary-button theme contrast and tracker uniqueness checks passed.
- Current ordinary desktop service selections consume catalogue-removal observations from the shared registry before sending requests; native-primary bridge selection remains separately scoped. Text-returning task routes require both `Text` and their task capability. Reviewed additional model IDs whose protocols encode model identity in the URL (Gemini/Workers AI) still require a separately matching configured route; the client does not rewrite those endpoint identities automatically.
- Mock interrupted transfers and HTTP redirects now exercise fail-closed generation downloads and error redaction; actual network/service/native acceptance remains unrun until the current suite/opt-in environment provides evidence. All five exit gates stay open.

### Superseding compiled/regression evidence for pending-work closure

Source **106d86d**, [Windows 48752590195](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48752590195), **SUCCESS**. GitHub job/step results confirm shared net8 AI bridge compilation, all retained startup checks (including model-framework/readiness/OBJ/STL/document/project-context cases), actual WPF PNG decoder/re-encoder/thumbnail fixtures, both desktop publishes, two setup EXEs, installation/upgrade/uninstall and licensing-denial checks. This supersedes earlier pending/unrun labels for those compiled/synthetic checks only. No local SDK execution, real model/provider calls, GPU benchmark, interactive accessibility, licensed Rhino compile/load/four-view or phase-wide acceptance claimed. Backend verification/release skipped. Follow-up eac61f5 adds independent Customer compilation; Windows 48753166580 still pending at recording.
