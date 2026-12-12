#!/usr/bin/env bash
# Destructive ONLY to the acknowledged disposable CLI project on this machine.
# No project link, deployment, production URL/password or remote database argument is supported.
set -euo pipefail
stage='prerequisites'
trap 'echo "::error title=Disposable local contract failure::Stage: $stage; line: $LINENO. No production fallback. Raw credentials/output suppressed."' ERR
cd "$(dirname "$0")/../.."
[[ "${JJ_LOCAL_BACKEND_DISPOSABLE:-}" == 1 ]] || { echo 'Refused: acknowledge disposable local database reset with JJ_LOCAL_BACKEND_DISPOSABLE=1'; exit 1; }
[[ ! -f supabase/.temp/project-ref ]] || { echo 'Refused: linked project metadata is present; use a clean disposable checkout.'; exit 1; }
for tool in supabase docker psql node; do command -v "$tool" >/dev/null || { echo "Missing local test prerequisite: $tool"; exit 1; }; done
[[ "$(supabase --version)" == '2.67.1' ]] || { echo 'Use reviewed Supabase CLI 2.67.1 for this fixture lane.'; exit 1; }
private=$(mktemp -d)
chmod 700 "$private"
trap 'rm -rf "$private"' EXIT
# CLI status/start can print ephemeral service tokens; never forward their output or upload logs.
stage='local-stack-start'
echo 'Starting disposable local stack (private startup output suppressed).'
if ! supabase start --exclude studio,imgproxy,edge-runtime,logflare,vector,supavisor,realtime >"$private/start.log" 2>&1; then
  echo 'Local stack startup failed; no production fallback. Private CLI output intentionally not uploaded.'; exit 1
fi
stage='clean-migration-bootstrap'
echo 'Local services started; bootstrapping all migrations from an empty local database.'
if ! supabase db reset --local --no-seed >"$private/reset.log" 2>&1; then
  # Migration errors contain source SQL, not customer data; return only error-category lines.
  grep -E 'ERROR:|SQLSTATE|failed to' "$private/reset.log" | head -10 || true
  echo 'Clean local migration bootstrap failed; no migration repair or remote fallback attempted.'; exit 1
fi
# This loopback URL is intentionally fixed, never taken from environment/deployment defaults.
echo 'Clean local migration bootstrap succeeded; running transactional fixtures.'
DB='postgresql://postgres:postgres@127.0.0.1:54322/postgres'
psql "$DB" -X -v ON_ERROR_STOP=1 -q <<'SQL'
insert into public.jj_owner_security(singleton,password_hash,must_change)
values(true,extensions.crypt(encode(extensions.gen_random_bytes(32),'hex'),extensions.gen_salt('bf',4)),false);
SQL
for fixture in supabase/tests/*.sql; do
  stage="local-sql-$(basename "$fixture")"
  echo "Local transactional contract: $(basename "$fixture")"
  psql "$DB" -X -v ON_ERROR_STOP=1 -q -f "$fixture"
done
supabase status -o json >"$private/status.json" 2>"$private/status.log"
stage='local-http-role-storage-lifecycle'
node tools/ci/Check-LocalBackendHttp.mjs "$private/status.json"
echo 'Rehearsing a private local database dump/restore into a NEW database (not a production backup).'
container='supabase_db_jj-jewel-cad'
# The CLI's disposable local cluster uses the fixed local-only postgres password; never a production secret.
stage='private-database-dump'
if ! docker exec -e PGPASSWORD=postgres "$container" pg_dump -h 127.0.0.1 -U supabase_admin -Fc -d postgres >"$private/local.dump" 2>"$private/dump.log"; then
  # Only fixed local tool error lines, never dump contents, SQL row values or status credentials.
  diagnostic=$(grep -E '^pg_dump: (error|detail):|^Error response from daemon:|^OCI runtime' "$private/dump.log" | head -3 | cut -c1-300 || true)
  diagnostic=${diagnostic//%/%25}; diagnostic=${diagnostic//$'\r'/%0D}; diagnostic=${diagnostic//$'\n'/%0A}
  echo "::error title=Local pg_dump prerequisite failure::$diagnostic"
  exit 1
fi
# Supabase attaches a generated GraphQL wrapper to its extension; pg_dump retains its
# ACL but extension installation alone does not recreate it. Back up the ACTUAL local
# definition/owner rather than suppressing failed ACL restore or inventing a stub.
stage='managed-wrapper-backup'
docker exec -e PGPASSWORD=postgres "$container" psql -h 127.0.0.1 -U supabase_admin -d postgres -X -Atq -v ON_ERROR_STOP=1 -c "select pg_get_functiondef(oid) || E';\nALTER FUNCTION graphql_public.graphql(text,text,jsonb,jsonb) OWNER TO ' || quote_ident(pg_get_userbyid(proowner)) || ';' from pg_proc where oid='graphql_public.graphql(text,text,jsonb,jsonb)'::regprocedure;" >"$private/managed-graphql.sql"
docker exec -i -e PGPASSWORD=postgres "$container" psql -h 127.0.0.1 -U supabase_admin -d postgres -X -Atq -v ON_ERROR_STOP=1 >>"$private/managed-graphql.sql" <<'SQL'
select 'DO $member$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_depend WHERE classid=''pg_proc''::regclass AND objid=''graphql_public.graphql(text,text,jsonb,jsonb)''::regprocedure AND refclassid=''pg_extension''::regclass AND deptype=''e'') THEN ALTER EXTENSION ' || quote_ident(e.extname) || ' ADD FUNCTION graphql_public.graphql(text,text,jsonb,jsonb); END IF; END $member$;'
from pg_depend d join pg_extension e on e.oid=d.refobjid
where d.classid='pg_proc'::regclass and d.objid='graphql_public.graphql(text,text,jsonb,jsonb)'::regprocedure and d.refclassid='pg_extension'::regclass and d.deptype='e';
SQL
[[ -s "$private/managed-graphql.sql" ]] || { echo '::error::Actual managed GraphQL wrapper backup missing'; exit 1; }
stage='new-restore-database'
docker exec -e PGPASSWORD=postgres "$container" createdb -h 127.0.0.1 -U supabase_admin -T template0 jj_contract_restore
stage='private-database-restore'
# pg_dump stores extension-member ACLs in the pre-data section too. Restore every
# definition/data object first, reconstruct the ACTUAL wrapper, then apply ALL ACLs.
# No failed ACL is ignored and no privilege is invented to make this lane pass.
restore_failed=0
if ! docker exec -i -e PGPASSWORD=postgres "$container" pg_restore -h 127.0.0.1 -U supabase_admin -d jj_contract_restore --no-acl --exit-on-error <"$private/local.dump" >>"$private/restore.log" 2>&1; then restore_failed=1; fi
if [[ "$restore_failed" == 0 ]]; then
  if ! docker exec -i -e PGPASSWORD=postgres "$container" psql -h 127.0.0.1 -U supabase_admin -d jj_contract_restore -X -q -v ON_ERROR_STOP=1 <"$private/managed-graphql.sql" >>"$private/restore.log" 2>&1; then restore_failed=1; fi
fi
if [[ "$restore_failed" == 0 ]]; then
  if ! docker exec -i "$container" pg_restore --list <"$private/local.dump" >"$private/archive.list" 2>>"$private/restore.log"; then restore_failed=1; fi
  awk '/^[0-9]+; [0-9]+ [0-9]+ (ACL|DEFAULT ACL) / {print}' "$private/archive.list" >"$private/acl.list"
  [[ -s "$private/acl.list" ]] || restore_failed=1
fi
if [[ "$restore_failed" == 0 ]]; then
  docker cp "$private/acl.list" "$container:/tmp/jj-contract-restore-acl.list" >>"$private/restore.log" 2>&1
  if ! docker exec -i -e PGPASSWORD=postgres "$container" pg_restore -h 127.0.0.1 -U supabase_admin -d jj_contract_restore --use-list=/tmp/jj-contract-restore-acl.list --exit-on-error <"$private/local.dump" >>"$private/restore.log" 2>&1; then restore_failed=1; fi
fi
if [[ "$restore_failed" == 1 ]]; then
  diagnostic=$(grep -E '^pg_restore: error:|^ERROR:|^Command was: (CREATE|ALTER|DROP|GRANT|REVOKE|COMMENT|SECURITY LABEL)' "$private/restore.log" | head -3 | cut -c1-300 || true)
  diagnostic=${diagnostic//%/%25}; diagnostic=${diagnostic//$'\r'/%0D}; diagnostic=${diagnostic//$'\n'/%0A}
  echo "::error title=Local restore failed::$diagnostic"
  echo 'Disposable database restore failed. No production fallback or automatic repair attempted.'; exit 1
fi
RESTORED='postgresql://postgres:postgres@127.0.0.1:54322/jj_contract_restore'
# Compare complete logical rows without printing proofs, hashes, Owner credentials or audit details.
for table in jj_owner_security jj_license_principals jj_machine_credentials jj_license_devices jj_license_audit jj_projects jj_project_assets; do
  query="select md5(coalesce(string_agg(value::text,'|' order by value::text),'')) from (select to_jsonb(t) as value from public.$table t) x;"
  stage="restored-row-parity-$table"
  original=$(psql "$DB" -X -v ON_ERROR_STOP=1 -Atq -c "$query")
  restored=$(psql "$RESTORED" -X -v ON_ERROR_STOP=1 -Atq -c "$query")
  [[ "$original" == "$restored" ]] || { echo 'Restored logical rows differ from local snapshot'; exit 1; }
done
stage='restored-managed-wrapper-parity'
query="select md5(pg_get_functiondef(p.oid)||pg_get_userbyid(p.proowner)||coalesce((select e.extname from pg_depend d join pg_extension e on e.oid=d.refobjid where d.classid='pg_proc'::regclass and d.objid=p.oid and d.refclassid='pg_extension'::regclass and d.deptype='e'),'')) from pg_proc p where p.oid='graphql_public.graphql(text,text,jsonb,jsonb)'::regprocedure;"
[[ "$(psql "$DB" -X -v ON_ERROR_STOP=1 -Atq -c "$query")" == "$(psql "$RESTORED" -X -v ON_ERROR_STOP=1 -Atq -c "$query")" ]] || { echo '::error::Restored actual GraphQL wrapper/owner/extension membership differs'; exit 1; }
for fixture in supabase/tests/*.sql; do
  stage="restored-sql-$(basename "$fixture")"
  echo "Restored-database transactional contract: $(basename "$fixture")"
  psql "$RESTORED" -X -v ON_ERROR_STOP=1 -q -f "$fixture"
done
echo 'PASS: local database dump/restore logical row parity and restored SQL contracts. Storage object bytes and production backups are NOT qualified.'
echo 'PASS: disposable local migration bootstrap, rolled-back SQL and real local HTTP role contracts. Not production/Edge/storage-upload/native acceptance.'
