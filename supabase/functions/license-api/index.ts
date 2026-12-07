// This function alone uses Supabase's server role. Never distribute server secrets to desktops.
const actions = new Set(['license-status','license-activate','license-trial','owner-login','owner-logout','owner-password','owner-list','owner-generate-key','owner-disable-key','owner-grant','owner-edit-expiry','owner-remove','owner-ban','owner-unban']);
const reply = (body: unknown, status = 200) => new Response(JSON.stringify(body), {status, headers: {'Content-Type':'application/json', 'Cache-Control':'no-store'}});
Deno.serve(async (req: Request) => {
  if (req.method !== 'POST') return reply({error:'method.invalid'},405);
  try {
    const text = await req.text();
    if (text.length > 16384) return reply({error:'request.too_large'},413);
    const input = JSON.parse(text);
    const action = input.action;
    if (!actions.has(action)) return reply({error:'action.invalid'},400);
    const body = input.body;
    if (!body || typeof body !== 'object' || Array.isArray(body)) return reply({error:'body.invalid'},400);
    const url = Deno.env.get('SUPABASE_URL')!;
    const service = Deno.env.get('SUPABASE_SERVICE_ROLE_KEY')!;
    const jwk = Deno.env.get('JJ_LICENSE_SIGNING_PKCS8');
    // Do not consume trials or keys if signing cannot succeed.
    let signer: CryptoKey | null = null;
    if (jwk) signer = await crypto.subtle.importKey('pkcs8', Uint8Array.from(atob(jwk), c => c.charCodeAt(0)), {name:'ECDSA',namedCurve:'P-256'}, false, ['sign']);
    if ((action === 'license-trial' || action === 'license-activate') && !signer) return reply({error:'licensing.signer_not_configured'},503);
    let actor: string | null = null;
    if (!action.startsWith('owner-')) {
      const authorization = req.headers.get('Authorization') ?? '';
      if (!authorization.startsWith('Bearer ')) return reply({error:'auth.required'},401);
      const auth = await fetch(`${url}/auth/v1/user`, {headers:{apikey:service, Authorization:authorization},signal:AbortSignal.timeout(10000)});
      if (!auth.ok) return reply({error:'auth.invalid'},401);
      actor = (await auth.json()).id;
      if (!actor) return reply({error:'auth.invalid'},401);
    }
    const rpc = await fetch(`${url}/rest/v1/rpc/jj_license_dispatch`, {
      method:'POST',headers:{apikey:service,Authorization:`Bearer ${service}`,'Content-Type':'application/json'},
      body:JSON.stringify({p_actor:actor,p_action:action,p_body:body,p_owner_token:input.ownerToken ?? null}),signal:AbortSignal.timeout(15000)
    });
    if (!rpc.ok) return reply({error:'licensing.request_rejected'},400);
    const result = await rpc.json();
    if (result.claims) {
      if (!signer) return reply({error:'licensing.signer_not_configured'},503);
      const payload = new TextEncoder().encode(JSON.stringify(result.claims));
      const signature = new Uint8Array(await crypto.subtle.sign({name:'ECDSA',hash:'SHA-256'},signer,payload));
      // WebCrypto emits IEEE-P1363 r||s; the desktop explicitly uses that format.
      const base64 = (bytes: Uint8Array) => btoa(String.fromCharCode(...bytes));
      return reply({signedPayload:base64(payload),signature:base64(signature)});
    }
    return reply(result);
  } catch {
    // Never log passwords, session tokens, activation keys or provider responses.
    return reply({error:'licensing.unavailable'},503);
  }
});
