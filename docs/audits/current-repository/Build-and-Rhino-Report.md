# Actual build and Rhino 8 integration report

Audited repository: `ff227c1c6fb5087f3d16361b4dc1dfc947e5761b`. This report adds no product code. Status vocabulary is that requested by the user; lack of a runtime test is never converted into success.

## Build environment and actual attempts

**BLOCKED BY EXTERNAL DEPENDENCY.** Host is Debian GNU/Linux 12, x86_64. `command -v dotnet msbuild csc mono devenv` found none. No Visual Studio installation is available on this Linux host. Searches of standard tool roots found no dotnet/Rhino installation. A licensed Windows Rhino instance is not accessible to this session. Rhino version therefore cannot be read.

`Build-Attempts.json` preserves exact commands and outcomes for ten attempts: SDK information/listing, MSBuild/Visual Studio probes, solution restore, solution build, customer build, owner build, plugin build and solution tests. Every attempt is recorded with `process_started: false`, exit-code sentinel 127 and executable-not-found explanation. There was **no compiler invocation**, so no C# compiler diagnostic, restored package graph or TRX file exists. These are launch failures, not failed compilation results.

| Artifact | Project | Declared target | Actual result |
|---|---|---|---|
| Customer WPF | `src/Desktop/JJ.JewelCad.Customer/JJ.JewelCad.Customer.csproj` | net10.0-windows, UseWPF, EnableWindowsTargeting | BLOCKED BY EXTERNAL DEPENDENCY |
| Owner WPF | `src/Desktop/JJ.JewelCad.Owner/JJ.JewelCad.Owner.csproj` | net10.0-windows, UseWPF, EnableWindowsTargeting | BLOCKED BY EXTERNAL DEPENDENCY |
| Rhino plugin | `src/Rhino/JJ.JewelCad.RhinoPlugin/JJ.JewelCad.RhinoPlugin.csproj` | net8.0 | BLOCKED BY EXTERNAL DEPENDENCY |
| Domain/contracts/application | See Inventory.json project rows | netstandard2.0 | BLOCKED BY EXTERNAL DEPENDENCY |
| Infrastructure/AI/hosting and test projects | See Inventory.json | Primarily net10.0; exact project rows authoritative | BLOCKED BY EXTERNAL DEPENDENCY |

No `global.json` pins an SDK in the audited tree. Versions are centrally specified in `Directory.Packages.props`, including Microsoft.Extensions 10.0.0, xUnit 2.9.3, Test SDK 17.14.1, QRCoder 1.7.0 and ZXing.Net 0.16.11. Full direct dependency inventory is in `Repository-Inventory.md`/`Inventory.json`. NuGet restore/transitive compatibility/vulnerability review is unexecuted. Packaging dependencies are currently still in shared Infrastructure; they are not isolated from the CAD build.

The plugin conditionally references `$(RhinoSystemDir)\RhinoCommon.dll`, with Private=false and two Windows default paths. There is no RhinoCommon NuGet package fallback in that project. Without the actual local assembly/reference resolution it cannot demonstrate genuine Rhino 8 compatibility. Target net8.0 versus net10.0 desktop is an intentional process boundary, not by itself a proven compatibility defect.

## Practical qualified-host setup (procedure, NOT executed evidence)

1. Use Windows x64 supported by the chosen Rhino 8 service release; install licensed genuine Rhino 8. Record its full version and runtime configuration. Verify installed `RhinoCommon.dll` file/assembly version. Do not substitute rhino3dm for the Rhino host.
2. Install Microsoft .NET 10 SDK x64. Ensure required .NET 8 targeting/runtime support for the chosen Rhino plugin runtime. Visual Studio with .NET desktop/WPF development support is optional for CLI builds but useful for XAML debugging; alternatively install corresponding Build Tools. Use tooling that supports net10.0.
3. Restore through authorized NuGet connectivity. Do not hardcode secrets or change every target framework to bypass the sandbox restrictions. Prior sandbox Microsoft-host SDK downloads failed; the durable resolution is a qualified machine/runner or authorized SDK archive plus network access.
4. From the repository in PowerShell, run and preserve stdout, exit codes and binlogs:

```powershell
dotnet --info
dotnet --list-sdks
$rhino = 'C:\Program Files\Rhino 8\System'
Test-Path "$rhino\RhinoCommon.dll"  # must be True; correct path if installed elsewhere
(Get-Item "$rhino\RhinoCommon.dll").VersionInfo | Format-List FileVersion,ProductVersion
dotnet restore .\JJ-JEWEL-CAD.sln "-p:RhinoSystemDir=$rhino"
dotnet build .\JJ-JEWEL-CAD.sln -c Release "-p:RhinoSystemDir=$rhino" -bl:solution.binlog
dotnet build .\src\Desktop\JJ.JewelCad.Customer\JJ.JewelCad.Customer.csproj -c Release
dotnet build .\src\Desktop\JJ.JewelCad.Owner\JJ.JewelCad.Owner.csproj -c Release
dotnet build .\src\Rhino\JJ.JewelCad.RhinoPlugin\JJ.JewelCad.RhinoPlugin.csproj -c Release "-p:RhinoSystemDir=$rhino" -bl:rhino.binlog
dotnet test .\JJ-JEWEL-CAD.sln -c Release "-p:RhinoSystemDir=$rhino" --logger trx --results-directory TestResults
```

Compilation may expose additional issues. In particular, fix the known invalid Border content in a separate implementation change, then rebuild; do not mislabel these future commands as successful today. Binlogs can contain local paths/configuration: review before sharing.

5. Load the built `.rhp` and its required dependencies using Rhino's PlugInManager on the test host. Run the registered plugin status command from `Commands/JJPluginStatusCommand.cs` (verify its actual command name in source). Confirm plugin version/runtime and manual companion connection before attempting automation.
6. Configure actual AI endpoint/model and credential through secure UI/storage only; test consent and authentication. Public appsettings contain empty provider lists and null backend configuration; they are not live credentials.

## Rhino source implementation vs live verification

| Capability | Source evidence | Status and unexecuted test |
|---|---|---|
| Plugin startup/shutdown | `JJJewelCadPlugin.cs`, `OnLoad`, `OnShutdown`; `.rhp` build target in csproj | IMPLEMENTED BUT NOT RUNTIME VERIFIED; load/unload/version/dependency discovery unexecuted |
| IPC pipe | `RhinoIpcServer.cs`, `NamedPipeRhinoClient.cs`; current-user pipe, framed JSON, hello/version/session validation | IMPLEMENTED BUT NOT RUNTIME VERIFIED; real Windows handshake, disconnect, timeout and multi-client cases unexecuted |
| Dispatch | `RhinoCommandRegistry.cs`, `RhinoIpcDispatcher.cs`, UI-thread invocation and allow-listed handlers | IMPLEMENTED BUT NOT RUNTIME VERIFIED; actual request/response and thread affinity unexecuted |
| Document access | `CreateSnapshot`, document enumeration/query; `DocumentRevisionTracker.cs` | IMPLEMENTED BUT NOT RUNTIME VERIFIED; active/multiple/closed document switching unexecuted |
| Primitive geometry | Dispatcher uses AddPoint/AddSphere/AddLine, revisions and undo | IMPLEMENTED BUT NOT RUNTIME VERIFIED; no object appeared in an observed Rhino viewport |
| Jewellery geometry | `Rhino*GeometryEngine.cs` and `Rhino*CommandService.cs` | IMPLEMENTED BUT NOT RUNTIME VERIFIED; actual validity/units/editability unexecuted |
| Replacement | Ring/gemstone/setting/ornament/wristwear services stage new Breps and delete prior objects with cleanup paths | IMPLEMENTED BUT NOT RUNTIME VERIFIED; simulated host failure, rollback and unrelated-object preservation unexecuted |
| Selection/change feed | Client GetSelectedObjectIdsAsync/SetSelectionAsync/GetChangesAsync; tracker and dispatcher counterparts | IMPLEMENTED BUT NOT RUNTIME VERIFIED; two-way live selection/revision synchronization unexecuted |
| Errors | IPC malformed/session validation, cancellation/timeout logging; typed failure responses and service cleanup | IMPLEMENTED BUT NOT RUNTIME VERIFIED; live malformed frame, cancel, stale/reused approval and host error tests unexecuted |

`tests/JJ.JewelCad.Infrastructure.Tests/RhinoIpcProtocolTests.cs` declares tests such as `Negotiate_SelectsHighestCommonMinorVersion`, `Negotiate_RejectsAnUnsupportedMajorVersion`, and `EnvelopeAndTypedGeometryPayload_RoundTripWithSessionBinding`. They test contracts/source behavior when run; they do not load a Rhino plugin. They have not run here. Do not infer live integration from their existence or from Python dispatch checks.

Exact current Rhino 8 APIs require compilation against the installed SDK; prior 9.x source research alone does not establish binary compatibility. CurrentUserOnly and session nonces are not executable identity attestation. Approval caches are bounded/in-memory. Security claims require Windows threat-model/runtime tests.
