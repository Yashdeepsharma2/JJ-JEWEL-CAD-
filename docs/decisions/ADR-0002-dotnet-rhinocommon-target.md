# ADR-0002 — .NET and RhinoCommon target compatibility

- **Status:** **User-selected implementation targets; compatibility remains unverified**
- **Date:** 2026-12-01
- **Decision owners:** Engineering and product owner

## Context

The desktop applications must be C# WPF and the Rhino 8 plugin must use genuine RhinoCommon. Rhino plugin loading, the supported .NET target, SDK/reference layout, Windows Desktop targeting pack, and compatibility across Rhino service releases must be confirmed before creating a pinned SDK policy. This sandbox is Debian 12 x86_64 and has no `dotnet`, MSBuild, Visual Studio, Windows/WPF host, Rhino 8, or `RhinoCommon.dll`.

## Decision

At the user's explicit direction, use **`net10.0-windows` for both WPF applications** and **`net8.0` for the Rhino 8 RhinoCommon plugin**. The user has explicitly accepted the .NET 8 support-lifecycle risk so Phase 02 implementation can proceed. Do not silently change these targets.

This is an implementation choice, not verified compatibility. The official RhinoCommon reference, Windows SDK/targeting pack, plugin packaging, WPF startup, Rhino load, document access, and cross-process IPC still require later verification on a qualified Windows/Rhino 8 host. The earlier Phase 01 gate remains unverified; the user explicitly overrode it for Phase 02 code work.

## Preliminary compatibility evidence reviewed (2026-12-01)

The McNeel-maintained [Rhino and Grasshopper developer samples](https://github.com/mcneel/rhino-developer-samples) provide useful, but non-conclusive, project examples:

- In Rhino 8 branch commit [`8462fc3`](https://github.com/mcneel/rhino-developer-samples/commit/8462fc3487f8b7a58595ef73f6a5c09f92717f60) (2025-12-19), [`SampleCsCommands.csproj`](https://github.com/mcneel/rhino-developer-samples/blob/8462fc3487f8b7a58595ef73f6a5c09f92717f60/rhinocommon/cs/SampleCsCommands/SampleCsCommands.csproj) multi-targets `net7.0-windows;net48` and references RhinoCommon `8.9.24194.18121`.
- The same commit's [`SampleCsWpf.csproj`](https://github.com/mcneel/rhino-developer-samples/blob/8462fc3487f8b7a58595ef73f6a5c09f92717f60/rhinocommon/cs/SampleCsWpf/SampleCsWpf.csproj) multi-targets `net7.0-windows;net48`, enables WPF, and references RhinoCommon/RhinoWindows `8.13.24317.13001`.
- As a cross-check only, Rhino 9 branch commit [`49b52d4`](https://github.com/mcneel/rhino-developer-samples/commit/49b52d4590ea445cfc4d245986d8f736e64b029d) (2026-11-30) shows the corresponding RhinoCommon command and WPF sample projects multi-targeting `net9.0-windows;net48` with RhinoCommon/RhinoWindows `9.0.26300.9401`.

The current McNeel [`Moving to .NET Core` guide](https://github.com/mcneel/developer.rhino3d.com/blob/d448ac8ac9f1e9519a3dff7a3400b03067bdd2c6/content/en/guides/rhinocommon/moving-to-dotnet-core/index.md), from repository commit `d448ac8` (2026-11-30), states that Rhino 8.20 installs/defaults to .NET 8.0.14 or later and recommends `net8.0` for Rhino 8's .NET Core runtime. It describes the Windows `net48` fallback as deprecated and says to avoid it for new work. The same guide recommends `net10.0` for Rhino 9; that is not applicable unless the product owner changes the Rhino 8 requirement.

Microsoft's [`dotnet/core` release table](https://github.com/dotnet/core/blob/5622e486c7f432309d62c2f9c15dcd7e9aca45c6/releases.md) at commit `5622e48` (2026-11-19) lists .NET 8 end-of-support as 2026-11-10, .NET 7 end-of-support as 2024-05-14, and .NET 10 as active LTS through 2028-11-14. The [version 7 release record](https://github.com/dotnet/core/blob/5622e486c7f432309d62c2f9c15dcd7e9aca45c6/release-notes/7.0/README.md) confirms its 18-month STS support period.

**Interpretation and limitation:** The older Rhino 8 sample (2025-12-19) targets .NET 7, while current McNeel guidance recommends `net8.0`; the Rhino 9 sample's `net9.0` also differs from its guide's `net10.0` recommendation. Treat sample project files as historical examples, not target authority. The current guide points Rhino 8 toward .NET 8, but Microsoft support for .NET 8 ended on 2026-11-10. The user accepted that lifecycle risk for the Rhino 8 plugin and selected `net8.0`; the two WPF apps target `net10.0-windows`. The `net48` fallback appears in samples but the current guide explicitly deprecates it for new work. These targets remain unverified until a real Windows/Rhino build and load test is authorized and passes. Do not silently switch the product to Rhino 9 or another TFM.

## Alternatives considered

1. **Use `net10.0` for the Rhino 8 plugin:** not selected because current Rhino 8 guidance names `net8.0`; compatibility is unverified.
2. **Use legacy `net48`:** not selected; the current guide deprecates this fallback for new work.
3. **Isolate the plugin in another process/protocol:** retained as a contingency only if later vendor guidance or runtime testing requires isolation; it would require a separately reviewed local IPC/deployment boundary.

## Rationale

The source architecture is separated by process and versioned IPC, allowing WPF to use .NET 10 while Rhino 8 uses the user-approved .NET 8 plugin target. The user explicitly chose to proceed despite the .NET 8 EOL risk. Framework compatibility remains a runtime/plugin-load property and cannot be proven from source or from the historical Linux environment assessment.

## Consequences and risks

- `Directory.Build.props`, central package versions, project target frameworks, and a solution now exist; no `global.json` or deployment installer is claimed.
- .NET 8 is past end of support as of 2026-11-10. The user accepted this risk for the Rhino 8 plugin; it must remain visible in release/security planning.
- No restore/build/test, WPF startup, Rhino load, IPC, or geometry result is verified because the current sandbox lacks the .NET/Windows/Rhino toolchain. Static Phase 01/02 documentation validators pass; they do not prove product compatibility.

## Migration path

Keep the selected targets while Phase 02 remains in progress. Verification is authorized; when a qualified Windows/Rhino host is available, record exact OS/.NET/Rhino/RhinoCommon versions, restore/build/test, load the plugin, and exercise the IPC/geometry path. If Rhino changes its supported runtime, make a reviewed ADR change and migration plan rather than silently retargeting or changing the Rhino product requirement.

## Missing input / next step

The product owner has supplied the lifecycle-risk acceptance and target choice. The remaining blocker is a qualified Windows x64 development host with the .NET 10 SDK, Windows Desktop targeting pack, Rhino 8, and its official RhinoCommon assembly. The user has authorized verification. Once the host is available, capture `dotnet --info`, Rhino build/reference version, build/test output, and plugin-load/geometry evidence; until then this ADR records an implementation target, not a verified compatibility result.
