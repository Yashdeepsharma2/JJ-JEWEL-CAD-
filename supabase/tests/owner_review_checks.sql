-- Service-operator synthetic transaction. Does not exercise password login or prove HTTP/RLS-role execution.
-- Never use real customer IDs; every row/session/key/audit entry below is rolled back.
begin;
do $$
declare
 principal uuid:=gen_random_uuid(); token text:=encode(extensions.gen_random_bytes(32),'hex'); expired text:=encode(extensions.gen_random_bytes(32),'hex');
 generation bigint; dev text; first_dev text; second_dev text; r jsonb; one jsonb; two jsonb; key_id uuid; i integer;
begin
 begin
   update public.jj_plan_definitions set trial_days=null where id='trial-1d';
   raise exception 'Null duration accepted';
 exception when check_violation then null;
 end;
 if has_function_privilege('anon','public.jj_owner_review_dispatch(text,jsonb,text)','EXECUTE') or has_function_privilege('authenticated','public.jj_owner_review_dispatch(text,jsonb,text)','EXECUTE') then raise exception 'Owner review granted to client role'; end if;
 if has_table_privilege('anon','public.jj_plan_definitions','SELECT') or not exists(select 1 from pg_tables where schemaname='public' and tablename='jj_plan_definitions' and rowsecurity) then raise exception 'Plan RLS/grants unsafe'; end if;
 if public.jj_owner_review_dispatch('owner-plans','{}',null)->>'error' is distinct from 'owner.session_required' then raise exception 'Missing Owner session accepted'; end if;
 select s.generation into generation from public.jj_owner_security s where singleton;
 if generation is null then raise exception 'Owner security not provisioned'; end if;
 insert into public.jj_owner_sessions values(encode(extensions.digest(token,'sha256'),'hex'),generation,now()+interval '5 minutes'),(encode(extensions.digest(expired,'sha256'),'hex'),generation,now()-interval '1 second');
 if public.jj_owner_review_dispatch('owner-plans','{}',expired)->>'error' is distinct from 'owner.session_required' then raise exception 'Expired session accepted'; end if;
 if jsonb_array_length(public.jj_owner_review_dispatch('owner-plans','{}',token)->'plans')<>5 then raise exception 'Supported fixed plan catalogue mismatch'; end if;
 insert into public.jj_license_principals values(principal);
 for i in 1..103 loop
   dev:=upper(encode(extensions.digest(principal::text||':'||i::text,'sha256'),'hex'));
   if i=1 then first_dev:=dev; elsif i=2 then second_dev:=dev; end if;
   insert into public.jj_license_devices(device_id,user_id,plan_id,status,expires_at) values(dev,principal,'1m','Active',now()+interval '1 day');
 end loop;
 r:=public.jj_owner_review_dispatch('owner-review',jsonb_build_object('query',principal,'status','Active','offset',0),token);
 if (r->>'total')::int<>103 or jsonb_array_length(r->'devices')<>100 then raise exception 'Filtered first page incorrect'; end if;
 r:=public.jj_owner_review_dispatch('owner-review',jsonb_build_object('query',principal,'status','Active','offset',100),token);
 if jsonb_array_length(r->'devices')<>3 then raise exception 'Second page incorrect'; end if;
 if (public.jj_owner_review_dispatch('owner-review','{"query":"%","status":"All"}',token)->>'total')::int<>0 then raise exception 'Search interpreted wildcard'; end if;
 if public.jj_owner_review_dispatch('owner-review','{"offset":-1}',token)->>'error' is distinct from 'review.filter_invalid' then raise exception 'Negative offset accepted'; end if;
 update public.jj_license_devices set expires_at=now()-interval '1 second' where device_id=first_dev;
 r:=public.jj_owner_review_dispatch('owner-review',jsonb_build_object('query',principal,'status','Expired'),token);
 if (r->>'total')::int<>1 then raise exception 'Effective expiry filter incorrect'; end if;
 r:=public.jj_owner_review_dispatch('owner-device-detail',jsonb_build_object('deviceId',first_dev),token);
 if r::text ~ '(key_hash|secret_hash|hardware_hashes|password_hash|token_hash)' then raise exception 'Review leaked protected verification material'; end if;
 one:=public.jj_machine_owner_dispatch('owner-generate-key','{"months":1,"reason":"Synthetic rollback-only key fixture"}',token);
 two:=public.jj_machine_owner_dispatch('owner-generate-key','{"months":3,"reason":"Synthetic rollback-only key fixture"}',token);
 if coalesce(one->>'activationKey','') !~ '^JJ-[A-F0-9]{48}$' or one->>'activationKey'=two->>'activationKey' then raise exception 'Key format/uniqueness failed'; end if;
 key_id:=(one->>'keyId')::uuid;
 if not exists(select 1 from public.jj_license_keys where id=key_id and key_hash=encode(extensions.digest(one->>'activationKey','sha256'),'hex')) then raise exception 'Key verification hash mismatch'; end if;
 perform public.jj_machine_owner_dispatch('owner-disable-key',jsonb_build_object('keyId',key_id,'reason','Synthetic rollback-only disable fixture'),token);
 r:=public.jj_license_dispatch(principal,'license-activate',jsonb_build_object('deviceId',first_dev,'activationCode',one->>'activationKey'),null);
 if r->>'error' is distinct from 'key.invalid_or_used' then raise exception 'Disabled key activated'; end if;
 r:=public.jj_license_dispatch(principal,'license-activate',jsonb_build_object('deviceId',first_dev,'activationCode',two->>'activationKey'),null);
 if r->'claims'->>'planId' is distinct from '3m' then raise exception 'Valid fixture activation failed'; end if;
 update public.jj_license_devices set status='Expired',expires_at=now()-interval '1 second' where device_id=second_dev;
 r:=public.jj_license_dispatch(principal,'license-activate',jsonb_build_object('deviceId',second_dev,'activationCode',two->>'activationKey'),null);
 if r->>'error' is distinct from 'key.invalid_or_used' then raise exception 'Redeemed key reused'; end if;
 if exists(select 1 from public.jj_license_audit where details->>'keyId' in (one->>'keyId',two->>'keyId') and (details::text like '%'||(one->>'activationKey')||'%' or details::text like '%'||(two->>'activationKey')||'%')) then raise exception 'Plaintext key in audit'; end if;
end $$;
rollback;
