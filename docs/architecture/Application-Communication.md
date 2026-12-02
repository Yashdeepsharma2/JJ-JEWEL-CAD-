# Application Communication

**Status:** Request-specific Phase 04 source now includes a versioned/session-bound desktop↔Rhino protocol and typed operations; request-specific Phase 05 adds protocol minor 2 typed ring-band operations (create/regenerate/inspect) and request-specific Phase 06 adds protocol minor 3 typed ring design operations (create/regenerate/inspect) over that protocol. No product build, C# test, Windows IPC/security test, live Supabase/provider call, Rhino load, or geometry operation has been run. This document describes source boundaries and limitations, not a verified live connection.

## Communication overview

```mermaid
sequenceDiagram
  participant User
  participant WPF as Customer WPF (.NET 10)
  participant App as Application / AI orchestrator
  participant Provider as Configured AI provider (HTTPS)
  participant Pipe as Current-user versioned named pipe
  participant Plugin as Rhino 8 plugin (.NET 8)
  participant Rhino as RhinoCommon / active document
  participant Owner as Owner WPF (.NET 10)
  participant Functions as Authenticated Supabase Edge Functions

  User->>WPF: Select provider and explicitly consent to data transfer
  WPF->>App: CreateDesignPlan(prompt, document, consent, actor)
  App->>Provider: HTTPS JSON (no body logging; caller cancellation)
  Provider-->>App: Untrusted structured response
  App->>App: Parse bounded allow-list plan; validate dependencies and limits
  App-->>WPF: Preview typed plan against document revision
  User->>WPF: Confirm the exact plan and active document
  WPF->>Pipe: Versioned typed operation + correlation/request IDs + deadline
  Pipe->>Plugin: Current-user local IPC frame
  Plugin->>Rhino: Validate operation/revision and invoke on Rhino UI/document thread
  Rhino-->>Plugin: Actual document revision and created object ID
  Plugin-->>Pipe: Correlated typed response/error
  Pipe-->>WPF: Result or bounded error
  Owner->>Functions: Owner user JWT + idempotent admin request
  Functions->>Functions: Verify role, enforce policy, persist audit and mutation
  Functions-->>Owner: Accepted/rejected result and audit ID
```

## Customer app ↔ Rhino plugin

- The WPF customer app and Rhino 8 run as separate processes. Rhino owns the live document, viewport and geometry; the companion never fabricates a viewport.
- A local byte-mode named pipe uses `PipeOptions.CurrentUserOnly`, a 4-byte big-endian frame length, a bounded JSON envelope that rejects unknown members, hello negotiation for protocol major/minor, a per-connection session ID, request/correlation IDs, deadline, operation, expected document revision, and one typed payload/result. Each request opens a new connection; the client checks the negotiated response version and correlation/session binding.
- The allow-list includes `document.snapshot.get`, `document.list`, `objects.list`, `object.inspect`, `selection.get`, `selection.set`, `document.changes.get`, and `geometry.operation.execute`. Typed geometry permits `CreatePoint`, `CreateSphere`, and `CreateLine` with finite bounded coordinates, radius and document-tolerance checks. No script, language, file path, arbitrary URL, or model-generated executable payload is accepted.
- The plugin marshals RhinoCommon operations to Rhino's UI/document thread. Document-scoped operations use explicit runtime document IDs; geometry additionally checks the expected revision, creates an undo record before mutation, and returns the actual object ID and updated snapshot. The in-memory change feed/revision tracker and one-time approval replay cache are volatile and bounded.
- The desktop approval checkbox is the current approval source. The plugin validates token shape/use and current-user pipe access, but does **not** cryptographically attest that the pipe client is the signed desktop executable; same-Windows-user malware is outside this IPC identity boundary. Hello nonces are not used to authenticate peers. Do not treat the token shape as a replacement for user consent or Windows process security.
- Caller cancellation before dispatch prevents an operation from starting. Once a synchronous Rhino mutation begins, cancellation does not roll it back; the caller may see an unknown outcome if the pipe closes. The UI must refresh and obtain a new approval rather than blindly retry.

## AI orchestration ↔ Rhino tools

- AI orchestration never calls RhinoCommon and never submits C#, Python, Rhino scripts or arbitrary generated code. It requests a bounded typed plan with a small geometry allow-list.
- The user must explicitly consent before the prompt and selected document metadata are sent to the chosen HTTPS provider. API credentials are retrieved by opaque reference from Windows CurrentUser DPAPI, not from appsettings or source.
- The response is untrusted JSON and is parsed/validated locally for operation allow-list, finite coordinate ranges, step counts, identifiers and dependency cycles.
- The customer UI displays the plan and document revision. A separate approval checkbox is required; execution is rejected if the active document ID/revision changed. The Rhino adapter checks those constraints again.
- Prompts, provider request/response bodies and CAD geometry are not logged by default. Correlation IDs and bounded error codes are retained.

## Customer app ↔ Supabase

- `JJ.JewelCad.Supabase` uses named `IHttpClientFactory` clients over HTTPS. Configuration includes only a public project URL/key; the signed-in user's access/refresh tokens are stored by CurrentUser DPAPI. Customer and owner executables use separate application-specific secret directories.
- Requests send the public key in `apikey` and the current user's access JWT as `Authorization: Bearer`. RLS and Storage policies must enforce per-user access; a public key is not an authorization boundary.
- PostgREST query identifiers are restricted to simple names and values are encoded. The adapter exposes typed methods, not raw SQL. Object storage paths are bounded and user-scoped by the calling service/policy.
- Activation/status and privileged operations use Edge Functions. Service-role and signing keys belong only in server-managed function secrets. No service-role fallback exists in the desktop clients.
- Refresh calls are serialized to avoid refresh-token races. Sign-out deletes local tokens before attempting best-effort remote logout. HTTP logs omit authorization/apikey headers and bodies.
- Database schema/migrations, RLS, Storage buckets/policies, function deployments and server keys have not been deployed by this source implementation.

## Owner app ↔ licensing services

- The separate owner WPF process has its own DPAPI token store and sends a user JWT to narrowly scoped Edge Functions.
- Client role text and disabled buttons are UX only. The function must validate owner claims, perform the mutation, enforce idempotency, and persist an audit record server-side.
- Customer entitlements are verified from a signed payload using a configured ECDSA public key and checked for user/device binding, status and expiry. Signing material never ships in the desktop app or Rhino plugin.

## HTTP errors, cancellation and retries

- Outgoing HTTP calls receive caller cancellation and configured timeouts; correlation IDs are added by the HTTP pipeline.
- Automatic retry is limited to idempotent methods by default. POST/PATCH require an explicit idempotency key and a bounded replayable body. AI provider requests intentionally omit an idempotency key and are not automatically retried.
- Transient statuses and transport errors use bounded backoff/jitter; caller cancellation is not logged as a server fault. A response lost after a remote mutation remains an ambiguous outcome and must be reconciled, not blindly replayed.
- Diagnostics retain host/method/status/duration/correlation metadata only. The structured logger redacts credential and selected design/privacy fields; it never records request/response bodies.
