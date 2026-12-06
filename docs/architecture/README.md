






> **Phase 29 command path:** [native typed command architecture and registry](../development/phase29/Command-Registry.md), source-only subset sharing existing ring engines.

> **Phase 28 host decision:** [ADR0009](../decisions/ADR-0009-integrated-rhino-workspace.md), native Rhino dock-panel source; runtime unverified.

> **Standing user-confirmed product direction:** [Integrated Rhino 8 jewellery CAD shell](Integrated-CAD-Product-Direction.md): top jewellery menus, left AI Workshop, actual Rhino center, right design panels; one shared modelling environment. Treat this as the target when interpreting ambiguous workflow requests.

# JJ-JEWEL-CAD Architecture Baseline

**Phase:** 002 — Architecture and technical decision records
**Status:** Core architecture is materialized in source for Phase 02; Phase 03 customer UI work remains in progress, and request-specific Phase 04 Rhino integration, Phase 05 jewellery domain/ring-band work, and Phase 06 advanced ring designing/ring creation tools work are separately authorized and in progress. Request-specific Phase 01 is In Progress with external verification pending; Phases 02–06 remain incomplete. Phase 07 is not authorized. Current static validator results are recorded in `docs/development/Phase-06-Report.md`; `dotnet` build/test/launch attempts could not start (shell exit 127, command not found), and product build/runtime verification is blocked because the sandbox lacks .NET, Windows, Rhino 8, and RhinoCommon.
**Date:** 2026-12-02 (UTC)

This document records a supportable architecture without pretending the missing Windows/.NET/Rhino SDK has been tested. The supplied master plan and Phase 01 requirements remain authoritative. Material decisions are linked from `docs/decisions/ADR-0001` through `ADR-0008`.

## 1. Architecture goals

1. Make Rhino 8 the foreground primary CAD window by default, with the required customer WPF executable as a side-by-side/on-demand companion; keep the owner WPF executable separate. Share UI-neutral contracts without leaking RhinoCommon types into ordinary desktop projects.
2. Make Rhino 8/RhinoCommon the sole CAD geometry/document authority. A Rhino plugin executes geometry operations on Rhino's supported execution context; the WPF app is a client/companion, not a substitute geometry kernel.
3. Treat IPC, AI model output, files, provider responses, and backend input as untrusted. AI-generated work is translated into typed, allow-listed tool requests and validated before Rhino dispatch.
4. Keep customer designs local by default. Use per-request consent for external AI transfer and explicit policies for Supabase storage.
5. Keep Supabase service-role and entitlement-signing secrets server-side. Desktop clients use user sessions and RLS-limited access; privileged owner/licence operations go through trusted server functions.
6. Make network, provider, Rhino, and licence outages explicit; preserve local files and avoid silent provider switching or destructive retries.
7. Prefer small, testable ports/adapters and deterministic tests. Use real Rhino 8, Supabase, and provider integration tests for their respective acceptance gates.

## 2. System context

```mermaid
flowchart LR
    Designer[Jewellery CAD designer] --> Customer[JJ-JEWEL-CAD customer WPF app]
    Owner[Product owner or administrator] --> Admin[JJ-JEWEL-OWNER WPF app]
    Customer <-->|Current-user versioned named pipe| Plugin[JJ-JEWEL-CAD Rhino plugin]
    Plugin --> Rhino[Rhino 8 plus RhinoCommon]
    Customer -->|Launch or attach; foreground Rhino| Rhino
    Customer -->|Consent-gated HTTPS| AIAdapters[AI provider adapters]
    AIAdapters --> Providers[Configured AI providers and optional 3D services]
    Customer -->|User JWT plus public client key; RLS enforced| SupabaseAuth[Supabase Auth and user-scoped REST/Storage]
    Admin -->|Owner JWT| Trusted[Trusted Supabase Edge Functions]
    Trusted --> Postgres[(Supabase PostgreSQL with RLS)]
    Trusted --> Signing[Server-only signing key and privileged secrets]
    SupabaseAuth --> Postgres
```

**User-confirmed default window arrangement:** Rhino 8 is the foreground primary CAD window and owns the real interactive viewport; the separate C# WPF customer app runs side-by-side or on demand for AI, settings, project files, and Sync Model. The WPF app may launch or attach to Rhino through a supported path, but no Rhino auto-load/foreground API has been tested in this sandbox.

The owner app does not receive a database service-role key. The Rhino plugin does not call AI providers or Supabase directly in the default architecture. A user must consent before the customer app sends design files or extracted design data to an external provider.

## 3. Container and deployment view

```mermaid
flowchart TB
    subgraph WindowsPC[Qualified Windows x64 workstation]
        subgraph DesktopProcess[Customer desktop process]
            UserWpf[WPF Views and ViewModels]
            UserApp[Application use cases]
            Shared[Contracts, domain, security, local infrastructure]
            ModelRegistry[Model registry and orchestration]
            Adapters[Provider adapters using HttpClient]
            UserWpf --> UserApp
            UserApp --> Shared
            UserApp --> ModelRegistry
            ModelRegistry --> Adapters
        end
        subgraph RhinoProcess[Rhino 8 process]
            PluginEntry[RhinoCommon plugin lifecycle and commands]
            IpcServerClient[Current-user pipe listener; no executable identity attestation]
            ToolDispatcher[Typed allow-listed tool dispatcher]
            Geometry[RhinoCommon document and geometry APIs]
            PluginEntry --> IpcServerClient
            IpcServerClient --> ToolDispatcher
            ToolDispatcher --> Geometry
        end
        UserApp <-->|Versioned Named Pipe protocol; proposed| IpcServerClient
        LocalSecrets[Windows DPAPI or reviewed OS secret store]
        LocalLogs[Redacted rotating local logs]
        Shared --> LocalSecrets
        Shared --> LocalLogs
        subgraph OwnerProcess[Separate owner desktop process]
            OwnerWpf[Owner WPF Views and ViewModels]
            OwnerUseCases[Owner application use cases]
            OwnerWpf --> OwnerUseCases
        end
    end
    subgraph Cloud[Trusted cloud boundary]
        SupabaseAuth[Supabase Auth]
        SupabaseRest[PostgREST and private Storage with RLS]
        Edge[Edge Functions: entitlement and owner operations]
        Db[(PostgreSQL: plans, licences, devices, audit, metadata)]
        Private[Server-only secrets and signing private key]
        SupabaseAuth --> SupabaseRest
        Edge --> Db
        Edge --> Private
    end
    Providers[External AI and optional 3D providers]
    Adapters -->|Only after user consent| Providers
    Shared -->|User JWT and public key; RLS| SupabaseAuth
    Shared --> SupabaseRest
    OwnerUseCases -->|User JWT and owner-authorised functions| Edge
```

### Deployment diagram

```mermaid
flowchart LR
    subgraph PC[Windows x64 workstation, one signed-in user]
        subgraph CustomerProcess[Customer WPF process]
            CustomerExe[JJ-JEWEL-CAD.exe]
            UserSettings[Per-user settings and DPAPI-protected provider keys]
            CustomerExe --> UserSettings
        end
        subgraph RhinoProcess[Rhino 8 process]
            RhinoExe[Rhino 8]
            RhinoPlugin[JJ-JEWEL-CAD RhinoCommon plugin]
            RhinoExe --> RhinoPlugin
        end
        subgraph OwnerProcess[Owner WPF process, separate install/session]
            OwnerExe[JJ-JEWEL-OWNER.exe]
        end
        CustomerExe -->|Launch or attach; foreground as primary CAD window| RhinoExe
        CustomerExe <-->|Current-user versioned named pipe; no executable identity attestation| RhinoPlugin
    end
    subgraph SupabaseCloud[Supabase project: ap-south-1, development only]
        Auth[Auth]
        PostgREST[PostgREST and RLS]
        Storage[Private Storage and RLS]
        Functions[Trusted Edge Functions]
        Database[(PostgreSQL)]
        FunctionSecrets[Function secrets and signing key]
        Auth --> PostgREST
        PostgREST --> Database
        Functions --> Database
        Functions --> FunctionSecrets
    end
    subgraph External[User-configured external services]
        AI[AI and optional 3D-generation APIs]
    end
    CustomerExe -->|TLS; user JWT plus public project key| Auth
    CustomerExe -->|TLS; user JWT; explicit storage policy| Storage
    OwnerExe -->|TLS; user JWT and server role check| Functions
    CustomerExe -->|TLS only after per-request consent| AI
```

This deployment diagram intentionally shows the Rhino viewport inside Rhino's process. Until official SDK evidence establishes a supported embedding API, the JJ WPF app does not pretend to host or simulate that viewport.

### Deployment boundaries

- The customer and owner programs are separate signed/releasable WPF executables with independent sessions and permissions.
- Rhino 8 is the user's foreground primary CAD window by default and owns the live viewport/document. The WPF customer app runs side-by-side or on demand as the AI/settings/project companion and may launch or attach to Rhino through a supported path. Do not reparent Rhino windows or render a fake viewport. Any in-app viewport embedding remains out of scope unless official Rhino 8 documentation and a real integration test prove a supported API.
- The WPF application and Rhino plugin communicate only over local IPC. The plugin dispatches actual geometry operations through RhinoCommon on Rhino's supported UI/document context.
- AI provider calls are HTTPS `HttpClient` requests from the customer application, on behalf of the user, after visible consent. Credentials are stored by a Windows OS-backed secret mechanism, not in appsettings or the repository.
- Supabase clients use a public/publishable project key plus the signed-in user's JWT and RLS. A public key is not a secret; RLS is still mandatory. Supabase service-role and offline-entitlement signing private keys are function/server secrets only.
- An offline customer can verify a signed entitlement until its claims expire; it cannot receive a remote revocation until reconnecting.

## 4. Component and dependency boundaries

```mermaid
flowchart LR
    Views[WPF Views] --> ViewModels[ViewModels and commands]
    ViewModels --> UseCases[Application use cases]
    UseCases --> Ports[Provider, persistence, licensing, IPC, file, and Rhino ports]
    Ports --> Infrastructure[HTTP, local files, Supabase REST, OS secret store]
    UseCases --> Planner[Design planner and policy validation]
    Planner --> ToolSchemas[Versioned typed Rhino tool schemas]
    ToolSchemas --> Ipc[Versioned current-user IPC; stronger peer authentication remains open]
    Ipc --> RhinoPlugin[Rhino plugin adapter]
    RhinoPlugin --> RhinoAPI[RhinoCommon APIs only in Rhino host]
    Adapters[Provider-specific AI adapters] --> HttpClient[Configured HttpClient instances]
    HttpClient --> Remote[Provider REST APIs]
    Registry[Model registry and capability metadata] --> Planner
    Registry --> Adapters
```

- **Contracts:** versioned IDs, DTOs, API/IPC envelopes, error types, and JSON schemas. They must not reference `RhinoCommon.dll` or WPF.
- **Domain:** jewellery, project, plan, licensing, units, and validation invariants. Deterministic, no provider network calls.
- **Application:** use cases and orchestration behind interfaces. It holds approval, cancellation, idempotency, and document-safety policy.
- **Infrastructure/security:** `HttpClient` adapters, local persistence, Supabase REST, file parsers, protected settings, signatures, logging and OS integration.
- **AI adapters:** one adapter per provider/protocol family. Capability/model metadata is source- and time-stamped; unsupported/stale models fail closed.
- **Rhino projects:** only plugin/compatibility/tool projects reference RhinoCommon. The desktop uses DTOs and IPC contracts.
- **UI projects:** customer and owner WPF screens bind to ViewModels and commands. A visible control is not accepted without an application operation, error state, and test.

## 5. Proposed interaction and failure rules

The provisional, non-gating Phase 05 shell layout and lifecycle prework is documented in [`app-shell.md`](app-shell.md). Its centre workspace is not a simulated or embedded Rhino viewport; it preserves the selected two-window architecture.

1. On start, the customer shell remains usable when Rhino or the network is absent. It reports `Disconnected` and exposes retry/help, not a mock viewport.
2. The plugin registers with the local bridge and reports protocol version, Rhino build, active document ID/revision, units, and capabilities. The app treats closed/stale documents as invalid.
3. The AI Workspace gathers user-approved references and consent, constructs an editable plan, and validates it locally before offering execution.
4. Each plan step references a versioned allow-listed tool and typed JSON parameters. The plugin revalidates parameters, current document identity/revision, object preconditions, units, and risk before changing geometry.
5. The plugin returns structured results and affected Rhino object IDs. The application records a redacted audit entry and updates progress. A failed/cancelled operation cannot be silently retried unless it is known idempotent or rollback-safe.
6. Manual Rhino edits increment/change the document snapshot. Sync Model compares current state, invalidates stale plan steps, and asks before adoption/overwrite.
7. Provider outages and quota errors never trigger an unapproved different provider or paid route. Preserve the draft and explain the recovery action.
8. Privileged licensing operations require a current owner session and server authorization. Local/offline entitlement checks do not bypass signed expiry or imply remote revocation while disconnected.

## 6. Technology selection state

| Concern | Proposed choice | Verification / status |
|---|---|---|
| Desktop | C# WPF, separate customer and owner processes, MVVM, composition root and DI | User-selected target is `net10.0-windows`; WPF startup and DI remain unverified. |
| .NET target | WPF `net10.0-windows`; Rhino 8 plugin `net8.0` | User explicitly accepted the .NET 8 lifecycle risk. Current RhinoCommon references and runtime load remain unverified. See ADR-0002. |
| Rhino integration | Rhino 8 foreground primary CAD window; WPF companion side-by-side/on-demand; RhinoCommon plugin; no unsupported window embedding | Plugin source includes versioned typed IPC, document/object/selection/change operations, and point/sphere/line operations. Launch/attach, plugin load, and real document operations are not verified. |
| IPC | Authenticated local IPC is the production requirement; current-user ACL/access control, versioned JSON, bounded frames, correlation/deadline/cancellation and document revision | Source uses a current-user OS access restriction via `PipeOptions.CurrentUserOnly`; this is not executable identity attestation or cryptographic peer authentication. The production authentication requirement remains unmet and no Windows IPC/security test has run. See ADR-0005. |
| AI | C# adapters over `HttpClient`/REST, model catalog, consent, typed schemas and user-confirmed tool dispatch | Consent-gated plan path and UI source exist. Provider/model/licence details and live calls remain unverified; no provider credential was supplied. |
| Backend | Supabase Auth/PostgreSQL/Storage/RLS and trusted Edge Functions for privileged licensing/owner actions | A Free non-production project exists (`zyalizjipsisdohhktzk`, `ap-south-1`); this implementation did not deploy schema, policies, buckets, functions or server keys. See ADR-0007. |
| Secret storage | Windows DPAPI CurrentUser for per-app token/provider secrets; server-side Supabase/signing secrets | Source implementation exists; Windows behavior has not been verified. |
| Logging/telemetry | Structured local rotating logs with redaction; remote telemetry disabled by default and opt-in only | Redacted structured logging source exists; retention and runtime behavior remain unverified. |

## 7. Architecture decision records

- [ADR-0001 — Modular clients and explicit component boundaries](../decisions/ADR-0001-modular-boundaries.md)
- [ADR-0002 — .NET and RhinoCommon target compatibility](../decisions/ADR-0002-dotnet-rhinocommon-target.md)
- [ADR-0003 — WPF MVVM and dependency injection](../decisions/ADR-0003-wpf-mvvm-di.md)
- [ADR-0004 — Rhino-primary launch with WPF companion](../decisions/ADR-0004-rhino-connected-window.md)
- [ADR-0005 — Local IPC transport and trust boundary](../decisions/ADR-0005-local-ipc.md)
- [ADR-0006 — AI adapters and typed tool orchestration](../decisions/ADR-0006-ai-adapters.md)
- [ADR-0007 — Supabase trusted-backend boundary](../decisions/ADR-0007-supabase-boundary.md)
- [ADR-0008 — Logging, telemetry, configuration, and secret storage](../decisions/ADR-0008-operations-and-secrets.md)

## 8. Known unresolved architecture blockers

- Rhino 8's current guide recommends `net8.0`, but that runtime reached Microsoft EOL on 2026-11-10; its `net48` fallback is deprecated for new work. The user explicitly accepted this lifecycle risk and selected `net8.0` for implementation. A qualified Windows/Rhino test is still required; verification is authorized but the host is unavailable. Do not silently change the target or Rhino 8 requirement.
- Official Rhino support for embedding or viewport hosting must be checked. The no-hack fallback is a connected Rhino window; an image preview is not a substitute for an interactive Rhino viewport.
- WPF and Windows named-pipe ACL/identity behavior, DPAPI behavior, installer behavior, high-DPI UI, and performance require real Windows tests.
- Supabase project selection is complete for development, but Auth settings, RLS, migrations, buckets, functions, and production separation are not.
- Provider/model API capabilities, terms, commercial licences, quotas, data retention, prices, and live calls remain unverified and must be gated per provider.

Phase 02 source, solution, tests, WPF apps, and the Rhino plugin are in progress; none has been built or run. This is not a claim that an executable starts, the Rhino plugin loads, backend deployment exists, or the Phase 02 exit criteria are complete.
