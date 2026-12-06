# Repository and module inventory

Snapshot: `cb37eedc36e4dfb98c0f88addd3a4e43d73924be`. Every tracked file is enumerated with SHA-256, byte and line counts in `Repository-Inventory.json`. Ignored scratch/generated files and credential storage are excluded. This inventories the complete tracked tree; it does not claim every line has had manual semantic or security review.

Tracked files: **806**. C# files: **634**. C# projects: **18**.

## Project dependency inventory

| Project | Target | Direct project references | Packages |
|---|---|---|---|
| `src/AI/JJ.JewelCad.AI/JJ.JewelCad.AI.csproj` | net10.0 | `../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`, `../Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj`, `../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj`, `../Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj` | `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.Logging.Abstractions` |
| `src/Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj` | netstandard2.0 | `../JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj`, `../JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj` |  |
| `src/Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj` | netstandard2.0 |  |  |
| `src/Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj` | netstandard2.0 |  |  |
| `src/Desktop/JJ.JewelCad.Customer/JJ.JewelCad.Customer.csproj` | net10.0-windows | `../../Hosting/JJ.JewelCad.Hosting/JJ.JewelCad.Hosting.csproj`, `../JJ.JewelCad.Presentation/JJ.JewelCad.Presentation.csproj`, `../../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj` |  |
| `src/Desktop/JJ.JewelCad.Owner/JJ.JewelCad.Owner.csproj` | net10.0-windows | `../../Hosting/JJ.JewelCad.Hosting/JJ.JewelCad.Hosting.csproj`, `../JJ.JewelCad.Presentation/JJ.JewelCad.Presentation.csproj`, `../../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`, `../../Licensing/JJ.JewelCad.Licensing/JJ.JewelCad.Licensing.csproj` |  |
| `src/Desktop/JJ.JewelCad.Presentation/JJ.JewelCad.Presentation.csproj` | net10.0-windows |  |  |
| `src/Hosting/JJ.JewelCad.Hosting/JJ.JewelCad.Hosting.csproj` | net10.0-windows | `../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`, `../Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj`, `../Infrastructure/JJ.JewelCad.Security.Windows/JJ.JewelCad.Security.Windows.csproj`, `../Infrastructure/JJ.JewelCad.Supabase/JJ.JewelCad.Supabase.csproj`, `../AI/JJ.JewelCad.AI/JJ.JewelCad.AI.csproj`, `../Licensing/JJ.JewelCad.Licensing/JJ.JewelCad.Licensing.csproj` | `Microsoft.Extensions.Hosting`, `Microsoft.Extensions.DependencyInjection` |
| `src/Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj` | net10.0 | `../../Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj`, `../../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj`, `../../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj` | `QRCoder`, `ZXing.Net`, `Microsoft.Extensions.Configuration.Binder`, `Microsoft.Extensions.Configuration.EnvironmentVariables`, `Microsoft.Extensions.Configuration.Json`, `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.Http`, `Microsoft.Extensions.Logging.Console`, `Microsoft.Extensions.Options.ConfigurationExtensions` |
| `src/Infrastructure/JJ.JewelCad.Security.Windows/JJ.JewelCad.Security.Windows.csproj` | net10.0-windows | `../../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj` | `Microsoft.Extensions.DependencyInjection`, `System.Security.Cryptography.ProtectedData` |
| `src/Infrastructure/JJ.JewelCad.Supabase/JJ.JewelCad.Supabase.csproj` | net10.0 | `../../Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj`, `../../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj`, `../../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`, `../JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj` | `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.Http`, `Microsoft.Extensions.Logging.Abstractions` |
| `src/Licensing/JJ.JewelCad.Licensing/JJ.JewelCad.Licensing.csproj` | net10.0 | `../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`, `../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj`, `../Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj` | `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.Logging.Abstractions` |
| `src/Rhino/JJ.JewelCad.RhinoPlugin/JJ.JewelCad.RhinoPlugin.csproj` | net8.0 | `../../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj`, `../../Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj` | `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.Logging` |
| `tests/JJ.JewelCad.Application.Tests/JJ.JewelCad.Application.Tests.csproj` | net10.0 | `../../src/Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`, `../../src/Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj` | `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio` |
| `tests/JJ.JewelCad.Architecture.Tests/JJ.JewelCad.Architecture.Tests.csproj` | net10.0 |  | `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio` |
| `tests/JJ.JewelCad.Customer.Tests/JJ.JewelCad.Customer.Tests.csproj` | net10.0-windows | `../../src/Desktop/JJ.JewelCad.Customer/JJ.JewelCad.Customer.csproj` | `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio` |
| `tests/JJ.JewelCad.Domain.Tests/JJ.JewelCad.Domain.Tests.csproj` | net10.0 | `../../src/Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj` | `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio` |
| `tests/JJ.JewelCad.Infrastructure.Tests/JJ.JewelCad.Infrastructure.Tests.csproj` | net10.0 | `../../src/Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj` | `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio` |

Package versions are centrally declared in `Directory.Packages.props`; binary references such as RhinoCommon also require local SDK review. Direct references are not a restored transitive/SBOM graph.

## Source and test module counts

| Directory | Files | Lines |
|---|---:|---:|
| `.editorconfig` | 1 | 29 |
| `.gitattributes` | 1 | 11 |
| `.github` | 2 | 34 |
| `.gitignore` | 1 | 66 |
| `CONTRIBUTING.md` | 1 | 39 |
| `Directory.Build.props` | 1 | 12 |
| `Directory.Packages.props` | 1 | 23 |
| `JJ-JEWEL-CAD.sln` | 1 | 123 |
| `JJ-JEWEL-CAD_100_Phases_10-15_Tasks_Each.pdf` | 1 | 1203 |
| `LICENSE` | 1 | 8 |
| `LICENSES-AND-THIRD-PARTY-NOTICES.md` | 1 | 25 |
| `README.md` | 1 | 63 |
| `docs` | 81 | 11483 |
| `src/AI/JJ.JewelCad.AI` | 5 | 204 |
| `src/Core/JJ.JewelCad.Application` | 55 | 4816 |
| `src/Core/JJ.JewelCad.Contracts` | 74 | 8803 |
| `src/Core/JJ.JewelCad.Domain` | 293 | 61818 |
| `src/Desktop/JJ.JewelCad.Customer` | 60 | 18431 |
| `src/Desktop/JJ.JewelCad.Owner` | 11 | 436 |
| `src/Desktop/JJ.JewelCad.Presentation` | 5 | 159 |
| `src/Hosting/JJ.JewelCad.Hosting` | 2 | 51 |
| `src/Infrastructure/JJ.JewelCad.Infrastructure` | 47 | 6735 |
| `src/Infrastructure/JJ.JewelCad.Security.Windows` | 5 | 234 |
| `src/Infrastructure/JJ.JewelCad.Supabase` | 10 | 556 |
| `src/Licensing/JJ.JewelCad.Licensing` | 9 | 281 |
| `src/Rhino/JJ.JewelCad.RhinoPlugin` | 42 | 16269 |
| `supabase` | 3 | 670 |
| `tests/JJ.JewelCad.Application.Tests` | 12 | 3727 |
| `tests/JJ.JewelCad.Architecture.Tests` | 2 | 87 |
| `tests/JJ.JewelCad.Customer.Tests` | 6 | 781 |
| `tests/JJ.JewelCad.Domain.Tests` | 23 | 4185 |
| `tests/JJ.JewelCad.Infrastructure.Tests` | 15 | 2637 |
| `tools` | 33 | 12856 |

## Domain submodules

| Folder | C# files |
|---|---:|
| `Animation` | 16 |
| `Business` | 5 |
| `Components` | 7 |
| `Export` | 11 |
| `Gemstones` | 14 |
| `Inventory` | 4 |
| `Manufacturing` | 11 |
| `Materials` | 14 |
| `Measurement` | 12 |
| `Ornaments` | 15 |
| `Packaging` | 4 |
| `Production` | 6 |
| `Projects` | 5 |
| `Quality` | 5 |
| `Rendering` | 12 |
| `Settings` | 24 |
| `Surfaces` | 13 |
| `Templates` | 19 |
| `Text` | 10 |
| `Wristwear` | 15 |
