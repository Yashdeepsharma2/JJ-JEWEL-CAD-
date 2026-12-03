# Shared domain and contract catalog

**Status:** Provisional PDF-plan P004 design pre-work; not an approved or released product contract. The user separately authorized request-specific Phase 04 IPC work and request-specific Phase 05 jewellery-domain/ring-band work; those authorizations do not advance, complete, or waive the PDF-plan P003/P004 gates or any PDF-plan phase.
**Phase gate:** The PDF-derived plan retains its P003/P004 gates. Separately, the user authorized Phase 02 source implementation despite the project-foundation gate; this does not complete or advance the PDF-plan phases.
**Scope:** Tasks P004-T01 through P004-T09. C# domain/contract types and serializer paths have since been authored in the current branch, but their build, conformance to these draft schemas, and runtime compatibility remain unverified.

This catalog defines proposed cross-boundary concepts. The current source includes C# Domain/Contracts projects and a versioned JSON IPC envelope. The implemented typed protocol is broader than these draft schemas: Phase 04 source implements document snapshot/list, object list/inspection, selection, a bounded change feed, and point/sphere/line geometry operations over protocol minor 1; request-specific Phase 05 source adds protocol minor 2 with typed `jewellery.operation.execute` create/regenerate/inspect ring-band operations; request-specific Phase 06 source adds protocol minor 3 with typed `ringdesign.operation.execute` create/regenerate/inspect advanced ring design operations; request-specific Phase 07 source adds protocol minor 4 with typed `gemstone.operation.execute` create/regenerate/inspect gemstone operations that also report a measured solid volume and a density-based carat estimate. These implemented operations are not represented in `ipc-operations.schema.json` (which still defines only `document.snapshot.get`), are not claimed to conform completely to the schemas or design decisions below, and remain build- and runtime-unverified. It keeps RhinoCommon types, WPF view models, provider SDK types, Supabase-generated types, and secrets out of shared public contracts. Draft schemas are in [`domain-contracts.schema.json`](domain-contracts.schema.json), the base wire envelope in [`ipc-envelope.schema.json`](ipc-envelope.schema.json), and the narrow IPC operation request/result slice in [`ipc-operations.schema.json`](ipc-operations.schema.json); deterministic synthetic fixtures are under `examples/`. The schemas remain drafts until product/security review, C# conformance tests, and real Windows/Rhino verification.

## Contract boundaries

- Shared contracts describe stable values exchanged between the customer app, Rhino plugin, trusted backend, and provider adapters. Each boundary may use a private adapter/DTO where its vendor or runtime requires one.
- Domain concepts must not depend on `RhinoCommon`, WPF, Supabase client classes, AI SDK classes, Windows handles, or serialization-specific runtime types.
- Wire data is UTF-8 JSON with explicit units, timestamps, versions, and stable string codes. Do not serialize CLR type names, exceptions, raw object graphs, delegates, or arbitrary executable code.
- Every input is untrusted. Enforce size/depth limits and validate operation-specific payloads at the receiving boundary before use.
- Security decisions are made by trusted code, not client-supplied roles, capabilities, approval flags, or timestamps.

## P004-T01 — Core values, results, and errors

| Concept | Draft rule |
|---|---|
| IDs | Use opaque UUIDs represented as lower-case canonical strings on the wire. Keep separate IDs for app entities, IPC messages, and Rhino document/object references; do not use display names as keys. |
| Timestamps | Use UTC RFC 3339 / ISO 8601 timestamps with a trailing `Z`; C# adapters should use `DateTimeOffset`. Local time is presentation-only. |
| Revisions | Treat document revisions as opaque concurrency tokens, not timestamps or incrementing client counters. A revision is valid only in the document scope that issued it. |
| Results | Use an explicit success/error union. A success carries a result value; an error carries a stable code and safe message. Do not serialize exceptions or stack traces. |
| Errors | Stable machine-readable code, category, retryable flag, optional correlation ID, and bounded redacted details. Categories distinguish validation, authorization, conflict, not-found, dependency, rate-limit, timeout, cancellation, unsupported-version, and internal failures. |
| Correlation | Carry a correlation ID through app, IPC, provider, and backend calls; it is for tracing, not authentication. Redact credentials and customer design data from diagnostics by default. |

The current source uses plain C# classes and `System.Text.Json` for a subset of domain/IPC values. This draft does not approve that implementation as the complete released contract: exact representations, serialization compatibility, and schema conformance remain unverified. Error codes are strings so new codes can be handled without depending on CLR enum ordinals.

## P004-T02 — Domain entities

| Entity | Draft fields / invariants |
|---|---|
| User profile | Opaque user ID, display preferences if needed, and a profile timestamp. Do not include access tokens, service keys, password material, or client-authoritative privilege claims. Server authorization remains authoritative. |
| Project | Project ID, owner user ID, bounded display name, created/updated UTC timestamps, and optional active document ID. A project does not contain the CAD file bytes by default. |
| Document reference | App document ID, project ID, Rhino document UUID as a plain value, opaque revision, normalized unit system, absolute tolerance, and last-synced timestamp. It is metadata about a real Rhino document, not a replacement document model. |
| Device | Opaque device ID, owning user ID, user-provided label, lifecycle status, activation/last-seen times. Never expose a raw hardware fingerprint or signed licence secret in a general domain DTO. |

Entity fields that require product-owner, privacy, licensing, or backend decisions remain optional/omitted until approved. A profile role or local activation record never grants an owner permission by itself.

## P004-T03 — Geometry and document metadata DTOs

Geometry summaries are descriptive, bounded metadata only. They do not transfer geometry authority out of Rhino.

- Use stable string identifiers for geometry kinds (proposed vocabulary: `brep`, `mesh`, `curve`, `surface`, `subd`, `point`, `text`, `instance`, `unknown`). Unknown kinds must be preserved as `unknown` with a safe extension value or rejected where an operation requires a specific kind.
- Represent bounds as three finite coordinates per minimum/maximum point plus an explicit unit system. Never rely on UI locale or implicit Rhino document units.
- Include only the object IDs, revision, layer/name metadata, and counts needed for the caller's task. Do not embed `RhinoObject`, `Brep`, `Mesh`, `Guid` CLR types, viewport handles, or raw geometry blobs in the shared DTO.
- Custom unit systems must include a positive scale-to-millimetres and an explicit symbol. Tolerance must be finite and non-negative; its unit must match the document.
- Object counts, labels, layer paths, and coordinate arrays must have configured bounds before serialization; the numeric limits remain a Phase 01/host qualification decision.

## P004-T04 — AI provider, model, and capability contracts

- Provider IDs are stable slugs; model IDs are the exact provider-issued IDs and are not inferred from display names.
- A capability is a typed string (for example text, vision, structured output, tool calling, image-to-3D, or text-to-3D) with an evidence state, verification timestamp, and source reference.
- “Unknown”, “not configured”, “verified”, and “disabled” are distinct states. A capability is not available merely because a provider or model name exists in the UI.
- Keep model discovery metadata separate from credentials, pricing promises, quotas, privacy terms, and runtime SDK classes. Those facts require dated provider verification and owner/customer configuration.
- Provider selection and fallback policy are user-visible. No contract instructs a silent switch to a different or paid provider.

## P004-T05 — Plans, steps, executions, and validation

- A plan is tied to a project, a document ID, and the document revision against which it was authored. If the document changes, the plan becomes stale until reconciled.
- Each plan step has a stable step ID, an allow-listed operation/tool ID, JSON parameters, dependencies, preconditions, postconditions, risk, approval requirement, and expected affected-object IDs where known.
- Model output never supplies an executable assembly, C#/Python/RhinoScript source, arbitrary command-line text, or unrestricted tool name. The receiving registry resolves a typed operation and validates its parameters.
- Plan-step tool IDs and IPC request operation IDs are separate namespaces. The draft IPC operation schema below does not define or authorize the future Rhino tool registry for plan execution.
- Steps progress through explicit states (proposed, awaiting approval, approved, running, succeeded, failed, cancelled, or stale). Only a trusted app approval tied to the current plan/document revision may authorize execution.
- Execution results identify the step, outcome, affected object IDs, structured validation findings, cancellation/recovery state, and a safe error code. Destructive actions require fresh confirmation and an undo/checkpoint strategy.
- Validation findings carry rule ID, severity, status, measured value/unit where applicable, and explanation. A warning is not a manufacturing certification.

## P004-T06 — Licensing, activation, and entitlement contracts

- Separate product plan definitions, licence activation state, device binding state, and signed offline entitlement claims; do not conflate them into a client-authoritative `isLicensed` boolean.
- Entitlement claims may include issuer, subject/user ID, device ID, plan/features, issued/not-before/expiry times, and key identifier. The signing algorithm and token format remain undecided until security review.
- A client carries only the public verification material required by the approved scheme. Signing private keys, service-role keys, raw licence keys, and owner secrets remain server-side or in approved secret storage.
- Offline validity is bounded by signed claims; a disconnected client cannot learn a remote revocation until it reconnects. Expiry and clock-rollback policy remains an open decision.
- Do not include raw hardware fingerprint components in shared contracts, logs, or support exports.

## P004-T07 — Versioned IPC envelope

The proposed envelope is defined in [`ipc-envelope.schema.json`](ipc-envelope.schema.json). It separates `kind`, protocol major/minor, message/correlation/session IDs, UTC send time, operation/event name, and a typed JSON payload. Requests and responses are paired by message ID; events do not imply a request. A hello exchange negotiates supported protocol ranges before normal operations. The offline validator rejects a synthetic range where `minMinor > maxMinor`, but runtime code must enforce that condition and select the highest mutually supported version; neither the schema nor this fixture check implements negotiation.

A session ID and correlation ID are not credentials. Authenticate the local channel with the reviewed OS mechanism (proposed named-pipe ACL and peer validation); never send bearer tokens, API keys, private keys, or licence secrets in the generic envelope. Operation-specific schemas and payload/resource limits are mandatory before a message can reach Rhino or a privileged backend action.

The separate [`ipc-operations.schema.json`](ipc-operations.schema.json) is a deliberately narrow, deny-by-default request/result slice. It currently defines only `document.snapshot.get`: the request requires `documentId` and `expectedRevision` with no extra payload properties, and the success-result projection reuses [`DocumentMetadata`](domain-contracts.schema.json). The proposed behavior is read-only and returns bounded metadata for the requested revision—not CAD file bytes or raw geometry. The schema does not authorize the caller, prove the revision is current, or implement dispatch. Because the generic response envelope has no operation field, the receiving code must correlate `inReplyTo` to a pending request and apply that request's result schema; the base envelope does not automatically do this. The offline validator checks that `inReplyTo`, correlation ID, session ID, and protocol match the request, plus result document ID and revision agreement; this one-operation slice is not a complete production allow-list or runtime validator.

The current branch has a bounded named-pipe transport for a small Rhino operation subset, but it does not implement this draft's full handshake/session model, heartbeat, or full operation registry. Windows ACL behavior, message-size/timeout/cancellation behavior, schema conformance, and Rhino dispatch still require authorized host verification.

## P004-T08 — Versioning and compatibility rules

- Version the IPC protocol independently from REST/backend API versions and persisted domain schema versions.
- The v1 schemas use closed object shapes to catch misspellings. Within a major version, new optional data must use an existing namespaced `extensions` bag; closed nested shapes without such a bag require a coordinated schema upgrade. Breaking changes, changed units/meaning, or incompatible state-machine transitions require a major version.
- Negotiate a mutually supported major/minor range before normal IPC. Reject an unknown major, unknown operation, unknown tool ID, malformed message, or incompatible required capability; never guess how to execute it.
- Ignore only unknown optional extension fields whose semantics are explicitly ignorable. Required security/approval fields and unknown enum-like values on security-sensitive operations fail closed.
- Keep golden request/response fixtures for every released major version. Deprecate fields with an announced overlap period and migration note; never silently reinterpret old data.
- Version labels in this file and schema are proposals, not a released compatibility guarantee. As implemented in source (not yet built or runtime-verified), protocol minor 2 is the first minor that exposes the typed `jewellery.operation.execute` operation; minor 1 peers are refused for that operation, and pre-minor-2 requests receive `ipc.feature.unavailable`. Protocol minor 3 is the first minor that exposes typed `ringdesign.operation.execute` operations; pre-minor-3 ring design requests receive `ipc.feature.unavailable`. Protocol minor 4 is the first minor that exposes typed `gemstone.operation.execute` operations; pre-minor-4 gemstone requests receive `ipc.feature.unavailable` (the envelope advertises minor 4 while jewellery operations still negotiate at minor 2 and ring design at minor 3). Neither the draft envelope schema nor its fixtures encode this negotiation rule — it is enforced only by the C# endpoints — so any schema-based conformance check here would pass payloads the runtime rejects.

## P004-T09 — Validation and test plan

The domain, IPC envelope, and IPC operation JSON Schemas are draft shape checks; they do not replace typed C# validation or security tests. Files under `examples/` are synthetic schema fixtures only; they do not claim that any IPC operation has been implemented. When optional `python-jsonschema` is available, the validator checks the existing request and success-response projections against the one-operation schema and rejects unknown operation IDs, unexpected request/result fields, a missing expected revision, and malformed metadata results. Before release, add:

1. C# serialization/deserialization round-trip tests for each public contract using the chosen production serializer and target frameworks.
2. Golden fixtures for requests, success/error responses, events, handshake, all domain entities, AI plans, and entitlement claims.
3. Negative tests for missing/unknown required fields, unknown operation/tool, invalid UUID/time/unit, unsupported protocol major, stale document revision, oversized/deep payloads, and malformed JSON.
4. Compatibility tests proving an older reader handles permitted additive fields and rejects incompatible major/security changes.
5. Redaction tests proving API credentials, licence keys, signing material, customer CAD bytes, and exception internals do not leak into errors or logs.
6. Real Windows named-pipe identity/ACL and real Rhino document/plugin integration tests on the qualified host.

The local Python validator also exercises draft cross-field consistency expectations that JSON Schema cannot express directly: creation/update and device timestamp order, matching document/bounds units and ordered bounds, unique provider/model capabilities, plan step identity and acyclic in-plan dependencies, approval/document revision agreement, unique execution step IDs and execution chronology, entitlement time order, `minMinor <= maxMinor` for each advertised protocol range, and request/response correlation plus snapshot document/revision agreement. These checks use synthetic fixtures and deliberately schema-valid counterexamples; they are design-time assertions, not an exhaustive domain validator or product runtime enforcement. The schema directly requires `finishedAt` for terminal executions and forbids it for `running` executions.

C# serializer/IPC source exists, but no build or contract-conformance test has run for the current implementation. No live Windows IPC, RhinoCommon, backend-policy, or provider integration result is claimed.
