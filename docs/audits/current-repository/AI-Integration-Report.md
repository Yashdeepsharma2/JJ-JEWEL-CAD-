# Actual AI integration status

Snapshot `ff227c1`. No API request or authentication handshake was executed. No provider secrets were read, requested or placed in this report.

| Check | Actual source/configuration evidence | Status / actual execution |
|---|---|---|
| Configured providers | Checked-in `src/Desktop/JJ.JewelCad.Customer/appsettings.json`: `AiProviders.Providers` is empty | NOT IMPLEMENTED for a usable checked-in provider configuration; external overrides/secure runtime state uninspected. This does not mean the adapter code is absent. |
| Provider adapter | `src/AI/JJ.JewelCad.AI/AiPlanService.cs`, registered by AiServiceCollectionExtensions | IMPLEMENTED BUT NOT RUNTIME VERIFIED; real HTTP chat-style JSON implementation, not a canned plan, but no service contact verified |
| Connectivity | HTTPS endpoint/configuration validation and shared HTTP client | BLOCKED BY EXTERNAL DEPENDENCY: no selected authorized endpoint/credential/live runtime; no request sent |
| Authentication | AiPlanService reads ISecretStore, uses Bearer header, clears key bytes; Windows security project provides storage infrastructure | IMPLEMENTED BUT NOT RUNTIME VERIFIED; actual provider acceptance/expired key/error behavior unexecuted |
| Model selection | `AiModelCatalog.cs` returns one configured model per enabled provider; desktop selection binds provider/model | IMPLEMENTED BUT NOT RUNTIME VERIFIED; hardcoded capability/context claims are not remote discovery |
| Text | Consent, prompt bounds, active document/identity and selected provider checks in CustomerMainViewModel.CreatePlanAsync | IMPLEMENTED BUT NOT RUNTIME VERIFIED |
| Image input | AiPlanRequest has no image field; desktop attachment allow-list `.txt/.md/.csv` | NOT IMPLEMENTED in the current provider-to-plan route; no vision request or geometry reconstruction verified |
| Structured response | AiPlanService parses bounded JSON steps and ToDomainStep restricts kinds to CreatePoint/CreateSphere | IMPLEMENTED BUT NOT RUNTIME VERIFIED for primitive planning only |
| Jewellery specification | No unified rich jewellery specification in this generic planner; DesignPlanStep wraps primitive GeometryOperation | NOT IMPLEMENTED for end-to-end AI jewellery intent; dedicated parameter models/studios exist separately |
| Plan validation | `DesignPlanValidationService.GetExecutionOrder`, bounded domain values, dependency existence/cycle checks | IMPLEMENTED BUT NOT RUNTIME VERIFIED; unit suites unexecuted |
| User approval | WPF PlanReview, ApprovalConfirmed, user confirmation, revision recheck, one-attempt state; DesignPlanService step approvals | IMPLEMENTED BUT NOT RUNTIME VERIFIED; UI cannot currently be assumed launchable |
| Host execution | DesignPlanService -> IGeometryOperationService -> NamedPipeRhinoClient -> Rhino dispatcher | IMPLEMENTED BUT NOT RUNTIME VERIFIED; no live text-to-Rhino execution |
| Jewellery create/edit via AI | Dedicated ring/setting/etc services are not exposed through the primitive provider schema | NOT IMPLEMENTED as a unified text/image jewellery-generation/edit route |
| Error/cancel | Request CancellationToken, HTTP bounds/timeouts, malformed response handling, UI command failure/cancel and best-effort audit outcomes | IMPLEMENTED BUT NOT RUNTIME VERIFIED; no provider/network/host cancel run |
| Conversation persistence | InMemoryAiConversationService, bounded retained messages | SOURCE CODE ONLY; no persistent AI history or full conversational jewellery compiler |

**Configured vs implemented distinction:** the adapter performs real HTTP code and strict conversion; it is not proof of any configured provider service working. Conversely, an empty provider list is honest unconfigured state, not a fake integration. Supabase is an account/storage/backend adapter, not an AI provider. No named vendor integration should be advertised from a generic chat-style endpoint alone.

## Existing plan tests, all unexecuted

- `tests/JJ.JewelCad.Application.Tests/DesignPlanServiceTests.cs`:
  - `ExecuteApprovedAsync_RejectsAStaleDocumentBeforeCallingRhino`
  - `ExecuteApprovedAsync_UsesChainedRevisionsAndUniqueOneTimeApprovalIds`
- `tests/JJ.JewelCad.Application.Tests/DesignPlanValidationServiceTests.cs`: dependency ordering/validation source; exact declared method names in Inventory.json.
- `tests/JJ.JewelCad.Domain.Tests/GeometryOperationTests.cs`: primitive input bounds, not jewellery generation or a provider test.

No dedicated live-provider/vision/end-to-end Rhino test evidence exists in this audit. These test doubles/unit declarations do not prove a provider or Rhino connection.

## Priority implementation path

Preserve the consent/secret/typed-operation protections. Add a versioned jewellery specification and validated compiler into existing ring/stone/setting engines, rather than expanding provider output into unrestricted scripts. First prove a single approved ring plus gemstone/setting creation and scoped prompt edit in genuine Rhino. Add image understanding with explicit unknown dimensions/assumptions and the same compiler. Then prove document/selection/parameter synchronization, disconnect/reconnect and actual render/export outputs.
