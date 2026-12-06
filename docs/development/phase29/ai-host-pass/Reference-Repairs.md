# Existing project-reference path repairs

Graph walk found 13 pre-existing paths resolving beneath AI/Core, Hosting/Core or Licensing/Core instead of src/Core (and equivalent other layers). Repaired only when prepending ../ resolved to an existing intended project. This is XML/path verification, not a successful build.

- `src/AI/JJ.JewelCad.AI/JJ.JewelCad.AI.csproj`: `../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj` → `../../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`
- `src/AI/JJ.JewelCad.AI/JJ.JewelCad.AI.csproj`: `../Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj` → `../../Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj`
- `src/AI/JJ.JewelCad.AI/JJ.JewelCad.AI.csproj`: `../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj` → `../../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj`
- `src/AI/JJ.JewelCad.AI/JJ.JewelCad.AI.csproj`: `../Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj` → `../../Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj`
- `src/Hosting/JJ.JewelCad.Hosting/JJ.JewelCad.Hosting.csproj`: `../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj` → `../../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`
- `src/Hosting/JJ.JewelCad.Hosting/JJ.JewelCad.Hosting.csproj`: `../Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj` → `../../Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj`
- `src/Hosting/JJ.JewelCad.Hosting/JJ.JewelCad.Hosting.csproj`: `../Infrastructure/JJ.JewelCad.Security.Windows/JJ.JewelCad.Security.Windows.csproj` → `../../Infrastructure/JJ.JewelCad.Security.Windows/JJ.JewelCad.Security.Windows.csproj`
- `src/Hosting/JJ.JewelCad.Hosting/JJ.JewelCad.Hosting.csproj`: `../Infrastructure/JJ.JewelCad.Supabase/JJ.JewelCad.Supabase.csproj` → `../../Infrastructure/JJ.JewelCad.Supabase/JJ.JewelCad.Supabase.csproj`
- `src/Hosting/JJ.JewelCad.Hosting/JJ.JewelCad.Hosting.csproj`: `../AI/JJ.JewelCad.AI/JJ.JewelCad.AI.csproj` → `../../AI/JJ.JewelCad.AI/JJ.JewelCad.AI.csproj`
- `src/Hosting/JJ.JewelCad.Hosting/JJ.JewelCad.Hosting.csproj`: `../Licensing/JJ.JewelCad.Licensing/JJ.JewelCad.Licensing.csproj` → `../../Licensing/JJ.JewelCad.Licensing/JJ.JewelCad.Licensing.csproj`
- `src/Licensing/JJ.JewelCad.Licensing/JJ.JewelCad.Licensing.csproj`: `../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj` → `../../Core/JJ.JewelCad.Application/JJ.JewelCad.Application.csproj`
- `src/Licensing/JJ.JewelCad.Licensing/JJ.JewelCad.Licensing.csproj`: `../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj` → `../../Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj`
- `src/Licensing/JJ.JewelCad.Licensing/JJ.JewelCad.Licensing.csproj`: `../Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj` → `../../Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj`
