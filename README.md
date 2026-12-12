# JJ-JEWEL-CAD

AI-assisted jewellery CAD for Windows, targeting a genuine same-process Rhino 8 workspace and a separate owner application. **Development only: native/product acceptance remains incomplete.**

Start here: [installation, Customer/Owner onboarding, developer/native setup, rollback and release NO-GO gates](docs/setup-and-release.md).

## Windows setup EXEs

The CI workflow now builds **two separate Windows x64 installers**, not product ZIP bundles:

| Installer | Installs | Latest published release download |
| --- | --- | --- |
| `JJ-JEWEL-CAD-Setup.exe` | Customer application (`JJ-JEWEL-CAD.exe`) | [Customer Setup EXE](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases/latest/download/JJ-JEWEL-CAD-Setup.exe) |
| `JJ-JEWEL-OWNER-Setup.exe` | Owner application (`JJ-JEWEL-OWNER.exe`) | [Owner Setup EXE](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases/latest/download/JJ-JEWEL-OWNER-Setup.exe) |

The `/releases/latest` links above may point to older stable assets. New automatic development publications are **prereleases**, not latest stable: use [All releases](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases) and download each Setup EXE directly from the matching development release. No manually entered tag is required. A branch change does not publish a release. Do not assume that a merged PR or a compiled EXE
means every CAD/backend workflow has been verified.

[Windows installer workflow](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/workflows/windows-release.yml) · [All releases](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/releases)

- Run a setup EXE directly on Windows x64. It installs for the current user under `%LOCALAPPDATA%\Programs`, with a Start menu shortcut, optional desktop shortcut and its own uninstaller. Customer and Owner use distinct installation identities and folders.
- Each setup includes its app, self-contained .NET runtime, default `appsettings.json` and legal notices. Development settings are excluded. Existing configuration is preserved on upgrade and intentionally retained after uninstall; remove it manually if desired.
- The owner installer does **not** grant server-side owner privileges. Backend authorization and configuration remain required.
- **Rhino 8 and the separately built/installed Rhino plugin are required for CAD operations and are not included.**
- Setups are unsigned development builds, not production-certified installers. Windows may show an unknown-publisher warning. No signing certificate/private key is embedded.
- CI uploads the two setup EXEs, `SHA256SUMS.txt`, source-bound `release-readiness.json` and a hash/version/source `release-manifest.json` as the product artifact. GitHub Actions itself wraps artifact downloads in a ZIP; that is a GitHub transport limitation, not a product ZIP installer. Published GitHub Release assets will download directly as `.exe` files.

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

## Requirements baseline

[Phase 001 requirements](docs/requirements/phase-001-baseline.md) records the latest user scope, proposed qualification targets and unresolved approvals. [Traceability](docs/requirements/traceability.csv) and [phase tracker](docs/plan/phase-tracker.md) are acceptance planning, not product-completion evidence. This baseline supersedes older conflicting side-by-side Rhino/customer-configuration descriptions; those implementation gaps remain to be resolved.

[Phase 002 architecture decisions](docs/architecture/phase-002-decisions.md) distinguish intended same-EXE architecture from current experimental wiring and unqualified runtime combinations.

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

## Accountless machine plans and Owner management

### Customer: no signup, login or manually entered PC ID

- Starts at **Machine plan**. There is no customer email, password, signup, sign-in/out or editable PC-ID field,
  including inside the CAD tool panel. No anonymous or hidden Supabase Auth user is created.
- Automatically reads Windows MachineGuid, SMBIOS System UUID and motherboard serial via registry/WMI.
  Empty, zero/default/placeholder IDs are rejected. Only domain-separated SHA-256 hashes are sent to
  Supabase, not raw serial numbers or Windows product/license keys. CPU/RAM/SSD/BIOS **version** changes
  are not fingerprint inputs.
- At least two valid identifiers are required. Activation pins a hardware baseline; later requests need
  **two matching identifiers plus the saved device credential**. One changed/missing identifier can be
  tolerated. Initial pending registration hashes are also kept so Owner can identify/activate a PC before
  it has a paid plan. Uniqueness checks/indexes use the effective activation/enrollment baseline to prevent
  simple new-PC-ID trial reuse, including after normal identifier drift.
- A separate random 256-bit device credential is saved with Windows current-user DPAPI **before** any
  enrollment request. It is not derived from public IDs and is never put in `appsettings.json`. Copying a
  PC ID alone is insufficient. The credential is Windows-profile protected; another Windows profile,
  deleted local secrets or a clean OS install may require Owner recovery, not customer signup.
- First-time trial is 24 hours on that registered machine. Trial history survives plan removal and ordinary
  app reinstall; recovery retains the original canonical PC ID and does not reset its trial.
- Paid plans are 1/3/6/12 **IST calendar months**, granted by a one-use key or explicitly through Owner.
  One row/plan per PC prevents overlapping plans. Consumed/disabled keys cannot activate another PC.
- Customer can refresh its machine plan, start the first trial or enter an activation key. No plan is granted
  merely by opening the app. Support: `yashdeep.sharma2@gmail.com`, phone/WhatsApp `+919509695161`.

Machine identity is **not cryptographic hardware/TPM attestation**. The app does not claim to read/verify a
TPM endorsement key. A local administrator, cloned VM or compromised OS can spoof software-reported
identifiers; multiple hashes are not proof against that threat. Major changes to the motherboard/system
identity require explicitly audited Owner rebind. Genuine TPM attestation would require a separate
provisioning/verification design, not a fabricated fallback ID.

### Time and license enforcement

Licensing calendar arithmetic uses `Asia/Kolkata`; Customer expiry and Owner plan/key/audit dates display
**IST** regardless of the PC's selected timezone. Owner expiry input without an explicit timezone is treated
as IST. Database `timestamptz` values remain unambiguous instants, rather than timezone-less local strings.
The server, not the PC clock, grants plan durations. Trials are rolling 24-hour periods, not an implicit
end-of-calendar-day cutoff.

The Customer opens the workspace immediately. Activate / Plan opens an optional machine-plan window.
Licensed async desktop commands require a signed machine-bound P-256/SHA-256 entitlement.
Signatures use IEEE-P1363 format. Verification leases last at most 60 seconds; desktop refresh is attempted
every 15 seconds, with a local expiry check each second even while refresh is pending. Cached access is
not extended by a failed refresh. Failed verification/expiry keeps the workspace visible, disables licensed commands and requests
cancellation of pending desktop operations. This is a desktop command gate, **not proven per-command Rhino
license enforcement**, a tamper-proof local clock, or rollback of operations already dispatched over IPC.
AI plan approval binds to the verified machine actor and existing document revision/consent checks, not
a fabricated signed-in human identity. Legacy cloud/storage APIs that still require Supabase user JWTs
remain separately authorized/fail closed; the device credential is never substituted for a JWT or service key.

### Owner EXE only

The requested initial password is provisioned as a server-side bcrypt hash, not committed/embedded in
an EXE. Successful login opens management directly. Password changes are optional through Settings. New passwords require 12–72 characters,
at most 72 UTF-8 bytes. Five failed logins lock password login for 15 minutes. The random Owner session
is held only in memory and expires after 15 minutes; password change revokes all sessions. Customer never
exposes Owner controls, even if the same person operates both applications.

Owner supports paged PC/binding IDs, hardware hashes, plan/expiry/status, trial/ban flags and revision lists;
audited plan grant/replacement, expiry edit, remove, ban/unban; one-use key generation/copy, unused-key
disable; password change, sign-out and recent audit history. Plaintext keys are shown once, not stored
on the server. Windows clipboard history is outside app control. Unban does not silently reactivate a plan;
stale revisions are rejected.

Two explicit, reasoned recovery operations are available:

- **Lost device proof:** a 15-minute, one-use claim window; at least two matching hardware hashes are still
  required. It revokes the old proof. After OS/profile changes, a successful recovery automatically restores
  the original canonical PC identity/plan without a PC-ID entry field or new trial.
- **Major hardware update:** a 15-minute, one-use rebind window requiring the existing protected device
  credential. Unauthorized mismatches stay locked. Losing both the proof and enough hardware identity
  requires manual Owner investigation/transfer, not automatic adoption of an unrelated PC.

Owner must verify the intended physical PC before opening recovery: software fingerprints are not TPM
attestation. This console administers **licensing only**, not arbitrary Supabase SQL, infrastructure or
remote desktop commands. An authorized Supabase administrator can reset the Owner bcrypt hash,
leave `must_change=false`, and increment `generation` to revoke sessions. Never paste secrets into chat/source.

### Backend and validation

`license-api` is deployed in the connected JJ-JEWEL-CAD Supabase project. Eight RLS-enabled licensing tables
are inaccessible to anonymous/authenticated database roles; privileged RPCs are service-role-only.
`jj_machine_license_dispatch` validates device proof and fingerprint matches; `jj_machine_owner_dispatch`
checks Owner sessions before management/recovery. Customer requests do **not** use Supabase Auth signup
or login. Internal principal UUIDs (including compatibility columns named `user_id`) identify machine license
bindings, not human accounts. Legacy identifiers were preserved; no customer/plan/Auth data was deleted.

`JJ_LICENSE_SIGNING_PKCS8` remains only in Supabase function secrets. Its matching public SPKI is bundled
in `packaging/windows/public-deployment.json`. No signing private key, server role or Owner password is
in either installer. Temporary local signing-key files from provisioning were deleted. Source migrations
record the initial server-authorized plan/key system and the later accountless hardware/IST transition.

Transaction-rolled-back synthetic SQL checks passed for missing/forged device-proof denial, hardware-bound
trial and duplicate rejection, activation baseline capture, one-ID-change tolerance, major mismatch denial,
authorized/time-limited rebind, proof recovery expiry/one-use, automatic canonical-ID recovery without a
second plan or trial, private grants, Owner hardware listing, IST month-boundary arithmetic and IST month
grant durations. Post-check counts showed zero Auth users, zero retained synthetic machines and the initial
Owner password-change requirement still enabled. Earlier checks covered key single use, plan lengths,
ban/unban/remove, stale revisions and Owner password/session throttling. These are sequential checks,
not concurrency/load or penetration certification.

Windows CI [47810645542](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/47810645542)
passed both installer builds, retained-config migration, Customer automatic hardware collection (at least
two real host identifiers), accountless shell/Owner password-window launch, binary hashes, reinstall,
uninstall and deployed endpoint rejection of missing machine proof/unauthorized Owner operations.
The `--startup-smoke` check suppresses CI-machine enrollment and never grants a license or bypasses its
gate. Full desktop activation through the edge signature into the CAD workspace, actual repaired hardware,
real Owner UI recovery, concurrency, revocation during CAD work and Rhino operations still need end-to-end
verification. Branch changes are not updated release downloads until main publication succeeds.

Startup UX update: installed Rhino 8 is launched (unless already running) from its standard Program Files path, and the bridge connection is retried. Rhino remains a separate real window; an embedded viewport is not implemented. Startup smoke does not launch Rhino or enroll a machine.

### CAD ribbon layout increment

The Customer workspace includes an original category-based CAD ribbon with existing view-model commands and clearly disabled `NOT IMPLEMENTED` entries for future tools. Category names do not imply MatrixGold feature parity. Existing command guards, current studio parameters and confirmation/approval requirements still apply. The charcoal dark palette and category markers are original UI styling; no third-party icons, code or branding are bundled. The real Rhino viewport still runs in Rhino 8 through the plugin bridge, not inside this WPF window. Integrated viewport, native layers/display-mode editing and the disabled modelling operations remain unimplemented. Reference screenshots are layout guidance, not evidence of implemented functionality or permission to redistribute proprietary assets.

### Native Rhino viewport/layer controls (source increment)

With the JJ Rhino plugin built and installed in Rhino 8, run `JJVIEWPORTLAYERS` to open the dockable **JJ Viewport & Layers** panel, or `JJWORKSPACE` to open it alongside AI Workshop and Jewellery Properties. The panel reads the real active document's LayerTable (full paths/current/visible/locked state) and installed display modes. Explicit buttons make an editable visible layer current or apply a display mode to the captured active viewport. Document/view changes invalidate actions until Refresh; no geometry is copied, created or deleted. Layer visibility/lock editing is not added in this increment. Dock positions remain controlled by Rhino docking.

This is a **Rhino-hosted native panel**, not Rhino embedded in the Customer WPF EXE. The existing Windows desktop installer CI does not compile/test the Rhino plugin or include it in the Customer installer. Rhino SDK compilation and real Rhino interaction are still required to validate this increment. No automatic four-view replacement or HWND reparenting is attempted.

### Uploaded `matrix` archive review

Reviewed the 12 ZIPs uploaded to the GitHub `matrix` directory as reference data, not dependencies: 693 file entries, 218,441,141 expanded bytes, and 99 duplicate-content entries across archives. Archive reads/CRC, entry path and encryption checks passed under bounded inspection; this is not malware certification. No supplied EXE, DLL or plugin was run, decompiled, loaded into Rhino, or bundled into JJ installers.

| Archive | Findings / reuse decision |
| --- | --- |
| Accord.Video.zip | 6 entries, including Accord and commercial Actipro assemblies; no blanket reuse permission established. |
| Animation Presets.zip | 5 JSON presets with camera/animation data; not imported. |
| GalaSoft.MvvmLight.Platform.zip | 27 mixed dependency entries, not a single verified upstream package; not imported. |
| MatrixGold.zip | Compiled MatrixGold EXE; not source and not imported. |
| MatrixGoldPlugin.zip | 135 plugin/dependency/resource entries; not imported. |
| Microsoft.Bcl.AsyncInterfaces.zip | 11 mixed entries, including application configuration and multimedia dependencies; not imported. |
| Resources.zip | 40 display-mode, binary animation, template, render-plugin and dependency entries; not imported. |
| StyleSheets.zip | 225 JSON presets with application graph data and embedded preview payloads, not WPF ResourceDictionaries; not imported. |
| System.IO.Pipelines.zip | 37 mixed binary/data entries, not a single verified upstream package; not imported. |
| avcodec-57.zip | One native codec DLL; exact build/license configuration not established; not imported. |
| fr.zip | 33 localization/layout/EULA entries. Included MatrixGold EULA restricts component separation and copying/modification/distribution except as permitted; no general redistribution grant established. |
| tr.zip | 172 localization/dependency/image/object-action entries; not imported. |

Archive filenames are not reliable package identities. Public availability of an upload is not a redistribution license. If a third-party library is needed, obtain a maintained official release and verify its license/version independently. Screenshots and common CAD concepts can inform independently authored UI/workflows; proprietary presets, graphs, embedded images, templates, binaries and branding remain excluded absent appropriate permission. The ribbon's category glyphs are original vector paths authored in this repository, not extracted icons. This review does **not** establish complete MatrixGold feature parity, embedded Rhino hosting, a functioning importer, or a tested Windows preview. Future Library/Collection uploads are not required for these archive findings and have not been inspected.

### Experimental Customer in-process Rhino host (not a release feature)

An opt-in adapter project, `src/Desktop/JJ.JewelCad.RhinoInside.Windows`, starts Rhino.Inside and places a **native RhinoWindows ViewportControl** in a WPF WindowsFormsHost in the Customer's center panel. Existing studios are retained in a second tab. The adapter lists real document layers read-only and can apply an installed display mode to its own viewport. It does not run uploaded binaries, reparent another process's HWND, create demonstration geometry, clear the document's Modified flag, or silently replace a failed native viewport with a simulation.

Build on a Windows x64 development machine with installed, licensed Rhino 8 and its `RhinoCommon.dll`/`RhinoWindows.dll`:

```powershell
dotnet build src/Desktop/JJ.JewelCad.Customer/JJ.JewelCad.Customer.csproj -c Debug -p:EnableExperimentalRhinoInside=true '-p:RhinoSystemDir=C:\Program Files\Rhino 8\System'
```

The optional dependency is pinned to `Rhino.Inside` 8.0.6-beta, matching the version used by McNeel's Rhino 8 .NET example. Official API references consulted:
- https://github.com/mcneel/rhino-developer-samples/tree/8/rhino.inside/dotnet/SampleWinFormsApp
- https://github.com/mcneel/rhino-developer-samples/tree/8/rhino.inside/dotnet-netcore/HelloWorld
- https://github.com/mcneel/rhino.inside

This is **uncompiled experimental source**, not a downloadable embedded-CAD build. Default Customer builds and `--startup-smoke` do not start it. It requires explicit launch consent in an opt-in build. The adapter targets .NET 8 while the Customer currently runs .NET 10; in-process native/runtime compatibility must be established before enabling release builds. Installed assembly location, resolver behavior and actual license startup must also be tested. The CI runners do not have the Rhino SDK/runtime and default installer CI does not validate this adapter.

Outstanding before enabling: Rhino SDK compilation; approved runtime alignment; startup/failure/restart/teardown and modified-document close handling; native input/focus/picking; four correctly oriented views; .3dm open/save with unsaved-change protection; supported plugin loading and same-document IPC/license integration; layer modifications with revision/undo safeguards; and repeated interaction tests on licensed Windows/Rhino. No complete CAD-readiness or MatrixGold parity claim is made. Do not distribute an experimental installer with this option enabled yet.

### Current Supabase project and reproducible source

Project: **JJ-JEWEL-CAD**, ref `bowmmzebrshmqzqopjgb`, region `ap-south-1`.
Only this project's public URL/key/verifier are bundled. Fresh installations use
these defaults; there is no retired-project detection, fallback or migration.
Custom administrator configurations and environment overrides are not changed.
ExamMocks is unrelated and must not be modified.

Authoritative source copies live in Git:
- `supabase/migrations/`: ordered database schema, SQL functions and RLS migrations.
- `supabase/functions/`: Edge Function source; executable copies must also be deployed to Supabase.
- `supabase/config.toml`: explicit function gateway JWT settings.
- `tools/ci/Deploy-Supabase.ps1`: target-allowlisted migration preview / deployment.

**Deployment status:** six migrations applied; all 14 public tables
have RLS enabled. `license-api` is ACTIVE with gateway JWT checking disabled
(machine proof / Owner-session RPC authorization remains required).
`publish-component` is ACTIVE with gateway JWT checking enabled. A fresh P-256
signer was provisioned as a Supabase secret; the matching public verifier, new
project URL and public publishable key are in `packaging/windows/public-deployment.json`.
No private signing key or service-role key is committed or shipped.

Rollback-only database checks passed for Owner login/list/logout, device proof,
duplicate hardware, one-day trials and repeat-trial denial, 60-second leases,
1/3/6/12 IST calendar-month plans, nonreusable activation keys, stale revisions,
revoke/ban, Owner-approved recovery/rebind, password/session revocation, and
private component search/RLS isolation. Final state: zero synthetic devices,
principals, credentials, keys, Owner sessions or Auth users retained.

Actual `license-api` source also passed a **local, mocked-RPC** signing test:
PKCS8 import, 64-byte P1363 signature verification with the shipped public key,
and tamper rejection. This is not live Edge-to-database HTTP evidence.
The manual hosted HTTP verification request was blocked by GitHub Actions
`403 Resource not accessible by integration`; `tools/ci/Verify-Supabase.mjs`
is available for an authorized runner (`verify_backend` workflow input).
Live signed-entitlement HTTP verification and component-publishing workflow
validation are not yet confirmed. Windows run 48506970266 passed application
publishing, setup compilation, installation lifecycle/startup smoke checks and
live denial checks for unauthorized licensing requests. This does not validate
the experimental embedded Rhino runtime or every subsequent source revision.

Deployment tooling defaults to migration preview. A trusted operator supplies
`SUPABASE_ACCESS_TOKEN` and `SUPABASE_DB_PASSWORD` from secure storage and runs
`tools/ci/Deploy-Supabase.ps1 -ProjectRef bowmmzebrshmqzqopjgb`; `-Apply` executes
migrations and deploys functions. Keep signing private keys and service-role keys
in Supabase secrets, never Git or shipped desktop binaries. Provision a signing
key and match the desktop public verifier before enabling customer licensing.
Git source is a schema/code backup, **not a database-data or secrets backup**.
Maintain separate encrypted data backups for recovery of customer records.

Fresh schema replay also corrects two component migration issues: the stored
search expression no longer uses PostgreSQL's non-immutable generic
`array_to_string` (tags retain their dedicated GIN index and explicit tag filter),
and search visibility is parenthesized so non-retired private rows cannot bypass
authorization. The latter also has an explicit upgrade migration for existing
deployments. Applied migration version IDs match the checked-in files so later
CLI deploys do not attempt to recreate the provisioned tables.

### McNeel repository adoption — first source-review batch

| Repository | Reviewed source / decision | Result in JJ |
|---|---|---|
| `mcneel/rhino.inside` | Rhino 8 resolver implementation; latest development source is not assumed compatible with the pinned 8.0.6-beta package. | Retain official NuGet dependency and separate no-inline native factory; reject missing owner handle/invalid callback before attempting runtime initialization. No resolver fork vendored. |
| `mcneel/rhino-developer-samples` | Rhino 8 `SampleWinFormsApp` and .NET Core HelloWorld. | Adapt native Ctrl sub-object picking; Shift extends selection; Alt/non-left input stays with navigation. Add hit budget/context checks and ObjRef cleanup. Preserve unsaved-document protection instead of copying `Modified=false`. |
| `mcneel/Rhino.Testing` | Setup/test fixtures and runtime configuration reviewed at pinned upstream revision. | Opt-in `tools/JJ.JewelCad.RhinoChecks` harness added; tests are not yet compiled or executed here. |
| `mcneel/setup-rhino3d` | Action and Windows download/install source reviewed at pinned commit. | Separate manual `rhino-native-checks.yml` added; compile-only by default, licensed tests require explicit authorization. No automatic license acquisition. |

The first two source reviews have concrete host changes and license/provenance
notices in `LICENSES-AND-THIRD-PARTY-NOTICES.md`. Selection-intent policy is linked
into the existing platform-independent startup checks. It does not establish
native focus, sub-object highlighting or input correctness: the optional adapter
still requires installed Rhino 8 SDK compilation and licensed interactive testing.
Other shortlisted repositories have not been imported or claimed adopted.

### Opt-in native Rhino checks — repository adoption batch 2

The Rhino.Testing integration is separate from the normal startup/installer checks
and is intentionally not included in the default solution or Customer/Owner builds.
It compiles the actual optional viewport adapter as a project reference, then runs
Rhino 8 SDK checks in a dedicated test process. It neither launches the Customer
application nor opens/replaces a user's active document.

On a Windows x64 machine with .NET 8 SDK/runtime, PowerShell 7 and installed,
properly licensed Rhino 8:

```powershell
./tools/ci/Run-RhinoChecks.ps1 -AcknowledgeLicensedRuntime
# Nonstandard installation:
./tools/ci/Run-RhinoChecks.ps1 -AcknowledgeLicensedRuntime -RhinoSystemDir 'D:\Rhino 8\System'
```

The runner validates installed files/major version, and does not acquire/activate
licenses. It uses NUnit/Rhino.Testing's setup fixture to initialize the runtime;
config disables automatic documents, views, Grasshopper and extra plugin loading.
Each persistence check creates its own headless document and GUID-named temporary
directory; no geometry is injected into customer files. Explicit synthetic checks:
- loaded native runtime major is Rhino 8;
- annular Boolean difference is one valid solid with the expected analytic volume;
- native `.3dm` write/read retains object ID, layer ID/index, millimeter units,
  tolerance, user-string metadata and solid volume.

Results go under ignored `out/rhino-checks` with a three-minute test-host hang
collector timeout. Test source/tooling and upstream attribution are checked in;
Rhino SDK/runtime DLLs and generated models/results are not. **This harness remains
uncompiled/unexecuted in this sandbox**. A passing run would not establish WPF
focus/input/four-view behavior, the Customer's .NET 10 compatibility, bridge
integration, actual Customer save/open workflow or manufacturing readiness.

### Opt-in Rhino installation CI — repository adoption batch 3

`.github/workflows/rhino-native-checks.yml` integrates McNeel's `setup-rhino3d`
action at commit `095a5ff63cdb7dc8383e229fc40ffa779915b0af`. It explicitly requests
**Rhino 8** (upstream defaults to 9) and installs the latest service release on a
Windows runner. There is no push/PR trigger, arbitrary download-URL input, automatic
activation, installer publishing or change to the regular Windows release job.

Before manual use, a repository administrator must configure the
`rhino-native-validation` environment and appropriate reviewers. Configure the
`RHINO_DOWNLOAD_EMAIL` environment secret for the official download service. The
email is sent to McNeel by the action, not recorded in our source/artifacts. The
upstream URL interpolation is unescaped, so this workflow conservatively rejects
email addresses with query metacharacters (including plus-tagged addresses).

- Default dispatch: install Rhino 8 and **compile only** the actual optional
  adapter and native test project; no Rhino test process is started.
- Runtime dispatch: requires **both** `run_native_tests` and
  `acknowledge_metered_billing`, plus an operator-authorized `RHINO_TOKEN`
  environment secret. Billing/license suitability remains the operator's
  responsibility. The token is supplied only to the test step, not to the action,
  compilation or artifact upload. No secrets are provisioned automatically.
- The runner also supports local `./tools/ci/Run-RhinoChecks.ps1 -CompileOnly`.
  Native runs delete the previous TRX and require at least three executed tests,
  all passed with none skipped; an empty/discovered-only suite is not success.
- Artifacts retain installed SDK versions/hashes and synthetic TRX results for
  seven days. Rhino binaries, installers, license state and hang dumps are excluded.

This workflow is **added, not executed/validated here**. Manual Actions dispatch
was previously denied for this integration; no retry or permission bypass was
attempted. An authorized GitHub operator must make the workflow available and
run it. Compile-only is not runtime validation; native tests do not certify WPF
viewport input, the Customer's .NET 10 compatibility, bridge operation or CAD
manufacturing accuracy. The current test harness targets .NET 8; runtime/support
alignment still needs approval before enabling the embedded release feature.

### Optional managed API checker — repository adoption batch 4

McNeel `compat` was reviewed at commit `21d97b006a7e66b44597ed6b360d42c95062660d`.
Its CLI checks managed API references with Mono.Cecil against the explicitly
supplied reference set. It can **skip unspecified assembly scopes**, so a zero
exit is not a transitive dependency or whole-plugin compatibility certificate.
Its source project uses legacy targets and a Rhino-specific Cecil dependency;
we have not copied its source/tests/binaries or silently replaced dependencies.

The new wrapper accepts an **explicitly provisioned trusted tool**, not a download
URL or PATH-based fallback, and reads the target/reference assembly identities:

```powershell
./tools/ci/Check-RhinoApiCompatibility.ps1 -CompatPath 'C:\ApprovedTools\Compat\Compat.dll'
```

Run this after compiling the optional native adapter. It checks that adapter by
default, or accepts an explicit compiled `-AssemblyPath` for a managed plugin.
The reference set is installed Rhino 8 `RhinoCommon.dll`, `RhinoWindows.dll` and
`Eto.dll`; no installed binary is vendored or uploaded. The tool's own required
runtime/dependencies must be present; there is no automatic roll-forward.

The wrapper uses upstream's flag order (`--quiet --check-access`), a two-minute
process deadline and strict nonzero-exit handling (warnings are not passes).
Tool, target and reference hashes are checked before/after; stale/changed inputs
are refused. A fresh `out/rhino-compat/compatibility.json` records selected scope,
exit code, identities/hashes and explicit limitations. Stdout/stderr are retained
separately. No selected-API pass is recorded for missing inputs or a timeout.

The existing **manual-only** Rhino workflow has an optional
`run_api_compatibility` input, default false. To enable it an authorized operator
must provision the approved managed tool on the ephemeral runner (for example,
if it is present in the installed Rhino distribution) and set the protected
environment variable `RHINO_COMPAT_PATH` to its actual path. The integration does
not assume Rhino includes it at any particular path. If absent, the requested
check fails rather than downloading an unreviewed binary or reporting success.
No new license token or billing permission is used by this step.

**Not executed here:** no local PowerShell 7, .NET SDK, Compat binary or Rhino
installation is available. This check does not validate native/PInvoke ABI,
unspecified/transitive dependencies, actual Rhino plugin loading, WPF input,
Customer .NET 10 runtime hosting, geometry correctness or manufacturing readiness.

### Standalone offline .3dm inventory — repository adoption batch 5

`tools/inspect_3dm.py` uses pinned **rhino3dm 8.35.0** outside the desktop process.
This avoids introducing a second overlapping Rhino geometry API into the C#/
RhinoCommon host. It is an optional developer/file-inspection utility, **not** a
Customer UI feature, interactive viewport, geometry engine replacement or importer.

```bash
python -m venv .venv
# Activate .venv using the command appropriate to your OS, then:
python -m pip install --only-binary=:all: -r tools/requirements-rhino3dm.txt
python tools/inspect_3dm.py /path/to/model.3dm
python tools/ci/Check-3dmInspector.py -v
```

Inspection produces JSON on stdout; it never writes the input model. It reports
SHA-256 of the same byte snapshot parsed, archive version, stored units/tolerance,
object-type counts, layer IDs/indices/parent IDs, validity flags, missing-layer
counts and up to 200 explicitly sampled object records. Definition objects and
instance references are counted, **not expanded into evaluated assemblies**.
It does not export user strings, render/plugin data, textures or embedded payloads.
Unknown/unitless models are not assigned a scale; no volume, density, weight,
strength or manufacturing-readiness result is inferred.

Safeguards: regular `.3dm` files only, leaf symlinks refused, a 50 MiB byte budget,
file-identity/size/time checks around the read, 100,000-object/2,000-layer report
budgets, a 20-second native-parser subprocess deadline and 2 MiB output limit.
These are **not an OS security sandbox or native allocation limit**; untrusted
models still require a suitably isolated environment. A failed parse/timeout does
not produce a partial success report. Instance transforms/linked assets are not
resolved. The wrapper requests no network access, Rhino startup, scripts or edits.

Local regression checks exercise real rhino3dm-generated temporary files, source
hash preservation, unitless input, explicit object sampling, malformed/truncated
files, wrong extension/directory, size refusal and symlink refusal. Fixtures/models
are generated temporarily rather than committed. The dedicated offline CI workflow
has no secrets, paid runtime, Rhino installation or connection to the Customer build.
Local Linux checks passed; Windows packaging/desktop integration is not claimed.

### RhinoAI grounding pattern — repository adoption batch 6

The useful read-only portion of `mcneel/RhinoAI` was reviewed at revision
`ed8a6aa4257363f90d38acc5f1dc244d53c64e48`: document/selection context,
structured tool-result formatting and tool-registration/threading rules.
We deliberately do not import its unrestricted scripting/project runners,
reflection-discovered tool registry, assistant sign-in/config installers or MCP
transport. Existing JJ provider-consent, credential storage and typed-execution
approval boundaries are unchanged. No MCP server/listener is started.

The optional embedded native host now has **Local AI context preview** in its
sidebar. It explicitly captures a read-only whole-object selection snapshot on
the owning UI thread and shows JSON in a local modal text viewer. No automatic
provider call, clipboard write, file export, persistence or geometry operation
is performed. It is a preparatory grounding preview, not an AI assistant feature
or permission to execute an operation.

JJ's own `LocalAiContext` envelope carries:
- actual document serial and a SHA-256 token of its captured revision (the raw
  backend revision may contain a local filename and is never serialized);
- stored document units/tolerance, layer count and the selected native tile;
- at most 64 unique real object IDs, actual layer IDs, native type and
  hidden/locked/reference flags; over-budget selections fail rather than truncate;
- explicit read-only/no-upload/no-execution declarations and limitations.

Names, paths, geometry, images, user strings and credentials are intentionally
excluded. Revision hashes are comparison tokens, not cryptographic attestation
or anonymization guarantees. Capture checks the native revision before/after,
then rechecks selection/state/units/tile before opening the viewer. The displayed
JSON is a **snapshot, not live state**, and sub-object target intent is not captured.
A future provider/execution route must obtain separate consent, explicitly bind
targets, revalidate context/permissions and require preview/final approval; this
preview grants none of that authority. Unknown units are reported, not rescaled.

Policy regression cases link the actual production context envelope into the
existing StartupChecks: copied/sorted selection, stale revision/selection/state,
path exclusion, read-only flags, missing/duplicate identities, malformed type,
nonfinite tolerance, empty selection and maximum/over-budget selections. They
are source additions pending Windows CI; the native preview remains uncompiled/
unexecuted here. This does not validate provider communication, MCP, native
viewport behavior or manufacturing readiness.

### GhCanvasViewport interaction pattern — repository adoption batch 7

Reviewed `mcneel/GhCanvasViewport` at
`14382809135fe793b09b869810859f554890424a`. Its embedded native viewport
right-click/context-menu pattern informs JJ's independently authored integration:
unmodified right-click in a native tile offers **Zoom extents**, **Single / four
views**, and **Refresh views**. These reuse existing guarded view operations;
no script, model edit or new entitlement is introduced. Zoom preserves JJ's
existing camera behavior rather than forcing upstream's 50mm lens reset.

`ViewportContextGesture` uses explicit pending state (origin is a valid click),
a strict 10-native-pixel movement threshold, permanent cancellation after a drag,
and cancellation on modifiers, another button or mouse capture change. Native
navigation still receives its normal events; the policy does not consume them.
The menu is disposed on close/show failure, and tile input handlers are detached
on disposal. A native capture-change event can conservatively suppress a menu;
Windows/Rhino interaction timing and DPI behavior require actual native testing.

No Grasshopper dependency, `.gha`, editor polling timer, `GH_HACK` viewport-name
workaround, floating resize widget, old Rhino 6 packages or hide-the-only-view
command is imported. Four-view WPF layout remains authoritative. Source regression
cases cover one-shot clicks, origin, exact threshold, drag-out-and-back, modifier/
capture cancellation and extreme coordinates. Local static checks only: no local
.NET toolchain or Windows/Rhino runtime was available to compile/run this batch.

### InputOverlay feedback concept — repository adoption batch 8

Reviewed `mcneel/InputOverlay` at
`948678dfa0d39ecb7875903b2bf9849b829dbad4`. Its modifier-feedback concept is
adapted as a **tile-local input guide**, not a separate overlay executable.
Each experimental embedded native tile shows selection intent: Shift extends,
Ctrl requests sub-objects, Shift+Ctrl extends sub-object selection, and Alt leaves
navigation to Rhino with JJ picking paused. Text derives from the same
`ViewportSelectionPolicy` used for picking; it is not proof of a successful hit,
a selection change, geometry edit, or native camera action.

Only native control mouse movement/down, focus and key events refresh the hint.
Pointer/focus leave clears the hint and pending context click. No character data
is inspected or retained, and no input log, settings file, network call, global
keyboard/mouse hook, background polling timer, process-name gate or topmost window
is added. The WPF caption area avoids overlaying the native viewport's airspace.
This is event-time intent, not continuous system-wide key state; native key-event
availability, focus, DPI, layout and WPF/WinForms timing require Windows/Rhino QA.

StartupChecks adds all eight Shift/Ctrl/Alt combinations against the actual pick
policy, plus bounded hint assertions. These test sources have not run locally:
.NET/Windows/Rhino are unavailable here. Static handler-cleanup and diff checks
passed; no local native compilation/runtime success is claimed.

### Combined source review — batch 9 (eight repositories)

Reviewed 2026-12-01: pinned repository metadata, trees, top-level README/license,
and selected source/dependency files, **not every file or a security audit**.
No source/assets/binaries/dependencies are imported by this batch; these are
integration decisions, not implemented features. Top-level license metadata is
MIT for seven repositories; Compute reports NOASSERTION in GitHub metadata but
its inspected LICENSE contains component-scoped MIT notices. Neither result
replaces component/submodule and redistribution review before copying code.

| Repository / reviewed revision | Decision and evidence |
| --- | --- |
| [`rhinoscriptsyntax`](https://github.com/mcneel/rhinoscriptsyntax/tree/848fe5387151dc54ac75e1ca25d97837bb102fdf) `848fe5387151dc54ac75e1ca25d97837bb102fdf` | Reference for typed modelling: curve/surface wrappers use document tolerances and mutate scriptcontext.doc. Do not import a Python execution route or copy immediate document mutations into preview/approval paths. |
| [`procedural-textures`](https://github.com/mcneel/procedural-textures/tree/68da92775b1c5e0fcbe2e7ba98e0637c6a9392c6) `68da92775b1c5e0fcbe2e7ba98e0637c6a9392c6` | Defer to rendering work. Checker evaluation uses RDK mapping transforms/unit conversion; these are Rhino 7 C++ renderer excerpts, not a standalone WPF texture engine or jewellery manufacturing model. |
| [`rhino-symbols-library`](https://github.com/mcneel/rhino-symbols-library/tree/58e36cff83796063fcac8d203ab691644c9938a4) `58e36cff83796063fcac8d203ab691644c9938a4` | Do not bulk import. README describes 3000+ generic 2D symbols, Rhino 7 format and unitless scale. Not a dimensioned jewellery library; insertion would need explicit scale and asset review. |
| [`glTFLib`](https://github.com/mcneel/glTFLib/tree/a63270856b55c88e41c8f4bb24545063dbe49e0b) `a63270856b55c88e41c8f4bb24545063dbe49e0b` | Defer. Schema/codegen/submodule scaffold, with a .NET Framework 4.6.1 example. Separate Khronos submodule/license/dependency review is needed; not an editable NURBS engine. |
| [`glTF-IO`](https://github.com/mcneel/glTF-IO/tree/8d066f24b1f74423490ab97c8931842a0478e642) `8d066f24b1f74423490ab97c8931842a0478e642` | Useful future preview/export candidate. Source explicitly converts document units to meters, maps coordinate axes and serializes float vertex buffers/materials. Audit resource limits, external resources, dependencies and precision before adoption. Not a CAD round-trip guarantee. |
| [`compute.rhino3d`](https://github.com/mcneel/compute.rhino3d/tree/56f6899069ab838de24fa2432d85c3c463c6153c) `56f6899069ab838de24fa2432d85c3c463c6153c` | Not a replacement for required same-EXE host. README requires Rhino 8 on Windows; inspected server startup and reflected geometry endpoints. No network geometry service, script route or API-key deployment added. |
| [`compute.rhino3d.clients`](https://github.com/mcneel/compute.rhino3d.clients/tree/dac0f1051f9b392b7a1a71d55d355c90c489efd9) `dac0f1051f9b392b7a1a71d55d355c90c489efd9` | Do not import as-is. README calls merge experimental; inspected Python Util posts serialized geometry, keeps global URL/key state and exposes PythonEvaluate; the inspected requests.post has no explicit timeout. Existing typed consent/secrets/transport boundaries stay authoritative. |
| [`RhinoUSD`](https://github.com/mcneel/RhinoUSD/tree/4d9eaae6b8981c5fd7e334b729b20d2331774e7a) `4d9eaae6b8981c5fd7e334b729b20d2331774e7a` | Blocked for current build path. README says project cannot currently build/debug without Rhino source access. Inspected SDK-facing shared header and openNURBS submodule declaration; MIT top-level license does not supply private SDK/source access. |

Selected source scope: `rhinoscriptsyntax` curve.py/surface.py;
`procedural-textures` RhRdkCheckerTexture.cpp/RhRdkTextureUtilities.h;
`glTFLib` .gitmodules/example Program.cs/project;
`glTF-IO` RhinoGeometryGltfConverter.cs/RhinoDocGltfConverter.cs/importer GltfUtils.cs;
`compute.rhino3d` Startup.cs/GeometryEndPoint.cs;
`compute.rhino3d.clients` Python Util.py/.NET project;
`RhinoUSD` .gitmodules/UsdShared.h. Symbols were evaluated from the README,
license and file tree only; individual binary assets were not inspected.

Priority from this batch: typed RhinoCommon modelling patterns first, bounded
preview export second, renderer materials later. No build/runtime test is claimed
for these external repositories. Existing consent, target identity, revision,
licensing and execution-approval guards remain unchanged.

### Offline mesh-only GLB preview (batch 9 implementation)

The glTF-IO review's explicit document-unit conversion and coordinate-system
boundary inform `tools/export_mesh_preview.py`, an independently authored,
optional offline preview exporter using the already pinned rhino3dm dependency.
No upstream glTF importer/plugin, old framework project, network client or script
executor is imported. This is a command-line tool, **not wired into desktop UI**.

```sh
# In the isolated Python environment described for the offline inspector:
python tools/export_mesh_preview.py mesh-model.3dm NEW-preview.glb
python tools/ci/Check-MeshPreview.py -v
```

It accepts real, valid mesh-only 3DM archives with explicit millimetre, centimetre,
metre, inch or foot units. Converts coordinates to metres and Rhino Z-up to glTF
Y-up, triangulates quads without changing source geometry, and writes one GLB
triangle primitive. Source names, IDs, paths, user strings, textures, materials,
normals and CAD history are not exported. Object boundaries are merged. A viewer
may render one-sided/default-shaded surfaces; appearance fidelity is not claimed.
Float32 coordinates can lose precision or collapse tiny features; no measurement,
normal/topology repair, watertightness, CAD round-trip, weight or manufacturing
readiness claim is made. Retain the original 3DM for editing.

Fail-closed limits: 50 MiB source, 200 objects, 250,000 vertices, 500,000 triangles,
32 MiB GLB and a 20-second native-parser/converter child timeout. Curves, Breps,
instances, annotations, hidden meshes/layers, nested layers and unknown/unsupported
units refuse the entire export rather than silently omitting or guessing. No
automatic tessellation or asset download. Source bytes are compared again after
conversion; output uses exclusive creation and never intentionally overwrites an
existing destination. Output publication is not crash-atomic; a killed process
can leave a partial new file. The native child is **not a security sandbox** or a
hard memory limit; isolate untrusted inputs at OS level.

Four local regression tests passed against actual synthetic 3DM files: GLB chunk/
index structure and axis/unit conversion with source-byte preservation; existing
output preservation; unsupported/hidden/nested/unitless refusal; vertex-budget
refusal. The existing eight inspector tests also passed. CI now runs both suites.
These are not independent glTF-validator, browser-viewer, Windows/Rhino or desktop
integration evidence.

#### Independent local GLB validation

The optional Khronos `gltf-validator` dependency is pinned to
`2.0.0-dev.3.10` with npm lockfile integrity under `tools/glb-validation`.
It is a development/offline tool, not a desktop dependency or viewer.

```sh
npm ci --prefix tools/glb-validation --ignore-scripts --no-audit --no-fund
node tools/glb-validation/validate.cjs NEW-preview.glb
python tools/ci/Check-GlbValidation.py
```

The wrapper reads at most 32 MiB of a regular non-symlink `.glb`, checks file
identity/change during read, and runs the validator in a 15-second worker with a
128 MiB old-generation heap limit. These are resource guards, **not a sandbox or
hard total-process memory cap**. External-resource requests are always rejected;
there is no HTTP or external-file loader. Reports include issue codes/severities
and counts, not validator issue messages that might contain asset names/URIs.
Errors/external-resource requests yield nonzero exit; warnings remain visible
and do not mean full visual/physical correctness. The report describes captured
bytes, not the ongoing state of the file.

Local independent validation accepted a real generated mesh preview with **zero
errors and zero warnings**. Regression checks also rejected truncated GLB,
out-of-range indices, an external buffer reference and a leaf symlink, and
confirmed the original preview bytes were unchanged. This does not certify a
browser view, CAD dimensional fidelity, manufacturing or Windows/Rhino integration.
CI runs the same checks. By default the exporter does not invoke this optional validator.
Use `--validate` to require it before publishing the final output (see below).

#### Validate before publishing a preview

```sh
python tools/export_mesh_preview.py --validate mesh-model.3dm NEW-preview.glb
```

This mode converts to a private temporary file, invokes the checked-in offline
validator, requires a well-formed successful report with zero errors and no
external-resource requests, compares the temporary bytes again, then exclusively
creates the NEW destination. Warning counts are printed, not hidden. The validator
and pinned npm dependency must already be installed; there is no automatic install
or fallback to unvalidated publication. Missing Node/dependency, timeout, validator
failure, malformed/contradictory reports or changed preview bytes refuse publication.
The default command without `--validate` remains explicitly unvalidated.

Regression checks exercise the real validated export plus no-publication on
validation failure, missing tooling and timeout, and rejection of malformed report
shapes/boolean error counts. This only joins the existing offline tools: desktop
integration and native Rhino QA remain pending. The old-generation heap/timeout
limits are not a total-memory cap or security sandbox. Existing crash/precision/
manufacturing limitations still apply. Local npm dependency directories are ignored;
only package metadata, lockfile and original wrapper source are tracked.

#### Mesh preview geometry-loss guards

The exporter now checks every emitted triangle using its **actual stored float32
metre coordinates**, rejecting zero cross-product area after conversion. This
catches coincident/collinear output and precision collapse without silently
repairing geometry, dropping faces or inventing an engineering epsilon. Nonzero
area does not prove usable feature size, acceptable error, orientation, absence
of self-intersections or manufacturing suitability. Nonplanar/concave quad
triangulation and global topology remain unverified; use previews accordingly.

The local mesh-export suite now has **11 passing tests**, including all five
supported unit systems, multiple actual mesh objects with combined index offsets,
triangle/object/output byte budgets, output-symlink preservation, and a real valid
synthetic mesh whose adjacent vertices collapse during mm-to-metre float32
conversion. That archive is refused before publication and its bytes remain
unchanged. Policy-level collinearity, precision-collapse and tiny nonzero-area
cases are also covered. The independent Khronos suite still accepts the ordinary
preview with zero errors/warnings. This is local offline test evidence, not native
Rhino or desktop UI verification.

### Native export evidence and exact-selection fixes

The actual Rhino IPC export path now leaves format-session success false until
both the exporter returns success **and** a nonempty output is confirmed; exceptions
cannot retain a previous true result for the newly attempted write. This is file
presence evidence only, not structural, precision or manufacturing validation.
Refused preflight requests do not count as attempted exporter runs.

Explicit target exports resolve all objects first and refuse missing, hidden,
locked or reference objects without partially changing selection. After native
selection calls, exact selected IDs must match the requested set before writing.
The dispatcher restores the previous selection even when it was empty or target
selection failed; previously an empty original selection could leave export
targets selected. Selection restoration is whole-object only; sub-object selection
state restoration remains unverified. Batch scope is refused in the single-file
service instead of silently treating it as a document export. The 3DM warning no
longer claims complete metadata preservation or that only Rhino can read 3DM.

The licensed native checks project links the **production** RhinoExportService
source and adds three synthetic headless-document cases: originally-empty
selection restoration, missing-target preflight preserving selection, and locked
target refusal. These are pending Windows/.NET/Rhino compilation/runtime execution;
local source/XML/diff checks are not native test passes. No change to licensing,
provider consent, IPC authorization or execution approvals.

### Native archive verification — unit-correct bounds

`RhinoExportService.ReopenThreeDm` now converts actual stored archive coordinates
to millimetres before populating the IPC `SizeXmm/SizeYmm/SizeZmm` fields. Supported
units are mm/cm/m/inches/feet; unknown, custom and other unsupported systems refuse
size verification instead of guessing. Empty archives, wrong extensions, invalid
bounds and nonfinite/overflowing dimensions return errors. Zero extent on an axis
is allowed for planar/linear content; no solid or manufacturing inference follows.
The IPC warning distinguishes parsing/bounds from source-geometry equivalence.

Seven native test cases (five explicit unit systems, unitless refusal, and
empty/wrong-extension refusal) link the actual production service through the
existing licensed native harness. Known-unit fixtures also compare source bytes
before/after inspection. These cases have **not** been compiled/run locally:
Windows/.NET/Rhino are unavailable. Local source/XML/diff checks only; installed
native execution remains necessary. Bounds are axis-aligned and do not certify
object topology, plugin history, feature dimensions or finished weight.

### Remaining McNeel inventory and second combined review

2026-12-01 GitHub public-organization pagination returned **160 repositories**.
This is metadata inventory coverage, **not 160 source audits or integrations**.
Repositories are not automatically dependencies: unrelated examples, IDE/docs,
Autodesk/mobile/Grasshopper hosts, interpreters, forks, archived projects and
components without verified permissions cannot all be shipped into JJ.
No automatic submodule checkout, package installation or asset copying was done.

Twelve additional candidates had pinned trees, root README/license and available
submodule declarations reviewed (not an all-source/security/license audit):

| Repository / pinned revision | Decision |
| --- | --- |
| [`RhinoCycles`](https://github.com/mcneel/RhinoCycles/tree/0206678b0cd9e20ec41b9301be4ccb14dd731f3d) `0206678b0cd9e20ec41b9301be4ccb14dd731f3d` | Rendering integration candidate only; no GPU/native runtime binaries imported. |
| [`cycles`](https://github.com/mcneel/cycles/tree/534bdc6c56811485a7372de0c676a637f7ef3607) `534bdc6c56811485a7372de0c676a637f7ef3607` | Standalone/native renderer dependency stack; do not vendor kernels or internal build instructions. |
| [`rhino.inside-revit`](https://github.com/mcneel/rhino.inside-revit/tree/e41eb746f3cf8a5d282e3d0137b3c69713692b5f) `e41eb746f3cf8a5d282e3d0137b3c69713692b5f` | Revit-specific host; reference only, no Autodesk dependency in JJ. |
| [`rhino.inside-autocad`](https://github.com/mcneel/rhino.inside-autocad/tree/35c4d3a1af35d9660de50d953434fa4d3f99737c) `35c4d3a1af35d9660de50d953434fa4d3f99737c` | Use documented runtime prerequisite insight: .NET 10 requires Rhino 8.32+. No AutoCAD host imported. |
| [`pythonstubs`](https://github.com/mcneel/pythonstubs/tree/98299771c9ff68157d657596020ed0019f2f3d94) `98299771c9ff68157d657596020ed0019f2f3d94` | Editor typing/autocomplete only; not a geometry runtime or shipping requirement. |
| [`rhino.inside-cpython`](https://github.com/mcneel/rhino.inside-cpython/tree/40ef6c10c783d902de79558de6ab607618873a12) `40ef6c10c783d902de79558de6ab607618873a12` | Separate Python embedding route; do not add competing native runtime or Python executor. |
| [`ghgl`](https://github.com/mcneel/ghgl/tree/3d34efa6d51828241b6fdda2883b35cdfbf08f6a) `3d34efa6d51828241b6fdda2883b35cdfbf08f6a` | Grasshopper/OpenGL shader route; not needed for WPF native viewport integration. |
| [`ThreeLib`](https://github.com/mcneel/ThreeLib/tree/1f595dcca429448cc4ef80e44edc8d15554bdb51) `1f595dcca429448cc4ef80e44edc8d15554bdb51` | Three.js JSON serialization route; do not duplicate the bounded GLB exporter dependency stack. |
| [`rhino3dm-dotnet-core-example`](https://github.com/mcneel/rhino3dm-dotnet-core-example/tree/0b34a8c423ebc9d26a656a96e0ef0cb018cbf69e) `0b34a8c423ebc9d26a656a96e0ef0cb018cbf69e` | Read-only file example/reference; existing bounded inspector remains authoritative. |
| [`cloudzoo-issuer`](https://github.com/mcneel/cloudzoo-issuer/tree/461a06c83b337bcde17bb6efe9211395d0801d51) `461a06c83b337bcde17bb6efe9211395d0801d51` | Third-party Rhino license issuer starter; not a replacement for JJ entitlements or a Rhino license grant. |
| [`RhinoLisp`](https://github.com/mcneel/RhinoLisp/tree/8858e2d0e13a61d5839f3f67e56fb81be10d6df6) `8858e2d0e13a61d5839f3f67e56fb81be10d6df6` | Interpreter with nested XLISP dependency; not imported into typed execution surface. |
| [`UISystem`](https://github.com/mcneel/UISystem/tree/a7ee3ef427e7a13e92b26e31d682e443a500081a) `a7ee3ef427e7a13e92b26e31d682e443a500081a` | Toolbar framework reference only. README itself flags RUI authorship review; do not copy toolbar/art assets. |

**Implemented:** `NativeRuntimePolicy` now checks the resolved RhinoCommon file
version before `RhinoCore` construction. JJ's conservative prerequisite set admits
Rhino 8 with .NET 8, or Rhino 8.32+ with .NET 10; other Rhino majors/runtime majors
are refused. The 8.32 boundary comes from the pinned AutoCAD README, not a local
native compatibility test. File-version metadata is not a signature/provenance
check. Passing this gate does not establish plugin compatibility, SDK availability,
licensing, native startup, WPF rendering or geometry accuracy. Existing post-start
Rhino-major check and one-attempt lifecycle policy remain. Pure policy cases were
added to StartupChecks, but no local .NET/Windows/Rhino toolchain was available to
compile/execute them. Static checks only.

All other inventoried repositories remain metadata-only/unreviewed unless an
earlier section explicitly records their review. “All repos used” is not claimed;
only useful and permitted components should proceed to integration.

### Focused ten-repository review — batch 10

Reviewed 2026-12-01, exactly ten candidates. Scope is pinned root documentation,
license discovery, repository trees and selected implementation/project files,
not full-source/security audit. No executables, submodules, artwork, dependencies
or source are copied by this **review-only** batch. An unidentified root license
means permission remains unverified, not that permission is necessarily absent.

| Repository / revision | Decision |
| --- | --- |
| [`RhinoPbrMaterial`](https://github.com/mcneel/RhinoPbrMaterial/tree/af0347df16ee32fbdebc519b1caa4394c7d2a1b5) `af0347df16ee32fbdebc519b1caa4394c7d2a1b5` | Hold: no root license identified in reviewed tree/metadata. Legacy Rhino 6/.NET 4.5 PBR reference; inspect current public Rhino APIs independently rather than copying this plugin. |
| [`RaytracedBlendMaterial`](https://github.com/mcneel/RaytracedBlendMaterial/tree/d6d2247e585106fdc42d0f594167731d6784cf12) `d6d2247e585106fdc42d0f594167731d6784cf12` | Defer: Apache-2.0, but material source depends on ccl/RhinoCyclesCore internals. Not a standalone material implementation or drop-in for JJ rendering. |
| [`RhinoUserText`](https://github.com/mcneel/RhinoUserText/tree/5373b02f155227d4557134566393e305f375102c) `5373b02f155227d4557134566393e305f375102c` | Hold: no root license identified. Document/attribute-string panel concept only; no user-string upload or old Rhino 6/.NET 4.5 UI code copied. |
| [`Plant-editor`](https://github.com/mcneel/Plant-editor/tree/ffc8fe91706f13f4fe36cef632b1ee1866fb8c4a) `ffc8fe91706f13f4fe36cef632b1ee1866fb8c4a` | Not adopted: plant rendering application is unrelated to jewellery modelling. Reviewed README/site build snippets do not establish reusable generator source or redistribution permission. |
| [`ImagingComponents`](https://github.com/mcneel/ImagingComponents/tree/b014929f832fa9aaedd698485923896fb66120dd) `b014929f832fa9aaedd698485923896fb66120dd` | Hold: no root license identified. Grasshopper/Rhino 6 imaging/Yak test components; bitmap projection/GDI helpers are not needed for the WPF/native CAD engine. |
| [`glTF-Rhino`](https://github.com/mcneel/glTF-Rhino/tree/ed5a8b67e27fd92aaab197b6230948aab47f6057) `ed5a8b67e27fd92aaab197b6230948aab47f6057` | Do not adopt as exporter: MPL-2.0 legacy scaffold. Inspected WriteFile serializes in memory then returns Success without writing filename; missing complete export evidence. Keep existing bounded exporter/validator instead. |
| [`rview`](https://github.com/mcneel/rview/tree/aa4169c38a0efe00fc0bf88727b043bf27535c59) `aa4169c38a0efe00fc0bf88727b043bf27535c59` | Defer: MIT Quasar/Vue/Three browser viewer, not an editable CAD host. Source has file/layer/display drawers; no web stack, sample assets or query-URL loader imported into JJ. |
| [`computeclient_py`](https://github.com/mcneel/computeclient_py/tree/7bd95bed576dd9cf523b0a456977e727d63bb109) `7bd95bed576dd9cf523b0a456977e727d63bb109` | Not adopted as-is: MIT generated remote geometry client; Util.py stores global credentials/URL, uses requests.post without explicit timeout and exposes PythonEvaluate. JJ typed execution/consent boundaries remain. |
| [`computeclient_js`](https://github.com/mcneel/computeclient_js/tree/64f97e2553e7229328124001e2d709810a28b1cd) `64f97e2553e7229328124001e2d709810a28b1cd` | Not adopted as-is: MIT client with node-fetch ^2.3.0; source prompts for auth and stores token in localStorage, posts geometry remotely and exposes GH evaluation. No browser credential storage or remote execution route imported. |
| [`RhinoVR`](https://github.com/mcneel/RhinoVR/tree/f34d85c82d542bb7cb83bfec208e3835789e6f28) `f34d85c82d542bb7cb83bfec208e3835789e6f28` | Hold/out of scope: no root license identified; Rhino 7/OpenVR/headset sample with Valve submodule and native runtime requirements. Not a replacement for required four-view desktop host. |

Implementation scope: RhinoPbrMaterial PbrMaterial.cs/plugin/project;
RaytracedBlendMaterial material/plugin/project; RhinoUserText DocumentText.cs/
plugin/project; Plant-editor README and site Grunt/main scripts (not a generator
audit); ImagingComponents BitmapProjection/CreateGdiEdge/CreateGdiSolidFill;
glTF-Rhino ModelExporter/export-plugin/project; rview package/App.vue/MainLayout.vue;
computeclient_py generated geometry wrappers plus Util.py; computeclient_js
package and both client bundles; RhinoVR managed command/marshal/project plus
OpenVR submodule declaration. Some large source excerpts were bounded to 24k
characters; no claim that every generated method was inspected.

Useful conclusions: renderer integration needs current Rhino/Cycles API and
native-dependency verification; metadata UI must not leak document user strings;
a browser viewer is not a CAD engine; export callbacks must not report success
without file evidence; remote clients must not introduce token prompts/storage or
arbitrary evaluation. Existing JJ guards are retained, not replaced. None of these
ten is currently approved for wholesale import. No build/runtime checks were
performed for the external projects, and no new JJ feature is claimed here.

### Complete public-repository initial screening (160/160)

**2026-12-01:** completed an initial pass across every repository returned by the
paginated McNeel public-organization listing (160 unique names). This supersedes
the earlier statement that the remaining inventory was metadata-only. Each entry
has a pinned commit, purpose/archive/license metadata, a root-file listing and,
where present, bounded README/license plus one build manifest or root source
excerpt. Missing-root-document entries received a recursive tree/nested-file
follow-up. Up to 18k characters per document were read in this pass; it is **not**
an all-file source, security, dependency or redistribution audit. No upstream
build commands were run and no projects/assets/dependencies were imported.

Classification is a JJ product-scope decision, not a finding that an entire
repository is safe or unsafe. “Prior targeted review” points to the detailed
sections above and does **not** mean whole-repository integration. “Useful
candidate” means investigate, not approved for shipping. Forks and subcomponents
need their own permission/provenance checks; GitHub SPDX metadata alone is not
license clearance. Unspecified/NOASSERTION is not permission to copy. Archived and
moved repos remain separately identified regardless of license.

Screening totals:

- **42** — Prior targeted review
- **17** — Docs/reference only
- **42** — External platform/tooling; not core JJ
- **24** — Script/remote/GH/workshop; no automatic adoption
- **15** — Moved/legacy; no new dependency
- **18** — Useful candidate; deeper review required
- **1** — Insufficient evidence / unrelated utility
- **1** — Copyleft tool; defer pending distribution review

Metadata license distribution (not legal clearance): AGPL-3.0: 2, Apache-2.0: 6, BSD-3-Clause: 1, BSL-1.0: 1, CC0-1.0: 1, GPL-2.0: 2, MIT: 63, MPL-2.0: 3, NOASSERTION: 15, Unspecified: 66.

Useful remaining investigation shortlist:
- **draco**: optional preview mesh compression; no CAD/NURBS precision claim and
  no need to add it until uncompressed preview handoff is established.
- **CCSycles / DirectXTK**: rendering/native dependency research only, not an
  alternative geometry kernel or permission to redistribute Rhino components.
- **Eto.Toolkit / Eto.ExtendedRichTextArea**: native plugin UI helpers, not a reason
  to replace the requested WPF customer shell; inspect runtime/version/license
  details and the latter's documented work-in-progress status.
- **dumpbin_compare / since / whatprop / SimpleRhinoTests**: diagnostics/test
  references; prefer existing compatibility/native-test tooling unless a concrete
  gap warrants another dependency. whatprop/SimpleRhinoTests permissions need review.
- **ShortestWalk**: curve-network pathfinding reference, not chain dynamics or
  wearability proof; reuse license remains unverified.
- **opennurbs / rhino_sdk_cpp**: SDK/archive references; existing rhino3dm already
  serves bounded offline inspection. Public SDK source does not grant a Rhino
  runtime license or access to private implementation.
- **Newtonsoft.Json/Bson**: serialization infrastructure, not CAD functionality;
  check current upstream/package and actual need rather than vendor a fork.

Detailed screening ledger follows. Evidence lists exactly the fetched text paths;
“tree only” explicitly means no eligible text document was obtained. Archived
status is GitHub metadata at screening time. No build/runtime success is implied.

<details>
<summary>All 160 pinned repositories, evidence and decisions</summary>

| Repository / pinned commit | License metadata | Archived | Evidence | Decision |
| --- | --- | --- | --- | --- |
| [acadia_2024_script-to-deploy](https://github.com/mcneel/acadia_2024_script-to-deploy/tree/a75e344b03816317c14b1062e21a97d003c0ce5f) `a75e344b0381` | Unspecified | No | `README.md` | Script/remote/GH/workshop; no automatic adoption |
| [aectech_2024_scripteditor](https://github.com/mcneel/aectech_2024_scripteditor/tree/b5819597cd2af38a428cb7d60c302a9591e3927c) `b5819597cd2a` | MIT | No | `README.md`, `LICENSE` | Script/remote/GH/workshop; no automatic adoption |
| [architecture-guide](https://github.com/mcneel/architecture-guide/tree/b7877e637d9b7b07204856198b0c9f9991b467a4) `b7877e637d9b` | MIT | No | `README.md`, `LICENSE` | Docs/reference only |
| [AutodeskPlatformServicesForRhino](https://github.com/mcneel/AutodeskPlatformServicesForRhino/tree/dba4196002a3de7b0a3dc11a1c6946012ac49078) `dba4196002a3` | MIT | No | `README.md`, `LICENSE` | External platform/tooling; not core JJ |
| [BIM360FileLockerForRhino](https://github.com/mcneel/BIM360FileLockerForRhino/tree/d2394c646a1240156d63743daaea6bb0894cf4fb) `d2394c646a12` | MIT | No | `README.md`, `LICENSE`, `BIM360FileLockerForRhino.sln` | External platform/tooling; not core JJ |
| [boost_1_55_0](https://github.com/mcneel/boost_1_55_0/tree/bb6e2c0eb61f91c75a8c942ab6897754f77a68a6) `bb6e2c0eb61f` | BSL-1.0 | No | `README.txt` | External platform/tooling; not core JJ |
| [build-utils](https://github.com/mcneel/build-utils/tree/68a8d765bcf94077e736a8b207aa31429e716074) `68a8d765bcf9` | Unspecified | No | `README.md` | External platform/tooling; not core JJ |
| [CCSycles](https://github.com/mcneel/CCSycles/tree/e8b89157c931f5271ab5b46b1712ee429b2df30d) `e8b89157c931` | Unspecified | No | `README.md`, `cycles.sln` (excerpt) | Useful candidate; deeper review required |
| [clam](https://github.com/mcneel/clam/tree/910369e6ccf32ff38d366cc990d3106dfa4a69b4) `910369e6ccf3` | MIT | No | `README.md`, `LICENSE`, `requirements.txt` | External platform/tooling; not core JJ |
| [cloudzoo-issuer](https://github.com/mcneel/cloudzoo-issuer/tree/461a06c83b337bcde17bb6efe9211395d0801d51) `461a06c83b33` | MIT | No | `README.md`, `LICENSE`, `requirements.txt` | Prior targeted review |
| [cloudzoo-licgen](https://github.com/mcneel/cloudzoo-licgen/tree/ad0174f88a1dab6424eae070359de6b15a3e61bb) `ad0174f88a1d` | MIT | No | `README.md`, `LICENSE` | Script/remote/GH/workshop; no automatic adoption |
| [compat](https://github.com/mcneel/compat/tree/21d97b006a7e66b44597ed6b360d42c95062660d) `21d97b006a7e` | MIT | No | `README.md`, `LICENSE` | Prior targeted review |
| [compat.mcneel.com](https://github.com/mcneel/compat.mcneel.com/tree/14f0ffa5598a61fb8cbbc6da4eec4dff4b74c018) `14f0ffa5598a` | Unspecified | No | Tree only; no eligible text obtained | Moved/legacy; no new dependency |
| [compute-workshop](https://github.com/mcneel/compute-workshop/tree/bb05978341d3e6e73e1a98adfed0c6060e9d6e68) `bb05978341d3` | MIT | Yes | `README.md`, `LICENSE` | Script/remote/GH/workshop; no automatic adoption |
| [compute.rhino3d](https://github.com/mcneel/compute.rhino3d/tree/56f6899069ab838de24fa2432d85c3c463c6153c) `56f6899069ab` | NOASSERTION | No | `README.md`, `LICENSE.md` | Prior targeted review |
| [compute.rhino3d-samples](https://github.com/mcneel/compute.rhino3d-samples/tree/53aa39f76b8113f8fa6dee59175c68c045403140) `53aa39f76b81` | Unspecified | Yes | `README.md` | Moved/legacy; no new dependency |
| [compute.rhino3d.appserver](https://github.com/mcneel/compute.rhino3d.appserver/tree/92c95a3b1d076a4d4a5360214ffd27c46425ff03) `92c95a3b1d07` | Unspecified | No | `README.md`, `package.json` | Script/remote/GH/workshop; no automatic adoption |
| [compute.rhino3d.clients](https://github.com/mcneel/compute.rhino3d.clients/tree/dac0f1051f9b392b7a1a71d55d355c90c489efd9) `dac0f1051f9b` | MIT | No | `README.md`, `LICENSE` | Prior targeted review |
| [computeclient_js](https://github.com/mcneel/computeclient_js/tree/64f97e2553e7229328124001e2d709810a28b1cd) `64f97e2553e7` | MIT | No | `README.md`, `LICENSE`, `package.json` | Prior targeted review |
| [computeclient_py](https://github.com/mcneel/computeclient_py/tree/7bd95bed576dd9cf523b0a456977e727d63bb109) `7bd95bed576d` | MIT | No | `README.md`, `LICENSE`, `requirements.txt` | Prior targeted review |
| [cpp-migrator](https://github.com/mcneel/cpp-migrator/tree/42ef56f2cbe3942f366fc8cd74bec9521c09adec) `42ef56f2cbe3` | Unspecified | No | `README.md` | External platform/tooling; not core JJ |
| [cycles](https://github.com/mcneel/cycles/tree/534bdc6c56811485a7372de0c676a637f7ef3607) `534bdc6c5681` | Apache-2.0 | No | `README.md`, `LICENSE`, `CMakeLists.txt` | Prior targeted review |
| [CyclesForRhino](https://github.com/mcneel/CyclesForRhino/tree/8d55f12e1a51a327a0600e12665cfda52414a2b9) `8d55f12e1a51` | NOASSERTION | No | `README.md`, `LICENSE`, `CyclesForRhino.csproj` | Moved/legacy; no new dependency |
| [developer.rhino3d.com](https://github.com/mcneel/developer.rhino3d.com/tree/957bd7f29483f05eba5ece94eeed0e5035edc0df) `957bd7f29483` | Unspecified | No | `README.md` | Docs/reference only |
| [developer.rhino3d.com-archive](https://github.com/mcneel/developer.rhino3d.com-archive/tree/dc4aaf2895d64ae463f09200afafdf73477c7b1a) `dc4aaf2895d6` | Unspecified | Yes | `README.md` | Docs/reference only |
| [DirectXTK](https://github.com/mcneel/DirectXTK/tree/bb5263d9f9b4a6032eb0486b6dcc9155c67ca081) `bb5263d9f9b4` | MIT | No | `README.md`, `LICENSE`, `CMakeLists.txt` (excerpt) | Useful candidate; deeper review required |
| [discourse](https://github.com/mcneel/discourse/tree/644c17d260cf32cf875b6b1291c7f76b3e534a56) `644c17d260cf` | GPL-2.0 | No | `README.md`, `LICENSE.txt` (excerpt) | External platform/tooling; not core JJ |
| [discourse-watch-category](https://github.com/mcneel/discourse-watch-category/tree/c87c46a5620936278358bfc22cb3802237975def) `c87c46a56209` | Unspecified | No | Tree only; no eligible text obtained | External platform/tooling; not core JJ |
| [docify](https://github.com/mcneel/docify/tree/7f77e7f3a4d83d6938d3a0340e6853d665bac090) `7f77e7f3a4d8` | MIT | Yes | `README.md`, `LICENSE` | Docs/reference only |
| [docker-windows-resource-info](https://github.com/mcneel/docker-windows-resource-info/tree/1711aba002282a2b2562abf10cdd11204bc9563a) `1711aba00228` | Unspecified | No | `README.md` | External platform/tooling; not core JJ |
| [dockerfiles](https://github.com/mcneel/dockerfiles/tree/89478d12a23fdd3305de7a9f5d7f517c77977d0a) `89478d12a23f` | MIT | No | `README.md`, `LICENSE` | External platform/tooling; not core JJ |
| [docomatic2xml](https://github.com/mcneel/docomatic2xml/tree/f4f26dd3f4ca83285649c294df65d36551416608) `f4f26dd3f4ca` | Unspecified | No | Tree only; no eligible text obtained | Insufficient evidence / unrelated utility |
| [draco](https://github.com/mcneel/draco/tree/9f856abaafb4b39f1f013763ff061522e0261c6f) `9f856abaafb4` | Apache-2.0 | No | `README.md` (excerpt), `LICENSE`, `CMakeLists.txt` (excerpt) | Useful candidate; deeper review required |
| [dumpbin_compare](https://github.com/mcneel/dumpbin_compare/tree/4d01d00ed2dbd418cb5f16063a6886886869dae6) `4d01d00ed2db` | MIT | No | `README.md`, `LICENSE`, `dumpbin_compare.csproj` | Useful candidate; deeper review required |
| [Eto](https://github.com/mcneel/Eto/tree/2c213572bb30310a5c2d08d512ff2f58383e5dae) `2c213572bb30` | NOASSERTION | No | `README.md`, `LICENSE.txt` | Useful candidate; deeper review required |
| [Eto.ExtendedRichTextArea](https://github.com/mcneel/Eto.ExtendedRichTextArea/tree/4bd427e10822f22a20de0ff55492ca1107cbb393) `4bd427e10822` | MIT | No | `README.md`, `LICENSE`, `Eto.ExtendedRichTextArea.LocalEto.sln` | Useful candidate; deeper review required |
| [Eto.Toolkit](https://github.com/mcneel/Eto.Toolkit/tree/249aa70991050cb91aa2ff630305239a3894461e) `249aa7099105` | MIT | No | `README.md`, `LICENSE` | Useful candidate; deeper review required |
| [ghapper](https://github.com/mcneel/ghapper/tree/bf61314abe37ecd27e566b9537aea4985b6ed42d) `bf61314abe37` | MIT | No | `README.md`, `LICENSE` | Script/remote/GH/workshop; no automatic adoption |
| [GhCanvasViewport](https://github.com/mcneel/GhCanvasViewport/tree/14382809135fe793b09b869810859f554890424a) `14382809135f` | MIT | No | `README.md`, `LICENSE`, `GhCanvasViewport.csproj` | Prior targeted review |
| [ghgl](https://github.com/mcneel/ghgl/tree/3d34efa6d51828241b6fdda2883b35cdfbf08f6a) `3d34efa6d518` | MIT | No | `README.md`, `LICENSE` | Prior targeted review |
| [ghgl-glslify](https://github.com/mcneel/ghgl-glslify/tree/af656f84a66a0d8ef08187ea0bd608afd88c088e) `af656f84a66a` | MIT | No | `README.md`, `LICENSE`, `package.json` | Script/remote/GH/workshop; no automatic adoption |
| [ghpython](https://github.com/mcneel/ghpython/tree/d00974bd40d322144c1f4e1da43565be707ed7fd) `d00974bd40d3` | Unspecified | Yes | `README.md`, `GhPython.csproj`, `PythonPluginInfo.cs` | Script/remote/GH/workshop; no automatic adoption |
| [ghrevit](https://github.com/mcneel/ghrevit/tree/aeb888df232c1bcc7c4353e882d8c440b2eff690) `aeb888df232c` | Unspecified | No | `README.md` | External platform/tooling; not core JJ |
| [GhShaderNodes](https://github.com/mcneel/GhShaderNodes/tree/c1e8b564a7b198689812cb5bc8ef1f323018c8cf) `c1e8b564a7b1` | Unspecified | No | `README.md`, `GhShaderGraph.sln` | Script/remote/GH/workshop; no automatic adoption |
| [glTF-IO](https://github.com/mcneel/glTF-IO/tree/8d066f24b1f74423490ab97c8931842a0478e642) `8d066f24b1f7` | MIT | No | `README.md`, `LICENSE.txt` | Prior targeted review |
| [glTF-Rhino](https://github.com/mcneel/glTF-Rhino/tree/ed5a8b67e27fd92aaab197b6230948aab47f6057) `ed5a8b67e27f` | MPL-2.0 | No | `README.md`, `LICENSE`, `glTF-Rhino.sln` | Prior targeted review |
| [glTFLib](https://github.com/mcneel/glTFLib/tree/a63270856b55c88e41c8f4bb24545063dbe49e0b) `a63270856b55` | MIT | No | `README.md`, `LICENSE`, `glTFLib.sln` | Prior targeted review |
| [gpu_shader_test](https://github.com/mcneel/gpu_shader_test/tree/93166fd0e02389adcdbf9bf3fb64da379de0de29) `93166fd0e023` | Unspecified | No | `README.md` | Useful candidate; deeper review required |
| [grasshopper-api-docs](https://github.com/mcneel/grasshopper-api-docs/tree/52f5ffe36a080d31a61b3630f6087eb0d506923c) `52f5ffe36a08` | Unspecified | No | `api/grasshopper/scripts/branding-Website.js` (excerpt) | Docs/reference only |
| [Grasshopper2ShapeToFab2025](https://github.com/mcneel/Grasshopper2ShapeToFab2025/tree/48f2449856894afe3f7242a83650f8122df8a0bd) `48f244985689` | MIT | No | `README.md`, `LICENSE` | Script/remote/GH/workshop; no automatic adoption |
| [GrasshopperTemplatePackage](https://github.com/mcneel/GrasshopperTemplatePackage/tree/6e4a875741da4609615ae3820f1dad25c01136c6) `6e4a875741da` | Unspecified | No | `NewGrasshopperTemplate.sln` | Moved/legacy; no new dependency |
| [GSA-Grasshopper](https://github.com/mcneel/GSA-Grasshopper/tree/3482053535dd6b58d81548c52acf1b396b788cd1) `3482053535dd` | Unspecified | No | `README.md`, `GhSA.sln` | External platform/tooling; not core JJ |
| [gyp](https://github.com/mcneel/gyp/tree/d233bad42bb6c7c7433cd79d9284f5e64135c986) `d233bad42bb6` | BSD-3-Clause | No | `README.md`, `LICENSE`, `PRESUBMIT.py` | External platform/tooling; not core JJ |
| [help-docs](https://github.com/mcneel/help-docs/tree/bfa6f4f9511084e081f671379a070c529d8f1e1a) `bfa6f4f95110` | Unspecified | No | `README.md` | Docs/reference only |
| [HLSLcc](https://github.com/mcneel/HLSLcc/tree/40e02493c1d7d7341ddfd499fda913a0277b8b7e) `40e02493c1d7` | NOASSERTION | No | `README.md`, `license.txt`, `CMakeLists.txt` | External platform/tooling; not core JJ |
| [hubot-slack](https://github.com/mcneel/hubot-slack/tree/4237c834d737a36f5aec6a79e530c11b76ec8d1f) `4237c834d737` | MIT | No | `README.md`, `LICENSE`, `package.json` | External platform/tooling; not core JJ |
| [hypar-functions](https://github.com/mcneel/hypar-functions/tree/0fccc20722aa2c6052b3a5ee183f041b2a98d075) `0fccc20722aa` | Unspecified | No | `RhinoHead/README.md` | External platform/tooling; not core JJ |
| [ImagingComponents](https://github.com/mcneel/ImagingComponents/tree/b014929f832fa9aaedd698485923896fb66120dd) `b014929f832f` | Unspecified | No | `README.md`, `GrasshopperImagingComponent.sln` | Prior targeted review |
| [InputOverlay](https://github.com/mcneel/InputOverlay/tree/948678dfa0d39ecb7875903b2bf9849b829dbad4) `948678dfa0d3` | MIT | No | `README.md`, `LICENSE` | Prior targeted review |
| [ironpython2](https://github.com/mcneel/ironpython2/tree/7955030af80f7316c4daaef2ce1da0df9b3bf8a8) `7955030af80f` | Apache-2.0 | No | `README.md`, `LICENSE`, `IronPython.sln` | Script/remote/GH/workshop; no automatic adoption |
| [ladybug-grasshopper](https://github.com/mcneel/ladybug-grasshopper/tree/63838f71ede57611c5e1acf987cf0e6b848ef4f5) `63838f71ede5` | AGPL-3.0 | No | `README.md`, `LICENSE` (excerpt), `setup.py` | Script/remote/GH/workshop; no automatic adoption |
| [ladybug-rhino](https://github.com/mcneel/ladybug-rhino/tree/5684c5cc913181427aacff7812dc9533910d6bf8) `5684c5cc9131` | AGPL-3.0 | No | `README.md`, `LICENSE` (excerpt), `requirements.txt` | Script/remote/GH/workshop; no automatic adoption |
| [lassie](https://github.com/mcneel/lassie/tree/b5e075e90404e79bd99e6cd67a5710487bfec7b9) `b5e075e90404` | MIT | No | `README.md`, `LICENSE`, `Lassie.sln` | Useful candidate; deeper review required |
| [maccore](https://github.com/mcneel/maccore/tree/22b24555d7ad5bb33fb3648aa1ae1925dc22eb8f) `22b24555d7ad` | NOASSERTION | No | `README`, `LICENSE` | External platform/tooling; not core JJ |
| [merge-down-action](https://github.com/mcneel/merge-down-action/tree/6090584ed63bf5d73a0f7619453f625b4934b6ec) `6090584ed63b` | MIT | No | `README.md`, `LICENSE`, `package.json` | External platform/tooling; not core JJ |
| [mono-basic](https://github.com/mcneel/mono-basic/tree/c68b229a66e4a6f00d3b56f4fd836aff883857c6) `c68b229a66e4` | NOASSERTION | No | `README`, `LICENSE` | External platform/tooling; not core JJ |
| [mono-sierra-fork](https://github.com/mcneel/mono-sierra-fork/tree/3b15da8f5f05679ef4e06a04817ff3a4b9d0fdad) `3b15da8f5f05` | Unspecified | No | `README.md`, `main.cpp` | External platform/tooling; not core JJ |
| [mono_embed](https://github.com/mcneel/mono_embed/tree/3c027e987cccd7146e8961a10fc43db610adad3f) `3c027e987ccc` | Unspecified | No | `README.md`, `main.cpp` | External platform/tooling; not core JJ |
| [monomac](https://github.com/mcneel/monomac/tree/c5028e3af2780f8b9a02784b72499b28a0b540b6) `c5028e3af278` | NOASSERTION | No | `README`, `LICENSE` | External platform/tooling; not core JJ |
| [MonoMac.Windows.Form](https://github.com/mcneel/MonoMac.Windows.Form/tree/73b19eff138ccc9ab9910ceb5e089be143358877) `73b19eff138c` | Unspecified | No | `MonoMac.Windows.Forms.sln` | External platform/tooling; not core JJ |
| [MOVED-Rhino5Samples_CPP](https://github.com/mcneel/MOVED-Rhino5Samples_CPP/tree/7d8fa5fbd4c91d689083ee185a0d54d9b1270204) `7d8fa5fbd4c9` | Unspecified | No | `README.md` | Moved/legacy; no new dependency |
| [MOVED-Rhino6Samples_CPP](https://github.com/mcneel/MOVED-Rhino6Samples_CPP/tree/2ac0100bc454a721365424cbbf18e6e19ee2319d) `2ac0100bc454` | Unspecified | No | `README.md` | Moved/legacy; no new dependency |
| [MOVED-Rhino6Samples_CS](https://github.com/mcneel/MOVED-Rhino6Samples_CS/tree/e9fb74ff9ec8a72ea23bf9121103a2dbcc0c768b) `e9fb74ff9ec8` | Unspecified | No | `README.md` | Moved/legacy; no new dependency |
| [MOVED-RhinoMobileSamples](https://github.com/mcneel/MOVED-RhinoMobileSamples/tree/704291c7be59650946a444af6380a86a1cb00fb9) `704291c7be59` | Unspecified | No | `README.md` | Moved/legacy; no new dependency |
| [MOVED-rhinoscript](https://github.com/mcneel/MOVED-rhinoscript/tree/978dded95969c386a0f54cc5dfbadf320902264c) `978dded95969` | Unspecified | No | `readme.md` | Moved/legacy; no new dependency |
| [Newtonsoft.Json](https://github.com/mcneel/Newtonsoft.Json/tree/7b8c3b0ed0380cf76d66894e81bf4d4d5b0bd796) `7b8c3b0ed038` | MIT | No | `README.md`, `LICENSE.md` | Useful candidate; deeper review required |
| [Newtonsoft.Json.Bson](https://github.com/mcneel/Newtonsoft.Json.Bson/tree/a1db92678e7e72eb733f37079f3a93bfb6215338) `a1db92678e7e` | MIT | No | `README.md`, `LICENSE.md` | Useful candidate; deeper review required |
| [NuGet.Client](https://github.com/mcneel/NuGet.Client/tree/80c3c74ca5c6d67912a19833e8cc2b10f875dc95) `80c3c74ca5c6` | NOASSERTION | No | `README.md`, `LICENSE.txt`, `NuGet.sln` (excerpt) | External platform/tooling; not core JJ |
| [opennurbs](https://github.com/mcneel/opennurbs/tree/3f83e25d9f65bae2bf2a476ad73d7161796f2e6c) `3f83e25d9f65` | NOASSERTION | No | `README.md`, `LICENSE`, `CMakeLists.txt` (excerpt) | Prior targeted review |
| [Owl](https://github.com/mcneel/Owl/tree/60f7aaf58b8170055796a9316f193c5805f6f0b7) `60f7aaf58b81` | MIT | No | `README.md`, `LICENSE` | Docs/reference only |
| [pascal-utilities](https://github.com/mcneel/pascal-utilities/tree/127a7b99833580a08041d50fe2f888e6e5841508) `127a7b998335` | MIT | No | `README.md`, `LICENSE` | Script/remote/GH/workshop; no automatic adoption |
| [Plant-editor](https://github.com/mcneel/Plant-editor/tree/ffc8fe91706f13f4fe36cef632b1ee1866fb8c4a) `ffc8fe91706f` | Unspecified | No | `README.md` | Prior targeted review |
| [presentationlinks](https://github.com/mcneel/presentationlinks/tree/e6835f91d7217e2b212e4a3e5db59fdebb030781) `e6835f91d721` | CC0-1.0 | No | `README.md`, `LICENSE` | Docs/reference only |
| [procedural-textures](https://github.com/mcneel/procedural-textures/tree/68da92775b1c5e0fcbe2e7ba98e0637c6a9392c6) `68da92775b1c` | MIT | No | `README.md`, `LICENSE` | Prior targeted review |
| [pythonnet](https://github.com/mcneel/pythonnet/tree/8390ede20128ad59461ca01922982cb739cfb653) `8390ede20128` | MIT | No | `README.rst`, `LICENSE`, `pyproject.toml` | Script/remote/GH/workshop; no automatic adoption |
| [pythonstubs](https://github.com/mcneel/pythonstubs/tree/98299771c9ff68157d657596020ed0019f2f3d94) `98299771c9ff` | MIT | No | `README.md`, `LICENSE` | Prior targeted review |
| [PythonSyntaxGenerator](https://github.com/mcneel/PythonSyntaxGenerator/tree/73576696837b0984ac2169903359d587764e78c9) `73576696837b` | MIT | No | `README.md`, `LICENSE`, `PythonSyntaxGenerator.sln` | External platform/tooling; not core JJ |
| [RaytracedBlendMaterial](https://github.com/mcneel/RaytracedBlendMaterial/tree/d6d2247e585106fdc42d0f594167731d6784cf12) `d6d2247e5851` | Apache-2.0 | No | `LICENSE`, `RaytracedBlendMaterial.sln` | Prior targeted review |
| [research](https://github.com/mcneel/research/tree/d29982004e408f330414111e42747657444f2def) `d29982004e40` | MIT | No | `README.md`, `LICENSE` | Docs/reference only |
| [ResolveThirdPartyReferenceLinks](https://github.com/mcneel/ResolveThirdPartyReferenceLinks/tree/2a80686dce9eea87aaf044d411601f9eb494b985) `2a80686dce9e` | MIT | No | `README.md`, `LICENSE`, `ResolveThirdPartyReferenceLinks.sln` | External platform/tooling; not core JJ |
| [resvg](https://github.com/mcneel/resvg/tree/6be2f2d396e539ddfcf022dc67f304d307c1211a) `6be2f2d396e5` | MPL-2.0 | No | `README.md`, `LICENSE.txt` | Useful candidate; deeper review required |
| [resvg_tests](https://github.com/mcneel/resvg_tests/tree/3163b916fb1dc6ddaa6caa4ac9bf296f63f57a78) `3163b916fb1d` | MIT | No | `README.md`, `LICENSE`, `resvg_tests.csproj` | Useful candidate; deeper review required |
| [rhiexec](https://github.com/mcneel/rhiexec/tree/344bf993aa9261c4d7538a037a2101aa1add72d5) `344bf993aa92` | Unspecified | Yes | `README.md`, `rhiexec_vs2010.csproj`, `OSInfo.cs` (excerpt) | Moved/legacy; no new dependency |
| [rhino-cpp-api-docs](https://github.com/mcneel/rhino-cpp-api-docs/tree/bc327f8df73f5423a6db65e3215e002a285d9e5e) `bc327f8df73f` | Unspecified | No | `api/cpp/dynsections.js` | Docs/reference only |
| [rhino-developer-samples](https://github.com/mcneel/rhino-developer-samples/tree/c5b21f0ed628142e0958849e6d9edbecc52cd743) `c5b21f0ed628` | NOASSERTION | No | `README.md`, `License.md` | Prior targeted review |
| [rhino-python](https://github.com/mcneel/rhino-python/tree/4d9a2c48b681e1120744ca5a424a657084a0f9cd) `4d9a2c48b681` | MIT | No | `README.md`, `LICENSE.md`, `package.json` | Script/remote/GH/workshop; no automatic adoption |
| [rhino-symbols-library](https://github.com/mcneel/rhino-symbols-library/tree/58e36cff83796063fcac8d203ab691644c9938a4) `58e36cff8379` | MIT | No | `README.md`, `LICENSE` | Prior targeted review |
| [rhino-transfer](https://github.com/mcneel/rhino-transfer/tree/0ba06e346f0c02f018234d231f414114af50e4eb) `0ba06e346f0c` | Unspecified | No | `README.md`, `RhTransfer.sln` | Script/remote/GH/workshop; no automatic adoption |
| [rhino.inside](https://github.com/mcneel/rhino.inside/tree/a67f39d4e204eb5efa666088a1e594928ee073f2) `a67f39d4e204` | MIT | No | `README.md`, `LICENSE` | Prior targeted review |
| [rhino.inside-autocad](https://github.com/mcneel/rhino.inside-autocad/tree/35c4d3a1af35d9660de50d953434fa4d3f99737c) `35c4d3a1af35` | MIT | No | `README.md`, `LICENSE.txt`, `Rhino.Inside.AutoCAD.sln` (excerpt) | Prior targeted review |
| [rhino.inside-cpython](https://github.com/mcneel/rhino.inside-cpython/tree/40ef6c10c783d902de79558de6ab607618873a12) `40ef6c10c783` | MIT | No | `README.md`, `LICENSE`, `pyproject.toml` | Prior targeted review |
| [rhino.inside-revit](https://github.com/mcneel/rhino.inside-revit/tree/e41eb746f3cf8a5d282e3d0137b3c69713692b5f) `e41eb746f3cf` | MIT | No | `README.md`, `LICENSE` | Prior targeted review |
| [Rhino.Inside-Workshop](https://github.com/mcneel/Rhino.Inside-Workshop/tree/42f66220a880ee837763f6ad84eb053c42434b9a) `42f66220a880` | MPL-2.0 | No | `README.md`, `LICENSE` | Script/remote/GH/workshop; no automatic adoption |
| [Rhino.Testing](https://github.com/mcneel/Rhino.Testing/tree/bb43d79bf29057bf2e2f4cb3a0748154ef29ea97) `bb43d79bf290` | MIT | No | `README.md`, `LICENSE`, `Rhino.Testing.sln` | Prior targeted review |
| [rhino3dm](https://github.com/mcneel/rhino3dm/tree/0fee4d8914752223dbdf7da78bc8758ff1cb12b0) `0fee4d891475` | MIT | No | `README.md`, `LICENSE`, `CMakeLists.txt` | Prior targeted review |
| [rhino3dm-ar-sample](https://github.com/mcneel/rhino3dm-ar-sample/tree/a3663fdd4905dff9fdb6528c91ef5cf0cb0e4be0) `a3663fdd4905` | Unspecified | No | `rhino3dm.js` (excerpt) | External platform/tooling; not core JJ |
| [rhino3dm-dotnet-core-example](https://github.com/mcneel/rhino3dm-dotnet-core-example/tree/0b34a8c423ebc9d26a656a96e0ef0cb018cbf69e) `0b34a8c423eb` | MIT | No | `README.md`, `LICENSE`, `Rhino3dmCoreExample.csproj` | Prior targeted review |
| [Rhino3dmIO-FileDump-SampleTemplPkg](https://github.com/mcneel/Rhino3dmIO-FileDump-SampleTemplPkg/tree/b06dd30b887037cb33c362da6708f51c369497d6) `b06dd30b8870` | Unspecified | No | `FileDumpSampleTemplate/FileDumpSample.csproj` | Moved/legacy; no new dependency |
| [Rhino4Samples_CPP](https://github.com/mcneel/Rhino4Samples_CPP/tree/fbbe856850f0d67e305e070a4b69ce9eadece9d6) `fbbe856850f0` | Unspecified | No | `README.md` | Moved/legacy; no new dependency |
| [Rhino4Samples_DotNet](https://github.com/mcneel/Rhino4Samples_DotNet/tree/afb71774e314cf374a4491270bf61d725e8a9f6f) `afb71774e314` | Unspecified | No | `README.md` | Moved/legacy; no new dependency |
| [rhino_sdk_cpp](https://github.com/mcneel/rhino_sdk_cpp/tree/8b9b1e89e64f76da62e4182938f55663a5cd16d5) `8b9b1e89e64f` | NOASSERTION | No | `README.md` (excerpt), `LICENSE.txt` | Useful candidate; deeper review required |
| [RhinoAI](https://github.com/mcneel/RhinoAI/tree/ed8a6aa4257363f90d38acc5f1dc244d53c64e48) `ed8a6aa42573` | MIT | No | `README.md`, `LICENSE` | Prior targeted review |
| [rhinocodetests](https://github.com/mcneel/rhinocodetests/tree/0f42bfe6c4573c4ef0194b18e4f40448f6541f19) `0f42bfe6c457` | Unspecified | No | `README.md` | Script/remote/GH/workshop; no automatic adoption |
| [rhinocodevscode](https://github.com/mcneel/rhinocodevscode/tree/da5a0a82ed164568905a9e8c5270b82f650a50ab) `da5a0a82ed16` | MIT | No | `README.md`, `LICENSE`, `package.json` | Script/remote/GH/workshop; no automatic adoption |
| [rhinocommon](https://github.com/mcneel/rhinocommon/tree/3aebe3553b5e2c78ed4d5ae1c21f3e752a6b7f69) `3aebe3553b5e` | Unspecified | Yes | `README.md`, `Rhino3dmIo.sln` | Prior targeted review |
| [rhinocommon-api-docs](https://github.com/mcneel/rhinocommon-api-docs/tree/0e87ac221bd307c2972ea3621995a84cac4be8a2) `0e87ac221bd3` | Unspecified | No | `api/RhinoCommon/scripts/branding-Website.js` (excerpt) | Docs/reference only |
| [RhinoCommonTemplatePackage](https://github.com/mcneel/RhinoCommonTemplatePackage/tree/e0d17008d2affc4492e492d4faa24ededea77c5a) `e0d17008d2af` | Unspecified | No | `NewRhinoCommonTemplate.sln` | Moved/legacy; no new dependency |
| [RhinoCycles](https://github.com/mcneel/RhinoCycles/tree/0206678b0cd9e20ec41b9301be4ccb14dd731f3d) `0206678b0cd9` | Apache-2.0 | No | `README.md`, `license.txt`, `RhinoCycles.csproj` | Prior targeted review |
| [rhinoissues](https://github.com/mcneel/rhinoissues/tree/5e456648eac5946edff97c7d6477723f745bbd38) `5e456648eac5` | Unspecified | No | `readme.md` | Docs/reference only |
| [rhinoleapsamples](https://github.com/mcneel/rhinoleapsamples/tree/169da60b27fa445315d9a9e0e0a4ddd03f1e93b1) `169da60b27fa` | Unspecified | No | `README.md`, `RhinoLeapSamples.sln` | External platform/tooling; not core JJ |
| [RhinoLisp](https://github.com/mcneel/RhinoLisp/tree/8858e2d0e13a61d5839f3f67e56fb81be10d6df6) `8858e2d0e13a` | MIT | No | `README.md`, `LICENSE`, `RhinoLispApp.cpp` | Prior targeted review |
| [rhinomac](https://github.com/mcneel/rhinomac/tree/9a08a533392ef665867f3aba7a90db5c1842f762) `9a08a533392e` | Unspecified | No | `README.md`, `RhinoMac.csproj`, `FontManagerController.cs` | External platform/tooling; not core JJ |
| [rhinomacpluginwizard](https://github.com/mcneel/rhinomacpluginwizard/tree/949860238de6f7451a4bee253937facfb070f658) `949860238de6` | Unspecified | No | `README.md` | External platform/tooling; not core JJ |
| [RhinoMCP](https://github.com/mcneel/RhinoMCP/tree/4e5b875a5d9870b3000c16dc60a84a32bd4a8346) `4e5b875a5d98` | Unspecified | No | `README.md` | Moved/legacy; no new dependency |
| [RhinoMobile](https://github.com/mcneel/RhinoMobile/tree/2c47c4990cdbe37dabc73b51d45fdbc1e5f1223c) `2c47c4990cdb` | Unspecified | No | `README.md`, `RhinoMobile.Droid.csproj`, `libopennurbs.linkwith.cs` | External platform/tooling; not core JJ |
| [RhinoPbrMaterial](https://github.com/mcneel/RhinoPbrMaterial/tree/af0347df16ee32fbdebc519b1caa4394c7d2a1b5) `af0347df16ee` | Unspecified | No | `README.md`, `RhinoPbrMaterial.sln` | Prior targeted review |
| [rhinopython101manual](https://github.com/mcneel/rhinopython101manual/tree/dca09673f90f632cc78fb4459b478e2092c94687) `dca09673f90f` | Unspecified | No | `README.md` | Docs/reference only |
| [rhinoscript-api-docs](https://github.com/mcneel/rhinoscript-api-docs/tree/01c3863b18d0c8b300f320f4fbed6824856e4c4e) `01c3863b18d0` | Unspecified | No | `api/rhinoscript/README.md` | Docs/reference only |
| [rhinoscriptsyntax](https://github.com/mcneel/rhinoscriptsyntax/tree/848fe5387151dc54ac75e1ca25d97837bb102fdf) `848fe5387151` | MIT | No | `README.md`, `LICENSE` | Prior targeted review |
| [rhinoscriptsyntax-api-docs](https://github.com/mcneel/rhinoscriptsyntax-api-docs/tree/c3fe4ee032b9c71f58c47eb30582ab7bd74fd640) `c3fe4ee032b9` | Unspecified | No | Tree only; no eligible text obtained | Docs/reference only |
| [rhinoscriptsyntax-api-docs-doxygen-src](https://github.com/mcneel/rhinoscriptsyntax-api-docs-doxygen-src/tree/52f5b258b5c6832edcca3a0680e37ba6850def87) `52f5b258b5c6` | Unspecified | No | `README.md` | Docs/reference only |
| [RhinoUSD](https://github.com/mcneel/RhinoUSD/tree/4d9eaae6b8981c5fd7e334b729b20d2331774e7a) `4d9eaae6b898` | MIT | No | `README.md`, `LICENSE` | Prior targeted review |
| [RhinoUserText](https://github.com/mcneel/RhinoUserText/tree/5373b02f155227d4557134566393e305f375102c) `5373b02f1552` | Unspecified | No | `README.md`, `RhinoUserText.csproj`, `RhinoUserTextPlugIn.cs` | Prior targeted review |
| [RhinoVisualStudioExtensions](https://github.com/mcneel/RhinoVisualStudioExtensions/tree/c7fe4572817062ca98ba03222e2554d890c2f9a8) `c7fe45728170` | Unspecified | No | `README.md`, `Rhino.VisualStudio.Windows.sln` | Prior targeted review |
| [RhinoVR](https://github.com/mcneel/RhinoVR/tree/f34d85c82d542bb7cb83bfec208e3835789e6f28) `f34d85c82d54` | Unspecified | No | `README.md`, `RhinoVR.sln` | Prior targeted review |
| [rpc](https://github.com/mcneel/rpc/tree/08c7c3902e313e8151ad644b702024ebfbeb2705) `08c7c3902e31` | Unspecified | No | `LBPBase64.cpp` | External platform/tooling; not core JJ |
| [rview](https://github.com/mcneel/rview/tree/aa4169c38a0efe00fc0bf88727b043bf27535c59) `aa4169c38a0e` | MIT | No | `README.md`, `LICENSE`, `package.json` | Prior targeted review |
| [S2F2025-script-to-deploy](https://github.com/mcneel/S2F2025-script-to-deploy/tree/09cfcc835bcf84016d539f45e29c18bb98873442) `09cfcc835bcf` | MIT | No | `README.md`, `LICENSE` | Script/remote/GH/workshop; no automatic adoption |
| [Schlepp](https://github.com/mcneel/Schlepp/tree/58f4e0ebffd5db5ae146f874bed45600aeab263e) `58f4e0ebffd5` | MIT | No | `README.md`, `LICENSE`, `Schlepp.sln` | Script/remote/GH/workshop; no automatic adoption |
| [setup-rhino3d](https://github.com/mcneel/setup-rhino3d/tree/095a5ff63cdb7dc8383e229fc40ffa779915b0af) `095a5ff63cdb` | MIT | No | `README.md`, `LICENSE`, `package.json` | Prior targeted review |
| [ShortestWalk](https://github.com/mcneel/ShortestWalk/tree/461e0fdad1da987ea10bc08284b48068c40a8414) `461e0fdad1da` | Unspecified | No | `README.md`, `ShortestWalk.sln` | Useful candidate; deeper review required |
| [SimpleRhinoTests](https://github.com/mcneel/SimpleRhinoTests/tree/d2cf632936ae1b011d436d62b904533002f2b0a6) `d2cf632936ae` | Unspecified | No | `README.md`, `SimpleNUnitTests.sln` | Useful candidate; deeper review required |
| [since](https://github.com/mcneel/since/tree/bc41a1e387a652b18214c38c9215e12961ff5ef2) `bc41a1e387a6` | MIT | No | `README.md`, `LICENSE`, `since.sln` | Useful candidate; deeper review required |
| [Sparkle](https://github.com/mcneel/Sparkle/tree/7437316ce4518f16074c304841f9fd8c820f95df) `7437316ce451` | NOASSERTION | No | `README.markdown`, `LICENSE` | External platform/tooling; not core JJ |
| [svgcleaner](https://github.com/mcneel/svgcleaner/tree/a4834e38036876fa6a7098bdb1bf45f67ab00eaf) `a4834e380368` | GPL-2.0 | No | `README.md`, `LICENSE.txt` (excerpt) | Copyleft tool; defer pending distribution review |
| [teamcity-webhooks](https://github.com/mcneel/teamcity-webhooks/tree/3ddd9a25a879adf1ca1044c8dd16f5d9dffa6b66) `3ddd9a25a879` | Apache-2.0 | Yes | `README.md`, `LICENSE.txt` | External platform/tooling; not core JJ |
| [test-custom-action](https://github.com/mcneel/test-custom-action/tree/905023c378ed52a9d303d9c7811ff2b2c8b88849) `905023c378ed` | Unspecified | No | `README.md` | External platform/tooling; not core JJ |
| [TestDigitizer](https://github.com/mcneel/TestDigitizer/tree/653e592500c762dde3d2076f9d0a9afe73e89953) `653e592500c7` | Unspecified | No | `README.md`, `TestDialog.cpp` | External platform/tooling; not core JJ |
| [TestMacSDK](https://github.com/mcneel/TestMacSDK/tree/0fbad038e888967d52379f23a86ada138ae4dc5e) `0fbad038e888` | Unspecified | No | `README.md`, `TestMacSDK.cpp` | External platform/tooling; not core JJ |
| [three.js](https://github.com/mcneel/three.js/tree/ab9d9c0d294a0c6dcd615af0fa552e56b60fc717) `ab9d9c0d294a` | MIT | No | `README.md`, `LICENSE`, `package.json` | Script/remote/GH/workshop; no automatic adoption |
| [ThreeLib](https://github.com/mcneel/ThreeLib/tree/1f595dcca429448cc4ef80e44edc8d15554bdb51) `1f595dcca429` | MIT | No | `README.md`, `LICENSE`, `ThreeLib.sln` | Prior targeted review |
| [UISystem](https://github.com/mcneel/UISystem/tree/a7ee3ef427e7a13e92b26e31d682e443a500081a) `a7ee3ef427e7` | MIT | No | `README.md`, `LICENSE`, `toolbars.sln` | Prior targeted review |
| [Verthandi](https://github.com/mcneel/Verthandi/tree/296149da15f4bfcc382077ddd119a0932883c861) `296149da15f4` | MIT | No | `README.md`, `LICENSE` | External platform/tooling; not core JJ |
| [vscode-rhino-debug](https://github.com/mcneel/vscode-rhino-debug/tree/0b14f4f16e07afdb809a418244f2595fb4a82253) `0b14f4f16e07` | NOASSERTION | No | `README.md`, `LICENSE.txt`, `package.json` | Script/remote/GH/workshop; no automatic adoption |
| [whatprop](https://github.com/mcneel/whatprop/tree/5a04656482ba9bb3fb2cc45a262c14cc88432878) `5a04656482ba` | Unspecified | No | `src/WhatProp/Program.cs` | Useful candidate; deeper review required |
| [wikidata](https://github.com/mcneel/wikidata/tree/acabebfdd3e00154a81e60e9d7aa6e174258e24b) `acabebfdd3e0` | Unspecified | Yes | `README.md` | Docs/reference only |
| [windows-session-protocol-info](https://github.com/mcneel/windows-session-protocol-info/tree/01e5f97889256716c42bbeb4a458d2ff442fc27b) `01e5f9788925` | Unspecified | No | `README.md`, `SessionProtocolInfo.csproj`, `Program.cs` | External platform/tooling; not core JJ |
| [xamarin-macios](https://github.com/mcneel/xamarin-macios/tree/b2bcad7a947d502db1355f017966a897966c9bb1) `b2bcad7a947d` | NOASSERTION | No | `README.md`, `LICENSE`, `Xamarin.Mac.sln` (excerpt) | External platform/tooling; not core JJ |
| [xwt](https://github.com/mcneel/xwt/tree/c7b717d1bfce60e126ad55fbcb9c05c52b09b5a2) `c7b717d1bfce` | Unspecified | No | `README.markdown`, `Xwt.sln` (excerpt) | External platform/tooling; not core JJ |
| [YouTrackSharp](https://github.com/mcneel/YouTrackSharp/tree/432440b048c0b202e5c4e96ce8093bbea741ddf5) `432440b048c0` | NOASSERTION | No | `README.md`, `LICENSE.txt` | External platform/tooling; not core JJ |

</details>

Tree-only cases are documentation/placeholder/tool repositories, not approved
components. Root metadata and available text for all 160 are now screened; full
source/dependency analysis and actual integration of useful candidates remain
separate work. Existing approval, revision, stable-target, secret-handling and
licensing boundaries are unchanged.

### Read-only native DLL architecture diagnostics

The shortlist's `dumpbin_compare` at
`4d01d00ed2dbd418cb5f16063a6886886869dae6` (README/license/Program.cs) and
`since` at `bc41a1e387a652b18214c38c9215e12961ff5ef2`
(README/license/cpp_versions/CppSince/Program.cs) were inspected beyond screening.
The former compares native exports via external Visual Studio tools; the latter
compares XML API signatures. Neither is a portable architecture preflight, so JJ
adds its **own independent** `tools/inspect_pe.py` rather than copying either tool,
launching dumpbin, enabling XML DTD parsing or vendoring historical SDK binaries.

```sh
python tools/inspect_pe.py 'C:/Program Files/Rhino 8/System/RhinoCommon.dll'
python tools/inspect_pe.py 'path/to/JJ.JewelCad.RhinoPlugin.rhp'
python tools/ci/Check-PeInspection.py -v
```

This optional standard-library-only tool reports PE machine/PE32+ metadata,
DLL bit, CLI presence/IL-only/32-bit-required/32-bit-preferred flags and SHA-256.
IL-only PE32 is **not** automatically labelled native x86 or loadable AnyCPU.
No assembly is loaded, reflected, executed or downloaded; no names, paths or
user strings are emitted in the JSON. Exit zero means metadata parsing succeeded,
not that the architecture is suitable for JJ. Unknown/ARM machines remain explicit.
It does not read assembly identity/version, dependency closure, native exports,
API/ABI compatibility, signatures, licensing or Rhino loadability. Continue using
the trusted Compat wrapper and licensed native tests for their separate scopes.

Inputs must be regular non-symlink DLL/EXE/RHP files up to 64 MiB; source identity
and timestamps are compared around a bounded read. PE headers/section counts,
data directory bounds and unique file-backed CLI-header ranges are checked.
The parser is not a complete PE verifier or security sandbox. Six local synthetic
header regression tests pass: architecture distinctions, CLI flags, malformed/
truncated data, hash/source preservation and leaf-symlink refusal, section budget/
unknown machines, and invalid/ambiguous CLI mappings. These are synthetic parser
tests, not installed Rhino or real plugin binary validation. CI includes them.

### Exact native-test evidence gate

The licensed runner no longer accepts an arbitrary three passing tests. The TRX
must contain exactly **13 unique, individually passed cases** from the nine
expected methods in NativeDocumentChecks, NativeExportSelectionChecks and
NativeArchiveMeasurementChecks (five unit-system cases for the parameterized
bounds method). Method/class identity is checked through test definitions/result
IDs, not just summary counts. Missing, duplicate, foreign, skipped/failed cases,
contradictory counters and XML DTDs refuse validation. XML input has a 4 MiB
character budget and external resolution is disabled. This is trusted local test
result evidence, not signed/cryptographic attestation or protection against a
runner that fabricates TRX. Update the explicit manifest when adding native cases.

Stale runtime TRX is removed before compilation, including compile-only attempts;
compile-only never creates a runtime pass. The ordinary Windows build now runs
`Check-NativeResultPolicy.ps1`: one complete synthetic report and nine deliberately
invalid reports, without starting Rhino or using a license. These PowerShell cases
were added but could not run locally (no pwsh); CI result remains pending. Local
source checks confirm the expected 13-case manifest matches current test source.
Actual licensed execution and interactive host verification remain separate.

### Point 2 — embedded workspace navigation and teardown

The existing experimental same-process native host now exposes explicit **Four
views**, **Single active view**, and **Top/Perspective/Front/Right** view buttons.
A maximized view can therefore switch to another real camera without first
restoring the grid. Caption click focuses that native control; caption double-click
toggles single/four view. No projection is renamed or regenerated for switching.
Layout policy actions are idempotent; repeated requests do not fabricate revisions.

Visible controls refresh after layout via one coalesced dispatcher callback.
Only explicit layout/view actions request native focus; ordinary refresh does not
steal text-entry focus. A disposed/hidden host or changed active tile cannot receive
that pending focus. Re-entering the same tile no longer resets the user's pending
display-mode choice; explicit document refresh still updates the available modes.
Open/save/unsaved-close remain on the guarded WorkspaceCoordinator path.

Context menus are owned/disposed by the workspace, pending callbacks are aborted
on teardown, and backend/menu disposal failure no longer prevents attempts to
release every tile/core. Tile native control/WindowsFormsHost disposal uses nested
finally blocks. This is best-effort resource release, not proof that Rhino teardown
is safe or leak-free; failed native initialization still requires process restart.

Startup policy regressions add explicit layout idempotence and 200 repeated view
switches preserving all original role placements. These do not load Rhino or test
WPF airspace, focus or native picking. Actual adapter compilation/native execution
remains blocked on the separately authorized Windows/Rhino workflow.

Interactive acceptance still required on an authorized Windows/Rhino machine:
1. Confirm one customer process and four genuinely distinct projections of an
   actual model; no separate Rhino process or simulated geometry.
2. Switch all four roles while maximized, restore the grid, resize/minimize/restore
   the window, and verify camera/projection state and redraw are preserved.
3. Test caption/toolbar focus, native camera gestures, right-click drag suppression,
   Shift/Ctrl sub-object picks and text entry without unintended focus stealing.
4. Test display-mode choice across same-tile focus and explicit refresh.
5. Open a real 3DM; test Save/Save As and unsaved-change cancel/save/discard for
   open/close. Inspect file paths/revisions and document content after each action.
6. Close with a menu open/layout callback queued; inspect native handles, shutdown
   and refusal to restart a disposed/failed native runtime within the same process.

No interactive success or point-2 completion is claimed until those checks run.

### Point 3 — request-time AI context binding

Typed AI proposals now retain a defensive snapshot of local command context
**before the provider request**, not just target IDs/revision. On response adoption
and on entering/finalizing local review, compare document identity/revision,
units/tolerance and selected object IDs/type/name/layer/editability. Selection
order alone is irrelevant. Context drift invalidates/refuses the proposal instead
of adopting a fresh context as its baseline. Provider request arguments are
unchanged: this local context is not uploaded. Final host geometry/material
preview and approval are still mandatory; matching context grants no permission.

Local motif proposal capture and vision create-only adoption also bind context.
Vision adoption refuses a changed document/revision or nonempty selection rather
than silently assigning targets. Rejection/approval consumes the proposal; stale
context keeps the approval action unavailable. Request-time capture is bounded by
the existing 64-object limit, and malformed captures are treated as unavailable
rather than silently truncating selection. Object/layer names with control
characters now fail context validation. This snapshot is not a full geometry hash,
sub-object intent model or cryptographic provenance; native revision tracking and
all downstream stable-target/geometry/type/approval guards remain necessary.

StartupChecks links actual production preflight and closed proposal-schema source
(without provider dependencies) and adds synthetic cases for copied selection,
order independence, changed identity/revision/units/tolerance/selection/state/type/
layer, target confirmation, unresolved inputs, locked/missing material targets,
invalid names/layers/tolerance, duplicate IDs and cancellation. No geometry is
created and no network request is made by these checks. Windows CI compilation/
execution is pending for this change; full plugin/Rhino and live-provider testing
remain blocked/unverified separately. Core modelling coverage is not declared
complete by this context-binding fix.

## Repository change conventions

Use the session's existing branch; do not create/switch branches in Arena sessions. Keep changes scoped to
requested phase/task and requirement IDs. Use descriptive imperative commit subjects (for example,
`Harden IPC frame validation`) and explicit PR summaries covering scope, checks and unrun acceptance cases.
The PR template and CODEOWNERS route high-risk code to the repository owner; repository rules must enforce
review separately. Never merge on an unsupported all-complete claim. No history rewrite or unnecessary
legacy compatibility layers.

`global.json` selects stable .NET SDK 10.0.100 or a newer installed .NET 10 feature band; centrally pinned
package versions remain in `Directory.Packages.props`. The optional native workflow also installs .NET 8
for native target/runtime compatibility. SDK selection does not certify .NET 10/Rhino host compatibility.
Run `dotnet run --project tools/JJ.JewelCad.StartupChecks -c Release` for the retained portable startup,
contract and workspace-policy checks. Run `python3 tools/ci/Check-WorkspaceThemes.py` for static theme-token
and primary-button contrast checks. These checks do not replace Windows accessibility or native Rhino QA.


## Phase 013–022 batch: measurement scale correction

Native measurements now convert raw model-space quantities at the response boundary: length/radius/
diameter/extents use the document-to-mm factor, area its square and volume its cube. Angles, counts and
already-mass quantities do not acquire a length factor. Unsupported/unitless documents refuse measurement
rather than attaching millimetre labels to unknown-scale values. Positive finite document tolerance is
required. This is source version `rhino-measurement/1.0.1`; earlier non-mm measurement results may have
incorrect scale and must be remeasured, not silently relabelled. Model reference coordinates remain in
document space. No density-derived finished-weight or manufacturing-readiness claim is introduced.

Portable startup checks now include measurement conversions/provenance, ring-size round-trips and
source-table isolation, and native-history preflight rejection. They require the .NET 10 SDK and have not
been executed in the current SDK-less sandbox. Native geometry/undo/file/mesh/view tests and expert review
remain outstanding. See the phase tracker for all 100 tasks mapped in this batch; mapped source is not a
completed feature or a passing native test.


### Latest Phase 001–025 verification

Source `40223fa` passed [Windows run 48708637718](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48708637718):
retained portable regression checks, Customer/Owner publishes, setup compilation, shell startup,
install/same-version reinstall/uninstall, endpoint licensing-denial checks and artifacts. This supersedes
SDK-less/unrun notes above for those portable cases, not for native Rhino or complete interactive CAD.
Curved channels now use chord separation/end-envelope fit/all-pair clearance; unqualified non-diamond
dimension-only weights refuse; factory-bypassing dimensions are validated at calculation boundaries.
Customer has an exclusive per-user instance lease and a persisted View > Reset workspace layout action.
Native compile-only dispatch was attempted on this branch and denied HTTP 403. Full menu/library/recovery
implementation and licensed native/expert acceptance remain open in the consolidated pending checklist.


### Native document menu routing

File > Open Rhino document / Save Rhino document / Save As and Ctrl+O / Ctrl+S / Ctrl+Shift+S
now route to the embedded host's existing .3dm coordinator. Ctrl+S no longer saves preferences;
Save preferences remains a distinct menu action. Native file commands are disabled without an
available embedded host or during close, and Save requires an active native document. This does not
enable experimental embedding in default builds, introduce a separate Rhino process fallback, or
claim native save fidelity. The coordinator retains unsaved-change, overwrite, context and result
checks. `python3 tools/ci/Check-NativeFileMenu.py` checks structural wiring only; native interactive
save/open/round-trip validation is still required. New CAD documents and recent-file workflows remain
separate pending work; “New planning session” is not advertised as Rhino New.


Native command search also opens ten already registered JJ panel types through closed typed actions:
CAD files, properties, setting review, component library, patterns, rendering, manufacturing preparation,
viewport/layers, native history review and surface workshop. Labels describe panel opening/review rather
than claiming instant geometry creation, Undo or manufacturing success. Other unsupported catalog actions
remain disabled. Panel tools retain their own document/target/approval guards. The structural checker
verifies panel registration and dispatch mapping; it does not compile or exercise the Rhino plugin.


Customer startup no longer automatically launches a separate `Rhino.exe`. Until qualified embedded
hosting is enabled, a visible host-availability notice explains the limitation; native document menu
commands remain disabled. Experimental embedding updates that notice after startup. This removes the
external-process fallback, not the native integration blocker. Manual development bridge connections
do not satisfy same-EXE production acceptance.


### Phase 026–030 provider/library increment

[Provider protocol configuration and limits](docs/architecture/provider-protocols.md) describes explicit
OpenAI Chat Completions and Google Gemini generateContent adapters, safe header authentication,
bounded responses, cancellation and no automatic retry/redirect. Existing local approval remains
mandatory. Token-limit metadata is unknown unless configured from reviewed evidence; structured-output
support is not universally assumed. Gemma deployments require separate protocol/model qualification.
Ornament repetition now checks invalid/nonfinite layouts and overflow; imports cannot claim built-in
identity or enumerate unlimited entries. Source `7c6b157` passed Windows run 48712451828 including the
mocked protocol/library regression cases; native libraries, live provider tests, streaming/discovery
and full library management UI remain incomplete.

### Phase 031–035 provider increment

Added explicit Claude Messages, DeepSeek, Grok/xAI, pinned-upstream OpenRouter and Cloudflare Workers AI text-run protocol routes through the existing consent/secret/typed-proposal approval flow. No model catalogue, price, free tier or live account access is invented. Unsupported tool outputs refuse; OpenRouter upstream fallback is disabled. These are bounded non-streaming subsets, **not five completed phases**; metadata/discovery/streaming/live/native gates remain open. Configuration, official source pins and limits: [provider protocols](docs/architecture/provider-protocols.md). Source `0a5b06c` passed Windows build/regression/publish/installer checks in [48727264843](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48727264843); no provider credential or paid request used.

Pending-work follow-up for Phases 001–035: strict AI plan schema/units, bounded read-only plan dependencies, duplicate provider-envelope refusal and gemstone density-provenance/metadata/corrupt-catalogue preservation fixes added. Native provider configuration source now selects explicit protocols; shared native AI bridge source links/SDK-only CI compilation corrected. Source `767a9a1` passed [Windows 48732797452](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48732797452). Full native composition compilation remains protected/403-blocked, not bypassed. [Connected fixes, evidence and still-open release gates](docs/plan/phase-001-025-pending.md#requested-phase-001035-pending-work-closure-pass). **Not all 350 tasks are complete.**

### Phase 036–040 implementation increment

Added explicit Hugging Face routed/dedicated chat configuration; opt-in exact-loopback compatible endpoints with optional no-auth; secret-store-backed generic headers; a consented Customer model-metadata refresh button; reviewed model registration/task routing with unknown/stale/cost/licence/backup-consent guards; and an async 3D-generation adapter framework with bounded secure downloads, strict untextured triangle OBJ normalization and unknown-unit/provenance-labelled temporary candidates. No external 3D provider is enabled, no model server or weights installed, and no generated candidate is automatically imported into CAD. [Source pins, configuration policies, tests and remaining gates](docs/architecture/provider-protocols.md#phase-036040-hf-customlocal-endpoints-registryrouter-and-mesh-jobs).

The earlier `5202d26` pending verification is superseded for retained compiled/synthetic checks by source `106d86d`, [Windows 48752590195](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48752590195), **SUCCESS** (shared bridge compilation, startup/WPF regressions, both desktop publishes, setup and lifecycle/denial checks). This is not live model/native runtime acceptance. All five phases are partial; full persistent registry/routing UI, provider-specific generation/live qualification and native import acceptance remain open.

Phases 041–045 are **partial/in progress**, not five completed integrations: [pinned model/legal/hardware review, readiness gates, consented geometry-only OBJ normalization and remaining benchmark/service gates](docs/architecture/generation-models.md). No model weights, paid calls, GLB conversion or native qualification added.

Phases 046–050 are **partial/in progress**: [bounded OBJ/binary-STL inspection, local document extraction/review, displayed-history export, project-scoped conversation state and ordered reference metadata](docs/architecture/ingestion-workspace.md). PDF/OCR, streaming, complete project-context UI and native import/acceptance remain open; the pending-work closure below adds the bounded image UI.

The earlier pending-work closure covered phases **001–050**; the subsequent next-five request authorizes **051–055** below. Customer image picker/drop/preview/notes/order and consented read-only vision analysis, local mesh inspection, export-workspace routing and stricter consent/logging guards are implemented in source; [scope, CI status and remaining blockers](docs/architecture/ingestion-workspace.md#001050-pending-work-closure-increment-source-d0908e6-and-follow-up). This is not completion of all 500 tasks.

**Verified implementation source `106d86d`:** [Windows run 48752590195](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48752590195) SUCCESS, including production-linked startup regressions, real WPF decoder/thumbnail fixtures, shared bridge compilation, Customer/Owner publish, two setup EXEs and install/upgrade/uninstall/licensing-denial checks. Backend verification/release skipped; same-process licensed Rhino and live providers remain unverified. Follow-up `eac61f5` only adds independent Customer compile coverage; its run 48753166580 was pending at recording.

### Phases 051–055 (partial)

Added bounded ZIP content review/approved temporary extraction, structured reusable design briefs, editable unverified reference findings and explicit sourced-length candidate conversion/conflict review. Existing pinned offline 3DM inspector was actually tested (8 synthetic tests passed). [Supported subsets, exact limits and remaining tasks](docs/architecture/brief-packages.md). STEP/native CAD workflow, region/style detection, full ring-system tables/PDF/OCR and complete phase exits remain open; no automatic CAD changes/upload from ingestion.

Verified source **b96ec15**: [Windows 48755061704 SUCCESS](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48755061704), including ZIP/brief/measurement/reference regressions, WPF fixtures, independent Customer build, both desktop publishes, two Setup EXEs and installer/licensing-denial lifecycle. This does not certify native Rhino/STEP/live AI or complete phases 051–055.

### Phases 056–060 (partial)

Added dependency/tool-validated generic plan scheduling with per-document locks, durable consumed-attempt journals, between-step pause/resume, conservative cancellation outcomes and distinct-revision checks; Customer typed plan edit/reject/progress; and explicit dimension-source/document-tolerance review before native shank create/regenerate. Arbitrary generated scripts remain prohibited, not a claimed sandbox. [Limits, test state and remaining native/recovery/ring requirements](docs/architecture/planning-execution.md). No complete five-phase or manufacturing acceptance claimed.

Verified planning/execution source **a30ff5e**: [Windows 48757492931 SUCCESS](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48757492931), including new scheduler/replay/pause/cancel/closed-tool/ring-review regressions, WPF checks, independent Customer compile, both app publishes, two setups and lifecycle/denial checks. Offline 48757492955 also passed. Same-EXE Rhino execution, complete planner/recovery and ring geometry acceptance remain open.

### Phases 061–065 (partial; current C# uncompiled)

Added strict seat support/direction validation (no silent clamp), pavé unit-normal validation, atomic revision-bound multi-input parameter edits, duplicate-ID domain refusal, supplied-tolerance assembly construction, and separate-material/outward-solid guards on the legacy ring Boolean path. [Task mapping, fixtures and outstanding native/UI/geometry gates](docs/architecture/setting-parametric-refinement.md). No full-phase or native/manufacturing acceptance claimed.

### Phases 066–070 (partial; 069 held)

Added nonpassing unknown measurement evidence, incomplete/duplicate geometry guards, collinear repair diagnostics and bounded weld tolerance, manual-edit correction conflict review, and bounded read-only execution journal review. New synthetic fixtures are wired but uncompiled/unrun here. **069 implementation remains held pending complete 068.** [Task mapping and native/history/security/UI gaps](docs/architecture/validation-recovery-history.md). No manufacturing or recovery certification.

### Phases 071–075 (partial; C# uncompiled)

Added dated free-hosted-API classification/filter and pre-send recheck, stronger secret-reference validation, shared bounded request admission/duplicate suppression, request-only counters, chat output caps, safe Retry-After guidance, opt-in complete-only OpenAI SSE ingestion, and visible conversation-eviction notices. No monetary budget manager, agent swarm or per-token UI completion claimed. [Task mapping, limits and open gates](docs/architecture/provider-controls-streaming.md).

### Active closure: pending work in 051–075

Cumulative source **f190c5e** passed [Windows 48776517418](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48776517418): new/retained startup/repair/correction/provider/history tests, CRC/retention/unknown-evidence fixtures, WPF checks, independent Customer/shared bridge, both publishes, two setup EXEs and install/upgrade/uninstall/licensing denial. Newer additions connect structured reference-region/confidence findings, sourced size-label lookup, incremental untrusted stream preview and exact plan authoring/edit lineage; final current-source evidence pending. [Task-by-task tracker](docs/plan/phase-tracker.md) retains all native/full-feature exits. **Not all 051–075 pending scope is finished; 069 remains held by 068.**

**Verified latest executable closure source: 0b50d8b — [Windows 48777385123 SUCCESS](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48777385123).** Includes new/retained regressions, WPF, Customer/shared bridge, both publishes, Setup EXEs and lifecycle/denial checks. Supersedes pending-current-source labels for compiled/synthetic subsets only. Full 051–075 feature/native/live-provider/manual exits are still OPEN; 069 is held by 068.

### Phases 091–095 — in progress

[Security hardening, privacy/retention notice, bounded metadata diagnostics, failure/recovery policy and contract-test evidence](docs/architecture/privacy-reliability-testing.md). No phase completeness or current-source native/performance/security acceptance is claimed.
