# Development Environment Setup

**Assessment date:** 2026-12-01 (UTC)
**Assessed host:** Arena sandbox at `/home/user/JJ-JEWEL-CAD-`
**Current branch:** `arena/1175af4c-jj-jewel-cad`, based on `491d4e8a13e3e0c01bbee9f744632b108cf0cc31`
**Status:** Updated host inventory and verification blockers for active request-specific Phase 04 Rhino integration and Phase 05 jewellery domain/ring band work; current C# product source remains unbuilt and untested.

## Last observed environment

A fresh bounded host probe for the current request confirms Debian GNU/Linux 12 (bookworm), Linux 6.1.158, x86_64. Request-specific Phase 04 Rhino integration is separately authorized while Phase 01–03 remain in progress; this authorization does not make the sandbox a qualified product workstation. `dotnet`, MSBuild, C# compiler, Visual Studio, PowerShell, Windows, Rhino 8, and `RhinoCommon.dll` are unavailable in the inspected paths. No Windows installation is present or accessible. The missing toolchain prevents Windows/WPF builds, tests, launch, and Rhino load/integration checks.

| Area | Last recorded result | Product consequence |
|---|---|---|
| OS/architecture | Debian GNU/Linux 12 (bookworm), Linux 6.1.158, x86_64; no Windows installation is present or accessible | Cannot run WPF/DPAPI or Rhino 8 desktop behavior here |
| .NET/IDE/MSBuild | `dotnet`, MSBuild, C# compiler and Visual Studio unavailable in the fresh probe | No C# restore/build/test result |
| Rhino 8 / RhinoCommon | No Rhino 8 installation or `RhinoCommon.dll` found in the fresh probe's inspected paths | Plugin cannot be load-tested on the sandbox |
| Git | `/usr/bin/git` (earlier inventory: Git 2.39.5); active workspace branch is fixed by Arena | Work remains on the active branch |
| Python | `/usr/bin/python3` (earlier inventory: Python 3.11.2) | Repository-only Python validators can run; they do not replace product builds |
| Node.js | `/usr/local/bin/node` (earlier inventory: Node.js 22.22.3) | Available for repository tooling only |
| Supabase | Development project `JJ-JEWEL-CAD` (`zyalizjipsisdohhktzk`, `ap-south-1`) was created earlier; no schema/policies/buckets/functions/keys were deployed | Backend services require separately configured deployments |
| Third-party AI | No live provider credential was supplied or used | Provider live calls are unavailable until explicitly configured |

Fresh-probe summary: `dotnet: unavailable`; no RhinoCommon assembly was found under the repository, `/usr/local`, or `/opt`. On the current tree, `python3 tools/validate_repository.py` and `python3 tools/validate_phase03.py` passed static inspection, and all six customer XAML files, both customer/test project files, and `app.manifest` (nine files) parsed as well-formed XML. .NET build/test/launch attempts stopped with shell exit 127 (`dotnet: command not found`), so no product build or C# test ran. These checks do not replace a product build. The earlier host assessment is preserved in [`../plan/environment-assessment.md`](../plan/environment-assessment.md).

## Current product targets and source status

The user explicitly selected:

- Customer and owner WPF: `net10.0-windows`.
- Rhino 8 RhinoCommon plugin: `net8.0`, with the .NET 8 lifecycle risk explicitly accepted.
- Shared Domain, Contracts and Application: `netstandard2.0`.

The solution, projects, customer/owner WPF source, infrastructure adapters, five test projects, and Rhino plugin/client source exist. Phase 03 added customer UI flows; the separately authorized Phase 04 source includes versioned/session-bound named-pipe IPC, a plugin lifecycle and revision tracker, an allow-listed dispatcher, and typed document/object/selection/change and point/sphere/line operations. The separately authorized Phase 05 source adds the unit-normalized jewellery domain foundation, protocol minor 2 `jewellery.operation.execute` create/regenerate/inspect handling, a genuine RhinoCommon ring-solid engine, guarded staged replacement, versioned in-object parameter persistence, and the customer ring band studio. The separately authorized Phase 06 source adds protocol minor 3 `ringdesign.operation.execute` create/regenerate/inspect handling, a 10-style advanced ring design domain module with deterministic stone-layout/collision feasibility, a genuine advanced-ring RhinoCommon geometry engine, guarded staged replacement, a local JSON ring design template library/store, and the customer advanced ring design workspace. Source presence does not prove restore/build compatibility, WPF launch, DPAPI operation, plugin load, Supabase configuration, or Rhino behavior. Request-specific Phase 01 is In Progress with external verification pending; Phases 02 and 03 remain in progress. The latest combined static-validator result (Phases 01–06 and project foundation) and product-toolchain limitations are recorded in `Phase-06-Report.md`; product build, C# tests, WPF launch, and Rhino integration remain blocked because `dotnet`, Windows/WPF, Rhino 8, and RhinoCommon are unavailable.

## Required qualified Windows/Rhino host

To perform the now-authorized product verification, provide a qualified Windows x64 host with:

1. .NET 10 SDK, Windows Desktop targeting pack, and a compatible Visual Studio/MSBuild environment.
2. Rhino 8 installation and exact service release recorded.
3. RhinoCommon assembly from that Rhino installation, with `RhinoSystemDir` set to its `System` directory.
4. Git checkout of the active branch and enough storage for SDK, desktop targeting pack, Rhino and package caches.
5. Separately deployed non-production Supabase schema/RLS/Storage/Edge Functions and explicit provider configuration for any opt-in live tests.

Do not place API keys, signing material, service-role keys, customer CAD files, or raw provider responses in test logs or the repository.

## Future host inventory commands

These are for a qualified host after verification is authorized; they were **not run** as part of the current implementation:

```powershell
Get-ComputerInfo | Select-Object WindowsProductName, WindowsVersion, OsBuildNumber, OsArchitecture
Get-Command dotnet, msbuild, csc, git -ErrorAction SilentlyContinue
dotnet --info
dotnet --list-sdks
dotnet --list-runtimes
git --version
git status --short --branch
where.exe Rhino.exe
```

Record the actual Rhino install path, exact Rhino build, `RhinoCommon.dll` version, and whether `JJ.JewelCad.RhinoPlugin.rhp` loads. Do not publish unnecessary account names, customer data, tokens, or private installation logs.

## Build/test entry points (blocked before execution)

On the qualified Windows/Rhino host, the documented commands are:

```powershell
dotnet build .\JJ-JEWEL-CAD.sln -p:RhinoSystemDir="C:\Program Files\Rhino 8\System"
dotnet test .\JJ-JEWEL-CAD.sln
```

The solution contains the Rhino plugin, so the RhinoCommon path must resolve for the solution build. Real Rhino document/geometry tests must run inside a qualified Rhino 8 host; unit tests and architecture tests do not prove plugin compatibility. The user has authorized verification, but .NET commands could not start in this sandbox (`dotnet: command not found`, exit 127) and Windows/Rhino integration checks require the unavailable host/toolchain.

See [Build Instructions](Build-Instructions.md), [Phase 01 status report](Phase-01-Report.md), [Phase 03 UI report](Phase-03-Report.md), [Phase 04 report](Phase-04-Report.md), [Phase 05 report](Phase-05-Report.md), [Rhino compatibility report](RhinoCompatibilityReport.md), and [ADR-0002](../decisions/ADR-0002-dotnet-rhinocommon-target.md).
