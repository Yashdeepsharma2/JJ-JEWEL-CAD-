// Machine licensing: no customer signup or Supabase Auth user is created.
// Gateway JWT checks are disabled; these service-only RPCs enforce device proof or Owner sessions.
const actions = new Set(['license-status','license-activate','license-trial','owner-login','owner-logout','owner-password','owner-list','owner-generate-key','owner-disable-key','owner-grant','owner-edit-expiry','owner-remove','owner-ban','owner-unban','owner-recover-device','owner-allow-hardware-update']);
const reply = (body: unknown, status = 200) => new Response(JSON.stringify(body), {status, headers: {'Content-Type':'application/json', 'Cache-Control':'no-store'}});
Deno.serve(async (req: Request) => {
  if (req.method !== 'POST') return reply({error:'method.invalid'},405);
  try {
    const text = await req.text();
    if (text.length > 16384) return reply({error:'request.too_large'},413);
    const {action, body, ownerToken} = JSON.parse(text);
    if (!actions.has(action)) return reply({error:'action.invalid'},400);
    if (!body || typeof body !== 'object' || Array.isArray(body)) return reply({error:'body.invalid'},400);
    const url = Deno.env.get('SUPABASE_URL')!;
    const service = Deno.env.get('SUPABASE_SERVICE_ROLE_KEY')!;
    const pkcs8 = Deno.env.get('JJ_LICENSE_SIGNING_PKCS8');
    let signer: CryptoKey | null = null;
    if (pkcs8) signer = await crypto.subtle.importKey('pkcs8', Uint8Array.from(atob(pkcs8), c => c.charCodeAt(0)), {name:'ECDSA',namedCurve:'P-256'}, false, ['sign']);
    if ((action === 'license-trial' || action === 'license-activate') && !signer) return reply({error:'licensing.signer_not_configured'},503);
    const owner = action.startsWith('owner-');
    const rpc = await fetch(`${url}/rest/v1/rpc/${owner ? 'jj_machine_owner_dispatch' : 'jj_machine_license_dispatch'}`, {
      method:'POST',headers:{apikey:service,Authorization:`Bearer ${service}`,'Content-Type':'application/json'},
      body:JSON.stringify(owner ? {p_action:action,p_body:body,p_owner_token:ownerToken ?? null} : {p_action:action,p_body:body}),signal:AbortSignal.timeout(15000)
    });
    if (!rpc.ok) return reply({error:'licensing.request_rejected'},400);
    const result = await rpc.json();
    if (result.claims) {
      if (!signer) return reply({error:'licensing.signer_not_configured'},503);
      const payload = new TextEncoder().encode(JSON.stringify(result.claims));
      const signature = new Uint8Array(await crypto.subtle.sign({name:'ECDSA',hash:'SHA-256'},signer,payload));
      const base64 = (bytes: Uint8Array) => btoa(String.fromCharCode(...bytes));
      return reply({signedPayload:base64(payload),signature:base64(signature)});
    }
    return reply(result);
  } catch {
    // No passwords, device credentials, activation keys or raw identifiers in logs/responses.
    return reply({error:'licensing.unavailable'},503);
  }
});
