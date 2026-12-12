-- Service-only Owner lifecycle operations. Preserve prior events/entitlement identity/trial history.
create function public.jj_owner_lifecycle_dispatch(p_action text,p_body jsonb,p_owner_token text) returns jsonb
language plpgsql security definer set search_path=pg_catalog,public,extensions as $$
declare s public.jj_owner_security%rowtype; d public.jj_license_devices%rowtype; updated public.jj_license_devices%rowtype; reason text; months integer;
begin
 select * into s from public.jj_owner_security where singleton for update;
 if not found or not exists(select 1 from public.jj_owner_sessions where token_hash=encode(extensions.digest(coalesce(p_owner_token,''),'sha256'),'hex') and generation=s.generation and expires_at>now()) then return jsonb_build_object('error','owner.session_required'); end if;
 if p_action not in ('owner-renew','owner-suspend','owner-reactivate') then return jsonb_build_object('error','action.invalid'); end if;
 if jsonb_typeof(p_body) is distinct from 'object' or octet_length(p_body::text)>16384 or coalesce(p_body->>'deviceId','') !~ '^[A-F0-9]{64}$' or coalesce(p_body->>'revision','') !~ '^[0-9]{1,15}$' then return jsonb_build_object('error','request.invalid'); end if;
 reason:=trim(coalesce(p_body->>'reason',''));
 if length(reason) not between 3 and 1000 or reason ~ '[[:cntrl:]]' then return jsonb_build_object('error','audit.reason_required'); end if;
 select * into d from public.jj_license_devices where device_id=p_body->>'deviceId' for update;
 if not found then return jsonb_build_object('error','device.not_registered'); end if;
 if d.revision<>(p_body->>'revision')::bigint then return jsonb_build_object('error','revision.stale'); end if;
 if d.banned then return jsonb_build_object('error','device.banned'); end if;
 if p_action='owner-renew' then
   if coalesce(p_body->>'months','') not in ('1','3','6','12') or d.status not in ('Active','Expired') then return jsonb_build_object('error','renewal.not_permitted'); end if;
   months:=(p_body->>'months')::integer;
   update public.jj_license_devices set plan_id=months||'m',expires_at=((greatest(now(),coalesce(d.expires_at,now())) at time zone 'Asia/Kolkata')+make_interval(months=>months)) at time zone 'Asia/Kolkata',status='Active',revision=revision+1,updated_at=now() where device_id=d.device_id returning * into updated;
 elsif p_action='owner-suspend' then
   if d.status<>'Active' or d.expires_at is null or d.expires_at<=now() then return jsonb_build_object('error','suspension.not_permitted'); end if;
   update public.jj_license_devices set status='Suspended',revision=revision+1,updated_at=now() where device_id=d.device_id returning * into updated;
 else
   if d.status<>'Suspended' or d.expires_at is null or d.expires_at<=now() then return jsonb_build_object('error','reactivation.not_permitted'); end if;
   update public.jj_license_devices set status='Active',revision=revision+1,updated_at=now() where device_id=d.device_id returning * into updated;
 end if;
 insert into public.jj_license_audit(actor,action,device_id,reason,details) values('owner',p_action,d.device_id,reason,jsonb_build_object('previous',to_jsonb(d),'current',to_jsonb(updated),'policy','Renewal extends from later of now/expiry in IST; suspension consumes calendar time, not a pause credit'));
 return jsonb_build_object('accepted',true,'revision',updated.revision,'expiresAt',updated.expires_at);
end $$;
revoke all on function public.jj_owner_lifecycle_dispatch(text,jsonb,text) from public,anon,authenticated;
grant execute on function public.jj_owner_lifecycle_dispatch(text,jsonb,text) to service_role;

-- Append-only against application/service DML, not against a privileged DB administrator/backups.
create function public.jj_refuse_license_audit_mutation() returns trigger language plpgsql set search_path=pg_catalog as $$ begin raise exception 'Licence audit is append-only'; end $$;
revoke all on function public.jj_refuse_license_audit_mutation() from public,anon,authenticated,service_role;
create trigger jj_license_audit_no_edit before update or delete on public.jj_license_audit for each row execute function public.jj_refuse_license_audit_mutation();
create trigger jj_license_audit_no_truncate before truncate on public.jj_license_audit for each statement execute function public.jj_refuse_license_audit_mutation();
revoke update,delete,truncate on public.jj_license_audit from public,anon,authenticated,service_role;
