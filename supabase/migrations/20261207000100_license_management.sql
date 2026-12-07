-- Service-role-only licensing RPC. Desktop clients never receive this role.
create extension if not exists pgcrypto with schema extensions;
create table public.jj_owner_security (
 singleton boolean primary key default true check(singleton), password_hash text not null,
 must_change boolean not null default true, failures integer not null default 0,
 locked_until timestamptz, generation bigint not null default 1
);
create table public.jj_owner_sessions (token_hash text primary key, generation bigint not null, expires_at timestamptz not null);
create table public.jj_license_devices (
 device_id text primary key check(length(device_id) between 16 and 160), user_id uuid not null references auth.users(id),
 entitlement_id uuid not null unique default gen_random_uuid(), plan_id text, expires_at timestamptz,
 status text not null default 'Expired' check(status in ('Active','Expired','Revoked','Suspended')),
 banned boolean not null default false, trial_used boolean not null default false,
 revision bigint not null default 1, updated_at timestamptz not null default now()
);
create table public.jj_trial_accounts (user_id uuid primary key references auth.users(id), started_at timestamptz not null default now());
create table public.jj_license_keys (
 id uuid primary key default gen_random_uuid(), key_hash text not null unique, months integer not null check(months in(1,3,6,12)),
 created_at timestamptz not null default now(), redeemed_at timestamptz, redeemed_device text, disabled boolean not null default false
);
create table public.jj_license_audit (
 id bigint generated always as identity primary key, occurred_at timestamptz not null default now(),
 actor text not null, action text not null, device_id text, reason text, details jsonb not null default '{}'
);
alter table public.jj_owner_security enable row level security;
alter table public.jj_owner_sessions enable row level security;
alter table public.jj_license_devices enable row level security;
alter table public.jj_trial_accounts enable row level security;
alter table public.jj_license_keys enable row level security;
alter table public.jj_license_audit enable row level security;
revoke all on public.jj_owner_security, public.jj_owner_sessions, public.jj_license_devices, public.jj_trial_accounts, public.jj_license_keys, public.jj_license_audit from anon, authenticated;

create or replace function public.jj_license_dispatch(p_actor uuid, p_action text, p_body jsonb, p_owner_token text default null)
returns jsonb language plpgsql security definer set search_path = pg_catalog, public, extensions as $$
declare
 s public.jj_owner_security%rowtype; d public.jj_license_devices%rowtype; k public.jj_license_keys%rowtype;
 v_offset integer := greatest(0,least(coalesce((p_body->>'offset')::integer,0),1000000));
 dev text := p_body->>'deviceId'; raw_key text; token text; months integer; reason text; result jsonb;
begin
 if p_action like 'owner-%' then
   select * into s from public.jj_owner_security where singleton for update;
   if not found then return jsonb_build_object('error','owner.not_provisioned'); end if;
   if p_action='owner-login' then
     if s.locked_until > now() then return jsonb_build_object('error','owner.rate_limited'); end if;
     if length(coalesce(p_body->>'password','')) not between 8 and 72 or
        extensions.crypt(p_body->>'password',s.password_hash) is distinct from s.password_hash then
       update public.jj_owner_security set failures=failures+1, locked_until=case when failures+1>=5 then now()+interval '15 minutes' else null end where singleton;
       insert into public.jj_license_audit(actor,action) values('unauthenticated','owner-login-denied');
       return jsonb_build_object('error','owner.denied');
     end if;
     token:=encode(extensions.gen_random_bytes(32),'hex');
     delete from public.jj_owner_sessions where expires_at<=now();
     insert into public.jj_owner_sessions values(encode(extensions.digest(token,'sha256'),'hex'),s.generation,now()+interval '15 minutes');
     update public.jj_owner_security set failures=0,locked_until=null where singleton;
     insert into public.jj_license_audit(actor,action) values('owner','owner-login');
     return jsonb_build_object('token',token,'mustChangePassword',s.must_change,'expiresAt',now()+interval '15 minutes');
   end if;
   if not exists(select 1 from public.jj_owner_sessions where token_hash=encode(extensions.digest(coalesce(p_owner_token,''),'sha256'),'hex') and generation=s.generation and expires_at>now()) then
     return jsonb_build_object('error','owner.session_required');
   end if;
   if p_action='owner-logout' then
     delete from public.jj_owner_sessions where token_hash=encode(extensions.digest(p_owner_token,'sha256'),'hex');
     return jsonb_build_object('accepted',true);
   end if;
   if p_action='owner-password' then
     if length(coalesce(p_body->>'newPassword','')) not between 12 and 72 or octet_length(p_body->>'newPassword')>72 or p_body->>'newPassword'=p_body->>'password' then return jsonb_build_object('error','password.minimum_12'); end if;
     if extensions.crypt(coalesce(p_body->>'password',''),s.password_hash) is distinct from s.password_hash then return jsonb_build_object('error','owner.denied'); end if;
     update public.jj_owner_security set password_hash=extensions.crypt(p_body->>'newPassword',extensions.gen_salt('bf',12)), must_change=false,generation=generation+1 where singleton;
     delete from public.jj_owner_sessions;
     insert into public.jj_license_audit(actor,action) values('owner',p_action);
     return jsonb_build_object('accepted',true,'signInAgain',true);
   end if;
   if s.must_change then return jsonb_build_object('error','owner.change_initial_password'); end if;
   if p_action='owner-list' then
     return jsonb_build_object('devices',coalesce((select jsonb_agg(to_jsonb(x)) from(select device_id,user_id,entitlement_id,plan_id,expires_at,case when status='Active' and expires_at<=now() then 'Expired' else status end as status,banned,trial_used,revision,updated_at from public.jj_license_devices order by updated_at desc,device_id limit 100 offset v_offset)x),'[]'::jsonb),
       'keys',coalesce((select jsonb_agg(to_jsonb(x)) from(select id,jj_license_keys.months,created_at,redeemed_at,redeemed_device,disabled from public.jj_license_keys order by created_at desc,id limit 100 offset v_offset)x),'[]'::jsonb),
       'audit',coalesce((select jsonb_agg(to_jsonb(x)) from(select * from public.jj_license_audit order by id desc limit 100)x),'[]'::jsonb));
   end if;
   reason:=trim(coalesce(p_body->>'reason',''));
   if length(reason) not between 3 and 1000 then return jsonb_build_object('error','audit.reason_required'); end if;
   if p_action='owner-generate-key' then
     months:=(p_body->>'months')::integer;
     if months is null or months not in(1,3,6,12) then return jsonb_build_object('error','plan.invalid'); end if;
     raw_key:='JJ-'||upper(encode(extensions.gen_random_bytes(24),'hex'));
     insert into public.jj_license_keys(key_hash,months) values(encode(extensions.digest(raw_key,'sha256'),'hex'),months) returning * into k;
     insert into public.jj_license_audit(actor,action,reason,details) values('owner',p_action,reason,jsonb_build_object('keyId',k.id,'months',months));
     return jsonb_build_object('activationKey',raw_key,'keyId',k.id,'months',months);
   end if;
   if p_action='owner-disable-key' then
     update public.jj_license_keys set disabled=true where id=(p_body->>'keyId')::uuid and redeemed_at is null;
     if not found then return jsonb_build_object('error','key.not_available'); end if;
     insert into public.jj_license_audit(actor,action,reason,details) values('owner',p_action,reason,jsonb_build_object('keyId',p_body->>'keyId'));
     return jsonb_build_object('accepted',true);
   end if;
   select * into d from public.jj_license_devices where device_id=dev for update;
   if not found then return jsonb_build_object('error','device.not_registered'); end if;
   if d.revision is distinct from (p_body->>'revision')::bigint then return jsonb_build_object('error','revision.stale'); end if;
   if p_action='owner-grant' then
     months:=(p_body->>'months')::integer;
     if months is null or months not in(1,3,6,12) or d.banned then return jsonb_build_object('error','plan.invalid_or_banned'); end if;
     update public.jj_license_devices set plan_id=months||'m',expires_at=now()+make_interval(months=>months),status='Active' where device_id=dev;
   elsif p_action='owner-edit-expiry' then
     if p_body->>'expiresAt' is null or (p_body->>'expiresAt')::timestamptz<=now() or d.banned then return jsonb_build_object('error','expiry.invalid'); end if;
     update public.jj_license_devices set expires_at=(p_body->>'expiresAt')::timestamptz where device_id=dev;
   elsif p_action='owner-remove' then
     update public.jj_license_devices set status='Revoked',expires_at=now() where device_id=dev;
   elsif p_action='owner-ban' then
     update public.jj_license_devices set banned=true,status='Suspended' where device_id=dev;
   elsif p_action='owner-unban' then
     -- Unban does not reactivate a plan; an explicit grant is required.
     update public.jj_license_devices set banned=false,status='Revoked' where device_id=dev;
   else return jsonb_build_object('error','action.invalid'); end if;
   update public.jj_license_devices set revision=revision+1,updated_at=now() where device_id=dev;
   insert into public.jj_license_audit(actor,action,device_id,reason,details) values('owner',p_action,dev,reason,jsonb_build_object('previous',to_jsonb(d)));
   return jsonb_build_object('accepted',true);
 end if;
 if p_actor is null then return jsonb_build_object('error','auth.required'); end if;
 if length(coalesce(dev,'')) not between 16 and 160 then return jsonb_build_object('error','device.invalid'); end if;
 -- Lock even new device/account requests, in a consistent order, before inserting.
 perform pg_advisory_xact_lock(hashtextextended(p_actor::text,1));
 perform pg_advisory_xact_lock(hashtextextended(dev,2));
 insert into public.jj_license_devices(device_id,user_id) values(dev,p_actor) on conflict do nothing;
 select * into d from public.jj_license_devices where device_id=dev for update;
 if d.user_id<>p_actor then return jsonb_build_object('error','device.bound_to_other_account'); end if;
 if d.banned then return jsonb_build_object('error','device.banned'); end if;
 if p_action='license-trial' then
   if d.trial_used or exists(select 1 from public.jj_trial_accounts where user_id=p_actor) or exists(select 1 from public.jj_license_devices where user_id=p_actor and plan_id is not null) then return jsonb_build_object('error','trial.already_used'); end if;
   insert into public.jj_trial_accounts(user_id) values(p_actor);
   update public.jj_license_devices set trial_used=true,plan_id='trial-1d',status='Active',expires_at=now()+interval '1 day',revision=revision+1,updated_at=now() where device_id=dev;
 elsif p_action='license-activate' then
   if d.status='Active' and d.expires_at>now() then return jsonb_build_object('error','plan.already_active'); end if;
   raw_key:=upper(trim(coalesce(p_body->>'activationCode','')));
   if length(raw_key)<>51 then return jsonb_build_object('error','key.invalid'); end if;
   select * into k from public.jj_license_keys where key_hash=encode(extensions.digest(raw_key,'sha256'),'hex') for update;
   if not found or k.disabled or k.redeemed_at is not null then return jsonb_build_object('error','key.invalid_or_used'); end if;
   update public.jj_license_keys set redeemed_at=now(),redeemed_device=dev where id=k.id;
   update public.jj_license_devices set plan_id=k.months||'m',status='Active',expires_at=now()+make_interval(months=>k.months),revision=revision+1,updated_at=now() where device_id=dev;
 elsif p_action<>'license-status' then return jsonb_build_object('error','action.invalid'); end if;
 if p_action<>'license-status' then insert into public.jj_license_audit(actor,action,device_id) values(p_actor::text,p_action,dev); end if;
 select * into d from public.jj_license_devices where device_id=dev;
 if d.status<>'Active' or d.expires_at<=now() or d.expires_at is null then return jsonb_build_object('signedPayload',null,'status',d.status); end if;
 result:=jsonb_build_object('entitlementId',d.entitlement_id,'userId',d.user_id,'deviceId',d.device_id,'planId',d.plan_id,'status','Active','issuedAt',now(),'expiresAt',d.expires_at,'keyId','jj-license-2026-01','verificationExpiresAt',least(d.expires_at,now()+interval '60 seconds'));
 return jsonb_build_object('claims',result);
end;
$$;
revoke all on function public.jj_license_dispatch(uuid,text,jsonb,text) from public,anon,authenticated;
grant execute on function public.jj_license_dispatch(uuid,text,jsonb,text) to service_role;

create index jj_license_devices_recent on public.jj_license_devices(updated_at desc,device_id);
create index jj_license_keys_recent on public.jj_license_keys(created_at desc,id);
