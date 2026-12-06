# Current repository inventory

Snapshot `ff227c1c6fb5087f3d16361b4dc1dfc947e5761b`. Counts exclude this audit's new untracked reports and ignored build/cache/scratch files.

- C# files: **634** (581 under src, 53 under tests).
- Projects: **18** (13 source, 5 test).
- Solutions: **1**: `JJ-JEWEL-CAD.sln`
- XAML files: **13** (includes App/resources/windows, not only views).
- ViewModel-named C# files: **27** (includes partials; not a count of distinct VM types).

## Projects and dependencies

| Path | Targets | Project references | Packages / assembly references |
|---|---|---|---|
| `src/AI/JJ.JewelCad.AI/JJ.JewelCad.AI.csproj` | net10.0 | `../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`, `../Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj`, `../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj`, `../Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj` | Microsoft.Extensions.DependencyInjection, Microsoft.Extensions.Logging.Abstractions |
| `src/Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj` | netstandard2.0 | `../JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj`, `../JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj` |  |
| `src/Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj` | netstandard2.0 |  |  |
| `src/Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj` | netstandard2.0 |  |  |
| `src/Desktop/JJ.JewelCad.Customer/JJ.JewelCad.Customer.csproj` | net10.0-windows | `../../Hosting/JJ.JewelCad.Hosting/JJ.JewelCad.Hosting.csproj`, `../JJ.JewelCad.Presentation/JJ.JewelCad.Presentation.csproj`, `../../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj` |  |
| `src/Desktop/JJ.JewelCad.Owner/JJ.JewelCad.Owner.csproj` | net10.0-windows | `../../Hosting/JJ.JewelCad.Hosting/JJ.JewelCad.Hosting.csproj`, `../JJ.JewelCad.Presentation/JJ.JewelCad.Presentation.csproj`, `../../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`, `../../Licensing/JJ.JewelCad.Licensing/JJ.JewelCad.Licensing.csproj` |  |
| `src/Desktop/JJ.JewelCad.Presentation/JJ.JewelCad.Presentation.csproj` | net10.0-windows |  |  |
| `src/Hosting/JJ.JewelCad.Hosting/JJ.JewelCad.Hosting.csproj` | net10.0-windows | `../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`, `../Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj`, `../Infrastructure/JJ.JewelCad.Security.Windows/JJ.JewelCad.Security.Windows.csproj`, `../Infrastructure/JJ.JewelCad.Supabase/JJ.JewelCad.Supabase.csproj`, `../AI/JJ.JewelCad.AI/JJ.JewelCad.AI.csproj`, `../Licensing/JJ.JewelCad.Licensing/JJ.JewelCad.Licensing.csproj` | Microsoft.Extensions.Hosting, Microsoft.Extensions.DependencyInjection |
| `src/Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj` | net10.0 | `../../Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj`, `../../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj`, `../../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj` | QRCoder, ZXing.Net, Microsoft.Extensions.Configuration.Binder, Microsoft.Extensions.Configuration.EnvironmentVariables, Microsoft.Extensions.Configuration.Json, Microsoft.Extensions.DependencyInjection, Microsoft.Extensions.Http, Microsoft.Extensions.Logging.Console, Microsoft.Extensions.Options.ConfigurationExtensions |
| `src/Infrastructure/JJ.JewelCad.Security.Windows/JJ.JewelCad.Security.Windows.csproj` | net10.0-windows | `../../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj` | Microsoft.Extensions.DependencyInjection, System.Security.Cryptography.ProtectedData |
| `src/Infrastructure/JJ.JewelCad.Supabase/JJ.JewelCad.Supabase.csproj` | net10.0 | `../../Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj`, `../../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj`, `../../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`, `../JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj` | Microsoft.Extensions.DependencyInjection, Microsoft.Extensions.Http, Microsoft.Extensions.Logging.Abstractions |
| `src/Licensing/JJ.JewelCad.Licensing/JJ.JewelCad.Licensing.csproj` | net10.0 | `../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`, `../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj`, `../Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj` | Microsoft.Extensions.DependencyInjection, Microsoft.Extensions.Logging.Abstractions |
| `src/Rhino/JJ.JewelCad.RhinoPlugin/JJ.JewelCad.RhinoPlugin.csproj` | net8.0 | `../../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj`, `../../Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj` | Microsoft.Extensions.DependencyInjection, Microsoft.Extensions.Logging, RhinoCommon |
| `tests/JJ.JewelCad.Application.Tests/JJ.JewelCad.Application.Tests.csproj` | net10.0 | `../../src/Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`, `../../src/Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj` | Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio |
| `tests/JJ.JewelCad.Architecture.Tests/JJ.JewelCad.Architecture.Tests.csproj` | net10.0 |  | Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio |
| `tests/JJ.JewelCad.Customer.Tests/JJ.JewelCad.Customer.Tests.csproj` | net10.0-windows | `../../src/Desktop/JJ.JewelCad.Customer/JJ.JewelCad.Customer.csproj` | Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio |
| `tests/JJ.JewelCad.Domain.Tests/JJ.JewelCad.Domain.Tests.csproj` | net10.0 | `../../src/Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj` | Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio |
| `tests/JJ.JewelCad.Infrastructure.Tests/JJ.JewelCad.Infrastructure.Tests.csproj` | net10.0 | `../../src/Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj` | Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio |

## WPF XAML

- `src/Desktop/JJ.JewelCad.Customer/AnimationWorkspaceView.xaml`
- `src/Desktop/JJ.JewelCad.Customer/App.xaml`
- `src/Desktop/JJ.JewelCad.Customer/Controls/ToolCategoryPanel.xaml`
- `src/Desktop/JJ.JewelCad.Customer/ExportWorkspaceView.xaml`
- `src/Desktop/JJ.JewelCad.Customer/MainWindow.xaml`
- `src/Desktop/JJ.JewelCad.Customer/MaterialWorkspaceView.xaml`
- `src/Desktop/JJ.JewelCad.Customer/MeasurementWorkspaceView.xaml`
- `src/Desktop/JJ.JewelCad.Customer/RenderingWorkspaceView.xaml`
- `src/Desktop/JJ.JewelCad.Customer/Themes/Dark.xaml`
- `src/Desktop/JJ.JewelCad.Customer/Themes/HighContrast.xaml`
- `src/Desktop/JJ.JewelCad.Customer/Themes/Light.xaml`
- `src/Desktop/JJ.JewelCad.Owner/App.xaml`
- `src/Desktop/JJ.JewelCad.Owner/MainWindow.xaml`

## ViewModels / partial ViewModels

- `src/Desktop/JJ.JewelCad.Customer/AnimationWorkspaceViewModel.cs`
- `src/Desktop/JJ.JewelCad.Customer/ConversationMessageViewModel.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Animation.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.ComponentLibrary.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Export.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Gemstone.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Material.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Measurement.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Ornament.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Rendering.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.RingBand.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.RingDesign.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Setting.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Surface.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Validation.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Workspaces.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.Wristwear.cs`
- `src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.cs`
- `src/Desktop/JJ.JewelCad.Customer/ExportWorkspaceViewModel.cs`
- `src/Desktop/JJ.JewelCad.Customer/MaterialWorkspaceViewModel.cs`
- `src/Desktop/JJ.JewelCad.Customer/MeasurementWorkspaceViewModel.cs`
- `src/Desktop/JJ.JewelCad.Customer/RenderingWorkspaceViewModel.cs`
- `src/Desktop/JJ.JewelCad.Customer/TextAttachmentViewModel.cs`
- `src/Desktop/JJ.JewelCad.Customer/ToolCategoryViewModels.cs`
- `src/Desktop/JJ.JewelCad.Customer/ValidationWorkspaceViewModel.cs`
- `src/Desktop/JJ.JewelCad.Owner/OwnerMainViewModel.cs`
- `tests/JJ.JewelCad.Customer.Tests/ToolCategoryViewModelTests.cs`

## Configuration and build files

- `.github/workflows/repository-validation.yml`
- `Directory.Build.props`
- `Directory.Packages.props`
- `JJ-JEWEL-CAD.sln`
- `src/AI/JJ.JewelCad.AI/JJ.JewelCad.AI.csproj`
- `src/Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`
- `src/Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj`
- `src/Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj`
- `src/Desktop/JJ.JewelCad.Customer/JJ.JewelCad.Customer.csproj`
- `src/Desktop/JJ.JewelCad.Customer/app.manifest`
- `src/Desktop/JJ.JewelCad.Customer/appsettings.Development.json`
- `src/Desktop/JJ.JewelCad.Customer/appsettings.Production.json`
- `src/Desktop/JJ.JewelCad.Customer/appsettings.Test.json`
- `src/Desktop/JJ.JewelCad.Customer/appsettings.json`
- `src/Desktop/JJ.JewelCad.Owner/JJ.JewelCad.Owner.csproj`
- `src/Desktop/JJ.JewelCad.Owner/appsettings.Development.json`
- `src/Desktop/JJ.JewelCad.Owner/appsettings.Production.json`
- `src/Desktop/JJ.JewelCad.Owner/appsettings.Test.json`
- `src/Desktop/JJ.JewelCad.Owner/appsettings.json`
- `src/Desktop/JJ.JewelCad.Presentation/JJ.JewelCad.Presentation.csproj`
- `src/Hosting/JJ.JewelCad.Hosting/JJ.JewelCad.Hosting.csproj`
- `src/Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj`
- `src/Infrastructure/JJ.JewelCad.Security.Windows/JJ.JewelCad.Security.Windows.csproj`
- `src/Infrastructure/JJ.JewelCad.Supabase/JJ.JewelCad.Supabase.csproj`
- `src/Licensing/JJ.JewelCad.Licensing/JJ.JewelCad.Licensing.csproj`
- `src/Rhino/JJ.JewelCad.RhinoPlugin/JJ.JewelCad.RhinoPlugin.csproj`
- `tests/JJ.JewelCad.Application.Tests/JJ.JewelCad.Application.Tests.csproj`
- `tests/JJ.JewelCad.Architecture.Tests/JJ.JewelCad.Architecture.Tests.csproj`
- `tests/JJ.JewelCad.Customer.Tests/JJ.JewelCad.Customer.Tests.csproj`
- `tests/JJ.JewelCad.Domain.Tests/JJ.JewelCad.Domain.Tests.csproj`
- `tests/JJ.JewelCad.Infrastructure.Tests/JJ.JewelCad.Infrastructure.Tests.csproj`

## src/Core/JJ.JewelCad.Domain

- `src/Core/JJ.JewelCad.Domain/Animation`: 16 C# files
- `src/Core/JJ.JewelCad.Domain/Business`: 5 C# files
- `src/Core/JJ.JewelCad.Domain/Components`: 7 C# files
- `src/Core/JJ.JewelCad.Domain/Export`: 11 C# files
- `src/Core/JJ.JewelCad.Domain/Gemstones`: 14 C# files
- `src/Core/JJ.JewelCad.Domain/Inventory`: 4 C# files
- `src/Core/JJ.JewelCad.Domain/Manufacturing`: 11 C# files
- `src/Core/JJ.JewelCad.Domain/Materials`: 14 C# files
- `src/Core/JJ.JewelCad.Domain/Measurement`: 12 C# files
- `src/Core/JJ.JewelCad.Domain/Ornaments`: 15 C# files
- `src/Core/JJ.JewelCad.Domain/Packaging`: 4 C# files
- `src/Core/JJ.JewelCad.Domain/Production`: 6 C# files
- `src/Core/JJ.JewelCad.Domain/Projects`: 5 C# files
- `src/Core/JJ.JewelCad.Domain/Quality`: 5 C# files
- `src/Core/JJ.JewelCad.Domain/Rendering`: 12 C# files
- `src/Core/JJ.JewelCad.Domain/Settings`: 24 C# files
- `src/Core/JJ.JewelCad.Domain/Surfaces`: 13 C# files
- `src/Core/JJ.JewelCad.Domain/Templates`: 19 C# files
- `src/Core/JJ.JewelCad.Domain/Text`: 10 C# files
- `src/Core/JJ.JewelCad.Domain/Wristwear`: 15 C# files
Top-level source: `AiConversation.cs`, `AiModelDescriptor.cs`, `AiProviderDescriptor.cs`, `ApplicationSettings.cs`, `AuditEvent.cs`, `CadBounds.cs`, `CadDocument.cs`, `CadDocumentChange.cs`, `CadDocumentChangeBatch.cs`, `CadObjectSummary.cs`, `CadSelectionMode.cs`, `ComponentRegenerationStatus.cs`, `CustomerProfile.cs`, `DesignPlan.cs`, `DeviceInfo.cs`, `DomainValidationException.cs`, `GemstoneParameters.cs`, `GeometryOperation.cs`, `GeometryReference.cs`, `GeometryRepresentationKind.cs`, `GeometryValidationIssue.cs`, `GeometryValidationResult.cs`, `GeometryValidationSeverity.cs`, `ICurveGeometryDescriptor.cs`, `IJewelleryComponent.cs`, `IMeshGeometryDescriptor.cs`, `IParametricComponent.cs`, `ISolidGeometryDescriptor.cs`, `ISurfaceGeometryDescriptor.cs`, `IsExternalInit.cs`, `JewelleryDesign.cs`, `JewelleryDesignComponent.cs`, `JewelleryDesignMetadata.cs`, `JewelleryModellingOperationKind.cs`, `JewelleryModellingRequest.cs`, `JewelleryModellingResult.cs`, `JewelleryProfileDefinition.cs`, `JewelleryProfileKind.cs`, `Length.cs`, `LengthUnit.cs`, `LengthUnitConverter.cs`, `LicenseEntitlement.cs`, `ModellingPrecision.cs`, `ParameterFormulaKind.cs`, `ParameterUpdateResult.cs`, `ParametricDesignModel.cs`, `ParametricModelSnapshot.cs`, `ParametricParameterDefinition.cs`, `ParametricParameterKind.cs`, `ParametricParameterValue.cs`, `ProfileVertex.cs`, `RhinoDocumentSession.cs`, `RingBandParameters.cs`, `RingDesignParameters.cs`, `RingDesignStyles.cs`, `RingDesignTemplate.cs`, `RingHeadKind.cs`, `RingHeadParameters.cs`, `RingShankKind.cs`, `RingShankParameters.cs`, `RingShoulderKind.cs`, `RingShoulderParameters.cs`, `RingSide.cs`, `RingSize.cs`, `RingStyleKind.cs`, `StoneArrangementKind.cs`, `StoneArrangementParameters.cs`, `StoneCutKind.cs`, `StoneLayout.cs`, `UserIdentity.cs`

## src/Infrastructure

- `src/Infrastructure/JJ.JewelCad.Infrastructure`: 46 C# files
- `src/Infrastructure/JJ.JewelCad.Security.Windows`: 4 C# files
- `src/Infrastructure/JJ.JewelCad.Supabase`: 9 C# files
Top-level source: 

## src/AI

- `src/AI/JJ.JewelCad.AI`: 4 C# files
Top-level source: 

## src/Rhino

- `src/Rhino/JJ.JewelCad.RhinoPlugin`: 41 C# files
Top-level source: 

## Centrally pinned packages

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Microsoft.Extensions.Configuration.Binder" Version="10.0.0" />
    <PackageVersion Include="Microsoft.Extensions.Configuration.EnvironmentVariables" Version="10.0.0" />
    <PackageVersion Include="Microsoft.Extensions.Configuration.Json" Version="10.0.0" />
    <PackageVersion Include="Microsoft.Extensions.DependencyInjection" Version="10.0.0" />
    <PackageVersion Include="Microsoft.Extensions.Hosting" Version="10.0.0" />
    <PackageVersion Include="Microsoft.Extensions.Http" Version="10.0.0" />
    <PackageVersion Include="Microsoft.Extensions.Logging.Abstractions" Version="10.0.0" />
    <PackageVersion Include="Microsoft.Extensions.Logging" Version="10.0.0" />
    <PackageVersion Include="Microsoft.Extensions.Logging.Console" Version="10.0.0" />
    <PackageVersion Include="Microsoft.Extensions.Options.ConfigurationExtensions" Version="10.0.0" />
    <PackageVersion Include="System.Security.Cryptography.ProtectedData" Version="10.0.0" />
    <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="17.14.1" />
    <PackageVersion Include="xunit" Version="2.9.3" />
    <PackageVersion Include="xunit.runner.visualstudio" Version="3.1.5" />
    <PackageVersion Include="QRCoder" Version="1.7.0" />
    <PackageVersion Include="ZXing.Net" Version="0.16.11" />
  </ItemGroup>
</Project>
```

Transitive packages were not restored. This is not a NuGet lockfile, vulnerability audit or binary compatibility result. Full machine-readable lists and source-declared test methods are in `Inventory.json`.
