# Phase 002 — Architecture and technical decisions

Date: 2026-12-01. Status: **Design recorded; runtime qualification and exit gate pending**.
Authority: [Phase 001 baseline](../requirements/phase-001-baseline.md), root PDF Phase 002. User requested proceeding with Phase 002; this does not approve Phase 001's proposed numerical budgets or licensing policies. No backend deployment is part of this architecture pass.

## System context (task 01)

```mermaid
flowchart LR
    Designer[Jewellery designer] --> Customer[Customer EXE: CAD and approved AI]
    Owner[Authorized owner] --> Admin[Separate Owner EXE]
    Customer -->|public deployment config + machine licensing| API[Trusted licensing API]
    Admin -->|server-authorized administration| API
    API --> DB[Supabase: isolated records and audit]
    Customer -->|explicit scoped consent| Providers[Qualified AI providers]
    Customer --> Files[Local projects and reference files]
    Customer --> Rhino[Licensed native Rhino runtime]
```

Machine identity is not Owner authorization. Providers, files and model output are untrusted. Public deployment identifiers do not authorize privileged database access.

## Containers and trust boundaries (task 01)

```mermaid
flowchart TB
    subgraph PC[Customer Windows account]
      subgraph EXE[Target: single Customer process]
        UI[WPF shell and viewmodels] --> App[Application services]
        App --> Adapter[Native CAD adapter]
        Adapter --> Host[Rhino.Inside and native views]
        App --> AI[AI adapters and orchestration]
        App --> Security[DPAPI and entitlement verifier]
      end
      UI -. optional diagnostic/plugin bridge .-> Pipe[Current-user named pipe]
      Pipe -.-> Plugin[Rhino plugin endpoint]
      Security --> Local[Local encrypted secrets and project files]
    end
    AI -->|HTTPS and consent| External[Provider endpoint]
    App -->|HTTPS public client requests| Backend[Server functions]
    Backend -->|privileged keys stay here| RLS[PostgreSQL / RLS / audit]
```

The plugin may also run inside a separately launched Rhino for development/compatibility testing; that is not the accepted production Customer workspace. The diagram is intended architecture, not proof that the release's default configuration uses the embedded path.

## Components (task 01)

```mermaid
flowchart LR
    View[WPF views] --> VM[Viewmodels and commands]
    VM --> Application[Application interfaces]
    Application --> Domain[Domain and deterministic rules]
    Application --> Contracts[Versioned typed contracts]
    Composition[Hosting composition root] --> Infrastructure[Infrastructure and security adapters]
    Composition --> AI[Provider registry and orchestration]
    Composition --> Licensing[Machine entitlement client]
    AI --> Proposal[Bounded typed proposal]
    Proposal --> Review[Context / target / revision / approval checks]
    Review --> Native[UI-thread native tool execution]
    Native --> Validation[Validate and record actual result]
```

Domain must remain independent of WPF, provider SDKs, database clients and Rhino host assemblies. Existing project references describe current implementation; these arrows specify responsibility boundaries, not an assertion of dependency enforcement.

## Deployment (task 01)

```mermaid
flowchart TD
    Build[Windows CI and qualified native build] --> CSetup[Customer Setup EXE]
    Build --> OSetup[Owner Setup EXE]
    Build --> RHP[Plugin package with managed dependencies]
    CSetup --> C[Windows x64: Customer and public deployment config]
    OSetup --> O[Separate authorized Owner installation]
    Vendor[User-installed licensed Rhino 8] --> C
    RHP --> Vendor
    Migrations[Versioned migrations and server functions] --> Server[Trusted Supabase environment]
    C -->|HTTPS| Server
    O -->|HTTPS with Owner authorization| Server
```

Never package RhinoCommon/Eto/native Rhino binaries as owned product assets. Installers need named-host verification, signing/notice decisions and independent release gates. A merged PR or published installer is not production acceptance.

## ADR-002-01 — Runtime and framework (task 02)

**Decision:** retain current targets for this pass; nominate .NET 10 Windows x64 for production desktop and qualify the Rhino embedding combination before changing native targets. Domain stays portable `netstandard2.0`. Do not blindly retarget every project.

**Observed:** Customer is `net10.0-windows`; embedded WPF/WinForms adapter is `net8.0-windows`; plugin is `net8.0`, with installed RhinoCommon/Eto references `Private=false`. This mismatch is an explicit unresolved qualification risk, not evidence that a .NET 10 process and native adapter work together.

**Rationale/alternatives:** downgrading desktop does not resolve runtime lifecycle support; upgrading plugin without vendor compatibility evidence can break Rhino loading. Separate Rhino process violates the requested customer experience. Existing pinned public-source review in README documents Rhino 8.32+ prerequisite for .NET 10; current vendor-supported SDK/runtime combination still needs direct verification and a named-machine build/load test. No new live vendor verification is claimed here.

**Path/gate:** qualify exact Rhino service release and licensed edition, native/runtime architecture, UI-thread startup/shutdown and plugin dependencies; then align native targets as needed in an isolated change and run clean desktop/plugin builds plus real host tests. Block production acceptance on failure; no fake viewport fallback. Dependencies: REQ-NFR-001, REQ-RHINO-001.

## ADR-002-02 — WPF and dependency injection (task 03)

**Decision:** WPF views/viewmodels, `Microsoft.Extensions.Hosting` composition root and constructor injection, retaining existing `AddJewelCadCustomerApplication` / `AddJewelCadOwnerApplication`. Keep CAD work on the Rhino UI thread and network/file work asynchronous. Commands expose busy, denial, cancellation and errors; viewmodels do not own privileged backend keys.

**Alternatives/rationale:** replacing with a web/Electron UI adds native focus/airspace/IPC complexity without satisfying a new requirement; broad framework migration is unnecessary. Code-behind may handle view lifecycle, not domain authorization. Current App registers windows/viewmodels as singletons; document-specific state must be cleared on document replacement and host services disposed at shutdown.

**Path/gate:** preserve separate composition roots; test service lifetimes, cancellation, high DPI, keyboard focus and shutdown before adding new windows. Evidence anchors: `src/Hosting/JJ.JewelCad.Hosting/ApplicationServiceCollectionExtensions.cs`, Customer `App.xaml.cs`. REQ-APP-001/002, REQ-NFR-002/003.

## ADR-002-03 — Native Rhino integration (task 04)

**Decision:** real Rhino.Inside host and original four-view WPF/native tiles in the same Customer EXE, through a narrow native workspace adapter. Plugin tools use supported RhinoCommon APIs and typed contracts. No arbitrary scripts as an integration shortcut.

**Observed gap:** Customer embeds only with `EnableExperimentalRhinoInside=true`; default release build is not proof of the required workspace. `EmbeddedRhinoBootstrap`, `EmbeddedRhinoView`, `EmbeddedViewportTile`, `IEmbeddedRhinoSession` and `NativeWorkspaceBackend` exist. Startup/focus/picking/DPI/disposal remain native qualification work.

**Alternatives/rationale:** external-window attach may be useful for development but fails the same-EXE acceptance. Simulated canvas rejected. SDK access does not imply redistribution permission.

**Path/gate:** qualify embedded build before making it release default; retain clear native-unavailable diagnostics and workspace state. Run four-view interaction, repeated switching, document close/reopen, undo and cleanup tests. REQ-APP-001, REQ-RHINO-001/003.

## ADR-002-04 — Local IPC (task 05)

**Decision:** retain bounded length-prefixed JSON over asynchronous current-user Windows named pipes for plugin communication; versioned hello/capability negotiation, typed operation allowlist, request identity and stale/replay rejection before mutation. In-process calls still pass the same tool/revision/approval rules and do not need loopback HTTP.

**Observed:** `RhinoIpcServer` uses `PipeOptions.CurrentUserOnly`, JSON depth 32 and disallows unknown members; frame limit is 1 MiB in `RhinoPluginOptions`. Nonces and negotiation exist. These observations are not a complete security audit: same Windows-user malware can access current-user resources. Nonces alone do not prove caller authenticity. No claim of OS-process attestation.

**Alternatives/rationale:** unauthenticated TCP/localhost endpoint increases exposure; arbitrary command strings bypass schemas. Keep local transport distinct from backend identity.

**Path/gate:** malformed/oversized/truncated frames, duplicate IDs, wrong nonce/version, document drift, cancellation, caller restrictions and disconnect tests. Never log raw request secrets or trust pipe access alone as tool authorization. REQ-SEC-002, REQ-RHINO-002; schemas in `docs/contracts`.

## ADR-002-05 — AI boundaries (task 06)

**Decision:** adapter per provider; capability/model registry separate from orchestration, design planning and native execution. Provider responses are data, never executable instructions. Native typed proposal review snapshots document identity/revision/selection/units before request and rejects stale adoption/approval. Scoped consent and server-independent local approval are both required.

**Alternatives/rationale:** direct provider-to-Rhino callbacks or arbitrary generated scripts create uncontrolled mutations. One global model name cannot represent modality, license, availability or pricing.

**Path/gate:** keep `NativeToolProposal` schema closed, `IntelligentCadCommandReview` validation and `NativeToolProposalExecutor` checks; test live provider responses separately from synthetic context tests. No paid fallback/retry or local-to-cloud fallback without consent. REQ-AI-001–006, REQ-PRIV-001.

## ADR-002-06 — Trusted backend (task 07)

**Decision:** customer machine licensing through trusted HTTPS functions with public deployment configuration; separate Owner authorization on every privileged action. Server owns nonreusable redemption, trial uniqueness, device binding, calendar expiry, signing and audit. PostgreSQL constraints/transactions plus RLS enforce isolation, not UI visibility.

**Observed:** `supabase/functions/license-api` and `publish-component` plus migrations exist. Their presence is not a fresh deployed-schema or live entitlement verification. Customer requires no Supabase Auth login; infrastructure registration of Supabase services is not authorization to add customer signup.

**Alternatives/rationale:** direct client writes to privileged plan tables or shipped service-role keys rejected; machine fingerprints are not unforgeable authentication.

**Path/gate:** migrations/rollback/restore, cross-device RLS, unauthorized Owner requests, concurrent redemption, signature/replay/expiry and next-online revocation tests. Signer private key never in either EXE. Offline grace/renewal policy still awaits Phase 001 approval. REQ-BE-001/002, REQ-LIC-001–004.

## ADR-002-07 — Configuration, logging and secrets (task 08)

**Decision:** ship validated public deployment defaults; environment overrides are developer/deployment facilities, not customer setup steps. Protect per-user provider secrets with Windows DPAPI CurrentUser behind `ISecretStore`. Bounded structured logs use identifiers/error categories, not raw keys, prompts, files, machine identifiers or entitlements. Telemetry/design upload is off unless specifically consented; diagnostics require preview/redaction.

**Observed:** `WindowsDpapiSecretStore` writes encrypted temporary files then replaces destination and zeroes temporary plaintext buffers. It does not protect against a compromised logged-in Windows user. Customer still calls `StartupConfiguration.EnsureConfigured`; validate release failure behaviour against the no-config-prompt baseline. Existing logger paths need redaction/retention review, not a blanket security pass.

**Alternatives/rationale:** plaintext config secrets, global embedded keys and automatic crash-content uploads rejected. DPAPI means account migration/recovery needs re-entry; do not silently copy decryptable secrets between accounts.

**Path/gate:** Windows protect/unprotect/wrong-user tests, atomic cancellation, release secret scan, error/log redaction and distribution config validation. Cloud retention/deletion decisions pending. REQ-SEC-001/004, REQ-PRIV-001.

## Task 09 — Decision change procedure and risk register

All ADRs above record a decision, alternatives, rationale and forward path. They are design decisions subject to the Phase 001 approval list and compatibility gate, not declarations that code satisfies them. When superseding, retain the decision ID, add reason/date, affected requirements and test evidence. Upgrade deployment/config in place; no obsolete deployment compatibility or backend migration scaffolding is introduced by this pass.

| Risk | Severity / disposition |
| --- | --- |
| Native framework/service-release compatibility unqualified | High; runtime decision provisional; block native release acceptance |
| Embedded integration experimental/default path may not meet same-EXE requirement | High; build and interactive qualification before release-default switch |
| Current-user pipe is not a hostile same-user process boundary | High; validate transport identity assumptions and mutation authorization |
| Public metadata/registry mistaken for live capability or license clearance | High; qualify each enabled provider/engine and disclose availability |
| Missing local Windows/.NET/Rhino test host and prior dispatch permission denial | High; no bypass; obtain authorized CI/native evidence |
| Phase 001 numerical/policy proposals unsigned | Open dependency; do not silently finalize limits/grace/retention |

## Task 10 — Completeness and evidence

Reviewed current project targets/references, Customer startup/composition, experimental embedded wiring, pipe server/options and DPAPI implementation. Four Mermaid diagrams and seven ADRs cover tasks 01–09. Consistency checks validate source anchors, diagrams, ADR sections and tracker coverage. No executable code or backend state changed; no build/native/provider/security test pass is claimed.

**Exit gate remains blocked:** exact current vendor SDK/runtime compatibility verification; approved Phase 001 decisions; clean relevant builds and native/IPC/security regression evidence. No phase is marked complete merely because diagrams exist. Planned verification is indexed by `../requirements/traceability.csv`; actual evidence must be attached to the tracker as it is obtained.
