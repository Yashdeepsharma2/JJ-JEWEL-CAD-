// Public-client HTTP verification. No Supabase service role or Owner password is needed.
// --trial explicitly creates ONE synthetic machine/trial; an authorized database operator
// must remove that exact synthetic device afterwards. Never run on a customer's machine identity.
import { readFileSync } from 'node:fs';
import { createHash, randomBytes, createPublicKey, verify } from 'node:crypto';
import assert from 'node:assert/strict';

const config = JSON.parse(readFileSync('packaging/windows/public-deployment.json', 'utf8'));
const base = config.Supabase.ProjectUrl;
assert.equal(base, 'https://bowmmzebrshmqzqopjgb.supabase.co');
assert.match(config.Supabase.PublicKey, /^sb_publishable_/);
const headers = { apikey: config.Supabase.PublicKey, 'Content-Type': 'application/json' };
async function call(action, body = {}, ownerToken) {
  if (action.startsWith('license-')) body = {...body, requestNonce:randomBytes(32).toString('hex').toUpperCase()};
  const response = await fetch(`${base}/functions/v1/license-api`, {
    method: 'POST', headers, body: JSON.stringify({ action, body, ownerToken }),
    signal: AbortSignal.timeout(25000)
  });
  assert.equal(response.status, 200, `License HTTP status ${response.status}`);
  const result = await response.json();
  if (result.signedPayload) assert.equal(JSON.parse(Buffer.from(result.signedPayload,'base64').toString('utf8')).requestNonce,body.requestNonce,'Signed request nonce mismatch');
  return result;
}
const missingOwner = await call('owner-list');
assert.equal(missingOwner.error, 'owner.session_required');
const missingProof = await call('license-status');
assert.equal(missingProof.error, 'device.proof_required');
const publisher = await fetch(`${base}/functions/v1/publish-component`, {
  method: 'POST', headers, body: '{}', signal: AbortSignal.timeout(25000)
});
assert.equal(publisher.status, 401, 'Component publishing must reject missing user JWT');
for (const table of ['jj_owner_security', 'jj_license_keys', 'jj_machine_credentials']) {
  const response = await fetch(`${base}/rest/v1/${table}?select=*&limit=1`, {
    headers, signal: AbortSignal.timeout(25000)
  });
  // A private table can be hidden from the schema cache (404) or deny privileges (401/403).
  assert.ok([401, 403, 404].includes(response.status), `Public access not denied: ${table}`);
}
console.log('PASS: live Edge/RPC routing, missing Owner/device proof denied, publishing requires user JWT, private tables inaccessible.');

if (process.argv.includes('--trial')) {
  assert.ok(process.env.GITHUB_RUN_ID, 'Live synthetic trial requires an identifiable GitHub workflow run');
  const hash = (value) => createHash('sha256').update(value).digest('hex').toUpperCase();
  const label = `jj-deployment-smoke:${process.env.GITHUB_RUN_ID}:${process.env.GITHUB_RUN_ATTEMPT}`;
  const deviceId = hash(label);
  console.log(`SYNTHETIC_DEVICE_ID=${deviceId}`);
  const body = {
    deviceId, deviceSecret: randomBytes(32).toString('base64'),
    fingerprints: { windows: hash(`${label}:windows`), system: hash(`${label}:system`) }
  };
  const key = createPublicKey({ key: Buffer.from(config.Licensing.EntitlementVerificationPublicKeySpki, 'base64'), format: 'der', type: 'spki' });
  function checkSigned(result) {
    assert.equal(typeof result.signedPayload, 'string', `No signed entitlement: ${result.error ?? 'unknown'}`);
    const payload = Buffer.from(result.signedPayload, 'base64');
    const signature = Buffer.from(result.signature, 'base64');
    assert.equal(signature.length, 64, 'Expected IEEE P1363 ECDSA signature');
    assert.equal(verify('sha256', payload, { key, dsaEncoding: 'ieee-p1363' }, signature), true);
    const claims = JSON.parse(payload.toString('utf8'));
    assert.equal(claims.deviceId, deviceId);
    assert.equal(claims.status, 'Active');
    assert.equal(claims.planId, 'trial-1d');
    const issued = Date.parse(claims.issuedAt);
    const lease = Date.parse(claims.verificationExpiresAt);
    assert.ok(Number.isFinite(issued) && Math.abs(Date.now() - issued) < 120000);
    assert.ok(lease > issued && lease - issued <= 60000);
    assert.equal(Date.parse(claims.expiresAt) - issued, 86400000);
    const tampered = Buffer.from(payload);
    tampered[0] ^= 1;
    assert.equal(verify('sha256', tampered, { key, dsaEncoding: 'ieee-p1363' }, signature), false);
  }
  checkSigned(await call('license-trial', body));
  checkSigned(await call('license-status', body));
  assert.equal((await call('license-trial', body)).error, 'trial.already_used');
  assert.equal((await call('license-status', { ...body, deviceSecret: randomBytes(32).toString('base64') })).error,
    'device.proof_invalid_owner_recovery_required');
  console.log('PASS: live trial, signed status, matching desktop public key, P1363 verification, tamper rejection, one-day expiry, short lease, repeat-trial and wrong-proof denial.');
}
