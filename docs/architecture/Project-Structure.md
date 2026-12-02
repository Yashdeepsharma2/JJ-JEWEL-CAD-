# Project Structure

**Status:** Source structure exists; request-specific Phases 02 and 03 remain in progress, and the user has separately authorized Phase 04 Rhino integration. Targets and project boundaries reflect the user's explicit choices; static validator results are recorded in `docs/development/Phase-04-Report.md`, but the solution, WPF apps, and Rhino plugin remain unverified because `dotnet` is unavailable (build/test commands could not start).

## Current solution layout

```text
JJ-JEWEL-CAD.sln
src/
  Core/
    JJ.JewelCad.Domain/                  # netstandard2.0
    JJ.JewelCad.Contracts/               # netstandard2.0
    JJ.JewelCad.Application/             # netstandard2.0
  Desktop/
    JJ.JewelCad.Customer/                # net10.0-windows, WPF, JJ-JEWEL-CAD.exe
    JJ.JewelCad.Owner/                   # net10.0-windows, WPF, JJ-JEWEL-OWNER.exe
    JJ.JewelCad.Presentation/            # shared WPF commands/observable base
  Hosting/
    JJ.JewelCad.Hosting/                 # net10.0-windows, separate customer/owner roots
  Infrastructure/
    JJ.JewelCad.Infrastructure/          # net10.0, HTTP/configuration/logging/files/settings/audit
    JJ.JewelCad.Security.Windows/         # net10.0-windows, CurrentUser DPAPI
    JJ.JewelCad.Supabase/                # net10.0, Auth/PostgREST/Storage/Edge Functions
  AI/
    JJ.JewelCad.AI/                      # net10.0, provider planning/catalog/conversations
  Licensing/
    JJ.JewelCad.Licensing/               # net10.0, signed entitlement client/verifier
  Rhino/
    JJ.JewelCad.RhinoPlugin/              # net8.0, RhinoCommon plugin + current-user IPC

tests/
  JJ.JewelCad.Domain.Tests/
  JJ.JewelCad.Application.Tests/
  JJ.JewelCad.Infrastructure.Tests/
  JJ.JewelCad.Architecture.Tests/
  JJ.JewelCad.Customer.Tests/
```

The repository uses lowercase `docs/architecture` and `docs/development` to match its existing convention and avoid case-only directory collisions on Windows.

## Dependency direction

```text
Domain        Contracts
    \          /
     Application
         |
  Infrastructure <---- Supabase / AI / Licensing / Windows Security
         |
  Hosting + WPF customer / owner apps

Contracts ---------------------------- RhinoCommon plugin (.NET 8)
Tests reference production projects; production projects never reference tests.
```

The concrete Rhino plugin is isolated from the .NET 10 infrastructure and desktop graphs. Only the customer/owner side contains DPAPI, Supabase, AI and licensing adapters. The plugin consumes plain IPC contract types and RhinoCommon from the installed Rhino 8 host.

## Project responsibilities

| Project | Target | Main dependencies / responsibility |
|---|---|---|
| `JJ.JewelCad.Domain` | `netstandard2.0` | Pure values/entities, constraints, settings, plans, devices, entitlements and document metadata |
| `JJ.JewelCad.Contracts` | `netstandard2.0` | Versioned request/response envelopes, typed Rhino IPC DTOs, service errors/results |
| `JJ.JewelCad.Application` | `netstandard2.0` | Ports for auth, data, settings, AI, licensing, audit, files, Rhino and plan orchestration |
| `JJ.JewelCad.Infrastructure` | `net10.0` | Options validation, settings migration, redacted JSON logging, retry/HTTP pipeline, audit and Rhino pipe client |
| `JJ.JewelCad.Security.Windows` | `net10.0-windows` | DPAPI CurrentUser secret/auth-token storage and per-process app data isolation |
| `JJ.JewelCad.Supabase` | `net10.0` | User-JWT Auth/PostgREST/Storage/Edge Function HTTP adapters |
| `JJ.JewelCad.AI` | `net10.0` | Consent-gated provider calls, typed plan parsing/validation and model catalog |
| `JJ.JewelCad.Licensing` | `net10.0` | Signed entitlement verification and customer/owner function clients; no signing key |
| `JJ.JewelCad.Hosting` | `net10.0-windows` | Independent customer and owner DI/composition extensions |
| Customer/owner WPF apps | `net10.0-windows` | Separate executables and composition roots; customer has plan review, owner has server-routed admin UI |
| `JJ.JewelCad.RhinoPlugin` | `net8.0` | RhinoCommon plugin lifecycle, document revision tracking, current-user versioned IPC server, and allow-listed document/object/selection/change and point/sphere/line operations (source only; unverified) |

## Dependency rules

- Domain and Contracts have no project references to runtime/UI/vendor projects.
- Application references only Domain and Contracts.
- Desktop applications do not reference RhinoCommon or the Rhino plugin.
- The Rhino plugin does not reference WPF, Windows DPAPI, Supabase, AI or licensing services.
- Owner privileged writes are only requests to trusted Edge Functions; the owner process has no service-role or signing-private-key material.
- Tests may reference production projects, but production projects must never reference `tests/*`.

## Verification status

A solution and five test projects now exist. The combined Phase 01–05 and project-foundation static validators pass, but no .NET build or C# tests have run because this sandbox lacks the .NET SDK, Windows Desktop host, Rhino 8, and RhinoCommon. The project graph has not been compiled or resolved by a toolchain; exact RhinoCommon load behavior and WPF target compatibility remain unverified. See [System Overview](System-Overview.md), [dependency architecture](Dependency-Architecture.md), and [Rhino plugin development](Rhino-Plugin-Development.md).
