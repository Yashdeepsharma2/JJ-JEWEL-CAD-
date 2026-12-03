# JJ-JEWEL-CAD

AI-assisted jewellery CAD for Windows, built around genuine Rhino 8 geometry and a separate owner application.

## Product boundaries

- **Primary CAD window:** Rhino 8 owns the real document, viewport, and geometry operations.
- **Customer companion:** `JJ-JEWEL-CAD.exe` is a separate C# WPF application for settings, account sign-in, consent-gated typed design plans, explicit plan approval, and Rhino controls. It does not simulate or embed a CAD viewport.
- **Owner application:** `JJ-JEWEL-OWNER.exe` is a separate WPF process for owner sign-in and audited licensing actions through server-side functions. The server—not this UI—must authorize owner roles.
- **Rhino integration:** `JJ.JewelCad.RhinoPlugin` is a RhinoCommon plugin boundary. The current source allow-list creates Rhino points, spheres, and lines and creates/regenerates/inspects a typed managed ring-band component (a genuine revolved Rhino solid) through a versioned same-user named pipe; it does not accept scripts or arbitrary model-generated code. These operations are not runtime-verified.
- **Backend:** desktop Supabase adapters use a public project key plus the signed-in user's JWT. Service-role and entitlement-signing secrets remain server-side.

## Implementation status

Phase 02 implementation is **in progress and unverified**. The solution, layered C# projects, two WPF applications, Windows DPAPI adapters, Supabase REST adapters, typed AI-plan orchestration, signed entitlement verification, local IPC contracts, and Rhino 8 plugin source are present. Their existence does not prove compilation or runtime behavior.

The requested **Phase 03 customer UI work is in progress** under the user's explicit override of the earlier Phase 01/02 gate. The customer app now has a broader MVVM workspace, searchable tool categories, menu/toolbar/keyboard routing, theme and window-layout preference plumbing, a session-only typed-plan workspace, text attachments with consent disclosure, and additional customer UI tests. Request-specific Phase 01 is **in progress with external verification pending**, Phase 02 remains **in progress**, and Phase 03 is **not complete**. The user separately authorized request-specific **Phase 04 — Rhino 8 Integration Engine & CAD Communication Bridge**, which is now in progress, and separately authorized request-specific **Phase 05 — Jewellery Domain Model & Ring Band Studio**, which is also in progress; neither authorization completes Phases 01–03 or any PDF-derived phase. The user separately authorized request-specific **Phase 06 — Advanced Ring Designing & Ring Creation Tools**, which is likewise in progress, and request-specific **Phase 07 — Gemstone Database & Advanced Stone Modelling Engine**, which is also in progress; none of these authorizations completes Phases 01–06, any PDF-derived phase, or authorizes Phase 08. Phase 04 source adds versioned/session-bound named-pipe IPC, a Rhino-side allow-listed dispatcher and revision tracker, and typed document/object/selection/change and point/sphere/line operations. Phase 05 source adds the unit-normalized jewellery domain foundation, protocol minor 2 typed `jewellery.operation.execute` requests (create/regenerate/inspect), a genuine RhinoCommon brep engine (revolved validated cross-section, closed-solid validation), guarded staged replacement that preserves the last valid solid on failure, versioned parameter persistence inside managed components, and a ring band studio in the customer app with explicit confirmation before every mutation and honest uncertainty reporting after lost IPC responses. Phase 06 source adds protocol minor 3 typed `ringdesign.operation.execute` requests (create/regenerate/inspect), a 10-style advanced ring design domain aggregate with deterministic stone-layout/collision feasibility checks, a genuine advanced-ring RhinoCommon geometry engine (lofted band sections, revolved heads, Boolean-unioned closed solid), guarded staged replacement preserving the last valid solid, a local JSON ring design template library (save/rename/duplicate/apply, versioning, corruption-tolerant load), and an advanced ring design workspace in the customer app. Phase 07 source adds protocol minor 4 typed `gemstone.operation.execute` requests (create/regenerate/inspect), a host-independent gemstone domain and faceted topology engine (14 shapes, 6 cut families, closed-manifold/volume gates), carat mathematics that always flags estimates and records density provenance, a bounded local gemstone catalogue with atomic JSON persistence and duplicate detection, a RhinoCommon mesh-to-solid bridge with measured-volume carat estimates, and a gemstone studio in the customer app. Verification is authorized, but this Debian 12 sandbox has no .NET SDK/MSBuild, Windows/WPF host, Rhino 8, or RhinoCommon. Product build, C# tests, WPF launch, Rhino load, IPC, and geometry evidence remain unavailable. User-selected targets remain WPF `net10.0-windows` and Rhino plugin `net8.0`; Microsoft support for .NET 8 ended on 2026-11-10, the user accepted that lifecycle risk, and compatibility remains unverified (see ADR-0002 and `docs/development/RhinoCompatibilityReport.md`).

The Supabase development project exists, but this repository work has not deployed database migrations, RLS policies, storage buckets, Edge Functions, or server keys. Configure and deploy these separately before backend workflows can be used in a real environment.

## Repository layout

- `JJ-JEWEL-CAD.sln` — customer, owner, Rhino plugin, shared libraries, and test projects.
- `src/Core` — domain, application ports/use cases, and versioned IPC contracts.
- `src/Infrastructure` — configuration, HTTP, redacted diagnostics, settings/files/audit, DPAPI, and Supabase adapters.
- `src/Desktop` — shared WPF presentation primitives and separate customer/owner executables.
- `src/Rhino` — RhinoCommon plugin, document revision tracking, typed dispatcher, and allow-listed operations.
- `src/AI`, `src/Licensing`, `src/Hosting` — provider planning, signed entitlement workflows, and independent composition roots.
- `tests` — domain, application, infrastructure-redaction, project-boundary, Windows customer-UI model, and Rhino IPC protocol tests (not yet executed).
- `docs/architecture` — system, dependency, communication, and Rhino plugin notes.

## Prerequisites and configuration

A qualified product build requires Windows x64, the .NET 10 SDK and Windows Desktop targeting pack, Rhino 8, and the official RhinoCommon assembly installed with that Rhino host. Set `RhinoSystemDir` to Rhino 8's `System` directory when building the plugin. The plugin project intentionally does not package or redistribute `RhinoCommon.dll`.

Configure public/backend settings through environment variables or deployment configuration; do not put credentials in Git:

- `JJ_Supabase__ProjectUrl` and `JJ_Supabase__PublicKey` — public Supabase project configuration.
- `JJ_Licensing__EntitlementVerificationPublicKeySpki` — public ECDSA verification key (never a signing key).
- `JJ_AiProviders__Providers__0__Id`, `...__DisplayName`, `...__Endpoint`, `...__Model`, `...__SecretReference`, and `...__Enabled` — provider metadata. Enter the provider credential in the customer app's password field; it is stored using Windows CurrentUser DPAPI under the configured secret reference.

Service-role, database-password, and signing-private-key material must be configured only as server-side secrets. Production options validation rejects missing or unsafe client configuration.

## Build and test instructions

Verification is authorized, but this Debian 12 sandbox lacks the .NET SDK/MSBuild, Windows Desktop host, Rhino 8, and RhinoCommon. Product build/test commands cannot run here; see the current evidence in `docs/development/Phase-03-Report.md`, `docs/development/Phase-04-Report.md`, and `docs/development/Phase-05-Report.md`.

On a qualified Windows host with Rhino 8 installed:

```powershell
dotnet build .\JJ-JEWEL-CAD.sln -p:RhinoSystemDir="C:\Program Files\Rhino 8\System"
dotnet test .\JJ-JEWEL-CAD.sln
```

The Rhino plugin emits `JJ.JewelCad.RhinoPlugin.rhp` alongside its managed dependencies. Install it into Rhino 8 and use the `JJCADDESKSTATUS` command to identify the plugin. Real Rhino document/geometry behavior still requires a qualified Rhino 8 runtime test; unit tests do not replace that test. Do not interpret source presence or the command list as a successful build/load.

Run `python3 tools/validate_repository.py` for the Phase 01–05 and project-foundation static checks. These repository checks inspect schemas, fixtures, and source inventory; they do not build C#, run C# tests, launch WPF, load Rhino, or verify runtime behavior. See `docs/development/Build-Instructions.md`, `docs/development/Environment-Setup.md`, `docs/development/Phase-03-Report.md`, `docs/development/Phase-04-Report.md`, `docs/development/Phase-05-Report.md`, and `docs/architecture/Rhino-Plugin-Development.md` for current status and limitations.

## Planning and requirements

The master plan is `JJ-JEWEL-CAD_100_Phases_10-15_Tasks_Each.pdf`, with the 1,000-task tracker at `docs/plan/phase-tracker.md`. Request-specific Phase 01–06 trackers/reports are in `docs/development/`. PDF-plan P001 discovery remains gated; request-specific Phase 01 is In Progress with external verification pending, and Phases 02 and 03 remain in progress. Request-specific Phases 04 and 05 are separately authorized and in progress; request-specific Phase 06 is separately authorized and in progress. They do not change PDF-plan P004 (Shared domain and contracts foundation), P009 (Rhino SDK feasibility/plugin lifecycle), P021/P022 (jewellery domain and ring library), mark earlier phases complete, or authorize Phase 07.

See `CONTRIBUTING.md` for naming, security, and review rules, `LICENSES-AND-THIRD-PARTY-NOTICES.md` for dependency notices, and `docs/decisions/ADR-0002-dotnet-rhinocommon-target.md` for the user-approved target choice and remaining runtime validation.
