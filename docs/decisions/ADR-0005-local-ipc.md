# ADR-0005 — Local IPC transport and trust boundary

- **Status:** Named-pipe transport and bounded protocol are implemented in source; peer identity hardening and Windows/Rhino verification remain open.
- **Date:** 2026-12-01
- **Decision owners:** Engineering and security reviewer

## Context

The customer WPF process and Rhino 8 plugin run separately. The desktop must send approved typed commands and receive document/result snapshots without loading RhinoCommon. The bridge must handle stale sessions, malformed input, cancellation and document revision changes. A pipe name alone is not authentication, and a same-user client may be another process running under that user's account.

The current code is a first transport implementation: the Rhino plugin hosts a server named pipe, the customer connects as a client, and both use `PipeOptions.CurrentUserOnly`. This is a current-user OS access boundary only. The implementation does not perform executable identity attestation, a cryptographic peer handshake, or signed-client/session-nonce validation.

## Decision

Use a Windows named pipe for the initial same-machine transport, with the following implemented source behavior:

- The Rhino plugin listens on `JJ-JEWEL-CAD-Rhino-v1`; the customer opens a client connection for each request.
- Both ends request `PipeOptions.CurrentUserOnly`. This restricts pipe access to the current Windows user where supported by the selected runtime; it does not distinguish the signed desktop executable from another process running as that user.
- Each connection handles one request. Frames contain a 4-byte big-endian length and UTF-8 JSON, capped at 1,048,576 bytes.
- Versioned envelopes carry protocol major/minor, request/correlation IDs, operation, expected document revision, deadline and a typed payload. The dispatcher requires major version 1; minor-version negotiation and heartbeat are not implemented.
- The current allow-list is `document.snapshot.get` plus `geometry.operation.execute` for `CreatePoint` and `CreateSphere`. Rhino work is dispatched through Rhino's UI thread and rechecks active document/revision and bounded parameters.
- Client-side deadlines, response version/correlation checks and server-side frame/request bounds fail closed. Caller cancellation or disconnect does not imply rollback of a geometry mutation already in progress.

Do not interpret an approval-ID shape check as cryptographic authorization. The application derives SHA-256 step IDs, but the plugin currently checks only their 64-hex-character shape and tracks recently completed IDs in bounded, in-memory state. This is a duplicate-use guard for the loaded plugin session, not a signed approval proof.

## Future hardening requirements

Before production release, security review must decide and test whether to add a stronger client/session binding, including explicit Windows SID/ACL behavior, caller process identity/signature policy, and a protocol handshake tied to the Rhino build/plugin/protocol. Never embed a reusable shared secret in the desktop executable and treat it as proof of identity. Any additional handshake must be reviewed for same-user malware limits and key lifecycle.

The production acceptance suite should exercise malformed/oversized/replayed requests, unknown operations, wrong document/revision, reconnect after process restart, deadline/cancellation/disconnect outcomes, and actual Rhino execution. Add heartbeats or reconnect state only if required by the product and designed with safe non-replay semantics.

## Alternatives considered

1. **Local TCP/WebSocket:** not selected as the initial transport because port discovery, firewall and network-listener exposure add surface on one Windows PC.
2. **Shared files/polling:** not selected because of latency, race conditions, stale commands and weaker cancellation semantics.
3. **Direct DLL/in-process call from WPF:** rejected because Rhino owns its runtime/document context and this bypasses plugin lifecycle.
4. **Windows named pipes:** selected for the initial local transport; OS identity behavior and security hardening still require a real Windows test and review.

## Rationale

Named pipes keep this initial same-machine traffic off the network and are available to the selected Windows desktop/Rhino processes. Bounded frames, typed operations, deadlines, correlation checks, and document revisions reduce malformed, stale, or accidental requests. These controls do not eliminate same-user process risk, so the current transport is not a production authentication claim.

## Consequences and risks

- The implementation is same-user local IPC, not authenticated executable-to-executable RPC. A compromised process under the same Windows account can attempt to connect.
- `PipeOptions.CurrentUserOnly`, named-pipe behavior, Rhino dispatch semantics and the selected target must be verified on the actual Windows/Rhino host.
- The pipe serializes one request per connection and the server handles one client at a time; there is no heartbeat or persistent authenticated session.
- A lost response after a non-idempotent geometry mutation leaves an ambiguous result. The client must refresh the document and must not blindly replay the operation.
- Frame bounds, correlation checks, deadlines, the operation allow-list and the document revision token reduce accidental/stale input but do not replace OS/process security or user approval.

## Migration path

Keep DTOs in `JJ.JewelCad.Contracts` and transport code behind the desktop adapter. Evolve the wire contract with coordinated client/plugin changes and explicit protocol-version behavior. Fuzz the parser and test the true Windows ACL/identity behavior before claiming a production trust boundary.

## Verification still required

The source has not been built, tested, loaded into Rhino, or exercised over a live pipe. Verification is authorized; when a qualified Windows/Rhino 8 host is available, record exact OS/.NET/Rhino/RhinoCommon versions and test `CurrentUserOnly`, caller process policy if added, malformed/oversized frames, replay, disconnect, restart, deadlines, cancellation, actual document revision behavior, undo, and geometry. Until then, this ADR records an implementation boundary and known security limitations—not a successful IPC test or production security approval.
