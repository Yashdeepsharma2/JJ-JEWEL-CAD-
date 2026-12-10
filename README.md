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
