# Phases 076–080: private projects and accountless backend

## Implemented subset

Customer AI Workshop has a local project expander: create metadata next to an existing saved `.3dm`, load metadata, rename/archive metadata, list missing required links, closed-file immutable hash backup and verified restore **to a new folder only**. Nothing opens/replaces the active Rhino document. Loading clears the current plan, approval and AI consent. Copies preserve project identity; they are not independent duplicate projects. Same-machine metadata owner is enforced by the UI (not OS filesystem authorization). Local plaintext metadata must remain on a trusted, access-controlled disk; no encryption claim.

`ProjectMetadataFile` rejects unknown/duplicate fields, bounded input growth and observed reparse paths. Cooperating writers use an exclusive sidecar lock and exact SHA256 optimistic revision; identity/owner/created time cannot change. Atomic same-directory replacement does not provide hostile-filesystem TOCTOU protection or durable multi-file transactions. External editors must close/reload; cloud revisions are separate, never inferred from timestamps.

JJ project `bowmmzebrshmqzqopjgb` only: migration `project_storage_foundation` adds projects, asset metadata, project audit events and request-window counters. All four tables RLS enabled, no public/anon/authenticated grants or permissive policies. Composite ownership FKs prevent cross-principal asset/event association. Private `jj-private-projects` bucket is capped at 50 MiB with MIME allowlist; **no upload or signed URL grant exists**. Asset rows alone are not verified uploaded objects. No cloud sync is enabled in Customer.

Deployed `project-api` v1 (`verify_jwt=false` deliberately; no Customer Auth). Server-only RPC validates existing machine secret and at least two stored hardware hashes, then active unbanned entitlement. It never enrolls/rebinds a machine or infers Owner authority. Actions: project-create/list/get/rename/archive. Per-principal transaction lock, 64 project cap, latest-64 list, exact revision checks, 60 valid requests/device/minute and audit writes in the mutation transaction. No absolute local paths, references, prompts, plan content or binaries are sent by Customer. Service key stays in Edge environment. Missing proofs and expired/banned plans fail closed. This budget does not protect unauthenticated invalid-proof traffic; platform/WAF admission remains necessary.

## Identity, retention and recovery policy

Customer immediately enters workspace; no signup/login/email/password/anonymous Auth. Existing machine binding and signed plan workflow remain separate from local project metadata. Owner uses the separate password/session application and established bcrypt lockout/session revocation APIs. Project API does not accept Owner sessions or reset credentials. Owner-authorized machine recovery remains time-limited via licensing; never bypass identity with a replacement machine ID. Local project owner migration after authorized hardware replacement is **not implemented**.

Archive is reversible metadata, not secure erase. No automatic project/asset deletion, cloud tombstone, purging, retention expiry, quota reclamation or cross-machine ownership transfer is exposed. Users retain originals/backups until a reviewed deletion/restore policy and dependency checks exist. Failed immutable snapshot stages follow existing quarantine behavior, not a secure-erasure promise. Never run database reset on production. Upgrades are forward migrations; destructive rollback requires operator-reviewed backup/restore. Do not seed customer IDs, secrets, plans or Owner passwords.

## Evidence and open exit gates

Live SQL transaction in JJ passed synthetic creation/rename, stale revision rejection, wrong/missing proof, cross-machine read denial, composite asset-owner FK denial, ban/expiry rejection, request budget, audit count, client grants/RLS and private bucket checks. Every fixture was rolled back. Reproducible `supabase/tests/project_storage_checks.sql`; this tests RPC behavior and catalog properties, **not actual HTTP/storage-policy execution as a client**. Edge deployment ACTIVE; no happy-path Customer cloud UI is claimed. Local C# fixtures cover metadata edits/conflicts/identity/JSON, byte-copy backup/restore and tamper rejection; opaque synthetic bytes are not Rhino reopen evidence. Executable source `78bb0f6`: [Windows run 48782290992](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48782290992) ingestion-regression **SUCCESS**, including new project fixtures and independent Customer compilation. Full build/installer job still running at recording; no new installer success claimed. Earlier db4ccae/4365c4b regression failures exposed an incomplete test exception filter (InvalidDataException); corrected in 78bb0f6. Offline inspector run 48781896118 passed for db4ccae. Static native-menu/theme checks, XAML XML and 1,000 unique tracker IDs passed. These are not live Rhino evidence.

All five phases remain IN PROGRESS:
- 076: independent duplicate project, conversation/reference/plan association, project-specific layout/activity, search UI, moved-link relinking, durable interruption/multiproject and native tests remain open.
- 077: durable upload queue/progress, encrypted cache, dedup integration, retry/resume, offline recovery and deletion workflow remain open. Upload is intentionally disabled, not simulated.
- 078: clean bootstrap, upgrade/rollback rehearsal, plans/profile adaptation audit and full production schema acceptance remain open. Existing six migrations retained; no compatibility removal or customer seed added.
- 079: accountless adaptation preserves standing design; complete lifecycle/suspension/deletion/recovery/Owner expiry and live access matrix still need testing.
- 080: signed object operations, verified content/quota reservation, safe removal, distributed unauthenticated throttling, observability and HTTP/client-policy/abuse acceptance remain open.

Prior 001–075 gates remain unchanged; 069 stays HELD pending complete 068. Support: yashdeep.sharma2@gmail.com / +919509695161.

## Subsequent retained-source verification

Executable source 829b6ad retains the 076–080 implementation and passes full [Windows 48788333724](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48788333724), including project regressions, both desktop compiles/publishes, two installers and lifecycle/denial checks. This supersedes the earlier pending installer label for retained executable paths; 48782290992 later ended CANCELLED, not success. Upload/sync/native/manual and full-phase gates above are unchanged.
