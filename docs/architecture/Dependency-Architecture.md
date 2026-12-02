# Dependency Architecture

**Status:** Project references and architecture-test source are authored. Static documentation validators pass; no .NET build or C# tests have run because the required SDK/Windows/Rhino host is unavailable. Compile-time resolution and test assertions remain unverified.

## Layer rules

```mermaid
flowchart BT
  Domain[JJ.JewelCad.Domain · netstandard2.0]
  Contracts[JJ.JewelCad.Contracts · netstandard2.0]
  Application[JJ.JewelCad.Application · netstandard2.0]
  Infrastructure[JJ.JewelCad.Infrastructure · net10.0]
  Supabase[JJ.JewelCad.Supabase · net10.0]
  AI[JJ.JewelCad.AI · net10.0]
  Licensing[JJ.JewelCad.Licensing · net10.0]
  Windows[JJ.JewelCad.Security.Windows · net10.0-windows]
  Hosting[JJ.JewelCad.Hosting · net10.0-windows]
  Presentation[JJ.JewelCad.Presentation · net10.0-windows]
  Customer[JJ-JEWEL-CAD.exe · net10.0-windows]
  Owner[JJ-JEWEL-OWNER.exe · net10.0-windows]
  Rhino[JJ.JewelCad.RhinoPlugin · net8.0]

  Application --> Domain
  Application --> Contracts
  Infrastructure --> Application
  Infrastructure --> Domain
  Infrastructure --> Contracts
  Supabase --> Application
  Supabase --> Infrastructure
  AI --> Application
  AI --> Domain
  AI --> Contracts
  AI --> Infrastructure
  Licensing --> Application
  Licensing --> Contracts
  Licensing --> Infrastructure
  Windows --> Application
  Hosting --> Infrastructure
  Hosting --> Windows
  Hosting --> Supabase
  Hosting --> AI
  Hosting --> Licensing
  Customer --> Hosting
  Customer --> Presentation
  Customer --> Application
  Owner --> Hosting
  Owner --> Presentation
  Owner --> Application
  Owner --> Licensing
  Rhino --> Contracts
```

Arrow direction means “references/depends on.” `Domain` and `Contracts` have no UI, HTTP, persistence, logging, or RhinoCommon dependencies. The desktop graph and Rhino plugin do not load each other's runtimes in-process; they communicate using plain contracts over local IPC.

## Project responsibilities and direct references

| Project | Direct references | Owns |
|---|---|---|
| `JJ.JewelCad.Domain` | None | Validated identity, profile, entitlement, device, CAD document, plan and settings values |
| `JJ.JewelCad.Contracts` | None | Versioned IPC envelopes/DTOs and service error/results |
| `JJ.JewelCad.Application` | Domain, Contracts | Ports and use cases for auth, data, Rhino, plans, AI, settings, secrets, audit and files |
| `JJ.JewelCad.Infrastructure` | Domain, Contracts, Application | Configuration/options, settings migration, `IHttpClientFactory`, safe retries, redacted diagnostics/audit and customer-to-Rhino pipe client |
| `JJ.JewelCad.Security.Windows` | Application | CurrentUser DPAPI secret/auth-token store and device identity |
| `JJ.JewelCad.Supabase` | Domain, Contracts, Application, Infrastructure | Auth, PostgREST, Storage and Edge Function HTTP adapters using public configuration plus user JWT |
| `JJ.JewelCad.AI` | Application, Domain, Contracts, Infrastructure | Consent-gated provider calls, typed plan parsing and model catalog |
| `JJ.JewelCad.Licensing` | Application, Contracts, Infrastructure | Signed customer entitlement verification and server-routed owner licensing actions; never signs entitlements |
| `JJ.JewelCad.Hosting` | Application, Infrastructure, Windows Security, Supabase, AI, Licensing | Separate composition roots for customer and owner processes |
| Customer WPF | Hosting, Presentation, Application | Customer login/settings/AI-plan/approval UI and executable startup |
| Owner WPF | Hosting, Presentation, Application, Licensing | Separate owner sign-in/admin UI and executable startup |
| Rhino plugin | Contracts, RhinoCommon from installed Rhino 8 | Rhino plug-in lifecycle/command, typed IPC dispatcher, document revision tracking and allow-listed geometry operations |
| Test projects | Relevant production project(s) | Unit, redaction and project-boundary scenarios; no production project references a test project |

## Registration policy

- `AddJewelCadInfrastructure(configuration, applicationName, environmentName)` configures options, validators, settings, file/audit services, redacted logging, named HTTP clients, and the customer-side Rhino pipe adapter.
- `AddJewelCadCustomerApplication(...)` and `AddJewelCadOwnerApplication(...)` are distinct composition extensions. The Windows secret/token directories use different application names.
- `AddJewelCadSupabase()`, `AddJewelCadAi()`, `AddJewelCadLicensing(...)`, and `AddJewelCadOwnerLicensing()` register bounded adapters with `TryAdd*` semantics.
- The Rhino plugin does not create the desktop `IHost` or DI graph; it owns a small dispatcher/listener/revision-tracker lifecycle.
- Unit and architecture test source has been authored under `tests/`; no C# test, registration-resolution, build, or runtime result is claimed. Verification is authorized, but the qualified host/toolchain is still required.

## Forbidden edges

- `Domain -> Application`, `Domain -> Infrastructure`, or `Domain -> any UI/vendor assembly`.
- `Application -> WPF`, `Application -> RhinoCommon`, or `Application -> concrete infrastructure`.
- `Customer/Owner -> RhinoCommon`.
- `RhinoPlugin -> WPF`, Supabase, AI, Licensing, DPAPI, or the .NET 10 desktop host.
- Any production project -> `tests/*`.
- A reference cycle between projects.

## Target-framework boundary

- WPF and hosting composition: `net10.0-windows`.
- Rhino 8 plugin: `net8.0`; the user explicitly accepted the .NET 8 lifecycle risk.
- Domain/application/contracts: `netstandard2.0`.
- Infrastructure, Supabase, AI and Licensing: `net10.0`.
- Windows DPAPI adapter: `net10.0-windows`.

These are implementation targets, not verified compatibility. No cross-runtime in-process load is attempted; desktop/Rhino communication uses the versioned IPC boundary.
