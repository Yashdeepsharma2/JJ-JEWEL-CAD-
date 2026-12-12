#!/usr/bin/env bash
# Destructive ONLY to the acknowledged disposable CLI project on this machine.
# No project link, deployment, production URL/password or remote database argument is supported.
set -euo pipefail
cd "$(dirname "$0")/../.."
[[ "${JJ_LOCAL_BACKEND_DISPOSABLE:-}" == 1 ]] || { echo 'Refused: acknowledge disposable local database reset with JJ_LOCAL_BACKEND_DISPOSABLE=1'; exit 1; }
[[ ! -f supabase/.temp/project-ref ]] || { echo 'Refused: linked project metadata is present; use a clean disposable checkout.'; exit 1; }
for tool in supabase docker psql node; do command -v "$tool" >/dev/null || { echo "Missing local test prerequisite: $tool"; exit 1; }; done
[[ "$(supabase --version)" == '2.67.1' ]] || { echo 'Use reviewed Supabase CLI 2.67.1 for this fixture lane.'; exit 1; }
private=$(mktemp -d)
chmod 700 "$private"
trap 'rm -rf "$private"' EXIT
# CLI status/start can print ephemeral service tokens; never forward their output or upload logs.
echo 'Starting disposable local stack (private startup output suppressed).'
if ! supabase start --exclude studio,imgproxy,edge-runtime,logflare,vector,supavisor,realtime >"$private/start.log" 2>&1; then
  echo 'Local stack startup failed; no production fallback. Private CLI output intentionally not uploaded.'; exit 1
fi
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
  echo "Local transactional contract: $(basename "$fixture")"
  psql "$DB" -X -v ON_ERROR_STOP=1 -q -f "$fixture"
done
supabase status -o json >"$private/status.json" 2>"$private/status.log"
node tools/ci/Check-LocalBackendHttp.mjs "$private/status.json"
echo 'Rehearsing a private local database dump/restore into a NEW database (not a production backup).'
container='supabase_db_jj-jewel-cad'
docker exec "$container" pg_dump -U postgres -Fc -d postgres >"$private/local.dump" 2>"$private/dump.log"
docker exec "$container" createdb -U postgres -T template0 jj_contract_restore
if ! docker exec -i "$container" pg_restore -U postgres -d jj_contract_restore --clean --if-exists --exit-on-error <"$private/local.dump" >"$private/restore.log" 2>&1; then
  grep -E '^pg_restore: error:' "$private/restore.log" | head -5 || true
  echo 'Disposable database restore failed. No production fallback or automatic repair attempted.'; exit 1
fi
RESTORED='postgresql://postgres:postgres@127.0.0.1:54322/jj_contract_restore'
# Compare complete logical rows without printing proofs, hashes, Owner credentials or audit details.
for table in jj_owner_security jj_license_principals jj_machine_credentials jj_license_devices jj_license_audit jj_projects jj_project_assets; do
  query="select md5(coalesce(string_agg(value::text,'|' order by value::text),'')) from (select to_jsonb(t) as value from public.$table t) x;"
  original=$(psql "$DB" -X -v ON_ERROR_STOP=1 -Atq -c "$query")
  restored=$(psql "$RESTORED" -X -v ON_ERROR_STOP=1 -Atq -c "$query")
  [[ "$original" == "$restored" ]] || { echo 'Restored logical rows differ from local snapshot'; exit 1; }
done
for fixture in supabase/tests/*.sql; do
  echo "Restored-database transactional contract: $(basename "$fixture")"
  psql "$RESTORED" -X -v ON_ERROR_STOP=1 -q -f "$fixture"
done
echo 'PASS: local database dump/restore logical row parity and restored SQL contracts. Storage object bytes and production backups are NOT qualified.'
echo 'PASS: disposable local migration bootstrap, rolled-back SQL and real local HTTP role contracts. Not production/Edge/storage-upload/native acceptance.'
