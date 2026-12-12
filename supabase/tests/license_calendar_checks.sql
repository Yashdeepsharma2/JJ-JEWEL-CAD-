-- Explicit synthetic future-date fixtures; every inserted row/event is rolled back. No customer dates.
begin;
do $$
declare principal uuid:=gen_random_uuid(); dev text; token text:=encode(extensions.gen_random_bytes(32),'hex'); gen bigint;
 fixture record; revision bigint:=1; entitlement uuid; r jsonb; accepted_expiry timestamptz;
begin
 dev:=upper(encode(extensions.digest(principal::text,'sha256'),'hex'));
 select generation into gen from public.jj_owner_security where singleton;
 if gen is null then raise exception 'Missing Owner fixture provisioning'; end if;
 insert into public.jj_owner_sessions values(encode(extensions.digest(token,'sha256'),'hex'),gen,now()+interval '5 minutes');
 insert into public.jj_license_principals values(principal);
 insert into public.jj_license_devices(device_id,user_id,plan_id,status,expires_at,trial_used) values(dev,principal,'1m','Active','3000-01-31 12:30:00+05:30',true) returning entitlement_id into entitlement;
 for fixture in select * from (values
   ('3000-01-31 12:30:00+05:30'::timestamptz,1,'3000-02-28 12:30:00+05:30'::timestamptz),
   ('3004-01-31 12:30:00+05:30'::timestamptz,1,'3004-02-29 12:30:00+05:30'::timestamptz),
   ('3004-02-29 12:30:00+05:30'::timestamptz,12,'3005-02-28 12:30:00+05:30'::timestamptz),
   ('3000-01-31 12:30:00+05:30'::timestamptz,3,'3000-04-30 12:30:00+05:30'::timestamptz),
   ('3000-01-31 12:30:00+05:30'::timestamptz,6,'3000-07-31 12:30:00+05:30'::timestamptz)
 ) as cases(previous_expiry,months,expected_expiry) loop
   update public.jj_license_devices set expires_at=fixture.previous_expiry,status='Active' where device_id=dev;
   r:=public.jj_owner_lifecycle_dispatch('owner-renew',jsonb_build_object('deviceId',dev,'revision',revision,'months',fixture.months,'reason','Synthetic calendar boundary'),token);
   if r->>'accepted' is distinct from 'true' or (r->>'expiresAt')::timestamptz<>fixture.expected_expiry then raise exception 'IST calendar month boundary mismatch'; end if;
   revision:=revision+1;
   if not exists(select 1 from public.jj_license_devices where device_id=dev and entitlement_id=entitlement and trial_used) then raise exception 'Calendar renewal changed identity/trial history'; end if;
 end loop;
 update public.jj_license_devices set expires_at=now()-interval '2 days',status='Expired' where device_id=dev;
 r:=public.jj_owner_lifecycle_dispatch('owner-renew',jsonb_build_object('deviceId',dev,'revision',revision,'months',1,'reason','Synthetic expired renewal'),token);
 accepted_expiry:=((now() at time zone 'Asia/Kolkata')+interval '1 month') at time zone 'Asia/Kolkata';
 if r->>'accepted' is distinct from 'true' or (r->>'expiresAt')::timestamptz<>accepted_expiry then raise exception 'Expired renewal did not start from current transaction time'; end if;
 revision:=revision+1;
 if public.jj_owner_lifecycle_dispatch('owner-renew',jsonb_build_object('deviceId',dev,'revision',revision,'months',2,'reason','Synthetic invalid duration'),token)->>'error' is distinct from 'renewal.not_permitted' then raise exception 'Unsupported calendar duration accepted'; end if;
 if (select count(*) from public.jj_license_audit where device_id=dev)<>6 then raise exception 'Calendar fixture audit incomplete or invalid mutation audited as accepted'; end if;
end $$;
rollback;
