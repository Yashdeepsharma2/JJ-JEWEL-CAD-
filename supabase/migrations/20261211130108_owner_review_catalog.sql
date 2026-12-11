-- Fixed supported offers only. No customer account, mutable feature grants, price or billing invented.
create table public.jj_plan_definitions (
 id text primary key check(id in ('trial-1d','1m','3m','6m','12m')),
 calendar_months integer check(calendar_months in (1,3,6,12)),
 trial_days integer check(trial_days=1),
 version integer not null default 1 check(version>0),
 retired boolean not null default false,
 check((id='trial-1d' and calendar_months is null and trial_days=1) or
       (id<>'trial-1d' and trial_days is null and calendar_months is not null and id=calendar_months||'m'))
);
insert into public.jj_plan_definitions(id,calendar_months,trial_days) values
 ('trial-1d',null,1),('1m',1,null),('3m',3,null),('6m',6,null),('12m',12,null);
alter table public.jj_plan_definitions enable row level security;
revoke all on public.jj_plan_definitions from public,anon,authenticated;
create index jj_license_audit_device_recent on public.jj_license_audit(device_id,id desc);

create function public.jj_owner_review_dispatch(p_action text,p_body jsonb,p_owner_token text) returns jsonb
language plpgsql security definer set search_path=pg_catalog,public,extensions as $$
declare s public.jj_owner_security%rowtype; q text; filter_status text; off integer; dev text; result jsonb; total bigint;
begin
 -- Match existing Owner mutation lock order; no delegation via an expensive unfiltered list.
 select * into s from public.jj_owner_security where singleton for update;
 if not found then return jsonb_build_object('error','owner.not_provisioned'); end if;
 if not exists(select 1 from public.jj_owner_sessions where token_hash=encode(extensions.digest(coalesce(p_owner_token,''),'sha256'),'hex') and generation=s.generation and expires_at>now()) then return jsonb_build_object('error','owner.session_required'); end if;
 if p_action not in ('owner-review','owner-device-detail','owner-plans') then return jsonb_build_object('error','action.invalid'); end if;
 if jsonb_typeof(p_body) is distinct from 'object' or octet_length(p_body::text)>16384 then return jsonb_build_object('error','body.invalid'); end if;
 if p_action='owner-plans' then
   return jsonb_build_object('plans',(select jsonb_agg(to_jsonb(x) order by coalesce(x.calendar_months,0)) from public.jj_plan_definitions x),'policy',jsonb_build_object('timezone','Asia/Kolkata','renewal','Explicit replacement grant; not automatic billing','featureChangesEnabled',false));
 end if;
 if p_action='owner-device-detail' then
   dev:=p_body->>'deviceId';
   if coalesce(dev,'') !~ '^[A-F0-9]{64}$' then return jsonb_build_object('error','device.invalid'); end if;
   select to_jsonb(x) into result from (select device_id,user_id,plan_id,status,expires_at,banned,trial_used,revision,updated_at from public.jj_license_devices where device_id=dev) x;
   if result is null then return jsonb_build_object('error','device.not_registered'); end if;
   -- No raw/hashed hardware, device secrets, session hashes, key hashes or full previous-row payloads in review exports.
   return jsonb_build_object('device',result,'activity',coalesce((select jsonb_agg(to_jsonb(x)) from
    (select id,occurred_at,action,reason,details->>'keyId' as key_id,details->>'months' as months from public.jj_license_audit where device_id=dev order by id desc limit 100) x),'[]'::jsonb));
 end if;
 q:=trim(coalesce(p_body->>'query','')); filter_status:=coalesce(p_body->>'status','All');
 if length(q)>120 or q ~ '[[:cntrl:]]' or filter_status not in ('All','Active','Expired','Revoked','Suspended','Banned') or coalesce(p_body->>'offset','0') !~ '^[0-9]{1,7}$' then return jsonb_build_object('error','review.filter_invalid'); end if;
 off:=coalesce((p_body->>'offset')::integer,0);
 if off>1000000 then return jsonb_build_object('error','review.offset_invalid'); end if;
 -- Literal substring, never SQL/LIKE syntax; expiry is computed at query time rather than stale stored status.
 with rows as (select device_id,user_id,plan_id,expires_at,case when status='Active' and expires_at<=now() then 'Expired' else status end as status,banned,trial_used,revision,updated_at from public.jj_license_devices),
 filtered as (select * from rows where (q='' or position(lower(q) in lower(device_id||' '||user_id::text||' '||coalesce(plan_id,'')))>0) and
 (filter_status='All' or (filter_status='Banned' and banned) or (filter_status<>'Banned' and status=filter_status and not banned)))
 select count(*) into total from filtered;
 with rows as (select device_id,user_id,plan_id,expires_at,case when status='Active' and expires_at<=now() then 'Expired' else status end as status,banned,trial_used,revision,updated_at from public.jj_license_devices),
 filtered as (select * from rows where (q='' or position(lower(q) in lower(device_id||' '||user_id::text||' '||coalesce(plan_id,'')))>0) and
 (filter_status='All' or (filter_status='Banned' and banned) or (filter_status<>'Banned' and status=filter_status and not banned)))
 select coalesce(jsonb_agg(to_jsonb(x)),'[]'::jsonb) into result from (select * from filtered order by updated_at desc,device_id limit 100 offset off) x;
 return jsonb_build_object('devices',result,'total',total,'offset',off,'pageSize',100,'observedAt',now());
end $$;
revoke all on function public.jj_owner_review_dispatch(text,jsonb,text) from public,anon,authenticated;
grant execute on function public.jj_owner_review_dispatch(text,jsonb,text) to service_role;
