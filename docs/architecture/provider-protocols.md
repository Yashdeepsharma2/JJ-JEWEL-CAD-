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
