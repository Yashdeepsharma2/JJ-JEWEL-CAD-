# JJ-JEWEL-CAD System Architecture

**Architecture status:** Request-specific Phase 01 is In Progress with external verification pending; Phases 02 and 03 remain in progress. The user separately authorized request-specific Phase 04 Rhino IPC integration. Current static-check results are recorded in `docs/development/Phase-04-Report.md`; product build/test/runtime checks are blocked because this Debian sandbox has no .NET SDK, Windows/WPF host, Rhino 8, or RhinoCommon.

## Product and process boundaries

| Project/process | Target | Responsibility | Must not own |
|---|---|---|---|
| `JJ.JewelCad.Customer.App` → `JJ-JEWEL-CAD.exe` | `net10.0-windows`, WPF | Customer workspace, settings, AI plans, approvals, project metadata, and Rhino companion controls | CAD viewport/geometry authority, server secrets, service-role key |
| `JJ.JewelCad.Owner.App` → `JJ-JEWEL-OWNER.exe` | `net10.0-windows`, WPF | Separate owner workflows for customer/device/license administration through authenticated server functions | Service-role key, signing private key, direct privileged database access |
| `JJ.JewelCad.RhinoPlugin` | `net8.0`, Rhino 8 host | Genuine RhinoCommon plugin lifecycle, commands, document access, and typed geometry tools | WPF UI, provider calls, Supabase credentials, independent CAD kernel |
| `JJ.JewelCad.Domain` | `netstandard2.0` | UI- and CAD-independent entities, value objects, validation and domain rules | WPF, RhinoCommon, HTTP, Supabase SDKs |
| `JJ.JewelCad.Contracts` | `netstandard2.0` | Versioned plain-value API/IPC contracts and error envelopes | Runtime/client implementations |
| `JJ.JewelCad.Application` | `netstandard2.0` | Use-case ports and orchestration boundaries | Framework, UI and vendor SDK dependencies |
| `JJ.JewelCad.Infrastructure` | `net10.0` | Configuration, HTTP pipeline, redacted diagnostics, settings persistence and composition for desktop applications | RhinoCommon, privileged credentials |
| `JJ.JewelCad.Security.Windows` | `net10.0-windows` | Current-user DPAPI secret persistence and token storage | Cross-platform assumptions or plaintext fallback |
| `JJ.JewelCad.Supabase` | `net10.0` | User-JWT REST adapters for Auth, PostgREST, Storage and Edge Functions | Service-role key or client-side privileged operations |
| `JJ.JewelCad.AI` | `net10.0` | Consent-gated provider calls, model catalogue and typed design-plan orchestration | Arbitrary model-generated code execution |
| `JJ.JewelCad.Licensing` | `net10.0` | Client-side activation/status/entitlement contracts and server-function client | Signing key or client-authoritative license grants |

The user selected .NET 10 for the WPF applications and accepted the .NET 8 end-of-support lifecycle risk for a Rhino 8 plugin targeting McNeel's current `net8.0` guidance. This is a user-approved implementation choice, **not** evidence of a compatible build or Rhino load. `docs/decisions/ADR-0002-dotnet-rhinocommon-target.md` records the choice and remaining validation status.

## Context diagram

```mermaid
flowchart LR
  Designer[Jewellery designer] --> Customer[Customer WPF app · .NET 10]
  Owner[Product owner] --> OwnerApp[Owner WPF app · .NET 10]
  Customer <-->|Versioned, same-user local IPC| Plugin[RhinoCommon plugin · .NET 8]
  Plugin --> Rhino[Rhino 8 document and viewport]
  Customer --> AppCore[Domain + application use cases]
  AppCore --> AI[Consent-gated AI orchestration]
  AI --> Providers[Configured HTTPS AI providers]
  AppCore --> Supabase[Supabase REST adapters]
  Supabase --> Auth[Supabase Auth + user JWT]
  Supabase --> RLS[(Postgres and Storage · RLS)]
  OwnerApp --> Functions[Authenticated Edge Functions]
  Functions --> RLS
  Functions --> Secrets[Server-only service/signing secrets]
```

## Runtime startup and composition roots

- The customer and owner WPF executables each build an independent `IHost`, configuration root, logging pipeline, and `IServiceProvider`. They share libraries and registration extensions, not processes or privileged identities.
- The Rhino plugin creates a small plugin-scoped dependency-injection container for its logger, revision tracker, allow-listed dispatcher, and named-pipe listener. It does not create the desktop `IHost` or register Supabase, DPAPI, AI, or licensing services.
- `TryAdd*` registrations and named/typed `IHttpClientFactory` clients keep composition idempotent. Application code receives constructor-injected interfaces; it does not resolve dependencies through a service locator.
- Startup validates options before showing the main window. Secrets are referenced by opaque identifiers in configuration and retrieved from the OS-backed store only when needed.

## Data and trust rules

1. Domain and application layers use value types and typed commands; RhinoCommon types remain in the Rhino adapter.
2. AI output is untrusted data. It can produce a bounded, validated design plan but never C#, Python, Rhino scripts or executable payloads.
3. Only the customer process sends user-selected design data to an AI provider, and only after consent. HTTP adapters do not log bodies or authorization headers.
4. Desktop Supabase clients use a public project URL/key plus the signed-in user's access token. RLS is the data authorization boundary.
5. The owner client calls authenticated Edge Functions. Service-role and entitlement-signing keys exist only in server-managed secrets.
6. Rhino commands mutate only an active Rhino document through RhinoCommon and return typed results; no worker process fabricates a viewport.

## Verification status

The solution, project/source files, tests, WPF apps, adapters, and Rhino IPC source are authored on the active branch. `docs/development/Phase-04-Report.md` records the latest combined repository-validator result and its exact scope. These validators do not evaluate/compile the product, and the earlier XML parser checks only customer XAML/project-file well-formedness. `dotnet` build/test/launch attempts stop with shell exit 127 because the executable is unavailable; no product build or C# test ran. Therefore the `net10.0-windows`, `net8.0`, and RhinoCommon references remain unverified; no claim of application startup, plugin load, DI resolution, security behavior, backend deployment, or service compatibility is made. Request-specific Phases 01–03 remain in progress.
