-- Owner explicitly opts to retain the configured password. Do not reset its hash,
-- clear lockout, revoke sessions, or weaken server-side authorization.
do $migration$
declare
 definition text;
 guard text := 'if s.must_change then return jsonb_build_object(''error'',''owner.change_initial_password''); end if;';
begin
 select pg_get_functiondef('public.jj_license_dispatch(uuid,text,jsonb,text)'::regprocedure) into definition;
 if position(guard in definition) > 0 then
   execute replace(definition, guard, '-- Password changes are optional through Owner Settings.');
 end if;
end;
$migration$;
alter table public.jj_owner_security alter column must_change set default false;
update public.jj_owner_security set must_change=false where singleton;
