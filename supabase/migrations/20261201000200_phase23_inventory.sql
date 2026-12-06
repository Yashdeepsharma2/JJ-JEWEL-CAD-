-- Phase 23 first increment. Review/test before deployment. No stock fixtures or role credentials.
-- Inventory-specific memberships deliberately do not inherit Phase 12 component publishing roles.
begin;
create table public.inventory_memberships (
    organization_id uuid not null,
    user_id uuid not null references auth.users(id),
    role text not null check (role in ('viewer','stockkeeper','manager')),
    primary key (organization_id, user_id)
);
alter table public.inventory_memberships enable row level security;
create policy inventory_membership_self on public.inventory_memberships for select to authenticated
using (user_id = (select auth.uid()));
revoke all on public.inventory_memberships from public, anon, authenticated;
grant select on public.inventory_memberships to authenticated;

create table public.inventory_items (
    id uuid primary key default gen_random_uuid(),
    organization_id uuid not null,
    name text not null check (char_length(name) between 1 and 200),
    category text not null check (category in ('metal','diamond','gemstone','physical_component','scrap','other')),
    unit text not null check (unit in ('gram','milligram','carat','piece')),
    precision_digits integer not null check (precision_digits between 0 and 6),
    location text not null check (char_length(location) between 1 and 200),
    on_hand numeric(24,6) not null default 0 check (on_hand >= 0),
    reserved numeric(24,6) not null default 0 check (reserved >= 0 and reserved <= on_hand),
    created_at timestamptz not null default now(),
    modified_at timestamptz not null default now(),
    check (unit <> 'piece' or precision_digits = 0),
    check (round(on_hand, precision_digits) = on_hand),
    check (round(reserved, precision_digits) = reserved),
    unique (organization_id, id)
);
create index inventory_items_org_idx on public.inventory_items(organization_id, category);
alter table public.inventory_items enable row level security;
create policy inventory_item_read on public.inventory_items for select to authenticated using (
    exists (select 1 from public.inventory_memberships m where m.organization_id = inventory_items.organization_id and m.user_id = (select auth.uid()))
);
revoke all on public.inventory_items from public, anon, authenticated;
grant select on public.inventory_items to authenticated;

create table public.inventory_movements (
    id uuid primary key default gen_random_uuid(),
    organization_id uuid not null,
    request_id uuid not null,
    item_id uuid not null,
    kind text not null check (kind in ('receive','return','issue','adjustment_in','adjustment_out','damaged','lost','scrap')),
    quantity numeric(24,6) not null check (quantity > 0),
    opening numeric(24,6) not null check (opening >= 0),
    closing numeric(24,6) not null check (closing >= 0),
    actor_id uuid not null references auth.users(id),
    reason text not null check (char_length(reason) between 1 and 2000),
    created_at timestamptz not null default now(),
    unique (organization_id, request_id),
    foreign key (organization_id, item_id) references public.inventory_items(organization_id, id)
);
create index inventory_movements_item_idx on public.inventory_movements(organization_id, item_id, created_at);
alter table public.inventory_movements enable row level security;
create policy inventory_movement_read on public.inventory_movements for select to authenticated using (
    exists (select 1 from public.inventory_memberships m where m.organization_id = inventory_movements.organization_id and m.user_id = (select auth.uid()))
);
revoke all on public.inventory_movements from public, anon, authenticated;
grant select on public.inventory_movements to authenticated;

-- RPC executes atomically. Row lock serializes same-item transactions; advisory lock serializes request retries.
-- Return is UNRESERVED incoming stock. This RPC does NOT implement purchase receipts or reservation release.
create function public.post_inventory_movement(
    p_organization uuid, p_request uuid, p_item uuid, p_kind text, p_quantity numeric, p_reason text
) returns uuid language plpgsql security definer set search_path = '' as $$
declare
    v_actor uuid := auth.uid();
    v_role text;
    v_item public.inventory_items%rowtype;
    v_prior public.inventory_movements%rowtype;
    v_closing numeric;
    v_id uuid;
begin
    select role into v_role from public.inventory_memberships
        where organization_id = p_organization and user_id = v_actor for share;
    if v_actor is null or v_role is null or v_role not in ('stockkeeper','manager') then
        raise exception 'Inventory write permission required' using errcode = '42501';
    end if;
    if p_request is null or p_item is null or p_quantity is null or
       p_quantity::text in ('NaN','Infinity','-Infinity') or p_quantity <= 0 or p_quantity > 1000000000000 or
       p_reason is null or char_length(btrim(p_reason)) not between 1 and 2000 or
       p_kind is null or p_kind not in ('receive','return','issue','adjustment_in','adjustment_out','damaged','lost','scrap') then
        raise exception 'Invalid stock command';
    end if;
    if p_kind in ('adjustment_in','adjustment_out','damaged','lost','scrap') and v_role <> 'manager' then
        raise exception 'Manager authorization required' using errcode = '42501';
    end if;
    perform pg_catalog.pg_advisory_xact_lock(pg_catalog.hashtextextended(p_organization::text || ':' || p_request::text, 0));
    select * into v_prior from public.inventory_movements
        where organization_id = p_organization and request_id = p_request;
    if found then
        if v_prior.item_id <> p_item or v_prior.kind <> p_kind or v_prior.quantity <> p_quantity or
           v_prior.reason <> btrim(p_reason) or v_prior.actor_id <> v_actor then
            raise exception 'Idempotency key reused for a different command';
        end if;
        return v_prior.id;
    end if;
    select * into v_item from public.inventory_items
        where organization_id = p_organization and id = p_item for update;
    if not found then raise exception 'Stock item not found'; end if;
    if round(p_quantity, v_item.precision_digits) <> p_quantity then raise exception 'Quantity precision mismatch'; end if;
    v_closing := v_item.on_hand + case when p_kind in ('receive','return','adjustment_in') then p_quantity else -p_quantity end;
    if v_closing < v_item.reserved then raise exception 'Insufficient unreserved stock'; end if;
    insert into public.inventory_movements(organization_id, request_id, item_id, kind, quantity, opening, closing, actor_id, reason)
        values(p_organization, p_request, p_item, p_kind, p_quantity, v_item.on_hand, v_closing, v_actor, btrim(p_reason))
        returning id into v_id;
    update public.inventory_items set on_hand = v_closing, modified_at = now() where id = p_item;
    return v_id;
end;
$$;
revoke all on function public.post_inventory_movement(uuid,uuid,uuid,text,numeric,text) from public, anon;
grant execute on function public.post_inventory_movement(uuid,uuid,uuid,text,numeric,text) to authenticated;
comment on table public.inventory_movements is 'Append-only for application roles. Privileged database administrators remain trusted. Never delete history to correct stock: post a reasoned compensating adjustment.';
commit;
