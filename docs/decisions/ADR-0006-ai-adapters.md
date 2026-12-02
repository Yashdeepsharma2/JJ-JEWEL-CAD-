# ADR-0006 — AI provider adapters and typed tool orchestration

- **Status:** Catalog and consent-gated plan source authored; live provider integration and verification pending
- **Date:** 2026-12-01
- **Decision owners:** Engineering, product owner, privacy/security reviewers

## Context

The product must support multiple AI providers, individual model selection by task, capability discovery, and 3D-generation candidates. Provider APIs, model names, licences, pricing, quotas, and data policies change. Provider output is untrusted and must not execute arbitrary code or geometry commands. Current source includes a generic configured chat-completions plan adapter, a model catalog, consent gating, and typed plan validation; it does not constitute verification of any named provider/model or live service.

## Decision

Use a provider-neutral set of C# interfaces/contracts with one adapter per provider/protocol family. Adapters use `HttpClient` and current documented REST/SSE or equivalent APIs; they normalize streaming, cancellation, usage, quota, refusal, and errors without erasing provider attribution. A model registry stores provider ID, model ID, supported modality/tool capabilities, source URL, verification timestamp, licence/price/quota evidence when known, and stale/disabled state.

The application assigns models by task capability (vision, reasoning/planning, coding/tool selection, 3D generation) and user selection. Primary/backup routing is opt-in and visible; no silent provider substitution or paid call occurs. All model output passes a schema/policy validator. Geometry changes are made only by an explicit editable plan and typed, allow-listed Rhino tool calls; raw generated C#/Python/RhinoScript is never executed.

Provider secrets are fetched from the OS-backed secret store at request time, redacted from diagnostics, and never checked into source or sent to another provider. User design data is sent only after the consent flow in the Phase 01 baseline.

## Alternatives considered

1. **One SDK/one provider embedded in ViewModels:** rejected because it couples UI to provider APIs, duplicates error handling, and makes model choice opaque.
2. **Hard-coded model names with no refresh/evidence:** rejected because names/capabilities/terms can become stale and produce false support claims.
3. **Unrestricted model-authored Rhino scripts:** rejected as an unacceptable execution boundary.
4. **Provider adapter plus capability registry and typed tool layer:** selected as the testable, auditable boundary.

## Rationale

The interface makes provider implementations replaceable, while per-provider adapters preserve API differences and provenance. Capability checks and explicit approval reduce modality errors, hidden costs, and prompt-injection impact.

## Consequences and risks

- Every provider requires ongoing documentation, licence, quota, data-retention, and compatibility review.
- Streaming formats and tool-call schemas differ; common interfaces must not discard provider-specific details needed for safety.
- Local/self-hosted models require endpoint validation and an explicit local-network policy.
- 3D generation does not imply watertight/manufacturing-ready geometry; output is tagged with provenance and review warnings.

## Migration path

The initial adapter interface, typed plan path, model catalog, and consent gate now exist in source. Keep named provider/model enablement disabled unless the owner supplies configuration and current official API, licence, cost/quota, and privacy evidence. Add provider-specific adapters only after that review; do not present the generic endpoint shape as verified support for a provider.

## Verification still required

For each provider configured by an owner/customer, verify current official API documentation, model catalogue/capabilities, commercial licence, cost/quota, retention/training terms, and an explicitly authorized live test. No provider credential or live-call evidence is present in this work, and no named provider/model capability is claimed as verified.
