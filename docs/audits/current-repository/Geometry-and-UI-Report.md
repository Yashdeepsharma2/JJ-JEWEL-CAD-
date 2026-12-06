# Real geometry and WPF implementation report

Snapshot: `ff227c1`. No real geometry or WPF runtime test was possible on this host. Source paths below identify candidates for qualified-host verification, not demonstrated successful outputs.

## Required actual geometry tests

**Common result for every row: BLOCKED BY EXTERNAL DEPENDENCY.** No licensed Rhino 8 host, RhinoCommon binary or C# toolchain was available. No geometry was generated, displayed, edited, measured, saved or reopened in this audit. Test-suite paths identify authored tests, all C# suites UNEXECUTED. Domain/protocol tests are not live geometry tests.

All host paths below are under `src/Rhino/JJ.JewelCad.RhinoPlugin/`; all test paths below are under `tests/`.

| Requested geometry | Implementation evidence | Authored test evidence | Required live acceptance, unexecuted |
|---|---|---|---|
| Ring | `RhinoRingDesignGeometryEngine.cs`, `RhinoRingDesignCommandService.cs` | `JJ.JewelCad.Domain.Tests/RingDesignParametersTests.cs`; `JJ.JewelCad.Infrastructure.Tests/RhinoRingDesignProtocolTests.cs` | Create complete ring, inspect nonempty valid document objects, alter parameters, undo, save/reopen |
| Ring shank | `RhinoRingBandGeometryEngine.cs`; CreateShank/LoftBand in `RhinoRingDesignGeometryEngine.cs` | `JJ.JewelCad.Domain.Tests/RingBandParametersTests.cs` | Check actual inner size/thickness/unit conversion and editable Brep, not a screenshot |
| Ring head | Create/build logic in `RhinoRingDesignGeometryEngine.cs`; `Domain/RingHeadParameters.cs` | `JJ.JewelCad.Domain.Tests/RingDesignParametersTests.cs` | Verify head/shoulder topology and geometry modification for supported style |
| Gemstone | `RhinoGemstoneGeometryEngine.cs`, `RhinoGemstoneCommandService.cs` | `JJ.JewelCad.Application.Tests/GemstoneMeshBuilderTests.cs`; `JJ.JewelCad.Application.Tests/GemstoneCatalogueTests.cs` | Create supported cut, inspect geometry/volume and parameter regeneration; editable faceted geometry is not necessarily analytic NURBS |
| Prong setting | `RhinoSettingGeometryEngine.cs`, `RhinoSettingCommandService.cs` | `JJ.JewelCad.Application.Tests/SettingEngineTests.cs`; `JJ.JewelCad.Infrastructure.Tests/RhinoSettingProtocolTests.cs` | Check separate prong parts, placement, resulting solid validity, linked stone and regeneration |
| Bezel setting | Same setting engine/service, typed setting configuration | Same setting suites | Verify bezel cavity/wall and stone clearance, validity/editability and undo |
| Pendant | `RhinoOrnamentGeometryEngine.cs`, `RhinoOrnamentCommandService.cs` | `JJ.JewelCad.Application.Tests/OrnamentEngineTests.cs`; `JJ.JewelCad.Infrastructure.Tests/RhinoOrnamentProtocolTests.cs` | Check pendant/bail parts, document object IDs, edit and save/reopen |
| Earring | Same ornament engine/service | Same ornament suites | Verify one/pair placement, mirroring, supported attachments and scoped regeneration |
| Bracelet | `RhinoWristwearGeometryEngine.cs`, `RhinoWristwearCommandService.cs` | `JJ.JewelCad.Application.Tests/WristwearEngineTests.cs`; `JJ.JewelCad.Infrastructure.Tests/RhinoWristwearProtocolTests.cs` | Check all links/clasp, dimensions/interference and unrelated-geometry preservation |
| Text/engraving | `RhinoTextGeometryEngine.cs`, `RhinoTextCommandService.cs` | `JJ.JewelCad.Domain.Tests/TextDomainTests.cs` | Verify real font outlines and supported planar engraving/solid operations. No dedicated text workspace found; no arbitrary curved engraving claim |

For each live case, record exact input parameters, document units/tolerances, full Rhino/SDK version, returned object IDs/types, IsValid/IsSolid where applicable, measured size, undo behavior and reopened file. Visual appearance alone is insufficient. Deliberately test invalid input and failed replacement leaving previous work intact. Genuine Rhino document objects are the acceptance criterion; a test mesh built outside Rhino does not satisfy it.

The complete source-declared test-method inventory is in `Inventory.json`, keyed by file. Method enumeration is not runtime test discovery and includes helpers; no executed test count is inferred.

## WPF views and ViewModels

**SOURCE CODE ONLY** for current shell usability because a source-level WPF content violation remains. Individual view/model implementations exist but cannot be called runtime verified. There are 13 tracked XAML files and 27 ViewModel-named C# files (partials included); full path lists are in Repository-Inventory.md.

- Customer entry/shell: `src/Desktop/JJ.JewelCad.Customer/App.xaml(.cs)`, `MainWindow.xaml(.cs)`, `CustomerMainViewModel.cs` and partials.
- Dedicated views: Material, Measurement, Animation, Rendering and Export workspace XAML/code-behind; remaining design studios are largely within the main shell, not necessarily separate views.
- Owner: `src/Desktop/JJ.JewelCad.Owner/App.xaml(.cs)`, `MainWindow.xaml(.cs)`, `OwnerMainViewModel.cs`.
- Shared commands/state: `src/Desktop/JJ.JewelCad.Presentation/RelayCommand.cs`, `AsyncRelayCommand.cs`, `ObservableObject.cs`.
- Authored customer suites: `AsyncRelayCommandTests`, `MaterialWorkspaceTests`, `ToolCategoryViewModelTests`, `ValidationWorkspaceTests`, `WindowPlacementStateTests`. All UNEXECUTED.

### Confirmed source findings

1. `MainWindow.xaml` around 2714–2721 has `RenderingWorkspaceView` and `ExportWorkspaceView` directly under one Border (single Content property). `UI-Source-Findings.json` captures the independently parsed content children. This is invalid WPF content, not an XML well-formedness error. No compiler was run; the defect follows the WPF content model.
2. `CustomerMainViewModel.Workspaces.cs` includes Export in enum/command, but lacks matching export visibility/name handling. Export is nested under Rendering visibility in XAML. Toolbar/keybinding presence is not correct navigation.
3. Searches find only declarations for `UseRenderTransport`, `UseAnimationTransport`, `UseExportTransport` and `AttachMeasurementTransport` in current source, not composition call sites. Relevant partials: Rendering, Animation, Export and Measurement. Core geometrical studios use injected modelling services separately; do not generalize this finding to every CAD command.
4. Export `IsExportAvailable` checks document-service nonnull, not its transport. `OpenExportFolder` sets a status line rather than opening a folder; directory prompt returns null. Paths: `CustomerMainViewModel.Export.cs`.
5. No runtime proof of WPF bindings, command enablement, theme/DPI/accessibility, window focus, live progress/cancel, disconnected operation or user flows. Static command-handler coverage does not prove these.

Repair these in a subsequent implementation change, preserve working studios and verify with actual WPF builds/interactions. This audit deliberately does not rewrite product source.
