# Initial development environment assessment

**Date:** 2026-12-02 (UTC)
**Repository:** `/home/user/JJ-JEWEL-CAD-`
**Branch:** `arena/1175af4c-jj-jewel-cad` (active)

## Current status addendum

This document preserves the **initial** host assessment and records the current limitations. A fresh bounded probe confirms the same Debian 12 x86_64 sandbox and no .NET SDK, Windows/WPF host, Rhino 8, or RhinoCommon assembly in the inspected paths. The user selected WPF `net10.0-windows` and Rhino 8 plugin `net8.0`, explicitly accepted the .NET 8 lifecycle risk, authorized request-specific Phase 03 customer UI work, and separately authorized request-specific Phase 04 Rhino integration and Phase 05 jewellery domain/ring band work while earlier-phase review continues. A solution, C# projects, five test projects, expanded WPF sources, and Rhino client/plugin source exist. The latest combined repository-validator result and the source-only/runtime limitations are recorded in `docs/development/Phase-05-Report.md`; product build/test/launch attempts stop with shell exit 127 because `dotnet` is unavailable, so no product build or C# test ran. Request-specific Project Foundation Phase 01 is In Progress with host/owner evidence pending; Phases 02 and 03 are also in progress. PDF-plan P001 remains separately Blocked on its owner/evidence gate. The Phase 04 and Phase 05 authorizations do not change PDF-plan P001/P004/P009/P021/P022 statuses, complete request-specific Phases 01–04, or authorize Phase 06.

This is the result of the requested first action. Commands and filesystem searches were run before any application code was added. The result is a Linux documentation/test sandbox, not a Windows/Rhino development workstation.

| Area | Observed result | Consequence / next step |
|---|---|---|
| OS / architecture | Debian GNU/Linux 12 (bookworm), Linux x86_64 (`uname -a`: Linux 6.1.158). | Can author files and run cross-platform text/Python checks; cannot launch or manually test a WPF Windows desktop application. |
| .NET SDK | `dotnet` is not on `PATH`; `dotnet --info` cannot run; no common `/usr/share/dotnet`, `/usr/lib/dotnet`, `/opt/dotnet`, or user SDK installation was found. | A .NET build/test result is unavailable. Use a supported Windows build host with the selected SDK before claiming build success. |
| Visual Studio / MSBuild / C# tools | `devenv`, `msbuild`, `csc`, `mono`, `nuget`, `xbuild`, and PowerShell are unavailable; no installed package candidate was found for dotnet SDK/MSBuild/Mono. | WPF compilation and Windows Desktop targeting-pack validation are blocked. |
| WPF runtime/host | No Windows/PowerShell host or graphical desktop (`DISPLAY` and `WAYLAND_DISPLAY` unset). | No UI launch, accessibility, DPI, installer, or end-to-end test can be performed here. |
| Rhino 8 | No Rhino executable/application was found in the inspected common paths or filesystem search. | Rhino document, viewport, command, plugin lifecycle, geometry, and performance tests are blocked. |
| RhinoCommon SDK | No `RhinoCommon.dll` or SDK path was found. | Plugin references and exact target-framework compatibility must be validated on a Rhino 8 host against official Rhino developer material. Do not stub RhinoCommon or claim genuine CAD operations have run. |
| Supabase | Created `JJ-JEWEL-CAD` (project ref `zyalizjipsisdohhktzk`) in `ap-south-1` on the Free plan, at the user's request; Auth, DB, and Storage health checks returned `ACTIVE_HEALTHY`. No migrations, buckets, functions, or API keys were added. | Treat it as non-production until confirmed. Backend schema/RLS implementation remains for later phases; use a separate production project only after explicit approval. |
| AI/3D service credentials | No provider/API credential was supplied or used. | Live calls, billing/quota, and provider smoke tests are not available; keep integrations disabled/unverified until customer/owner configuration and official capability review. |
| Repository at start | Only the supplied 125 KiB master-build-plan PDF was present; branch was clean before work. | Work began on the current active branch. No other branch was created or checked out. |

## Verification commands/results

- `dotnet --info` → `dotnet: command not found`.
- `command -v msbuild csc mono nuget devenv xbuild powershell.exe Rhino.exe rhino` → unavailable.
- `find / -iname 'RhinoCommon.dll' -o -iname 'Rhino.exe' -o -iname 'RhinoCommon'` → no matches.
- `dpkg-query` and `apt-cache policy` for dotnet SDK/MSBuild/Mono → no installed packages or candidates reported.
- `uname -a` and `/etc/os-release` → Debian 12 x86_64.

## Rhino 8 framework evidence reviewed

On 2026-12-01, inspected McNeel's current [`Moving to .NET Core` guide](https://github.com/mcneel/developer.rhino3d.com/blob/d448ac8ac9f1e9519a3dff7a3400b03067bdd2c6/content/en/guides/rhinocommon/moving-to-dotnet-core/index.md) at repository commit `d448ac8` (2026-11-30). It says Rhino 8.20 installs/defaults to .NET 8.0.14 or later and recommends plugin target `net8.0` for Rhino 8's .NET Core runtime. It marks the Windows `net48` fallback as deprecated and advises avoiding it for new work. Its Rhino 9 guidance recommends `net10.0`.

Microsoft's [`dotnet/core` release table](https://github.com/dotnet/core/blob/5622e486c7f432309d62c2f9c15dcd7e9aca45c6/releases.md), inspected at commit `5622e48` (2026-11-19), lists .NET 8 EOL on 2026-11-10, .NET 7 EOL on 2024-05-14, and .NET 10 LTS active through 2028-11-14. McNeel's older Rhino 8 sample commit [`8462fc3`](https://github.com/mcneel/rhino-developer-samples/commit/8462fc3487f8b7a58595ef73f6a5c09f92717f60) uses `net7.0-windows;net48`; the Rhino 9 sample commit [`49b52d4`](https://github.com/mcneel/rhino-developer-samples/commit/49b52d4590ea445cfc4d245986d8f736e64b029d) uses `net9.0-windows;net48`, differing from the current guide. Treat sample project files as historical examples, not target authority.

**Result at initial assessment:** Current vendor guidance pointed Rhino 8 at .NET 8, but that runtime reached Microsoft EOL on 2026-11-10; the alternative `net48` path is deprecated. .NET 10 is supported by Microsoft but the current Rhino guide recommends it for Rhino 9, not Rhino 8. The user subsequently selected `net8.0` for the Rhino 8 plugin and explicitly accepted the lifecycle risk, while selecting `net10.0-windows` for WPF. This user choice allows implementation to proceed but does not verify compatibility. A qualified Windows/Rhino build/load test remains required; verification is authorized but the current sandbox lacks that host. Do not change the user's Rhino 8 or TFM choice implicitly. See [ADR-0002](../decisions/ADR-0002-dotnet-rhinocommon-target.md).

## Blockers and practical next steps

1. **Windows/.NET:** provide a Windows x64 host with the supported .NET SDK and Windows Desktop targeting pack; capture `dotnet --info`; build the solution and run the full test suite there.
2. **Rhino 8:** install a licensed Rhino 8 build on that host, install/reference the official RhinoCommon SDK, record the exact service release/API and supported plugin target, then run plugin load/real geometry/IPC tests.
3. **External APIs/legal:** verify current provider endpoints, model IDs/capabilities, pricing/quotas/licences/data policies from official sources; use only owner/customer-provided opt-in credentials for live smoke tests.
4. **Backend:** choose a non-production Supabase project explicitly before making migrations or configuration changes; never put service-role/signing secrets in the repository or desktop EXEs.

These are environmental/product blockers, not passing tests. They are tracked in `docs/requirements/open-decisions.md` and `docs/plan/phase-tracker.md`.

## Refreshed inventory for the requested Phase 01 checklist

**Refresh date:** 2026-12-02 (UTC). The checks below were rerun for the user-provided Phase 01 tasks; they confirm the earlier host assessment.

| Check | Observed result |
|---|---|
| OS and Windows availability | Debian GNU/Linux 12 (bookworm), kernel `6.1.158`, x86_64. No Windows host or installed Windows build was available to query, so a Windows version cannot be supplied from this sandbox. |
| .NET, IDE, compiler and test runner | `dotnet`, `msbuild`, `csc`, `mcs`, Mono, NuGet, `vstest.console`, `vswhere`, Visual Studio (`devenv`), PowerShell and Wine are unavailable. SDK/runtime versions therefore cannot be listed. |
| Rhino 8 / RhinoCommon | No Rhino installation or `RhinoCommon.dll` found in common paths or the bounded filesystem search; only the ADR text matched the broad `rhinocommon` filename query. No Rhino installation path exists to report. |
| Git and branch | Git `2.39.5` at `/usr/bin/git`; `origin` points to the GitHub project; local Git author name/email are configured. Active branch is `arena/1175af4c-jj-jewel-cad`, based on `491d4e8a13e3e0c01bbee9f744632b108cf0cc31`. The workspace branch is fixed and was not switched or renamed. `.gitignore`, `.gitattributes`, `.editorconfig`, and CODEOWNERS are present. |
| Checkout state | Foundation commit `67facb757ff92e074ba7a81b481bc3f28b4432dc` is on the active branch. Its fresh local clone checked out cleanly and passed the repository validators; no product build was possible. The current workspace branch was not switched or renamed. |
| Git LFS | `git-lfs` unavailable. Current checkout is approximately 2.7 MiB and the plan PDF is 127,837 bytes (about 125 KiB; `du -h` reports 128K); LFS is not required for current assets. |
| Other development tools | Python `3.11.2` at `/usr/bin/python3`; Node.js `22.22.3` at `/usr/local/bin/node`; npm `10.9.8` at `/usr/local/bin/npm`; GNU Make `4.3` at `/usr/bin/make`; GCC `12.2.0` at `/usr/bin/gcc`. Docker/Podman unavailable. These do not replace the mandatory C#/.NET/WPF toolchain. |
| Resources | 2 logical CPU cores; approximately 3.8 GiB RAM; 21 GiB root filesystem with about 20 GiB free at inspection. |
| GitHub CI | GitHub Actions workflow `.github/workflows/repository-validation.yml` is configured for repository validators only. A hosted workflow execution is not available as local build evidence and does not build .NET/Rhino. |

At initial assessment the application solution, C# projects, WPF apps, Rhino plugin, and product test assemblies were absent; they have since been authored on the active branch. Current customer UI changes and additional tests are also authored, but compilation/runtime status is unverified. Verification is authorized, and build/test attempts must be recorded; this sandbox lacks the required .NET/Windows/Rhino tools. See `docs/development/Phase-01-Report.md` and `docs/development/Phase-03-Report.md` for current status.
