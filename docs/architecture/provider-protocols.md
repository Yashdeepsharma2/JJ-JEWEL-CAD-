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
