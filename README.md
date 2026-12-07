# JJ-JEWEL-CAD

AI-assisted jewellery CAD for Windows with a genuine Rhino 8 workspace and a separate owner application.

## Windows setup EXEs

The CI workflow now builds **two separate Windows x64 installers**, not product ZIP bundles:

| Installer | Installs | Latest published release download |
| --- | --- | --- |
| `JJ-JEWEL-CAD-Setup.exe` | Customer application (`JJ-JEWEL-CAD.exe`) | [Customer Setup EXE](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases/latest/download/JJ-JEWEL-CAD-Setup.exe) |
| `JJ-JEWEL-OWNER-Setup.exe` | Owner application (`JJ-JEWEL-OWNER.exe`) | [Owner Setup EXE](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases/latest/download/JJ-JEWEL-OWNER-Setup.exe) |

Latest published downloads may be older than this branch. The new licensing UI requires a successful
merge-to-main build/release before those links update. Do not assume that a merged PR or a compiled EXE
means every CAD/backend workflow has been verified.

[Windows installer workflow](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/workflows/windows-release.yml) · [All releases](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases)

- Run a setup EXE directly on Windows x64. It installs for the current user under `%LOCALAPPDATA%\Programs`, with a Start menu shortcut, optional desktop shortcut and its own uninstaller. Customer and Owner use distinct installation identities and folders.
- Each setup includes its app, self-contained .NET runtime, default `appsettings.json` and legal notices. Development settings are excluded. Existing configuration is preserved on upgrade and intentionally retained after uninstall; remove it manually if desired.
- The owner installer does **not** grant server-side owner privileges. Backend authorization and configuration remain required.
- **Rhino 8 and the separately built/installed Rhino plugin are required for CAD operations and are not included.**
- Setups are unsigned development builds, not production-certified installers. Windows may show an unknown-publisher warning. No signing certificate/private key is embedded.
- CI uploads only the two setup EXEs and `SHA256SUMS.txt` as the product artifact. GitHub Actions itself wraps artifact downloads in a ZIP; that is a GitHub transport limitation, not a product ZIP installer. Published GitHub Release assets will download directly as `.exe` files.

## Build and publish

The Windows workflow publishes both desktop projects, compiles two Inno Setup installers, checks silent install/same-version upgrade/uninstall, and uploads the setup EXEs on pushes and pull requests. The Windows runner must have Inno Setup 6 or 7 installed. It does **not** require Rhino to build these two desktop applications and does **not** build the Rhino plugin.

Merges/pushes to `main` automatically publish both verified installers with a generated development tag.
Branches and PRs build artifacts only. Manual `workflow_dispatch` with a new `release_tag` remains optional.
A failed build, startup or endpoint authorization check blocks publication. Builds remain unsigned and
experimental; setting a release as latest is not production certification.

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

**Next verification needs:** a Windows x64 desktop to launch both bundles, approved public backend/entitlement configuration for connected workflows, and a licensed Rhino 8 installation plus a separately built/installed plugin for actual CAD scenarios. No privileged backend keys are required or requested for compilation. The new installer build and install/reinstall/uninstall checks also passed in run 47758621102. Automatic main releases do not require the integration to dispatch a workflow manually.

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
checks remain required. The licensing backend described below is provisioned separately from public desktop configuration.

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

## Customer plans and Owner management

### Customer

- Starts at **Login and plan**, without technical URL/key prompts or Owner controls.
- Create a customer account (Supabase email confirmation policy applies), sign in/out, display stable PC ID,
  refresh plan, request a first-time 1-day trial, or submit an activation key.
- Trial is limited to once per registered device **and** account, and is not granted to an account with a
  previous paid plan. Trial history survives plan removal and ordinary app reinstall.
- Paid plans are 1, 3, 6 or 12 **calendar months**, calculated server-side. One row/plan per device prevents
  overlapping plans. Customer activation rejects an already active plan; Owner can explicitly replace it.
- Keys use 192 random bits, are stored only as SHA-256 hashes and are redeemed under row locks in the same
  transaction as the plan grant. Consumed/disabled keys cannot activate another PC.
- A signed account/device-bound plan is required before constructing the CAD workspace. P-256/SHA-256
  signatures use IEEE-P1363 format. Online verification leases last at most 60 seconds; desktop refresh is
  attempted every 15 seconds with local expiry checks every second, including while a refresh is pending.
- Failed verification/expiry disables and hides the workspace and requests cancellation of pending desktop
  operations. This is a desktop gate, not proven per-command Rhino enforcement or rollback of dispatched IPC.
- Support: `yashdeep.sharma2@gmail.com`, phone/WhatsApp `+919509695161`.

PC IDs hash the Windows MachineGuid with an application namespace and are stable across app reinstalls
and Windows accounts on the same installation. This is **not hardware attestation**: OS reinstall/cloning or
an administrator spoofing the identifier can defeat a purely software PC identity. Older prototype random
IDs are not silently treated as hardware IDs or imported as paid entitlements.

### Owner EXE only

The initial password was provisioned **as a server-side bcrypt hash**, not committed or embedded in either
EXE. Owner startup displays the password prompt; successful login receives a random 256-bit session token
held only in memory, expiring after 15 minutes. Five failed logins lock password login for 15 minutes. The
initial password must be changed before management is allowed. New passwords require 12–72 characters,
at most 72 UTF-8 bytes (bcrypt's limit). Password change revokes all sessions. Owner data clears on lock,
expiry or sign-out. The single shared Owner credential is distinct from customer Supabase Auth accounts;
logging into Customer never creates an Owner session or unlocks management.

The Owner console provides:

- PC/user ID, plan, expiry, status, ban/trial flags and revision lists, paged in groups of 100.
- Explicit audited plan grant/replacement, expiry edit, removal, ban and unban. Unban does not automatically
  reactivate a plan. Stale revisions are rejected rather than overwriting another change.
- Generate a one-use plan key, copy it once, list key metadata and disable unused keys. Plaintext keys cannot
  be recovered later. Windows clipboard history is outside the application's control.
- Password change, sign-out and recent audit history. Required reasons and confirmation protect destructive
  UI actions; authorization is always checked again on the server.

This is license-management control over Supabase data and Customer access, **not** arbitrary SQL execution,
infrastructure administration, remote desktop control or a service-role key bundled into the Owner EXE.
An authorized Supabase administrator can reset the Owner hash in `jj_owner_security` using bcrypt, set
`must_change=true`, and increment `generation` to revoke all outstanding Owner sessions. Do not paste
passwords/private keys into chat, source, logs or public deployment JSON.

### Backend deployment and verification

The connected JJ-JEWEL-CAD Supabase project now has six RLS-enabled, desktop-inaccessible licensing tables
and the service-role-only `jj_license_dispatch` RPC. `supabase/functions/license-api/index.ts` is deployed as
`license-api`. Gateway JWT validation is disabled deliberately: the function explicitly verifies Customer
bearer tokens with Supabase Auth, while Owner requests require the separate server-issued Owner session.
The function alone uses provider-managed service credentials. Anonymous/authenticated database roles
cannot call the privileged RPC or read/write these tables directly. No pre-existing CAD/business tables or
customer plans were deleted.

`JJ_LICENSE_SIGNING_PKCS8` is stored only in Supabase function secrets. The matching public SPKI is bundled
in `packaging/windows/public-deployment.json`; existing explicitly configured verification keys take
precedence. The first JSON/JWK secret write failed; provisioning as Base64 PKCS8 then succeeded and the
function was updated accordingly. Local temporary private-key files were deleted after a cryptographic
format/matching-public-key check. No signing private key is present in source or either installer.

SQL verification used clearly synthetic, transaction-rolled-back fixtures (not real customer sessions).
Checks passed for RLS/private grants, initial-password gate, password/session revocation, trial reuse/device
ownership rejection, key single-use, all four calendar-month durations, expiry edits, ban/unban/remove,
stale revisions, paid-account trial rejection, Owner listing/pagination and five-failure login lockout. One ambiguous SQL column found during
these checks was corrected before the rerun passed. No synthetic users/devices/plans were retained and
the initial Owner password-change requirement remains in force. These were sequential checks, not a
concurrency/load or penetration test.

Windows CI [47804242867](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/47804242867)
built both installers and passed Customer locked-shell/Owner password-window startup, retained blank
configuration migration, binary hashes, reinstall/uninstall and deployed endpoint rejection of unauthenticated
Customer status, Owner listing and password change. This successful run covers source commit `f9660092eec8f40cf4c44360dd2ea10cc5c94bee`, including the signed-lease timer, password bounds, pagination and bounded installer lifecycle waits.
Authenticated desktop signup/email confirmation, trial/activation all the way through the edge signature
and into the CAD workspace, live Owner UI edits/password change, concurrency, revocation during CAD work,
and Rhino operations remain to be exercised end-to-end. These limits must not be represented as complete
production/runtime certification. Branch changes are not new release assets until main publication succeeds.
