// Machine licensing: no customer signup or Supabase Auth user is created.
// Gateway JWT checks are disabled; these service-only RPCs enforce device proof or Owner sessions.
const actions = new Set(['license-status','license-activate','license-trial','owner-login','owner-logout','owner-password','owner-list','owner-generate-key','owner-disable-key','owner-grant','owner-edit-expiry','owner-remove','owner-ban','owner-unban','owner-recover-device','owner-allow-hardware-update','owner-review','owner-device-detail','owner-plans','owner-renew','owner-suspend','owner-reactivate']);
const reply = (body: unknown, status = 200) => new Response(JSON.stringify(body), {status, headers: {'Content-Type':'application/json', 'Cache-Control':'no-store'}});
Deno.serve(async (req: Request) => {
  if (req.method !== 'POST') return reply({error:'method.invalid'},405);
  try {
    if (!req.body) return reply({error:'body.invalid'},400);
    const reader = req.body.getReader(); const parts: Uint8Array[] = []; let size = 0;
    try {
      for (;;) {
        const {value,done} = await reader.read(); if (done) break;
        size += value.byteLength;
        if (size > 16384) { await reader.cancel(); return reply({error:'request.too_large'},413); }
        parts.push(value);
      }
    } finally { reader.releaseLock(); }
    const bytes = new Uint8Array(size); let cursor = 0;
    for (const part of parts) { bytes.set(part,cursor); cursor += part.byteLength; }
    const envelope = JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(bytes));
    if (!envelope || typeof envelope !== 'object' || Array.isArray(envelope) || Object.keys(envelope).some(k => !['action','body','ownerToken'].includes(k))) return reply({error:'body.invalid'},400);
    const {action, body, ownerToken} = envelope;
    if (ownerToken !== undefined && ownerToken !== null && (typeof ownerToken !== 'string' || !/^[a-f0-9]{64}$/.test(ownerToken))) return reply({error:'owner.session_required'},403);
    if (!actions.has(action)) return reply({error:'action.invalid'},400);
    if (!body || typeof body !== 'object' || Array.isArray(body)) return reply({error:'body.invalid'},400);
    const machine = action.startsWith('license-');
    if (machine && (typeof body.requestNonce !== 'string' || !/^[A-F0-9]{64}$/.test(body.requestNonce))) return reply({error:'request.nonce_required'},400);
    const url = Deno.env.get('SUPABASE_URL')!;
    const service = Deno.env.get('SUPABASE_SERVICE_ROLE_KEY')!;
    const pkcs8 = Deno.env.get('JJ_LICENSE_SIGNING_PKCS8');
    let signer: CryptoKey | null = null;
    if (pkcs8 && machine) signer = await crypto.subtle.importKey('pkcs8', Uint8Array.from(atob(pkcs8), c => c.charCodeAt(0)), {name:'ECDSA',namedCurve:'P-256'}, false, ['sign']);
    if ((action === 'license-trial' || action === 'license-activate') && !signer) return reply({error:'licensing.signer_not_configured'},503);
    const owner = action.startsWith('owner-');
    const review = ['owner-review','owner-device-detail','owner-plans'].includes(action);
    const lifecycle = ['owner-renew','owner-suspend','owner-reactivate'].includes(action);
    if (lifecycle && Object.keys(body).some(k => !['deviceId','revision','months','expiresAt','reason'].includes(k))) return reply({error:'body.invalid'},400);
    if (review) {
      const permitted: Record<string,string[]> = {'owner-review':['query','status','offset'],'owner-device-detail':['deviceId'],'owner-plans':[]};
      if (Object.keys(body).some(k => !permitted[action].includes(k))) return reply({error:'body.invalid'},400);
    }
    const rpc = await fetch(`${url}/rest/v1/rpc/${lifecycle ? 'jj_owner_lifecycle_dispatch' : review ? 'jj_owner_review_dispatch' : owner ? 'jj_machine_owner_dispatch' : 'jj_machine_license_dispatch'}`, {
      method:'POST',headers:{apikey:service,Authorization:`Bearer ${service}`,'Content-Type':'application/json'},
      body:JSON.stringify(owner ? {p_action:action,p_body:body,p_owner_token:ownerToken ?? null} : {p_action:action,p_body:body}),signal:AbortSignal.timeout(15000)
    });
    if (!rpc.ok) return reply({error:'licensing.request_rejected'},400);
    const result = await rpc.json();
    if (result.claims) {
      if (!signer) return reply({error:'licensing.signer_not_configured'},503);
      // Bind signed evidence to this exact client request, not an indefinitely replayable captured reply.
      result.claims.requestNonce = body.requestNonce;
      const payload = new TextEncoder().encode(JSON.stringify(result.claims));
      const signature = new Uint8Array(await crypto.subtle.sign({name:'ECDSA',hash:'SHA-256'},signer,payload));
      const base64 = (bytes: Uint8Array) => btoa(String.fromCharCode(...bytes));
      return reply({signedPayload:base64(payload),signature:base64(signature),machineId:result.machineId});
    }
    return reply(result);
  } catch {
    // No passwords, device credentials, activation keys or raw identifiers in logs/responses.
    return reply({error:'licensing.unavailable'},503);
  }
});
