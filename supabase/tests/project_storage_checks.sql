-- Synthetic fixtures exist only inside this rolled-back transaction. Never replace IDs with customer data.
begin;
do $$
declare
 a uuid:=gen_random_uuid(); b uuid:=gen_random_uuid(); project uuid:=gen_random_uuid();
 da text:=upper(encode(extensions.digest(a::text,'sha256'),'hex')); db text:=upper(encode(extensions.digest(b::text,'sha256'),'hex'));
 sa text:=encode(extensions.gen_random_bytes(32),'base64'); sb text:=encode(extensions.gen_random_bytes(32),'base64');
 ids_a jsonb:=jsonb_build_object('windows',upper(encode(extensions.digest(a::text||'windows','sha256'),'hex')),'board',upper(encode(extensions.digest(a::text||'board','sha256'),'hex')));
 ids_b jsonb:=jsonb_build_object('windows',upper(encode(extensions.digest(b::text||'windows','sha256'),'hex')),'board',upper(encode(extensions.digest(b::text||'board','sha256'),'hex')));
 pa jsonb; pb jsonb; r jsonb; i integer;
begin
 if has_function_privilege('anon','public.jj_project_dispatch(text,jsonb)','EXECUTE') or has_function_privilege('authenticated','public.jj_project_dispatch(text,jsonb)','EXECUTE') then raise exception 'Client can invoke privileged project RPC'; end if;
 if has_table_privilege('anon','public.jj_projects','SELECT') or has_table_privilege('authenticated','public.jj_project_assets','INSERT') then raise exception 'Client has direct project table access'; end if;
 if exists(select 1 from pg_tables where schemaname='public' and tablename in ('jj_projects','jj_project_assets','jj_project_events','jj_project_request_limits') and not rowsecurity) then raise exception 'RLS disabled'; end if;
 if not exists(select 1 from storage.buckets where id='jj-private-projects' and not public and file_size_limit=52428800) then raise exception 'Private bucket limit missing'; end if;
 if public.jj_project_dispatch('project-list','{}')->>'error'is distinct from 'device.proof_required' then raise exception 'Missing proof accepted'; end if;
 insert into public.jj_license_principals values(a),(b);
 insert into public.jj_machine_credentials(device_id,principal_id,secret_hash,enrollment_ids) values(da,a,encode(extensions.digest(sa,'sha256'),'hex'),ids_a),(db,b,encode(extensions.digest(sb,'sha256'),'hex'),ids_b);
 insert into public.jj_license_devices(device_id,user_id,status,expires_at) values(da,a,'Active',now()+interval '1 day'),(db,b,'Active',now()+interval '1 day');
 pa:=jsonb_build_object('deviceId',da,'deviceSecret',sa,'fingerprints',ids_a);
 pb:=jsonb_build_object('deviceId',db,'deviceSecret',sb,'fingerprints',ids_b);
 if public.jj_project_dispatch('project-list',pa||jsonb_build_object('deviceSecret',sb))->>'error'is distinct from 'device.proof_invalid' then raise exception 'Wrong proof accepted'; end if;
 r:=public.jj_project_dispatch('project-create',pa||jsonb_build_object('projectId',project,'name','Synthetic project','documentRelativePath','model.3dm'));
 if r->'project'->>'revision'is distinct from '1' or coalesce(r->'project' ? 'principal_id',false) then raise exception 'Project creation/projection failed'; end if;
 if public.jj_project_dispatch('project-get',pb||jsonb_build_object('projectId',project))->>'error'is distinct from 'project.not_found' then raise exception 'Cross-machine access accepted'; end if;
 r:=public.jj_project_dispatch('project-rename',pa||jsonb_build_object('projectId',project,'expectedRevision',1,'name','Renamed fixture'));
 if r->'project'->>'revision'is distinct from '2' then raise exception 'Revision did not advance'; end if;
 if public.jj_project_dispatch('project-rename',pa||jsonb_build_object('projectId',project,'expectedRevision',1,'name','Stale overwrite'))->>'error'is distinct from 'project.revision_conflict' then raise exception 'Stale overwrite accepted'; end if;
 begin
  insert into public.jj_project_assets(id,project_id,principal_id,object_path,sha256,byte_count) values(gen_random_uuid(),project,b,'synthetic/never-uploaded',repeat('A',64),1);
  raise exception 'Cross-owner asset FK accepted';
 exception when foreign_key_violation then null;
 end;
 update public.jj_license_devices set banned=true where device_id=da;
 if public.jj_project_dispatch('project-list',pa)->>'error'is distinct from 'license.active_required' then raise exception 'Banned machine accepted'; end if;
 update public.jj_license_devices set banned=false,expires_at=now()-interval '1 second' where device_id=da;
 if public.jj_project_dispatch('project-list',pa)->>'error'is distinct from 'license.active_required' then raise exception 'Expired plan accepted'; end if;
 update public.jj_license_devices set expires_at=now()+interval '1 day' where device_id=da;
 for i in 1..61 loop r:=public.jj_project_dispatch('project-list',pa); end loop;
 if r->>'error'is distinct from 'request.rate_limited' then raise exception 'Request budget not enforced'; end if;
 if (select count(*) from public.jj_project_events where principal_id=a)<>2 then raise exception 'Unexpected project audit history'; end if;
end $$;
rollback;
