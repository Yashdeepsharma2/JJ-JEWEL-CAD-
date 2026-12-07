# JJ-JEWEL-CAD

AI-assisted jewellery CAD for Windows with a genuine Rhino 8 workspace and a separate owner application.

## Windows setup EXEs

The CI workflow now builds **two separate Windows x64 installers**, not product ZIP bundles:

| Installer | Installs | Permanent release download (pending publication) |
| --- | --- | --- |
| `JJ-JEWEL-CAD-Setup.exe` | Customer application (`JJ-JEWEL-CAD.exe`) | [Customer Setup EXE](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases/latest/download/JJ-JEWEL-CAD-Setup.exe) |
| `JJ-JEWEL-OWNER-Setup.exe` | Owner application (`JJ-JEWEL-OWNER.exe`) | [Owner Setup EXE](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases/latest/download/JJ-JEWEL-OWNER-Setup.exe) |

**Both setup EXEs were built and installation-checked successfully on Windows CI:** [successful installer build 47758621102](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/47758621102), source commit `1f36e066680cb9a97af6d0b5dd0834066f62ae61`.

- Customer setup: **55,587,895 bytes**.
- Owner setup: **55,414,751 bytes**.
- Both passed silent install, installed-EXE SHA-256 comparison, configuration-preserving same-version reinstall, and uninstall checks. The app GUIs and Rhino were not launched.
- The run's `JJ-JEWEL-Windows-Installers-x64` artifact contains just the two setup EXEs plus their checksum file (not per-app ZIP packages). GitHub sign-in is required and artifact retention limits apply.

**Permanent direct EXE release downloads remain pending:** the integration previously returned HTTP 403 for workflow dispatch. No release was created, and the reserved release links above are not active. A repository owner must run the release workflow with a `release_tag` using an authorized identity, or reconnect the Arena GitHub integration with the necessary Actions access. No passwords or tokens should be shared in chat.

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

**Next verification needs:** a Windows x64 desktop to launch both bundles, approved public backend/entitlement configuration for connected workflows, and a licensed Rhino 8 installation plus a separately built/installed plugin for actual CAD scenarios. No privileged backend keys are required or requested for compilation. The new installer build and install/reinstall/uninstall checks also passed in run 47758621102. Release publication remains blocked by the integration's workflow-dispatch permission, not by compilation or installer creation.

## License

See [LICENSE](LICENSE) and [third-party notices](LICENSES-AND-THIRD-PARTY-NOTICES.md). Distribute the notices with binaries.

### First launch and desktop shortcuts

New installers select **Create a desktop shortcut** by default (it can be deselected).
Both desktop EXEs and installers include product icons. Existing installations need the updated installer;
previously downloaded EXEs will not change automatically.

Customer and Owner installers now bundle the JJ-JEWEL-CAD project's **public publishable** deployment
configuration from `packaging/windows/public-deployment.json` as `deployment-defaults.json`. End users
are not asked for project URLs or keys. On first launch (including upgrades retaining the old empty
`appsettings.json`), a completely unconfigured Supabase pair is filled automatically. Existing configured
projects and environment overrides remain authoritative; partial custom configurations fail rather than
silently mixing projects. No service-role/secret key, password, license or Owner privilege is bundled.
The public project identifier/key are intentionally distributable; server authentication, RLS and entitlement
checks remain required. No database schema, policies or users were modified by this packaging change.

If startup fails, the dialog names a local diagnostics file under
`%LOCALAPPDATA%\JJ-JEWEL-CAD\Diagnostics\startup-error.txt` (Owner uses `JJ-JEWEL-OWNER`).
This file records exception types and stack traces, not exception messages or configuration values.
The new CI check requires the installed workspace window without a deployment-key prompt, including
migration of a retained blank configuration. Passing this check is not CAD/backend/interaction certification.
The previously published installers still show the old prompt until these changes are merged and a new
main release succeeds.

### Automatic installer publication

Every push/merge to `main` now publishes a new development release automatically **only after** both
Windows installers build and pass the installation/first-run/reinstall/uninstall checks. The tag is generated
as `v0.1.0-dev.<workflow-run-number>.<attempt>`; no manual `release_tag` is needed. Branch pushes and PR
checks build artifacts only and cannot publish. Manual tagged releases remain available. Release publication
is serialized, checks the downloaded SHA-256 sums, and skips superseded main builds. The latest release
links update only when publication succeeds; merging alone does not prove a release succeeded.
The GitHub Actions job needs repository `contents: write` permission (declared in the workflow).
If repository policy blocks it, the run will fail visibly rather than claim delivery. Builds remain unsigned
and experimental; first-run window checks do not verify the configured main workspace or Rhino operations.

Current branch validation: Windows CI run
[47790179177](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/47790179177)
compiled both applications and setup EXEs, but the Customer workspace launch check failed with an
`OptionsValidationException`. The shipped licensing verification public key is still absent and the Production
validator requires it. This branch does not disable that validation or invent a signing/verification key.
Therefore no updated release has been published and full workspace startup is **not** claimed.

### Locked customer startup and licensing scope

The Customer starts at **Login and plan**, not directly in the CAD workspace. A missing licensing
verification public key no longer kills application startup: the verifier rejects entitlement verification
when that key is absent. Supplied malformed keys still fail configuration validation. The shell supports
sign-in/sign-out, device ID display, activation-key submission and a server-backed plan refresh. It constructs
the CAD workspace only after a signed, account/device-bound usable entitlement is returned. While that
workspace is open it rechecks online every 15 seconds and disables/hides the workspace and requests
cancellation of pending operations on failed verification. This is a desktop UI gate, not proof of per-command
Rhino enforcement or instantaneous revocation; backend authorization remains mandatory. In-flight IPC
operations may already have reached Rhino and are not claimed to roll back.

Owner revoke/suspend contracts and implementation now compile only into the Owner project, not the shared
licensing library shipped with Customer. Signing into Customer with an Owner account does not expose Owner
management controls. Support is `yashdeep.sharma2@gmail.com`, phone/WhatsApp `+919509695161`.

Windows CI [47799637441](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/47799637441)
passed both installer builds, retained-empty-config migration, Customer locked login shell/Owner window
launch, binary hash checks, reinstall and uninstall. Authenticated activation, positive licensed workspace
entry, revocation/expiry transitions and Rhino actions have not been exercised end-to-end.

**Not yet implemented/deployed as a complete management system:** first-device/account-only 1-day trial;
1/3/6/12 calendar-month plan provisioning; transactionally single-use keys; one plan per PC; Owner list,
assign/edit/remove/ban controls and audit history; server-side Owner startup-password bootstrap/change and
attempt throttling. The requested initial Owner password is intentionally not embedded in source or EXEs.
It must be provisioned as a server-side credential with authorized Owner identity and password hashing;
a shared local password cannot grant Supabase privileges. No signing keys, backend license endpoints,
Supabase policies or Owner credentials were created/changed in this increment. The missing license server
configuration continues to deny licensed access, rather than granting a demo/implicit trial. A complete
license-management deployment and its security/concurrency checks are still required.
