-- Disposable LOCAL fixture only: temporarily replaces local Owner hash inside a rolled-back transaction.
-- Never run this fixture against a deployed project. No actual Owner credential is read or printed.
begin;
do $$
declare initial text:=encode(extensions.gen_random_bytes(24),'hex'); replacement text:=encode(extensions.gen_random_bytes(24),'hex');
 first_token text; next_token text; original_generation bigint; r jsonb; i integer;
begin
 update public.jj_owner_security set password_hash=extensions.crypt(initial,extensions.gen_salt('bf',4)),failures=0,locked_until=null,must_change=false where singleton returning generation into original_generation;
 if original_generation is null then raise exception 'Missing local fixture provisioning'; end if;
 r:=public.jj_machine_owner_dispatch('owner-login',jsonb_build_object('password',initial),null);
 first_token:=r->>'token';
 if first_token is null then raise exception 'Local valid password login failed'; end if;
 r:=public.jj_machine_owner_dispatch('owner-password',jsonb_build_object('password','incorrect-local-fixture','newPassword',replacement),first_token);
 if r->>'error' is distinct from 'owner.denied' then raise exception 'Wrong current password accepted'; end if;
 if not exists(select 1 from public.jj_owner_security where generation=original_generation and extensions.crypt(initial,password_hash)=password_hash) then raise exception 'Denied password change modified credential/generation'; end if;
 r:=public.jj_machine_owner_dispatch('owner-password',jsonb_build_object('password',initial,'newPassword',replacement),first_token);
 if r->>'accepted' is distinct from 'true' then raise exception 'Authorized local password change failed'; end if;
 if public.jj_machine_owner_dispatch('owner-list','{}',first_token)->>'error' is distinct from 'owner.session_required' then raise exception 'Old Owner session survived password change'; end if;
 r:=public.jj_machine_owner_dispatch('owner-login',jsonb_build_object('password',replacement),null); next_token:=r->>'token';
 if next_token is null then raise exception 'Replacement password not usable'; end if;
 r:=public.jj_machine_owner_dispatch('owner-logout','{}',next_token);
 if public.jj_machine_owner_dispatch('owner-list','{}',next_token)->>'error' is distinct from 'owner.session_required' then raise exception 'Logged-out Owner session usable'; end if;
 for i in 1..5 loop perform public.jj_machine_owner_dispatch('owner-login',jsonb_build_object('password','incorrect-local-fixture'),null); end loop;
 if public.jj_machine_owner_dispatch('owner-login',jsonb_build_object('password',replacement),null)->>'error' is distinct from 'owner.rate_limited' then raise exception 'Owner lockout not enforced'; end if;
 if not exists(select 1 from public.jj_owner_security where generation=original_generation+1 and extensions.crypt(replacement,password_hash)=password_hash) then raise exception 'Denied login reset Owner password'; end if;
end $$;
rollback;
