// Accountless metadata only. No files uploaded/signed and no Customer Auth account created.
const actions = new Set(['project-create','project-list','project-get','project-rename','project-archive']);
const proofKeys = ['deviceId','deviceSecret','fingerprints'];
const fields: Record<string,string[]> = {
  'project-create': [...proofKeys,'projectId','name','documentRelativePath'],
  'project-list': proofKeys,
  'project-get': [...proofKeys,'projectId'],
  'project-rename': [...proofKeys,'projectId','name','expectedRevision'],
  'project-archive': [...proofKeys,'projectId','archived','expectedRevision'],
};
const reply = (body: unknown, status = 200) => new Response(JSON.stringify(body), {
  status, headers: {'Content-Type':'application/json','Cache-Control':'no-store','X-Content-Type-Options':'nosniff', ...(status === 429 ? {'Retry-After':'60'} : {})}
});
Deno.serve(async (req: Request) => {
  if (req.method !== 'POST') return reply({error:'method.invalid'},405);
  try {
    if (!req.body) return reply({error:'request.invalid'},400);
    const reader = req.body.getReader(); const chunks: Uint8Array[] = []; let length = 0;
    try {
      for (;;) {
        const {value,done} = await reader.read(); if (done) break;
        length += value.byteLength;
        if (length > 16384) { await reader.cancel(); return reply({error:'request.too_large'},413); }
        chunks.push(value);
      }
    } finally { reader.releaseLock(); }
    const bytes = new Uint8Array(length); let offset = 0;
    for (const part of chunks) { bytes.set(part,offset); offset += part.length; }
    const envelope = JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(bytes));
    if (!envelope || typeof envelope !== 'object' || Array.isArray(envelope) || Object.keys(envelope).some(k => !['action','body'].includes(k))) return reply({error:'request.invalid'},400);
    const {action,body} = envelope;
    if (!actions.has(action) || !body || typeof body !== 'object' || Array.isArray(body) || Object.keys(body).some(k => !fields[action].includes(k))) return reply({error:'action_or_body.invalid'},400);
    const url = Deno.env.get('SUPABASE_URL'); const service = Deno.env.get('SUPABASE_SERVICE_ROLE_KEY');
    if (!url || !service) return reply({error:'backend.unavailable'},503);
    const response = await fetch(`${url}/rest/v1/rpc/jj_project_dispatch`,{
      method:'POST',headers:{apikey:service,Authorization:`Bearer ${service}`,'Content-Type':'application/json'},
      body:JSON.stringify({p_action:action,p_body:body}),signal:AbortSignal.timeout(15000)
    });
    if (!response.ok) return reply({error:'project.request_rejected'},400);
    const result = await response.json();
    if (result.error) return reply({error:result.error}, result.error === 'request.rate_limited' ? 429 : result.error.startsWith('device.') || result.error.startsWith('license.') ? 403 : 409);
    return reply(result);
  } catch { return reply({error:'project.unavailable'},503); } // No raw passwords, paths, proof or provider bodies in logs.
});
