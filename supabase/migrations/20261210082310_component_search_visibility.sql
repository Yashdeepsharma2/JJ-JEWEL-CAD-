-- Upgrade path for existing deployments: a non-retired row must NOT bypass visibility.
-- Fresh installs also use this condition in the baseline migration.
create or replace function public.search_components(
    p_text text default null, p_category text default null, p_tags text[] default null,
    p_limit integer default 50, p_offset integer default 0)
returns table (component_id text, version integer, name text, category text, kind text,
    description text, tags text[], scope public.component_scope, material text, created_at timestamptz)
language sql stable security definer set search_path = pg_catalog, public as $$
    select c.component_id, c.version, c.name, c.category, c.kind, c.description,
           c.tags, c.scope, c.material, c.created_at
    from public.components c
    where (c.state <> 'retired' or c.owner_id = auth.uid())
      and public.can_view_component(c.scope, c.owner_id, c.organization_id)
      and (p_text is null or p_text = '' or to_tsvector('simple', c.search_text) @@ plainto_tsquery('simple', p_text))
      and (p_category is null or c.category = p_category)
      and (p_tags is null or c.tags @> p_tags)
    order by c.name asc, c.version desc
    limit least(greatest(coalesce(p_limit, 50), 1), 200)
    offset greatest(coalesce(p_offset, 0), 0);
$$;
revoke all on function public.search_components(text,text,text[],integer,integer) from public,anon;
grant execute on function public.search_components(text,text,text[],integer,integer) to authenticated;
