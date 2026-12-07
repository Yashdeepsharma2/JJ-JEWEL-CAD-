-- Preserve legacy principal IDs without creating Supabase Auth accounts for machines.
create table public.jj_license_principals(id uuid primary key);
insert into public.jj_license_principals select user_id from public.jj_license_devices union select user_id from public.jj_trial_accounts;
alter table public.jj_license_principals enable row level security;
revoke all on public.jj_license_principals from public,anon,authenticated;
alter table public.jj_license_devices drop constraint jj_license_devices_user_id_fkey;
alter table public.jj_trial_accounts drop constraint jj_trial_accounts_user_id_fkey;
alter table public.jj_license_devices add foreign key(user_id) references public.jj_license_principals(id);
alter table public.jj_trial_accounts add foreign key(user_id) references public.jj_license_principals(id);
create table public.jj_machine_credentials(
 device_id text primary key, principal_id uuid not null unique references public.jj_license_principals(id),
 secret_hash text, recover_until timestamptz, rebind_until timestamptz, enrollment_ids jsonb not null, activation_ids jsonb,
 created_at timestamptz not null default now()
);
alter table public.jj_machine_credentials enable row level security;
revoke all on public.jj_machine_credentials from public,anon,authenticated;
create unique index jj_machine_pair_ws on public.jj_machine_credentials((coalesce(activation_ids,enrollment_ids)->>'windows'),(coalesce(activation_ids,enrollment_ids)->>'system')) where coalesce(activation_ids,enrollment_ids) ? 'windows' and coalesce(activation_ids,enrollment_ids) ? 'system';
create unique index jj_machine_pair_wb on public.jj_machine_credentials((coalesce(activation_ids,enrollment_ids)->>'windows'),(coalesce(activation_ids,enrollment_ids)->>'board')) where coalesce(activation_ids,enrollment_ids) ? 'windows' and coalesce(activation_ids,enrollment_ids) ? 'board';
create unique index jj_machine_pair_sb on public.jj_machine_credentials((coalesce(activation_ids,enrollment_ids)->>'system'),(coalesce(activation_ids,enrollment_ids)->>'board')) where coalesce(activation_ids,enrollment_ids) ? 'system' and coalesce(activation_ids,enrollment_ids) ? 'board';

create function public.jj_machine_license_dispatch(p_action text,p_body jsonb) returns jsonb
language plpgsql security definer set search_path=pg_catalog,public,extensions as $$
declare c public.jj_machine_credentials%rowtype; ids jsonb:=p_body->'fingerprints'; dev text:=p_body->>'deviceId'; secret text:=p_body->>'deviceSecret'; principal uuid; result jsonb; matched integer;
begin
 if p_action not in('license-status','license-trial','license-activate') then return jsonb_build_object('error','action.invalid'); end if;
 if coalesce(dev,'')!~'^[A-F0-9]{64}$' or coalesce(secret,'')!~'^[A-Za-z0-9+/]{43}=$' then return jsonb_build_object('error','device.proof_required'); end if;
 if ids is null or jsonb_typeof(ids)<>'object' then return jsonb_build_object('error','hardware.identifiers_required'); end if;
 if (select count(*) from jsonb_object_keys(ids)) not between 2 and 3 or exists(select 1 from jsonb_each(ids) e where e.key not in('windows','system','board') or jsonb_typeof(e.value)<>'string' or (ids->>e.key)!~'^[A-F0-9]{64}$') then return jsonb_build_object('error','hardware.identifiers_required'); end if;
 perform pg_advisory_xact_lock(hashtextextended(dev,3));
 select * into c from public.jj_machine_credentials where device_id=dev for update;
 if c.device_id is null then
   select count(*) into matched from public.jj_machine_credentials x where (select count(*) from jsonb_each_text(ids) e where coalesce(x.activation_ids,x.enrollment_ids)->>e.key=e.value)>=2;
   if matched>1 then return jsonb_build_object('error','hardware.ambiguous_owner_recovery_required'); end if;
   if matched=1 then
     select * into c from public.jj_machine_credentials x where (select count(*) from jsonb_each_text(ids) e where coalesce(x.activation_ids,x.enrollment_ids)->>e.key=e.value)>=2 for update;
     if c.secret_hash is not null or coalesce(c.recover_until<=now(),true) then return jsonb_build_object('error','hardware.already_registered'); end if;
     dev:=c.device_id;
     p_body:=jsonb_set(p_body,'{deviceId}',to_jsonb(dev));
   end if;
 end if;
 if c.device_id is null then
   if exists(select 1 from public.jj_license_devices where device_id=dev) then return jsonb_build_object('error','device.owner_recovery_required'); end if;
   if exists(select 1 from public.jj_machine_credentials x where (select count(*) from jsonb_each_text(ids) e where coalesce(x.activation_ids,x.enrollment_ids)->>e.key=e.value)>=2) then return jsonb_build_object('error','hardware.already_registered'); end if;
   principal:=gen_random_uuid();
   insert into public.jj_license_principals values(principal);
   insert into public.jj_machine_credentials(device_id,principal_id,secret_hash,enrollment_ids) values(dev,principal,encode(extensions.digest(secret,'sha256'),'hex'),ids) returning * into c;
 else
   select count(*) into matched from jsonb_each_text(ids) e where coalesce(c.activation_ids,c.enrollment_ids)->>e.key=e.value;
   if matched<2 then
     if c.rebind_until>now() and c.secret_hash=encode(extensions.digest(secret,'sha256'),'hex') then
       update public.jj_machine_credentials set enrollment_ids=ids,activation_ids=case when activation_ids is null then null else ids end,rebind_until=null where device_id=dev;
       update public.jj_license_devices set revision=revision+1,updated_at=now() where device_id=dev;
       insert into public.jj_license_audit(actor,action,device_id) values(c.principal_id::text,'hardware-rebound-with-device-proof',dev);
     else return jsonb_build_object('error','hardware.mismatch_owner_recovery_required'); end if;
   end if;
   if c.secret_hash is null then
     if coalesce(c.recover_until<=now(),true) then return jsonb_build_object('error','device.recovery_window_expired'); end if;
     -- Only an explicitly audited, time-limited Owner recovery can clear this hash.
     update public.jj_machine_credentials set secret_hash=encode(extensions.digest(secret,'sha256'),'hex'),recover_until=null where device_id=dev;
     insert into public.jj_license_audit(actor,action,device_id) values(c.principal_id::text,'device-proof-recovered',dev);
   elsif c.secret_hash<>encode(extensions.digest(secret,'sha256'),'hex') then return jsonb_build_object('error','device.proof_invalid_owner_recovery_required'); end if;
 end if;
 result:=public.jj_license_dispatch(c.principal_id,p_action,p_body);
 if result ? 'claims' and c.activation_ids is null then update public.jj_machine_credentials set activation_ids=ids where device_id=dev; end if;
 return result || jsonb_build_object('machineId',dev);
end $$;
revoke all on function public.jj_machine_license_dispatch(text,jsonb) from public,anon,authenticated;
grant execute on function public.jj_machine_license_dispatch(text,jsonb) to service_role;

-- Existing Owner authorization remains unchanged. A helper wrapper adds explicit recovery and read-only hashes.
create function public.jj_machine_owner_dispatch(p_action text,p_body jsonb,p_owner_token text) returns jsonb
language plpgsql security definer set search_path=pg_catalog,public,extensions as $$
declare result jsonb; row_data public.jj_license_devices%rowtype;
begin
 if p_action in('owner-recover-device','owner-allow-hardware-update') then
   result:=public.jj_license_dispatch(null,'owner-list','{}',p_owner_token);
   if result ? 'error' then return result; end if;
   if length(trim(coalesce(p_body->>'reason',''))) not between 3 and 1000 then return jsonb_build_object('error','audit.reason_required'); end if;
   perform 1 from public.jj_machine_credentials where device_id=p_body->>'deviceId' for update;
   if not found then return jsonb_build_object('error','device.legacy_migration_required'); end if;
   select * into row_data from public.jj_license_devices where device_id=p_body->>'deviceId' for update;
   if not found or row_data.revision is distinct from (p_body->>'revision')::bigint then return jsonb_build_object('error','revision.stale'); end if;
   if not exists(select 1 from public.jj_machine_credentials where device_id=row_data.device_id) then return jsonb_build_object('error','device.legacy_migration_required'); end if;
   if p_action='owner-recover-device' then
     update public.jj_machine_credentials set secret_hash=null,recover_until=now()+interval '15 minutes' where device_id=row_data.device_id;
   else
     update public.jj_machine_credentials set rebind_until=now()+interval '15 minutes' where device_id=row_data.device_id;
   end if;
   update public.jj_license_devices set revision=revision+1,updated_at=now() where device_id=row_data.device_id;
   insert into public.jj_license_audit(actor,action,device_id,reason) values('owner',p_action,row_data.device_id,p_body->>'reason');
   return jsonb_build_object('accepted',true);
 end if;
 result:=public.jj_license_dispatch(null,p_action,p_body,p_owner_token);
 if p_action='owner-list' and not(result ? 'error') then
   result:=jsonb_set(result,'{devices}',coalesce((select jsonb_agg(d.value || jsonb_build_object('hardware_hashes',coalesce(c.activation_ids,c.enrollment_ids))) from jsonb_array_elements(result->'devices') d left join public.jj_machine_credentials c on c.device_id=d.value->>'device_id'),'[]'::jsonb));
 end if;
 return result;
end $$;
revoke all on function public.jj_machine_owner_dispatch(text,jsonb,text) from public,anon,authenticated;
grant execute on function public.jj_machine_owner_dispatch(text,jsonb,text) to service_role;

-- Calendar-month entitlement calculations use IST boundaries; timestamps remain unambiguous UTC instants.
do $$ declare definition text; begin
 select pg_get_functiondef('public.jj_license_dispatch(uuid,text,jsonb,text)'::regprocedure) into definition;
 definition:=replace(definition,'now()+make_interval(months=>months)', '((now() at time zone ''Asia/Kolkata'')+make_interval(months=>months)) at time zone ''Asia/Kolkata''');
 definition:=replace(definition,'now()+make_interval(months=>k.months)', '((now() at time zone ''Asia/Kolkata'')+make_interval(months=>k.months)) at time zone ''Asia/Kolkata''');
 execute definition;
end $$;

alter function public.jj_license_dispatch(uuid,text,jsonb,text) set timezone='Asia/Kolkata';
