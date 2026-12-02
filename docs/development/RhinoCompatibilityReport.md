# Rhino 8 Compatibility Report

**Report date:** 2026-12-01 (UTC)
**Status:** **UNVERIFIED — source implementation only**
**Branch:** `arena/1175af4c-jj-jewel-cad` (active)
**Base commit:** `491d4e8a13e3e0c01bbee9f744632b108cf0cc31`

## Summary

The user-selected Rhino plugin target remains **`net8.0`** for a Rhino 8 host. The user explicitly accepted the .NET 8 lifecycle risk so implementation could proceed. That decision is not evidence that this source compiles against a particular Rhino 8 service release or that Rhino loads the resulting `.rhp`.

McNeel's current `Moving to .NET Core` guidance was inspected at repository commit `d448ac8` on 2026-12-01. It describes .NET 8 for Rhino 8.20 and recommends `net8.0` for Rhino 8 plugins. The host-side requirements are not available in this Debian 12 sandbox: there is no .NET SDK/MSBuild, Rhino 8 installation, or `RhinoCommon.dll`. Consequently, no target-framework compatibility, API signature, plugin load, IPC, document, geometry, or undo claim has been verified by a build or runtime test.

## Evidence and confidence

| Area | Evidence available | Result |
|---|---|---|
| Selected plugin TFM | User decision recorded in ADR-0002 and `src/Rhino/JJ.JewelCad.RhinoPlugin/JJ.JewelCad.RhinoPlugin.csproj` | `net8.0` is preserved; compatibility is not proven by selection alone. |
| Vendor framework guidance | McNeel guide at commit `d448ac8`; see [Rhino compatibility references](RhinoSdkVersionInfo.md) | Guidance supports investigating `net8.0` for Rhino 8.20; it is not a build result for this checkout. |
| Exact Rhino/RhinoCommon version | No Rhino executable or `RhinoCommon.dll` was found in the inspected host paths | Unknown; no reference assembly was available. |
| C# plugin build | `dotnet`, MSBuild, and C# compilers are unavailable | Not run; build is blocked before compilation. |
| Rhino load / live behavior | No Rhino 8 host is available | Not run; no plugin load, IPC, real document, geometry, or undo evidence exists. |
| Repository checks | See `Phase-04-Report.md` for the latest exact static-validator result | Static checks are source/document inspection only and do not establish compatibility. |

## Compatibility constraints

- The selected plugin target is .NET 8 (`net8.0`). Microsoft .NET 8 support ended on 2026-11-10; the user accepted that lifecycle risk. Do not silently change the selected target.
- Rhino 8 service releases and installed runtime/API versions may differ. Record the exact Rhino build and `RhinoCommon.dll` file/product version from the qualified test host.
- McNeel sample projects are reference examples, not a compatibility guarantee for this project. The Rhino 8 sample snapshot inspected earlier targets `net7.0-windows;net48`; the current guide and this project target differ from that historical example.
- The plugin source uses RhinoCommon event, document, object enumeration, selection, geometry, and UI-thread APIs. Their signatures and runtime behavior remain unverified until compiled against the installed vendor assembly and tested inside Rhino.
- The named-pipe `CurrentUserOnly` behavior, plugin lifecycle, document event delivery, undo-record behavior, unload/reload behavior, and desktop/plugin serialization compatibility all require Windows/Rhino validation.

## Required verification before a compatibility claim

On a qualified Windows x64 machine with Rhino 8 installed:

1. Record Windows build, `dotnet --info`, exact Rhino version/service release, and the installed `RhinoCommon.dll` version/path.
2. Build the solution and the plugin with `RhinoSystemDir` pointing to that exact Rhino installation; record command, exit code, warnings, and artifact versions.
3. Load `JJ.JewelCad.RhinoPlugin.rhp` in that host, run `JJCADDESKSTATUS`, and confirm clean load/shutdown and managed dependency resolution.
4. Exercise the named-pipe client/server handshake, session/version/correlation checks, cancellation/disconnect, limits, and malformed frames on Windows.
5. In disposable documents, test open/close/change tracking, active and non-active document targeting, object listing/inspection, selection, point/sphere/line creation, stale revision rejection, approval replay, undo, and redraw.
6. Repeat after Rhino restart and plugin reload; preserve redacted evidence without customer CAD data, credentials, or private payloads.

Do not mark this report verified until the exact host build and runtime evidence are recorded. This request-specific Phase 04 integration work does not mark request-specific Phases 01–03 complete and does not change the separate PDF-derived P004 or P009 statuses.
