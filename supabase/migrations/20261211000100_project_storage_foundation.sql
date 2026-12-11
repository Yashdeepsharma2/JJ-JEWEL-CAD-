-- Accountless machine-owned metadata. No customer Auth account or desktop service-role credential.
create table public.jj_projects (
 id uuid primary key,
 principal_id uuid not null references public.jj_license_principals(id),
 name text not null check(length(name) between 1 and 120 and name !~ '[[:cntrl:]]'),
 document_relative_path text not null check(length(document_relative_path) between 5 and 240 and document_relative_path ~ '^[A-Za-z0-9_-][A-Za-z0-9_./ -]*[.]3dm$' and document_relative_path !~ '(^|/)\.\.(/|$)' and document_relative_path !~ '//'),
 revision bigint not null default 1 check(revision > 0),
 archived boolean not null default false,
 created_at timestamptz not null default now(),
 updated_at timestamptz not null default now(),
 unique(id,principal_id)
);
create index jj_projects_owner_updated on public.jj_projects(principal_id,updated_at desc,id);
create table public.jj_project_assets (
 id uuid primary key,
 project_id uuid not null,
 principal_id uuid not null,
 object_path text not null unique check(length(object_path) between 1 and 500),
 sha256 text not null check(sha256 ~ '^[A-F0-9]{64}$'),
 byte_count bigint not null check(byte_count between 1 and 52428800),
 state text not null default 'pending' check(state in ('pending','verified','deletion_requested','deleted')),
 created_at timestamptz not null default now(),
 foreign key(project_id,principal_id) references public.jj_projects(id,principal_id),
 unique(project_id,sha256)
);
create index jj_project_assets_owner_state on public.jj_project_assets(principal_id,project_id,state);
create table public.jj_project_events (
 id bigint generated always as identity primary key,
 principal_id uuid not null references public.jj_license_principals(id),
 project_id uuid not null,
 action text not null check(action in ('created','renamed','archived','unarchived')),
 revision bigint not null,
 occurred_at timestamptz not null default now(),
 foreign key(project_id,principal_id) references public.jj_projects(id,principal_id)
);
create index jj_project_events_owner_time on public.jj_project_events(principal_id,occurred_at desc);
create table public.jj_project_request_limits (
 device_id text primary key references public.jj_machine_credentials(device_id),
 window_started timestamptz not null,
 requests integer not null check(requests between 1 and 61)
);
alter table public.jj_projects enable row level security;
alter table public.jj_project_assets enable row level security;
alter table public.jj_project_events enable row level security;
alter table public.jj_project_request_limits enable row level security;
revoke all on public.jj_projects,public.jj_project_assets,public.jj_project_events,public.jj_project_request_limits from public,anon,authenticated;
revoke all on sequence public.jj_project_events_id_seq from public,anon,authenticated;
-- Private by default. No storage.objects client policy or upload signing endpoint is granted by this migration.
insert into storage.buckets(id,name,public,file_size_limit,allowed_mime_types)
 values('jj-private-projects','jj-private-projects',false,52428800,array['application/octet-stream','application/json','image/png','image/jpeg']);

create function public.jj_project_dispatch(p_action text,p_body jsonb) returns jsonb
language plpgsql security definer set search_path=pg_catalog,public,extensions as $$
declare
 c public.jj_machine_credentials%rowtype;
 d public.jj_license_devices%rowtype;
 p public.jj_projects%rowtype;
 dev text:=p_body->>'deviceId'; secret text:=p_body->>'deviceSecret'; ids jsonb:=p_body->'fingerprints';
 target uuid; expected bigint; hits integer; project_name text; relative_path text;
begin
 if p_action not in ('project-create','project-list','project-get','project-rename','project-archive') then return jsonb_build_object('error','action.invalid'); end if;
 if jsonb_typeof(p_body) is distinct from 'object' or octet_length(p_body::text)>16384 then return jsonb_build_object('error','body.invalid'); end if;
 if coalesce(dev,'') !~ '^[A-F0-9]{64}$' or coalesce(secret,'') !~ '^[A-Za-z0-9+/]{43}=$' or jsonb_typeof(ids) is distinct from 'object' then return jsonb_build_object('error','device.proof_required'); end if;
 if (select count(*) from jsonb_object_keys(ids)) not between 2 and 3 or exists(select 1 from jsonb_each(ids) e where e.key not in ('windows','system','board') or jsonb_typeof(e.value)<>'string' or (ids->>e.key)!~'^[A-F0-9]{64}$') then return jsonb_build_object('error','device.proof_required'); end if;
 select * into c from public.jj_machine_credentials where device_id=dev;
 if c.device_id is null or c.secret_hash is distinct from encode(extensions.digest(secret,'sha256'),'hex') or
    (select count(*) from jsonb_each_text(ids) e where coalesce(c.activation_ids,c.enrollment_ids)->>e.key=e.value)<2 then return jsonb_build_object('error','device.proof_invalid'); end if;
 -- No enrollment, recovery, plan activation or owner-role inference occurs on this metadata API.
 select * into d from public.jj_license_devices where device_id=dev and user_id=c.principal_id;
 if d.device_id is null or d.banned or d.status<>'Active' or d.expires_at is null or d.expires_at<=now() then return jsonb_build_object('error','license.active_required'); end if;
 perform pg_advisory_xact_lock(hashtextextended(c.principal_id::text,76));
 insert into public.jj_project_request_limits(device_id,window_started,requests) values(dev,now(),1)
 on conflict(device_id) do update set
 requests=case when jj_project_request_limits.window_started<now()-interval '1 minute' then 1 else least(jj_project_request_limits.requests+1,61) end,
 window_started=case when jj_project_request_limits.window_started<now()-interval '1 minute' then now() else jj_project_request_limits.window_started end
 returning requests into hits;
 if hits>60 then return jsonb_build_object('error','request.rate_limited'); end if;
 if p_action='project-list' then
   return jsonb_build_object('projects',coalesce((select jsonb_agg(to_jsonb(x)) from
    (select id,name,document_relative_path,revision,archived,created_at,updated_at from public.jj_projects where principal_id=c.principal_id order by updated_at desc,id limit 64) x),'[]'::jsonb));
 end if;
 if coalesce(p_body->>'projectId','') !~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$' then return jsonb_build_object('error','project.id_invalid'); end if;
 target:=(p_body->>'projectId')::uuid;
 if target='00000000-0000-0000-0000-000000000000'::uuid then return jsonb_build_object('error','project.id_invalid'); end if;
 if p_action='project-create' then
   if (select count(*) from public.jj_projects where principal_id=c.principal_id)>=64 then return jsonb_build_object('error','project.quota'); end if;
   project_name:=trim(p_body->>'name'); relative_path:=p_body->>'documentRelativePath';
   if coalesce(length(project_name),0) not between 1 and 120 or project_name ~ '[[:cntrl:]]' or coalesce(length(relative_path),0) not between 5 and 240 or relative_path !~ '^[A-Za-z0-9_-][A-Za-z0-9_./ -]*[.]3dm$' or relative_path ~ '(^|/)\.\.(/|$)' or relative_path ~ '//' then return jsonb_build_object('error','project.metadata_invalid'); end if;
   insert into public.jj_projects(id,principal_id,name,document_relative_path) values(target,c.principal_id,project_name,relative_path) returning * into p;
 else
   select * into p from public.jj_projects where id=target and principal_id=c.principal_id for update;
   if p.id is null then return jsonb_build_object('error','project.not_found'); end if;
   if p_action<>'project-get' then
     if coalesce(p_body->>'expectedRevision','') !~ '^[0-9]{1,15}$' then return jsonb_build_object('error','project.revision_required'); end if;
     expected:=(p_body->>'expectedRevision')::bigint;
     if expected<>p.revision then return jsonb_build_object('error','project.revision_conflict'); end if;
     if p_action='project-rename' then
       project_name:=trim(p_body->>'name');
       if coalesce(length(project_name),0) not between 1 and 120 or project_name ~ '[[:cntrl:]]' then return jsonb_build_object('error','project.name_invalid'); end if;
       update public.jj_projects set name=project_name,revision=revision+1,updated_at=now() where id=target returning * into p;
     elsif p_action='project-archive' then
       if jsonb_typeof(p_body->'archived') is distinct from 'boolean' then return jsonb_build_object('error','project.archive_invalid'); end if;
       update public.jj_projects set archived=(p_body->>'archived')::boolean,revision=revision+1,updated_at=now() where id=target returning * into p;
     end if;
   end if;
 end if;
 if p_action<>'project-get' then
   insert into public.jj_project_events(principal_id,project_id,action,revision) values(c.principal_id,p.id,
    case p_action when 'project-create' then 'created' when 'project-rename' then 'renamed' else case when p.archived then 'archived' else 'unarchived' end end,p.revision);
 end if;
 return jsonb_build_object('project',to_jsonb(p)-'principal_id');
exception when unique_violation then return jsonb_build_object('error','project.conflict');
end $$;
revoke all on function public.jj_project_dispatch(text,jsonb) from public,anon,authenticated;
grant execute on function public.jj_project_dispatch(text,jsonb) to service_role;
