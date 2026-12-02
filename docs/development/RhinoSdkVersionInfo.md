# Rhino SDK and Version Information

**Last reviewed:** 2026-12-01 (UTC)
**Status:** Vendor references reviewed; installed SDK/version **not available or verified**.

## This checkout

| Item | Value | Evidence / limitation |
|---|---|---|
| Rhino product target | Rhino 8 | User-selected host product; no Rhino executable is installed in the sandbox. |
| Plugin target framework | `net8.0` | Preserved in `src/Rhino/JJ.JewelCad.RhinoPlugin/JJ.JewelCad.RhinoPlugin.csproj`; not compiled here. |
| RhinoCommon reference path | `RhinoSystemDir` or documented Rhino 8 default install paths | No path resolved in this environment; the project intentionally does not copy the host's `RhinoCommon.dll`. |
| Installed Rhino service release | Unknown | No Rhino 8 executable/installation is available to query. |
| Installed RhinoCommon assembly version | Unknown | No `RhinoCommon.dll` was found under the inspected repository, `/usr/local`, or `/opt` paths. |
| .NET SDK/MSBuild used for plugin | None | `dotnet`, MSBuild, and C# compiler are unavailable; no product build was run. |
| Plugin load result | Not run | Requires a qualified Rhino 8 host. |

## Vendor references inspected

1. McNeel's [Moving to .NET Core guide](https://github.com/mcneel/developer.rhino3d.com/blob/d448ac8ac9f1e9519a3dff7a3400b03067bdd2c6/content/en/guides/rhinocommon/moving-to-dotnet-core/index.md), at repository commit `d448ac8` (2026-11-30), states that Rhino 8.20 installs/defaults to .NET 8.0.14 or later and recommends `net8.0` for Rhino 8 plugins. This is vendor guidance, not a compile/load result for this plugin.
2. McNeel's [Rhino 8 developer-samples snapshot](https://github.com/mcneel/rhino-developer-samples/tree/8462fc3487f8b7a58595ef73f6a5c09f92717f60), commit `8462fc3`, includes a historical sample project targeting `net7.0-windows;net48` and referring to RhinoCommon `8.9.24194.18121`. It provides examples only and must not be treated as current target authority.
3. McNeel's [Rhino 9 developer-samples snapshot](https://github.com/mcneel/rhino-developer-samples/tree/49b52d4590ea445cfc4d245986d8f736e64b029d), commit `49b52d4`, was inspected as a later sample reference. It is not a Rhino 8 compatibility source.
4. McNeel's Rhino 8 [`SampleCsEventHandlers.cs`](https://github.com/mcneel/rhino-developer-samples/blob/8462fc3487f8b7a58595ef73f6a5c09f92717f60/rhinocommon/cs/SampleCsEventWatcher/SampleCsEventHandlers.cs) declares `ReplaceRhinoObject` with `RhinoReplaceObjectEventArgs`; the [`SampleCsObjectEnumerator.cs`](https://github.com/mcneel/rhino-developer-samples/blob/8462fc3487f8b7a58595ef73f6a5c09f92717f60/rhinocommon/cs/SampleCsCommands/SampleCsObjectEnumerator.cs) and [`SampleCsInvertSelected.cs`](https://github.com/mcneel/rhino-developer-samples/blob/8462fc3487f8b7a58595ef73f6a5c09f92717f60/rhinocommon/cs/SampleCsCommands/SampleCsInvertSelected.cs) show object enumeration and selection patterns. The current source reflects the replace-event argument type. These examples do not prove that all plugin calls compile against the actual installed Rhino 8 assembly or verify runtime behavior.

Microsoft .NET release information inspected at commit `5622e48` lists .NET 8 end of support as **2026-11-10**. The user explicitly accepted this lifecycle risk while choosing `net8.0`; the decision is recorded in `docs/decisions/ADR-0002-dotnet-rhinocommon-target.md`. Do not retarget without authorization.

## Reproduce the version inventory on a qualified host

Run from a Windows x64 checkout after Rhino 8 and the .NET SDK are installed:

```powershell
Get-ComputerInfo | Select-Object WindowsProductName, WindowsVersion, OsBuildNumber, OsArchitecture
dotnet --info
dotnet --list-sdks
$rhinoSystem = 'C:\Program Files\Rhino 8\System'
(Get-Item (Join-Path $rhinoSystem 'RhinoCommon.dll')).VersionInfo |
  Select-Object FileVersion, ProductVersion, FileName
& (Join-Path $rhinoSystem 'Rhino.exe') /nosplash
```

Adjust `RhinoSystemDir` to the actual host path. Record the observed Rhino version shown by the application and the assembly version/file version from the actual file; do not infer either from sample projects or the target framework.

Then run:

```powershell
dotnet build .\src\Rhino\JJ.JewelCad.RhinoPlugin\JJ.JewelCad.RhinoPlugin.csproj `
  -p:RhinoSystemDir="$rhinoSystem"
```

No command above has been executed in this sandbox. The exact SDK and RhinoCommon versions remain **unknown**, not merely unreported.
