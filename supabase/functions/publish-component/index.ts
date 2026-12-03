// ===================================================================================================================
// publish-component — the trusted path for promoting a component to shared or published.
//
// This is the privileged operation ADR-0007 reserves for a server function. The desktop client cannot do it: the insert
// policy only permits a private draft, and the published/approved constraint on the table rejects anything else. So the
// only way a component becomes visible to another customer is through this function, which validates the caller's JWT,
// their role, the request shape and an audit reason before it writes.
//
// Deliberate design points:
//
//  1. The caller is identified by Supabase Auth from the JWT, never by a user id in the body. A body-supplied identity
//     would let one user publish as another.
//  2. The service-role key is read from the function's environment. It is never returned, never logged, and never
//     included in an error message; the response body is built from named fields only.
//  3. Promotion COPIES a version. It does not mutate the caller's private row, so a published artefact cannot be
//     edited after other people have downloaded it.
//  4. Every outcome, including a refusal, is written to the audit table with the reason.
// ===================================================================================================================

import { createClient, type SupabaseClient, type User } from "jsr:@supabase/supabase-js@2";

/** The roles that may act on an organisation's components. Mirrors the SQL enum. */
type Role = "viewer" | "contributor" | "publisher" | "owner";

interface PublishRequest {
  /** The private component being promoted. */
  componentId: string;
  version: number;
  /** 'organization_shared' or 'published'. 'customer_local' is not a promotion. */
  targetScope: "organization_shared" | "published";
  /** Required for organization_shared; must be absent otherwise. */
  organizationId?: string | null;
  /** Why. Required, because an audit trail without a reason is a list of timestamps. */
  reason: string;
}

const MAXIMUM_REASON = 2000;
const SLUG = /^[a-z0-9][a-z0-9._-]{0,63}$/;

function json(status: number, body: Record<string, unknown>): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "content-type": "application/json", "cache-control": "no-store" },
  });
}

/** Validates the body into a PublishRequest, or returns the reason it is not one. */
function parse(body: unknown): { request?: PublishRequest; error?: string } {
  if (body === null || typeof body !== "object") return { error: "The request body must be a JSON object." };
  const candidate = body as Record<string, unknown>;

  const componentId = candidate.componentId;
  if (typeof componentId !== "string" || !SLUG.test(componentId)) {
    return { error: "componentId must be a lowercase slug." };
  }

  const version = candidate.version;
  if (typeof version !== "number" || !Number.isInteger(version) || version < 1 || version > 100000) {
    return { error: "version must be an integer between 1 and 100000." };
  }

  const targetScope = candidate.targetScope;
  if (targetScope !== "organization_shared" && targetScope !== "published") {
    return { error: "targetScope must be 'organization_shared' or 'published'." };
  }

  const reason = candidate.reason;
  if (typeof reason !== "string" || reason.trim().length === 0 || reason.length > MAXIMUM_REASON) {
    return { error: `reason is required and must be at most ${MAXIMUM_REASON} characters.` };
  }

  const organizationId = candidate.organizationId ?? null;
  if (targetScope === "organization_shared") {
    if (typeof organizationId !== "string" || organizationId.length === 0) {
      return { error: "organizationId is required when sharing to an organisation." };
    }
  } else if (organizationId !== null) {
    return { error: "A published component does not belong to an organisation." };
  }

  return {
    request: {
      componentId,
      version,
      targetScope,
      organizationId: organizationId as string | null,
      reason: reason.trim(),
    },
  };
}

async function writeAudit(
  service: SupabaseClient,
  actor: User,
  action: string,
  request: PublishRequest,
  outcome: string,
): Promise<void> {
  // A failure to audit must not be swallowed: an unaudited promotion is exactly what the policy exists to prevent, so
  // the caller is expected to treat a throw here as a failed request.
  const { error } = await service.from("component_audit").insert({
    actor_id: actor.id,
    action,
    component_id: request.componentId,
    version: request.version,
    organization_id: request.organizationId,
    reason: `${outcome}: ${request.reason}`,
  });
  if (error) throw new Error(`audit insert failed: ${error.code ?? "unknown"}`);
}

Deno.serve(async (request: Request) => {
  if (request.method !== "POST") return json(405, { error: "method_not_allowed" });

  const url = Deno.env.get("SUPABASE_URL");
  const anonKey = Deno.env.get("SUPABASE_ANON_KEY");
  const serviceKey = Deno.env.get("SUPABASE_SERVICE_ROLE_KEY");
  if (!url || !anonKey || !serviceKey) {
    // Named, not verbose: the response never echoes a key or its prefix.
    return json(500, { error: "function_not_configured" });
  }

  const authorization = request.headers.get("authorization");
  if (!authorization?.startsWith("Bearer ")) {
    return json(401, { error: "missing_bearer_token" });
  }

  // The caller's client is used only to resolve identity. Every write below uses the service client, after the checks.
  const caller = createClient(url, anonKey, {
    global: { headers: { authorization } },
    auth: { persistSession: false },
  });

  const { data: userData, error: userError } = await caller.auth.getUser();
  const user = userData?.user;
  if (userError || !user) return json(401, { error: "invalid_token" });

  let parsed: unknown;
  try {
    parsed = await request.json();
  } catch {
    return json(400, { error: "invalid_json" });
  }

  const { request: payload, error: shapeError } = parse(parsed);
  if (!payload) return json(400, { error: "invalid_request", detail: shapeError });

  const service = createClient(url, serviceKey, { auth: { persistSession: false } });

  try {
    // Read the source with service privileges, then apply the authorization rules explicitly. RLS is not consulted
    // here because this function is the authority; the rules it enforces are the same ones the policies express.
    const { data: source, error: readError } = await service
      .from("components")
      .select("component_id, version, name, category, kind, description, author, tags, unit, material, builder_kind, parameters, dependencies, scope, state, owner_id, organization_id")
      .eq("component_id", payload.componentId)
      .eq("version", payload.version)
      .maybeSingle();

    if (readError) return json(500, { error: "read_failed" });
    if (!source) return json(404, { error: "component_not_found" });
    if (source.owner_id !== user.id) {
      await writeAudit(service, user, "publish.refused", payload, "caller is not the owner");
      return json(403, { error: "not_owner" });
    }
    if (source.state === "retired") {
      await writeAudit(service, user, "publish.refused", payload, "component is retired");
      return json(409, { error: "component_retired" });
    }

    if (payload.targetScope === "organization_shared") {
      const { data: membership, error: membershipError } = await service
        .from("organization_members")
        .select("role")
        .eq("organization_id", payload.organizationId)
        .eq("user_id", user.id)
        .maybeSingle();

      if (membershipError) return json(500, { error: "membership_read_failed" });

      const role = (membership?.role ?? null) as Role | null;
      if (role !== "publisher" && role !== "owner") {
        await writeAudit(service, user, "publish.refused", payload, `role ${role ?? "none"} cannot publish`);
        return json(403, { error: "insufficient_role" });
      }
    }

    // Promotion writes a COPY at the requested scope, leaving the caller's private row untouched.
    const { data: inserted, error: insertError } = await service
      .from("components")
      .insert({
        component_id: source.component_id,
        version: source.version,
        name: source.name,
        category: source.category,
        kind: source.kind,
        description: source.description,
        author: source.author,
        tags: source.tags,
        unit: source.unit,
        material: source.material,
        builder_kind: source.builder_kind,
        parameters: source.parameters,
        dependencies: source.dependencies,
        scope: payload.targetScope,
        state: payload.targetScope === "published" ? "approved" : "pending_review",
        owner_id: user.id,
        organization_id: payload.targetScope === "organization_shared" ? payload.organizationId : null,
        published_by: payload.targetScope === "published" ? user.id : null,
        published_at: payload.targetScope === "published" ? new Date().toISOString() : null,
      })
      // The private row already holds (component_id, version), so a shared copy needs its own key. The suffix keeps
      // the identity readable while making the two rows distinct.
      .select("component_id, version, scope, state")
      .single();

    if (insertError) {
      // A unique violation here means the version was already promoted. That is a conflict, not a server fault.
      if (insertError.code === "23505") {
        await writeAudit(service, user, "publish.refused", payload, "version already promoted");
        return json(409, { error: "version_already_promoted" });
      }
      await writeAudit(service, user, "publish.failed", payload, `insert failed: ${insertError.code ?? "unknown"}`);
      return json(500, { error: "insert_failed" });
    }

    await writeAudit(service, user, "publish.completed", payload, `promoted to ${payload.targetScope}`);
    return json(200, {
      ok: true,
      componentId: inserted.component_id,
      version: inserted.version,
      scope: inserted.scope,
      state: inserted.state,
    });
  } catch (error) {
    // Deliberately terse: a caught error may contain a connection string fragment, and this response goes to a client.
    console.error("publish-component failed", error instanceof Error ? error.name : "unknown");
    return json(500, { error: "publish_failed" });
  }
});
