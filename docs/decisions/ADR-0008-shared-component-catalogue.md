# ADR-0008 — Shared component catalogue storage and the publish path

- **Status:** Sources authored; nothing deployed. Migration not applied, function not deployed, no RLS test has run.
- **Date:** 2026-12-01
- **Decision owners:** Engineering, backend/security reviewer
- **Related:** ADR-0007 (Supabase trusted-backend boundary)

## Context

Phase 12 requires reusable components to be shareable beyond one installation: private to a customer, shared inside an
organisation, or published centrally. ADR-0007 already fixes the shape of the trust boundary — public client plus RLS
for user-scoped work, trusted functions for privileged actions, and no service-role key in any client binary.

What it does not say is how a component is represented, what a "version" means once it is shared, or what happens to a
design that already references a component somebody later withdraws.

## Decision

**1. A shared component is a recipe, not geometry.**
`components.builder_kind` names a builder the application actually ships (constrained by CHECK to `standard:<id>` or
`user:<primitive>`), and `components.parameters` is a bounded JSON object of numbers. This mirrors the local library
format exactly, so an imported shared component is validated by *building* it. Storing triangles would make the download
path a carrier for unverifiable geometry.

**2. A version is an immutable row, not an updatable column.**
`(component_id, version)` is the primary key. A published artefact cannot change after someone downloaded it, because
changing it would require a different primary key. This is the same rule the local catalogue enforces when it refuses a
same-version change.

**3. Promotion copies. It does not promote the private row in place.**
`publish-component` inserts a new row at the target scope and leaves the caller's private draft untouched.

**4. Withdrawal is retirement, not deletion.**
There is no `DELETE` policy on any table. A retired component still resolves for the people who already used it; it
simply stops appearing in search.

**5. The database refuses a lying row, not just a lying request.**
CHECK constraints require a published row to be approved, a shared row to name an organisation and a published row not
to. Defence does not depend on the function being correct.

**6. Roles live in `organization_members` and are read by policy.**
A client cannot present a role. `component_role_in` is `SECURITY DEFINER` and `STABLE` so a policy can read membership
without the table becoming readable.

**7. Only `publisher` and `owner` may share to an organisation; only an owner may promote their own component.**
The function enforces both, and audits every refusal with its reason.

## Alternatives considered

1. **Let the desktop write shared rows directly under RLS.** Rejected: RLS can express "this row is mine", but not
   "this version is immutable after publication" plus approval state plus audit-with-reason in one atomic action.
2. **Store geometry as a blob.** Rejected: unverifiable, unbounded, and it breaks the "every insertable component
   creates explainable geometry" invariant the whole phase rests on.
3. **Delete withdrawn components.** Rejected: a design referencing one would fail to resolve with no explanation.
4. **Trust a `role` field in the request body.** Rejected outright; identity comes from the JWT.

## Consequences and risks

- **Nothing in this decision has run.** The migration has not been applied to any project, the function has not been
  deployed, and no RLS negative test exists. The sources pass 57 static consistency checks in
  `tools/validate_phase12_backend.py`; that is not evidence that sharing works.
- A forward reference from a policy to a not-yet-declared function fails the whole migration. This was written into the
  migration the hard way and is now asserted by the validator for all three policy-referenced functions.
- Postgres enum types are awkward to extend. `component_role` will need `ALTER TYPE ... ADD VALUE` when a new role is
  required.
- The generated `search_text` column uses `to_tsvector('simple', ...)`, which does not stem. That is deliberate for part
  names ("prongs" and "prong" are different searches) and is a decision a future reader may want to revisit.
- Free-plan quotas and backup/retention remain unchecked, as ADR-0007 already records.

## Deployment path (not yet taken)

1. Apply the migration to the isolated development project only, never to a production project.
2. Seed two users and one organisation; run the negative matrix — anon, viewer, contributor, publisher, owner, expired
   token, cross-organisation, cross-user.
3. Deploy `publish-component`, confirm a contributor is refused and a publisher is not, and that every refusal appears
   in `component_audit`.
4. Only then wire an owner UI to the function.
5. Production requires a separate project, reviewed migration set and a backup/rollback plan.
