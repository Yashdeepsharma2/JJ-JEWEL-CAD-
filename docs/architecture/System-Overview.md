# System Overview

**Phase status:** Request-specific Phase 01 is In Progress with external verification pending; Phases 02–06 remain in progress (Phases 04, 05, and 06 are separately authorized). The user explicitly overrides the earlier gates to authorize Phase 03 customer UI work, Phase 04 Rhino integration, Phase 05 jewellery domain/ring band work, and Phase 06 advanced ring designing/ring creation tools work while earlier phases are reviewed concurrently. Phase 07 is not authorized. Current source is not verified by a product build or runtime check; this Debian sandbox lacks the .NET/Windows/Rhino toolchain.

## Products and responsibilities

| Component | Target | Responsibility | Boundary |
|---|---|---|---|
| `JJ-JEWEL-CAD.exe` | WPF `net10.0-windows` | Customer sign-in, settings, explicit AI consent, typed plan preview/approval, Rhino companion controls | Separate customer process; no RhinoCommon reference or viewport simulation |
| `JJ-JEWEL-OWNER.exe` | WPF `net10.0-windows` | Owner sign-in and licensing administration requests | Separate process; owner role and privileged writes must be checked by server-side Edge Functions |
| `JJ.JewelCad.RhinoPlugin.rhp` | RhinoCommon `net8.0` | Rhino 8 lifecycle, versioned/current-user named pipe, document/object/selection/change operations, typed point/sphere/line geometry, typed create/regenerate/inspect ring-band operations (genuine revolved ring solid) | Real Rhino document authority; no WPF, Supabase or AI provider client; source not runtime-verified |
| Domain/contracts/application | `netstandard2.0` | Validated values, use-case ports, plan dependency validation, versioned IPC DTOs | Framework-neutral; RhinoCommon-free |
| Infrastructure | `net10.0` | Configuration, validated options, HTTP, redacted logs, settings migration, local files/audit, Rhino pipe client | No privileged credentials or RhinoCommon |
| Windows security | `net10.0-windows` | CurrentUser DPAPI secret and auth-token storage, per-application data isolation | Never writes plaintext secrets to settings or logs |
| Supabase adapters | `net10.0` | Auth, PostgREST, object storage and Edge Function HTTP clients using public key + user JWT | RLS and server functions remain authorization boundaries |
| AI and licensing | `net10.0` | Consent-gated typed-plan provider flow, catalog, conversations and signed entitlement verification | Never executes generated code or signs entitlements locally |

The user explicitly selected WPF `.NET 10` and Rhino 8 plugin `.NET 8`, accepting the .NET 8 support-lifecycle risk. The targets are not compatibility evidence. The Supabase development project has not received migrations, RLS policies, Storage configuration, Edge Functions, or secrets from this work.

## Runtime shape

- The customer and owner WPF applications create independent `IHost` instances, configuration roots, service providers, token stores, settings directories, audit directories, and log directories.
- Customer and Rhino communicate through a bounded, versioned, same-user named pipe. The plugin marshals RhinoCommon work to Rhino's UI/document thread, checks deadlines and document revisions, and permits only its small allow-list.
- AI provider data leaves the customer process only after explicit user consent. Responses are parsed as bounded typed plans; a separate review/approval step is required before Rhino mutation.
- Supabase desktop clients send only a public project key and signed-in user's access token. The owner app sends its user JWT to narrowly scoped Edge Functions; server-side role checks are mandatory.

## Trust and privacy rules

- Domain/application code remains free of WPF and RhinoCommon types.
- Provider output, CAD metadata, files, IPC frames and HTTP payloads are untrusted. Validate size, enum, coordinates, identifiers, operation kind, correlation, deadline and document revision.
- Only current-user DPAPI protects local provider credentials and authentication tokens. Customer and owner token stores are separated by application directory.
- Logs redact structured credential/design fields and omit bodies. Prompts, CAD geometry, authorization values, API keys, refresh tokens, service-role keys and signing private keys must not be logged or committed.
- Owner authorization, entitlement signing, RLS and Storage policies are server responsibilities. Desktop checks are not authorization boundaries.
- Rhino owns all actual geometry and viewport state. The customer app never fabricates a CAD viewport.

## Implementation limits and verification status

The solution, project files, customer/owner UI sources, infrastructure adapters, test sources and RhinoCommon plugin project are present. The current Rhino geometry allow-list includes point, sphere, and line creation; the typed IPC bridge also exposes document snapshots/lists, object summaries/inspection, selection, and a bounded change feed. Phase 05 adds protocol minor 2 typed `jewellery.operation.execute` requests and a ring band studio; the create/regenerate path revolves a validated cross-section into a closed Rhino Brep, stages replacement to preserve the last valid solid on failure, and persists versioned parameters inside the managed component. Phase 06 adds protocol minor 3 typed `ringdesign.operation.execute` requests, a 10-style advanced ring design domain model with deterministic stone collision/clearance feasibility, a genuine advanced-ring geometry engine (lofted band, revolved head, Boolean union), guarded staged replacement, a local ring design template library, and an advanced ring design workspace. These are source implementations only, not verified runtime features or a complete jewellery modelling toolset. AI requires configured provider metadata and a DPAPI-stored provider credential. Backend functionality requires deployed Supabase schema/policies/functions. RhinoCommon references require a Rhino 8 installation.

The current Phase 03 customer UI work includes MVVM panel/navigation, searchable tools with honest disabled states, theme and layout persistence, a session-only typed-plan workflow, consented text attachments, cancellation, and explicit approval. Request-specific Phase 04 Rhino IPC/client/plugin source, Phase 05 jewellery domain/ring band source, and Phase 06 advanced ring design source are separately authorized and in progress. No product build, C# test, WPF launch, or Rhino runtime integration has been verified. Phase 01 is In Progress with external verification pending; Phases 02–06 remain in progress. These authorizations do not complete earlier phases or authorize Phase 07.
