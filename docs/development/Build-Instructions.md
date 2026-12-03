# Build and Verification Instructions

**Status:** Request-specific Phase 03 remains in progress; the user has separately authorized request-specific Phase 04 Rhino IPC integration work and request-specific Phase 05 jewellery domain/ring band work. Verification is authorized. Product build is blocked in this Debian 12 sandbox because the .NET SDK/MSBuild, Windows Desktop host, Rhino 8, and RhinoCommon are unavailable. The Windows/Rhino commands below are not runnable here and have not passed; source presence is not build or runtime evidence.

## Project targets

- Customer and owner WPF applications: `net10.0-windows` (preserved; Windows targeting is enabled for cross-target evaluation).
- Rhino 8 RhinoCommon plugin: `net8.0` (the user explicitly accepted the .NET 8 lifecycle risk; compatibility remains unverified).
- Shared domain, application, and contracts: `netstandard2.0`.
- Other infrastructure and service libraries: `net10.0`.
- Customer UI tests: `net10.0-windows`, WPF-enabled; they require a compatible Windows Desktop test host.

These are user-selected implementation targets, not confirmed compatibility results. The Rhino plugin references the `RhinoCommon.dll` installed with Rhino 8 and does not copy or redistribute that vendor assembly. See [Rhino Plugin Development](../architecture/Rhino-Plugin-Development.md) for the current boundary, lifecycle, IPC behavior, limitations, and host-check plan.

## Qualified Windows/Rhino build commands

Use a Windows x64 development host with the .NET 10 SDK, Windows Desktop targeting pack, and Rhino 8. Set `RhinoSystemDir` to the actual Rhino 8 `System` directory. Run:

```powershell
dotnet restore .\JJ-JEWEL-CAD.sln -p:RhinoSystemDir="C:\Program Files\Rhino 8\System"
dotnet build .\src\Desktop\JJ.JewelCad.Customer\JJ.JewelCad.Customer.csproj --no-restore
dotnet build .\src\Desktop\JJ.JewelCad.Owner\JJ.JewelCad.Owner.csproj --no-restore
dotnet build .\src\Rhino\JJ.JewelCad.RhinoPlugin\JJ.JewelCad.RhinoPlugin.csproj -p:RhinoSystemDir="C:\Program Files\Rhino 8\System"
dotnet build .\JJ-JEWEL-CAD.sln --no-restore -p:RhinoSystemDir="C:\Program Files\Rhino 8\System"
dotnet test .\JJ-JEWEL-CAD.sln --no-build
```

Adjust the install path to the actual qualified host. If a test-only build is needed, use `dotnet test .\tests\JJ.JewelCad.Customer.Tests\JJ.JewelCad.Customer.Tests.csproj` on Windows. Record restore/build/test exit codes and SDK, Windows, Rhino, and RhinoCommon versions. The solution build includes the Rhino plugin and therefore needs RhinoCommon to resolve.

The plugin project emits `JJ.JewelCad.RhinoPlugin.rhp`; keep its managed dependencies adjacent. Rhino supplies `RhinoCommon.dll`. Build success alone does not establish that the plugin loads or mutates a real document correctly.

## Manual Phase 03 verification checklist (Windows + Rhino 8)

After a successful build, capture actual results for each item; do not mark a check complete from source inspection alone.

1. Launch the customer app; verify first-run defaults and restore of size, location, maximized state, panel widths, and panel visibility after closing/reopening.
2. Change monitor DPI, resize the app, move it between monitors, test an off-screen saved location, and check that the title, menu, tool list, AI panel, and status bar remain usable.
3. Exercise Dark, Light, System, and Windows high-contrast modes; inspect keyboard focus, tab order, screen-reader names, disabled controls, and contrast.
4. Exercise File/View/Rhino/AI menus, toolbar actions, Ctrl+S, F5, Ctrl+Enter, Ctrl+N, Ctrl+K, Ctrl+1, Ctrl+2, and Esc. Search tool names/categories and confirm unavailable jewellery tools have no executable command.
5. Verify the center panel reports the real Rhino session/document state and never displays a simulated viewport. Test connect, disconnect, document changes, and revisions against the installed Rhino 8 plugin.
6. Configure an explicitly approved AI provider in a non-production environment. Test secure credential status/store/clear, provider/model selection, brief limits, text-only attachment limits, consent, cancellation, provider errors, and session-only history. Do not claim general chat, image/PDF attachments, or free-form responses are supported.
7. Review the exact typed plan, reject it, approve it, cancel execution, change the active user/document/revision before execution, and confirm those stale contexts are rejected. Verify supported point/sphere/line operations through the genuine Rhino plugin and inspect resulting Rhino geometry and undo behavior.
8. Run the Windows test suite and UI automation. Preserve logs/screenshots without credentials, customer CAD data, provider secrets, or raw private prompts.

## Manual Phase 05 verification checklist (qualified Windows + Rhino 8)

After a successful product build and the Phase 04 checklist, verify the typed ring-band operations in a disposable Rhino 8 session. Record exact Windows, .NET SDK, Rhino service-release, and `RhinoCommon.dll` versions. The current code is not verified by source inspection.

1. Reconnect after negotiation at protocol minor 4 (Phase 07); confirm a pre-minor-2 peer is refused for ring-band operations, a pre-minor-3 peer is refused for ring design operations, and a pre-minor-4 peer is refused for gemstone operations, each with `ipc.feature.unavailable` and before any geometry work.
2. Create all eight ring profiles (flat, rounded, round, half-round, square, rectangular, oval, tapered) with realistic dimensions; confirm each yields one closed solid Brep with finite positive volume.
3. Regenerate an existing managed component; confirm the new solid is created and the previous object is removed only after the replacement exists, as one undoable step.
4. Inspect the managed component; confirm persisted parameter round-trip (display name, parameter version, JSON payload, fingerprint) and refusal on tampered or inconsistent fingerprint/version state.
5. Attempt regeneration when the managed component is missing, locked, hidden, ambiguous, or is not a closed solid; confirm refusal without touching existing geometry and that references are reported.
6. Force a staged replacement failure (for example, by deleting the previous object between checks); confirm partial-failure reporting with explicit geometry references and revision.
7. Disconnect or lose the pipe response after mutation; confirm the desktop reports an uncertain outcome and does not retry automatically; confirm undo restores the previous state as one action.
8. Verify the customer UI: dimension validation messages, ISO/US size preview, confirmation dialog content (document and revision), DPI at 100/150/200%, keyboard navigation to all ring-studio controls, and that cancel sends nothing to Rhino.

## Manual Phase 07 verification checklist (qualified Windows + Rhino 8)

After a successful build and the Phase 05/06 checklists, verify the typed gemstone operations in a disposable Rhino 8 session. Record exact Windows, .NET SDK, Rhino service-release, and `RhinoCommon.dll` versions. The current source is not verified by inspection alone.

1. Negotiate protocol minor 4 and confirm a pre-minor-4 peer is refused with `ipc.feature.unavailable` before any geometry work.
2. Create one gemstone per cut family (round brilliant, step, mixed, rose, single, cabochon) across several shapes; confirm each yields exactly one closed solid Brep with a finite positive measured volume and no degenerate faces.
3. Compare the reported `MeasuredVolumeCubicMillimeters` and the advisory carat estimate against an independent volume calculation; confirm the estimate is labelled as an approximation and that its density source is displayed.
4. Regenerate a managed gemstone; confirm staged add-then-swap, single undo step, and that a failed regeneration leaves the previous solid untouched.
5. Inspect the component; confirm persisted parameters, version, fingerprint, and volume round-trip, and that a tampered fingerprint or version is refused.
6. Attempt a second mutation with a replayed approval ID; confirm `approval.already_used` and no geometry change.
7. Exercise the catalogue: save, search, load, duplicate detection, delete, export, import (merge and replace), a corrupted file (moved aside, entries skipped, diagnostics shown), an oversized file (refused), and a newer schema version (refused).
8. Verify the customer UI: per-field numeric validation, derived-depth readout, estimate labelling, confirmation dialog content, DPI 100/150/200 %, keyboard access to every gemstone control, and that cancel sends nothing to Rhino.

## Manual Phase 04 verification checklist (qualified Windows + Rhino 8)

After a successful product build, test the desktop named-pipe client and Rhino plugin in a disposable environment. Record exact Windows, .NET SDK, Rhino service-release, and `RhinoCommon.dll` versions. The current code is not verified by source inspection.

1. Load the plugin and run `JJCADDESKSTATUS`; confirm startup, shutdown, and managed dependency resolution.
2. Connect the desktop client; verify hello negotiation, selected major/minor version, connection-scoped session binding, request/correlation matching, bounded frames, malformed/oversized-frame rejection, cancellation, disconnect, and reconnect.
3. Open multiple Rhino documents before and after plugin load; verify active/non-active snapshots, document listing and explicit document targeting. Confirm runtime serial IDs are treated as session-scoped only.
4. Test object list paging and inspection, selection get/replace/add/remove/clear, and change-feed cursors/truncation across document open/close, object changes, property changes, and selection changes.
5. Execute explicitly approved point, sphere, and line operations in disposable documents. Verify coordinate/radius/tolerance checks, exact document/revision binding, approval replay rejection, undo-record failure (no mutation), one-step undo behavior, returned object ID, revision update, and redraw.
6. Disconnect during a request, cancel before dispatch, unload/reload the plugin, and restart Rhino. Confirm ambiguous mutation outcomes require refresh and are never blindly retried.
7. Inspect the redacted JSON-lines log and confirm no IPC payload, file path, CAD geometry, provider secret, token, exception message, or exception stack is recorded.

The same-user pipe option is not executable identity attestation or cryptographic peer authentication. This test plan does not imply a security review has passed; review the limitations in [Rhino Plugin Development](../architecture/Rhino-Plugin-Development.md).

## Configuration and security notes

Configure Supabase public client settings through protected deployment/environment configuration. Production inputs include `JJ_Supabase__ProjectUrl`, `JJ_Supabase__PublicKey`, and public ECDSA entitlement verification key `JJ_Licensing__EntitlementVerificationPublicKeySpki`. Configure enabled provider metadata under indexed `JJ_AiProviders__Providers__N__...` keys. Enter provider API credentials in the customer app so Windows CurrentUser DPAPI can store them under the configured opaque `SecretReference`.

Do not put Supabase service-role keys, database passwords, signing private keys, or provider credentials in source, appsettings files, or desktop binaries. Owner operations require deployed Edge Functions with server-side role checks and audit persistence. Database workflows require deployed migrations/RLS and Storage policies; those have not been deployed by this source work.

## Current verification and blockers

The host assessment is Debian GNU/Linux 12 x86_64. `dotnet`, MSBuild, C# compiler, Visual Studio, PowerShell, Windows/WPF, Rhino 8, and `RhinoCommon.dll` are unavailable in the inspected paths. Therefore the customer/owner/plugin/solution builds, C# tests, WPF launch, UI interaction, DPI/resizing check, Rhino load/geometry test, and provider integration test are blocked here. Only source/XML/static-validator checks that actually ran may be reported as passed; they do not compile C# or validate WPF bindings.

Request-specific Phase 01 is In Progress with external verification pending; Phase 02, Phase 03, Phase 04, Phase 05, and Phase 06 remain in progress. Phase 04 Rhino IPC work, Phase 05 jewellery domain/ring band work, and Phase 06 advanced ring designing/ring creation tools work are separately authorized and in progress; those authorizations do not complete earlier phases or authorize Phase 07. Repository validators are static checks only and do not replace a Windows/.NET/Rhino product build, C# tests, plugin load, or live operation evidence.

See [Environment Setup](Environment-Setup.md), [Phase 01 status report](Phase-01-Report.md), [Phase 03 UI report](Phase-03-Report.md), [Phase 04 report](Phase-04-Report.md), [Phase 05 report](Phase-05-Report.md), [Rhino compatibility report](RhinoCompatibilityReport.md), and [ADR-0002](../decisions/ADR-0002-dotnet-rhinocommon-target.md).
