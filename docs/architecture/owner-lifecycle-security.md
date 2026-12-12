# Phases 081–085 — Owner review and licensing safety

## Scope and standing design

Separate Owner EXE; password directly opens dashboard, optional password change under Settings. Customer stays accountless and has no Owner controls, even on the Owner PC. Fixed supported offers: one-day first trial and 1/3/6/12 calendar months, IST display. Do not add customer email/password/anonymous Auth, fabricated customers, arbitrary feature grants/prices or Owner password resets.

## Connected implementation

- **081:** `OwnerSessionGate` epoch/cancellation guard protects login and authenticated HTTP responses; local lock/expiry/close cancels pending work, clears rows, details, secrets, filters and key reveal. A late login cannot unlock a newly locked console; a late list cannot repopulate it. Every server operation still checks the server session. Explicit immediate local-lock button works during network activity. Responses bounded to 512 KiB/depth 24. Settings exports allowlisted environment diagnostics without tokens, passwords, machine identifiers, paths, request bodies or exception dumps. Explicit sign-out revokes remotely; local lock/close does not promise remote revocation during an outage (server session expires after 15 minutes).
- **082:** Owner-session-only server device query: literal substring search over device/binding/plan, status filtering (effective expiry), total count and 100-row offset pages; banned devices are excluded from non-banned status filters. Separate key pagination, selected-PC latest-100 activity review and private displayed-page JSON export. Export excludes full audit details, key material and hardware hashes. Server change/observation timestamps are **not last customer sync**. No invented email/name/customer profile. Offset pagination is not a consistent historical snapshot during concurrent edits.
- **083:** RLS-protected fixed `jj_plan_definitions` catalogue and Owner-only policy review. Only metadata/reference definitions: existing licence calculation remains authoritative. No mutable plan/feature/price/retirement endpoint and no retroactive edits to active entitlements. Explicit replacement grant starts now, not after existing expiry; confirmation states this. Catalogue version/retired fields do not implement versioned entitlement migration.
- **084:** Existing 192-bit random single-use activation keys remain hash-only in DB, shown at creation only. UI now confirms audited key creation and clears in-memory reveal after 60 seconds, copy or lock; reveal expiry is checked again at copy. Key itself remains valid until redeemed/disabled, not merely 60 seconds. Clipboard history is Windows-controlled, not secure-erased. Server still enforces reason, unused-key disable and atomic redemption. Existing key listing omits secrets/hashes. Key search/reveal rotation are not newly implemented.
- **085:** Existing three Windows/system/board inputs with two-match server policy and Owner-authorized 15-minute recovery/rebind windows retained. Extracted pure `MachineFingerprintInput` rejects placeholders/control characters and preserves v3 hash outputs for valid existing values. Windows collector now fails before enrollment with fewer than two usable inputs, never fabricates fallback identity. Hashes are privacy minimization, **not hardware attestation**; administrator/VM cloning/spoofing and OS-reinstall cases require support validation, not a bypass.

`license-api` now bounds the **streamed UTF-8 bytes** before JSON parsing (16 KiB), validates envelope/session shape, allowlists new review fields, and routes only three new read operations to service-only `jj_owner_review_dispatch`. Existing machine/Owner mutations remain under existing proof/session RPCs. Service/signing keys remain in Edge secrets. Invalid-proof traffic/WAF and distributed admission remain open; byte limits are not comprehensive abuse protection.

## Live changes and evidence

JJ project `bowmmzebrshmqzqopjgb` only: applied `owner_review_catalog` and null-safe `owner_catalog_duration_integrity`, deployed `license-api` v3 ACTIVE with deliberate JWT false; RPC enforces Owner sessions. No Owner hash/password/session reset. ExamMocks untouched. Local migration filename matches the returned applied version. Review RPC/catalog RLS/client-grant checks and a rollback-only synthetic transaction passed:
- missing/expired Owner session denial;
- supported five-plan catalogue;
- 103 synthetic device rows, first 100 / next 3 pages, exact query and literal `%`, negative-offset rejection, effective-expiry filter;
- device-detail projection excludes protected verification material;
- two independently generated keys have required format/distinct values and correct stored hashes;
- disabled key denied, valid key redeemed, reuse denied, no key plaintext in matching audit records.

Synthetic Owner session insertion is a service-operator fixture, **not password-login testing or end-user impersonation**. All fixtures/session rows/keys/audit writes were rolled back. Reproducer: `supabase/tests/owner_review_checks.sql`. Public-client HTTP/RLS-role execution is not proven by catalog/service-SQL tests.

Local mocked Node checks pass ingress bounds, UTF-8 byte budget, action/body allowlist, review/legacy/machine routing, no-store and sanitized backend errors. Pure C# regressions cover stale/expired/locked login/response tickets, cancellation, token validation, hardware placeholders, hash namespaces and v3 stability. Executable source **829b6ad**, [Windows 48788333724 SUCCESS](https://github.com/Yashdeepsharma2/JJ-JEWEL-CAD-/actions/runs/48788333724): startup/project/Owner lifecycle/fingerprint regressions, WPF checks, mocked API tests, independent Customer **and Owner** compilation, shared native bridge compile, both application publishes, both Setup EXEs, installer install/upgrade/uninstall and licensing-denial checks passed. Backend-verification/release jobs skipped; live SQL evidence above is separate. This does not prove interactive Owner acceptance, real hardware behavior, native Rhino runtime or full-phase completeness. Subsequent source changes are SQL integrity/reproducer and evidence only; C# executable source unchanged.

## Completeness sweep: open exits (all five IN PROGRESS)

081: interactive accessibility/resizing, crash/restart/session-race acceptance and full Owner diagnostics/role-navigation validation.
082: complete activation history attribution, customer lifecycle/deletion, key search, large-scale query performance, consistent export snapshot and operator acceptance. Account suspension is existing explicit PC ban/unban, not invented customer Auth suspension.
083: Owner-editable/versioned plan definitions, feature limits, affected-licence/history review, retirement and safe migration remain open; configurable pricing requires actual requirements. Fixed standing durations must not be silently changed.
084: systematic entropy/collision/concurrency/failure/tamper/live-HTTP suite, full key query/lifecycle UI and operator acceptance.
085: genuine multi-PC/VM/hardware replacement/reinstall/spoofing/support validation, timeout/recovery concurrency and suspicious-change observability. Existing protection is not DRM certainty.

Prior 001–080 open gates remain; 069 HELD pending complete 068. Support: yashdeep.sharma2@gmail.com / +919509695161.
