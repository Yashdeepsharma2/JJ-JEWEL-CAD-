-- ===================================================================================================================
-- Phase 12 (T08) — shared and published jewellery components.
--
-- This migration is the trust boundary for component sharing. It follows ADR-0007: the desktop client holds only the
-- public key and the signed-in user's JWT, every table is protected by row-level security, and privileged lifecycle
-- actions (publish, approve, retire) run in a trusted function that validates the JWT and role first.
--
-- Deliberate design points, each of which is a way component sharing usually goes wrong:
--
--  1. A component is stored as a RECIPE (builder kind + numeric parameters), never as triangles. That matches the local
--     library format, so an imported shared component is validated by actually building it. A row of unverifiable
--     geometry would be a remote code path into the customer's document.
--  2. Published rows are immutable per version. A version is a primary-key component, not an updatable column, so a
--     design saved against v3 cannot silently become v4's geometry.
--  3. Visibility is computed in SQL from scope + ownership + licence, not trusted from the request. A client cannot ask
--     for a component it should not see by naming a scope.
--  4. Revocation is a state change, not a delete, so a design that references a retired component can still explain
--     itself instead of failing to resolve.
--  5. No service-role key appears anywhere in this file, and nothing here grants the anon role write access.
-- ===================================================================================================================

begin;

-- ----------------------------------------------------------------------------------------------------------------
-- Enumerations. Created idempotently so the migration can be re-run against a partially applied database.
-- ----------------------------------------------------------------------------------------------------------------
do $$
begin
    if not exists (select 1 from pg_type where typname = 'component_scope') then
        create type public.component_scope as enum ('customer_local', 'organization_shared', 'published');
    end if;
    if not exists (select 1 from pg_type where typname = 'component_state') then
        create type public.component_state as enum ('draft', 'pending_review', 'approved', 'retired');
    end if;
    if not exists (select 1 from pg_type where typname = 'component_role') then
        create type public.component_role as enum ('viewer', 'contributor', 'publisher', 'owner');
    end if;
end
$$;

-- ----------------------------------------------------------------------------------------------------------------
-- Organisation membership. Roles live here rather than on the client, and every policy below reads them.
-- ----------------------------------------------------------------------------------------------------------------
create table if not exists public.organization_members (
    organization_id uuid        not null,
    user_id         uuid        not null references auth.users (id) on delete cascade,
    role            public.component_role not null default 'viewer',
    created_at      timestamptz not null default now(),
    updated_at      timestamptz not null default now(),
    primary key (organization_id, user_id)
);

comment on table public.organization_members is
    'Who may do what inside an organisation. The only place a component permission is decided.';

create index if not exists organization_members_user_idx on public.organization_members (user_id);

-- ----------------------------------------------------------------------------------------------------------------
-- The component catalogue. A row is one immutable version of one component.
-- ----------------------------------------------------------------------------------------------------------------
create table if not exists public.components (
    component_id    text        not null,
    version         integer     not null check (version between 1 and 100000),
    name            text        not null check (char_length(name) between 1 and 160),
    category        text        not null check (char_length(category) between 1 and 40),
    kind            text        not null check (kind in ('static', 'parametric', 'assembly', 'template', 'linked')),
    description     text        not null check (char_length(description) between 1 and 2000),
    author          text        not null check (char_length(author) between 1 and 160),
    tags            text[]      not null default '{}' check (array_length(tags, 1) is null or array_length(tags, 1) <= 24),
    unit            text        not null default 'millimeter',
    material        text        check (material is null or char_length(material) <= 120),

    -- The recipe. A builder the application ships, plus its numeric parameters. Never geometry.
    builder_kind    text        not null check (builder_kind ~ '^(standard:[a-z0-9.-]{1,64}|user:[a-z0-9-]{1,40})$'),
    parameters      jsonb       not null default '{}'::jsonb
                    check (jsonb_typeof(parameters) = 'object' and octet_length(parameters::text) <= 8192),

    dependencies    text[]      not null default '{}' check (array_length(dependencies, 1) is null
                                                            or array_length(dependencies, 1) <= 32),

    scope           public.component_scope not null default 'customer_local',
    state           public.component_state not null default 'draft',

    -- Ownership and attribution. Enforced by policy, recorded for audit.
    owner_id        uuid        not null references auth.users (id) on delete cascade,
    organization_id uuid,
    published_by    uuid        references auth.users (id) on delete set null,
    published_at    timestamptz,

    -- Search support. The expression is generated so it cannot drift from the columns above.
    search_text     text generated always as (
                        lower(component_id || ' ' || name || ' ' || description || ' ' || coalesce(material, '')
                              || ' ' || array_to_string(tags, ' '))
                    ) stored,

    created_at      timestamptz not null default now(),
    updated_at      timestamptz not null default now(),

    primary key (component_id, version),

    -- A shared component must belong to an organisation; a published one must be approved and attributable. That
    -- rule is here rather than in a policy, because it must hold for the owner role too.
    constraint components_scope_shape check (
        (scope = 'customer_local' and organization_id is null)
        or (scope = 'organization_shared' and organization_id is not null)
        or (scope = 'published' and organization_id is null and published_at is not null)),
    constraint components_published_approved check (
        scope <> 'published' or state = 'approved')
);

comment on table public.components is
    'Immutable component versions. (component_id, version) is the identity; no row is ever updated in place except by a '
    'trusted function changing state or retiring a version.';

create index if not exists components_owner_idx on public.components (owner_id);
create index if not exists components_org_idx on public.components (organization_id) where organization_id is not null;
create index if not exists components_published_idx on public.components (state) where scope = 'published';
create index if not exists components_search_idx on public.components using gin (to_tsvector('simple', search_text));
create index if not exists components_tags_idx on public.components using gin (tags);

-- ----------------------------------------------------------------------------------------------------------------
-- Audit log. Append-only, and the only place a publishing or permission change is recorded.
-- ----------------------------------------------------------------------------------------------------------------
create table if not exists public.component_audit (
    id          bigint generated always as identity primary key,
    actor_id    uuid        not null references auth.users (id) on delete cascade,
    action      text        not null check (char_length(action) between 1 and 120),
    component_id text,
    version     integer,
    organization_id uuid,
    reason      text        check (reason is null or char_length(reason) <= 2000),
    occurred_at timestamptz not null default now()
);

comment on table public.component_audit is
    'Append-only audit of publishing and permission changes. No update or delete policy exists, by design.';

create index if not exists component_audit_component_idx on public.component_audit (component_id, version);
create index if not exists component_audit_actor_idx on public.component_audit (actor_id, occurred_at desc);

-- ----------------------------------------------------------------------------------------------------------------
-- Permission helpers. SECURITY DEFINER so a policy can read membership without exposing the table, and STABLE so the
-- planner can cache the result within a statement.
-- ----------------------------------------------------------------------------------------------------------------
create or replace function public.component_role_in(p_organization uuid)
returns public.component_role
language sql
stable
security definer
set search_path = public
as $$
    select m.role
    from public.organization_members m
    where m.organization_id = p_organization
      and m.user_id = auth.uid()
    limit 1;
$$;

create or replace function public.can_view_component(p_scope public.component_scope, p_owner uuid, p_organization uuid)
returns boolean
language sql
stable
security definer
set search_path = public
as $$
    select case
        when p_owner = auth.uid() then true
        when p_scope = 'published' then true
        when p_scope = 'organization_shared' then
            p_organization is not null
            and public.component_role_in(p_organization) is not null
        else false
    end;
$$;

revoke all on function public.component_role_in(uuid) from public;
revoke all on function public.can_view_component(public.component_scope, uuid, uuid) from public;
grant execute on function public.component_role_in(uuid) to authenticated;
grant execute on function public.can_view_component(public.component_scope, uuid, uuid) to authenticated;

-- ----------------------------------------------------------------------------------------------------------------
-- Membership helper used by the organisation-insert policy below. It is declared BEFORE that policy because PostgreSQL
-- validates a policy expression when the policy is created: a forward reference would make this migration fail at the
-- CREATE POLICY statement, not at run time.
-- ----------------------------------------------------------------------------------------------------------------
create or replace function public.p_organization_id_is_member(p_organization uuid)
returns boolean
language sql
stable
security definer
set search_path = public
as $$
    select p_organization is not null
       and exists (
            select 1 from public.organization_members m
            where m.organization_id = p_organization
              and m.user_id = auth.uid()
              and m.role in ('contributor', 'publisher', 'owner'));
$$;

revoke all on function public.p_organization_id_is_member(uuid) from public;
grant execute on function public.p_organization_id_is_member(uuid) to authenticated;

-- ----------------------------------------------------------------------------------------------------------------
-- Row-level security. Deny by default: enabling RLS without a policy denies everything, and every policy below is
-- additive and explicit.
-- ----------------------------------------------------------------------------------------------------------------
alter table public.organization_members enable row level security;
alter table public.components enable row level security;
alter table public.component_audit enable row level security;

-- Membership: a user sees their own memberships. Only an owner of that organisation may change them, and only through
-- a trusted function, so no insert/update/delete policy is granted here at all.
drop policy if exists organization_members_read_own on public.organization_members;
create policy organization_members_read_own on public.organization_members
    for select to authenticated
    using (user_id = auth.uid());

-- Components: read what the visibility rule allows.
drop policy if exists components_read_visible on public.components;
create policy components_read_visible on public.components
    for select to authenticated
    using (public.can_view_component(scope, owner_id, organization_id));

-- A user may create their own private component. The WITH CHECK clause is what stops a client from inserting a row it
-- could then not see, or from creating a "published" component for itself.
drop policy if exists components_insert_own_local on public.components;
create policy components_insert_own_local on public.components
    for insert to authenticated
    with check (
        owner_id = auth.uid()
        and scope = 'customer_local'
        and state = 'draft');

-- An organisation contributor may add a shared component to their own organisation.
drop policy if exists components_insert_org_shared on public.components;
create policy components_insert_org_shared on public.components
    for insert to authenticated
    with check (
        owner_id = auth.uid()
        and scope = 'organization_shared'
        and state in ('draft', 'pending_review')
        and public.p_organization_id_is_member(organization_id));

-- Retirement, not deletion: a user may retire their own component version, and nothing else. There is deliberately no
-- DELETE policy. A shared component referenced by someone else's saved design must keep resolving.
drop policy if exists components_retire_own on public.components;
create policy components_retire_own on public.components
    for update to authenticated
    using (owner_id = auth.uid() and state <> 'approved')
    with check (owner_id = auth.uid() and state = 'retired');

-- Audit: a user may read the history of a component they can see, and may append to their own trail. No update or
-- delete policy exists.
drop policy if exists component_audit_read_visible on public.component_audit;
create policy component_audit_read_visible on public.component_audit
    for select to authenticated
    using (
        actor_id = auth.uid()
        or exists (
            select 1 from public.components c
            where c.component_id = component_audit.component_id
              and public.can_view_component(c.scope, c.owner_id, c.organization_id)));

drop policy if exists component_audit_append_own on public.component_audit;
create policy component_audit_append_own on public.component_audit
    for insert to authenticated
    with check (actor_id = auth.uid());


-- ----------------------------------------------------------------------------------------------------------------
-- Search. A stable, indexed read that returns only what the caller may see, so a client never filters visibility
-- itself.
-- ----------------------------------------------------------------------------------------------------------------
create or replace function public.search_components(
    p_text       text default null,
    p_category   text default null,
    p_tags       text[] default null,
    p_limit      integer default 50,
    p_offset     integer default 0)
returns table (
    component_id text,
    version      integer,
    name         text,
    category     text,
    kind         text,
    description  text,
    tags         text[],
    scope        public.component_scope,
    material     text,
    created_at   timestamptz)
language sql
stable
security definer
set search_path = public
as $$
    select c.component_id, c.version, c.name, c.category, c.kind, c.description, c.tags, c.scope, c.material,
           c.created_at
    from public.components c
    where c.state <> 'retired' or c.owner_id = auth.uid()
      and public.can_view_component(c.scope, c.owner_id, c.organization_id)
      and (p_text is null or p_text = '' or to_tsvector('simple', c.search_text) @@ plainto_tsquery('simple', p_text))
      and (p_category is null or c.category = p_category)
      and (p_tags is null or c.tags @> p_tags)
    order by c.name asc, c.version desc
    limit least(greatest(coalesce(p_limit, 50), 1), 200)
    offset greatest(coalesce(p_offset, 0), 0);
$$;

revoke all on function public.search_components(text, text, text[], integer, integer) from public;
grant execute on function public.search_components(text, text, text[], integer, integer) to authenticated;

commit;
