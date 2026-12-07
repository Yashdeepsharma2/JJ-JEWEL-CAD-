# JJ-JEWEL-CAD

AI-assisted jewellery CAD for Windows with a genuine Rhino 8 workspace and a separate owner application.

## Windows setup EXEs

The CI workflow now builds **two separate Windows x64 installers**, not product ZIP bundles:

| Installer | Installs | Permanent release download (pending publication) |
| --- | --- | --- |
| `JJ-JEWEL-CAD-Setup.exe` | Customer application (`JJ-JEWEL-CAD.exe`) | [Customer Setup EXE](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases/latest/download/JJ-JEWEL-CAD-Setup.exe) |
| `JJ-JEWEL-OWNER-Setup.exe` | Owner application (`JJ-JEWEL-OWNER.exe`) | [Owner Setup EXE](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases/latest/download/JJ-JEWEL-OWNER-Setup.exe) |

**Installer CI verification is pending for this change.** The earlier successful portable-application build is not proof that these installers work. Permanent release assets have not been published: the integration previously returned HTTP 403 for workflow dispatch. The reserved release links above are not active until an authorized release succeeds.

[Windows installer workflow](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/workflows/windows-release.yml) · [All releases](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases)

- Run a setup EXE directly on Windows x64. It installs for the current user under `%LOCALAPPDATA%\Programs`, with a Start menu shortcut, optional desktop shortcut and its own uninstaller. Customer and Owner use distinct installation identities and folders.
- Each setup includes its app, self-contained .NET runtime, default `appsettings.json` and legal notices. Development settings are excluded. Existing configuration is preserved on upgrade and intentionally retained after uninstall; remove it manually if desired.
- The owner installer does **not** grant server-side owner privileges. Backend authorization and configuration remain required.
- **Rhino 8 and the separately built/installed Rhino plugin are required for CAD operations and are not included.**
- Setups are unsigned development builds, not production-certified installers. Windows may show an unknown-publisher warning. No signing certificate/private key is embedded.
- CI uploads only the two setup EXEs and `SHA256SUMS.txt` as the product artifact. GitHub Actions itself wraps artifact downloads in a ZIP; that is a GitHub transport limitation, not a product ZIP installer. Published GitHub Release assets will download directly as `.exe` files.

## Build and publish

The Windows workflow publishes both desktop projects, compiles two Inno Setup installers, checks silent install/same-version upgrade/uninstall, and uploads the setup EXEs on pushes and pull requests. The Windows runner must have Inno Setup 6 or 7 installed. It does **not** require Rhino to build these two desktop applications and does **not** build the Rhino plugin.

To publish actual GitHub release downloads, run **Windows EXE installers and release** manually from the intended branch/ref with a new `release_tag`, for example `v0.1.0-dev.1`. Leave the field empty to build artifacts without creating a release. A release is created only after both applications publish and both installers pass the CI checks; it is explicitly labelled an experimental development build and set as the latest release so the stable download URLs above resolve. Do not interpret the absence of a prerelease flag as production certification.

For a local desktop build, use Windows x64 and the .NET 10 SDK:

```powershell
dotnet publish .\src\Desktop\JJ.JewelCad.Customer\JJ.JewelCad.Customer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -o .\out\Customer
dotnet publish .\src\Desktop\JJ.JewelCad.Owner\JJ.JewelCad.Owner.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -o .\out\Owner
```

After local publishing, copy `LICENSE` and `LICENSES-AND-THIRD-PARTY-NOTICES.md` into both output folders, install Inno Setup 6 or 7, then run:

```powershell
./packaging/windows/Build-Installers.ps1
```

Installer output goes to `artifacts/`. The CI smoke checks validate file installation and hashes, configuration preservation during a same-version reinstall, and removal of binaries by the uninstaller. They do not launch the application GUI or Rhino, and do not establish cross-version upgrade or production readiness.

Build the Rhino plugin separately on a qualified Rhino 8 development machine:

```powershell
dotnet build .\src\Rhino\JJ.JewelCad.RhinoPlugin\JJ.JewelCad.RhinoPlugin.csproj -c Release -p:RhinoSystemDir="C:\Program Files\Rhino 8\System"
```

Install the resulting `.rhp` with its managed dependencies into Rhino. Do not redistribute RhinoCommon/Eto assemblies from the host. Actual compatibility and document operations still require live Rhino testing.

## Configuration and security

Desktop startup validates configuration. Configure these using environment variables or the bundle's deployment configuration; a downloaded EXE alone does not connect a backend automatically:

- `JJ_Supabase__ProjectUrl` and `JJ_Supabase__PublicKey`: public project configuration.
- `JJ_Licensing__EntitlementVerificationPublicKeySpki`: public ECDSA verification key.
- AI provider settings under `JJ_AiProviders__Providers__0__...`; enter provider credentials through the app's secure credential controls.

Never put Supabase service-role keys, database passwords, entitlement-signing private keys or AI provider secrets in source or release assets. Owner authorization must be enforced by the server, not the owner EXE. Supabase migrations/functions require separate deployment. AI proposals remain subject to typed allowlists, consent and local approval; the Rhino command reference does not permit arbitrary command/script execution.

## Source layout and current status

- `src/Desktop`: customer and owner WPF applications.
- `src/Core`: jewellery domain, application services and typed contracts.
- `src/Rhino`: Rhino plugin and real-document tools.
- `src/AI`, `src/Hosting`, `src/Infrastructure`, `src/Licensing`, `src/Shared`: supporting modules.
- `supabase`: backend source and migrations.
- `docs/contracts`: retained interface schemas and example messages.
- `tools/generate_jj_rui.py`: Rhino toolbar resource generator.

Source increments extend through Phase 68, but many advanced workflows remain partial. Full constraint solving, dependent regeneration, recovery and real-time multi-user geometry synchronization are not complete. No production-readiness claim is made.

At the user's request, test projects, historical phase validators/mirror checks, Markdown reports and generated audit outputs were removed. The solution no longer includes the five removed test projects. This cleanup **reduces regression coverage; it does not resolve defects or count as passing tests**. Product source, contract schemas, backend files, toolbar resources and legal notices are retained. Deleted material remains recoverable from Git history.

The local development sandbox still has no .NET SDK or Rhino, but the Windows GitHub Actions build now **succeeds for both desktop applications**: [run 47752322461](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/47752322461). Customer EXE: 146,246,875 bytes; Owner EXE: 145,620,244 bytes. Project references, portable API compatibility, invalid/duplicate members, immutable updates, IPC mapping and WPF compilation errors were repaired iteratively using actual Windows compiler results. This verifies Release compilation and self-contained publishing, not interactive GUI startup or CAD behaviour. No C# test suite was run (the test sources were removed at the user's request), and the Rhino plugin was not built in this workflow.

Release compiler, nullability and security diagnostics retain their warning-as-error policy. Only cosmetic `IDE0008` (explicit type versus `var`) and `IDE0011` (braces) remain nonblocking warnings, not suppressed diagnostics. Full publish logs are retained in the `Windows-publish-logs` Actions artifact. The workflow attempts both desktop projects even if one fails, but the combined binary artifact/release stage requires both to succeed.

**Next verification needs:** a Windows x64 desktop to launch both bundles, approved public backend/entitlement configuration for connected workflows, and a licensed Rhino 8 installation plus a separately built/installed plugin for actual CAD scenarios. No privileged backend keys are required or requested for compilation. Release publication remains blocked by the integration's workflow-dispatch permission, not by compilation.

## License

See [LICENSE](LICENSE) and [third-party notices](LICENSES-AND-THIRD-PARTY-NOTICES.md). Distribute the notices with binaries.
