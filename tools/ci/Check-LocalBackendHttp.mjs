// Real disposable local PostgREST/Storage contracts; no remote fallback or Customer Auth signup.
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {createHash, createHmac, randomBytes, randomUUID} from 'node:crypto';
import {spawnSync} from 'node:child_process';
assert.equal(process.env.JJ_LOCAL_BACKEND_DISPOSABLE, '1', 'Disposable local acknowledgement required');
const config = JSON.parse(readFileSync(process.argv[2], 'utf8'));
const base = 'http://127.0.0.1:54321';
assert.equal(config.API_URL, base, 'Only fixed local stack may be used');
assert.ok(config.ANON_KEY && config.SERVICE_ROLE_KEY && config.JWT_SECRET, 'Local role credentials unavailable');
function sql(query) {
  const result = spawnSync('psql', ['postgresql://postgres:postgres@127.0.0.1:54322/postgres','-X','-v','ON_ERROR_STOP=1','-Atq'], {input:query,encoding:'utf8'});
  assert.equal(result.status,0,'Local SQL observation failed; raw output suppressed');
  return result.stdout.trim();
}
const authCount = sql('select count(*) from auth.users;');
const encode = value => Buffer.from(JSON.stringify(value)).toString('base64url');
const input = `${encode({alg:'HS256',typ:'JWT'})}.${encode({sub:randomUUID(),role:'authenticated',aud:'authenticated',exp:Math.floor(Date.now()/1000)+600})}`;
// Local auth-role fixture token only. No Auth user or customer account is created.
const authenticated = `${input}.${createHmac('sha256',config.JWT_SECRET).update(input).digest('base64url')}`;
async function call(path, token, options={}) {
  return fetch(`${base}${path}`, {...options, headers:{apikey:config.ANON_KEY,Authorization:`Bearer ${token}`,'Content-Type':'application/json',...options.headers},signal:AbortSignal.timeout(15000)});
}
async function rpc(name, body) {
  const response = await call(`/rest/v1/rpc/${name}`,config.SERVICE_ROLE_KEY,{method:'POST',body:JSON.stringify(body)});
  assert.equal(response.status,200,`Local service RPC failed: ${name}`);
  return response.json();
}
for (const token of [config.ANON_KEY,authenticated]) {
  for (const table of ['jj_owner_security','jj_owner_sessions','jj_license_devices','jj_license_keys','jj_machine_credentials','jj_license_audit','jj_projects','jj_project_assets','jj_project_events']) {
    const response = await call(`/rest/v1/${table}?select=*&limit=1`,token);
    assert.ok([401,403,404].includes(response.status),'Client role exposed private table');
  }
  for (const [name,body] of [
    ['jj_project_dispatch',{p_action:'project-list',p_body:{}}],
    ['jj_machine_license_dispatch',{p_action:'license-status',p_body:{}}],
    ['jj_owner_lifecycle_dispatch',{p_action:'owner-renew',p_body:{},p_owner_token:null}]
  ]) {
    const response = await call(`/rest/v1/rpc/${name}`,token,{method:'POST',body:JSON.stringify(body)});
    assert.ok([401,403,404].includes(response.status),'Client role invoked privileged RPC');
  }
}
const hash = value=>createHash('sha256').update(value).digest('hex').toUpperCase();
function proof() {
  const id=randomUUID();
  return {deviceId:hash(id),deviceSecret:randomBytes(32).toString('base64'),fingerprints:{windows:hash(id+'windows'),board:hash(id+'board')}};
}
const a=proof(),b=proof();
for (const p of [a,b]) {
  const result=await rpc('jj_machine_license_dispatch',{p_action:'license-trial',p_body:p});
  assert.equal(result.claims.status,'Active','Local synthetic trial failed');
  assert.equal(result.claims.deviceId,p.deviceId);
  const reused=await rpc('jj_machine_license_dispatch',{p_action:'license-trial',p_body:p});
  assert.equal(reused.error,'trial.already_used');
}
assert.equal(sql('select count(*) from auth.users;'),authCount,'Machine trial created an Auth account');
const projectId=randomUUID();
const created=await rpc('jj_project_dispatch',{p_action:'project-create',p_body:{...a,projectId,name:'Synthetic local HTTP project',documentRelativePath:'not-created.3dm'}});
assert.equal(created.project.id,projectId);
const isolated=await rpc('jj_project_dispatch',{p_action:'project-get',p_body:{...b,projectId}});
assert.equal(isolated.error,'project.not_found');
const wrong=await rpc('jj_project_dispatch',{p_action:'project-list',p_body:{...a,deviceSecret:b.deviceSecret}});
assert.equal(wrong.error,'device.proof_invalid');
// Two real concurrent Owner renewals with the same observed revision: exactly one may commit.
const ownerToken=randomBytes(32).toString('hex');
sql(`insert into public.jj_owner_sessions(token_hash,generation,expires_at) select encode(extensions.digest('${ownerToken}','sha256'),'hex'),generation,now()+interval '5 minutes' from public.jj_owner_security where singleton;`);
const revision=Number(sql(`select revision from public.jj_license_devices where device_id='${a.deviceId}';`));
const renewals=await Promise.all([1,2].map(()=>rpc('jj_owner_lifecycle_dispatch',{p_action:'owner-renew',p_body:{deviceId:a.deviceId,revision,months:1,reason:'Synthetic local concurrent renewal'},p_owner_token:ownerToken})));
assert.equal(renewals.filter(r=>r.accepted===true).length,1,'Concurrent stale renewal committed twice');
assert.equal(renewals.filter(r=>r.error==='revision.stale').length,1,'Concurrent losing renewal was not stale');
const expiry=sql(`select expires_at from public.jj_license_devices where device_id='${a.deviceId}';`);
const suspended=await rpc('jj_owner_lifecycle_dispatch',{p_action:'owner-suspend',p_body:{deviceId:a.deviceId,revision:revision+1,reason:'Synthetic local suspend'},p_owner_token:ownerToken});
assert.equal(suspended.accepted,true);
assert.equal((await rpc('jj_project_dispatch',{p_action:'project-list',p_body:a})).error,'license.active_required');
const active=await rpc('jj_owner_lifecycle_dispatch',{p_action:'owner-reactivate',p_body:{deviceId:a.deviceId,revision:revision+2,reason:'Synthetic local reactivate'},p_owner_token:ownerToken});
assert.equal(active.accepted,true);
assert.equal(sql(`select expires_at from public.jj_license_devices where device_id='${a.deviceId}';`),expiry,'Suspend/reactivate extended calendar time');
const banned=await rpc('jj_machine_owner_dispatch',{p_action:'owner-ban',p_body:{deviceId:a.deviceId,revision:revision+3,reason:'Synthetic local ban'},p_owner_token:ownerToken});
assert.equal(banned.accepted,true);
assert.equal((await rpc('jj_project_dispatch',{p_action:'project-list',p_body:a})).error,'license.active_required');
const unbanned=await rpc('jj_machine_owner_dispatch',{p_action:'owner-unban',p_body:{deviceId:a.deviceId,revision:revision+4,reason:'Synthetic local unban'},p_owner_token:ownerToken});
assert.equal(unbanned.accepted,true);
const afterUnban=await rpc('jj_machine_license_dispatch',{p_action:'license-status',p_body:a});
assert.equal(afterUnban.claims,undefined,'Unban silently reactivated a revoked plan');
assert.equal((await rpc('jj_project_dispatch',{p_action:'project-list',p_body:a})).error,'license.active_required');
const owner=await rpc('jj_machine_owner_dispatch',{p_action:'owner-list',p_body:{},p_owner_token:null});
assert.equal(owner.error,'owner.session_required');
// Actual tiny private Storage object, not an invented CAD asset or customer-upload implementation.
const object=`local-contract/${randomUUID()}.json`;
const content=JSON.stringify({synthetic:'private-local-storage-contract'});
const upload=await call(`/storage/v1/object/jj-private-projects/${object}`,config.SERVICE_ROLE_KEY,{method:'POST',body:content});
assert.ok(upload.ok,'Local service upload failed');
for (const token of [config.ANON_KEY,authenticated]) {
  const read=await call(`/storage/v1/object/jj-private-projects/${object}`,token);
  assert.ok([400,401,403,404].includes(read.status),'Client read private storage object');
  const write=await call(`/storage/v1/object/jj-private-projects/local-contract/${randomUUID()}.json`,token,{method:'POST',body:content});
  assert.ok([400,401,403,404].includes(write.status),'Client wrote private storage object');
  const sign=await call(`/storage/v1/object/sign/jj-private-projects/${object}`,token,{method:'POST',body:JSON.stringify({expiresIn:60})});
  assert.ok([400,401,403,404].includes(sign.status),'Client minted a private-object signed URL');
  const list=await call('/storage/v1/object/list/jj-private-projects',token,{method:'POST',body:JSON.stringify({prefix:'local-contract',limit:100})});
  if (list.ok) assert.deepEqual(await list.json(),[],'Private storage listing exposed object');
  else assert.ok([400,401,403,404].includes(list.status),'Unexpected storage listing result');
}
const publicRead=await call(`/storage/v1/object/public/jj-private-projects/${object}`,config.ANON_KEY);
assert.ok([400,401,403,404].includes(publicRead.status),'Private bucket exposed public-object URL');
const reread=await call(`/storage/v1/object/jj-private-projects/${object}`,config.SERVICE_ROLE_KEY);
assert.equal(reread.status,200); assert.equal(await reread.text(),content);
console.log('PASS: actual local anon/authenticated HTTP table/RPC/storage isolation, private service byte roundtrip, accountless trial/reuse and project proof/cross-machine contracts. No remote project or Customer signup used.');
