# ADR-0007 — Supabase trusted-backend boundary

- **Status:** Client adapter source authored; project provisioned, schema/security deployment and integration verification remain open
- **Date:** 2026-12-01
- **Decision owners:** Engineering, product owner, backend/security reviewer

## Context

The product requires Supabase PostgreSQL, Auth, Storage, migrations, RLS, trusted licence verification, and owner-only operations. A development project was created at the user's request: `JJ-JEWEL-CAD`, ref `zyalizjipsisdohhktzk`, region `ap-south-1`, Free plan. Auth, database, and storage health checks returned `ACTIVE_HEALTHY`. The current branch contains C# Auth/PostgREST/Storage/Edge Function client source, but no schema, migration, bucket, Edge Function deployment, RLS policy, API key, or production environment was configured by this implementation.

## Decision

Use a **public client plus RLS for ordinary user-scoped operations** and **trusted Supabase Edge Functions for privileged actions**:

- Desktop clients hold only the project URL/ref and a publishable/anon client key, plus the signed-in user's short-lived JWT. A public key is not treated as authorization; every table and bucket is protected by RLS.
- Owner actions and licence activation/verification/renewal/revocation/device-reset operations call authenticated server functions. Functions validate the JWT, role, request schema, rate limits, and audit reason before database mutation.
- Service-role/database-admin keys and offline-entitlement signing private keys are server-side secrets only. They are never shipped in WPF apps, plugin files, `appsettings`, public repositories, or client diagnostics.
- Private project assets use private Storage policies and short-lived signed URLs only where explicitly needed. External AI upload is separately consent-gated.
- Local migrations are source-controlled and ordered. Production schema changes require review, backup/rollback plan, and a separately selected production project.

## Alternatives considered

1. **Embed a service-role key in the owner executable:** rejected; client binaries are inspectable and the key bypasses RLS.
2. **Let the desktop mutate licence tables directly:** rejected; RLS alone does not replace trusted lifecycle, key hashing/signing, audit, and rate-limit logic.
3. **Send all customer CAD assets to Supabase by default:** rejected; violates local-first consent baseline and increases data exposure.
4. **RLS-limited user REST plus trusted Edge Functions for privileged operations:** selected provisionally.

## Rationale

Supabase provides the required database/auth/storage building blocks, while server-side functions form the trust boundary for licence authority and owner controls. RLS gives defence in depth for user-owned data, not a substitute for function authorization.

## Consequences and risks

- Policies must be tested with anon, normal-user, owner, expired, suspended, and cross-user identities.
- Edge Functions and SQL migrations introduce a TypeScript/SQL deployment component; application domain and desktop clients remain C#.
- Free-plan quotas/availability and production backup/retention must be checked before any production claim.
- The current project is a development target only; production separation and secret provisioning remain unapproved.

## Migration path

Keep migrations in `supabase/migrations/`, local config/seed under `supabase/`, and trusted functions in `supabase/functions/`. Apply first to an isolated development target, run RLS/negative tests, then request explicit production approval and deploy a reviewed migration set. Do not create policies/functions merely to make the project appear complete.

## Verification performed / pending

Performed: project creation; project listing confirmed the exact name/ref; Auth, DB, and Storage health reported `ACTIVE_HEALTHY`.

Pending: Auth configuration, schema, RLS, storage buckets/policies, functions, migration tests, backup/restore, service-role secret setup, and production review. No API key was created in this action.
