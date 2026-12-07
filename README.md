# JJ-JEWEL-CAD

AI-assisted jewellery CAD for Windows with a genuine Rhino 8 workspace and a separate owner application.

## Windows downloads

**Both Windows EXEs have now been successfully built and published as an Actions build artifact.**

### Download the successful build now

[Download Windows build ZIP — includes both EXEs and their configuration bundles](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/47752322461/artifacts/16029974680)

GitHub sign-in is required for Actions artifact downloads; artifacts are subject to repository retention limits. The ZIP contains `JJ-JEWEL-CAD.exe`, `JJ-JEWEL-OWNER.exe`, per-application ZIP bundles and `SHA256SUMS.txt`. Prefer the per-application ZIP for configuration and legal notices. [Successful Windows build](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/47752322461) from source commit `47c12bce6327add88b20a861b9b7c91628067572`.

**Permanent release downloads are still pending.** The connection used to request the release workflow returned HTTP 403 (`Resource not accessible by integration`). No GitHub release was created. The table below contains reserved release endpoints, not active release downloads. A repository owner must dispatch the release workflow with an appropriate GitHub identity/Actions permission, or reconnect the Arena GitHub integration with the necessary access. Never share a password or token in chat.

| Application | Direct EXE download (pending first release) | Recommended bundle (pending first release) |
| --- | --- | --- |
| Customer CAD companion | [JJ-JEWEL-CAD.exe](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases/latest/download/JJ-JEWEL-CAD.exe) | [Customer ZIP](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases/latest/download/JJ-JEWEL-CAD-win-x64.zip) |
| Owner / licensing application | [JJ-JEWEL-OWNER.exe](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases/latest/download/JJ-JEWEL-OWNER.exe) | [Owner ZIP](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases/latest/download/JJ-JEWEL-OWNER-win-x64.zip) |

[All releases](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases) · [Windows build workflow](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/workflows/windows-release.yml)

- Planned output: self-contained **Windows x64 portable applications**, not setup installers. No separate .NET runtime should be required for these published bundles.
- ZIP bundles include configuration files and legal notices. Extract the complete ZIP before launching. A direct EXE alone requires environment configuration; it is not the complete recommended distribution.
- **Rhino 8 and our separately built/installed Rhino plugin are required for CAD operations. Neither is included in these downloads.** The companion EXE does not replace Rhino or simulate its viewport.
- Builds are unsigned and experimental. Build success is not proof of successful launch, geometry correctness, security validation or production readiness.
- Release assets include `SHA256SUMS.txt` for download integrity checking.

## Build and publish

The Windows workflow builds the two desktop projects on pushes and pull requests, then uploads an Actions artifact. It does **not** require Rhino to build these two desktop applications and does **not** build the Rhino plugin.

To publish actual GitHub release downloads, run **Windows desktop build and release** manually from the intended branch/ref with a new `release_tag`, for example `v0.1.0-dev.1`. Leave the field empty to build artifacts without creating a release. A release is created only after both applications publish successfully; it is explicitly labelled an experimental development build and set as the latest release so the stable download URLs above resolve. Do not interpret the absence of a prerelease flag as production certification.

For a local desktop build, use Windows x64 and the .NET 10 SDK:

```powershell
dotnet publish .\src\Desktop\JJ.JewelCad.Customer\JJ.JewelCad.Customer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -o .\out\Customer
dotnet publish .\src\Desktop\JJ.JewelCad.Owner\JJ.JewelCad.Owner.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -o .\out\Owner
```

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
