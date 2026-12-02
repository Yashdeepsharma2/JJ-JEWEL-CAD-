# Rhino 8 Plugin Development

**Status:** Request-specific Phase 04 source is authorized and in progress, and request-specific Phase 05 jewellery domain/ring-band work is authorized and in progress (see `docs/development/Phase-05-Report.md` and `RhinoApiSupportMatrix.md`). The plugin/client source, typed protocol, and static checks exist, but no .NET build, C# test, Rhino load, Windows IPC, or geometry operation has been verified. The user selected `net8.0` for Rhino 8 and explicitly accepted the .NET 8 lifecycle risk; compatibility remains unverified.

## Scope and boundary

`src/Rhino/JJ.JewelCad.RhinoPlugin/` is the Rhino-hosted adapter. Rhino 8 remains the authority for the interactive document, viewport, selection, and actual CAD geometry. The separate `JJ-JEWEL-CAD.exe` WPF process is a companion client; it does not embed or simulate the Rhino viewport.

The plugin references the plain-value `JJ.JewelCad.Contracts` project and the `RhinoCommon.dll` supplied by the installed Rhino 8 host. It creates a small plugin-scoped dependency-injection container for its logger, revision tracker, command registry, dispatcher, and listener; it does not create the desktop `IHost` or load WPF, DPAPI, Supabase, AI, or licensing adapters.

## Selected target and SDK evidence

- Target framework: **`net8.0`** for the Rhino 8 plugin, as explicitly selected by the user.
- The user explicitly accepted the .NET 8 lifecycle risk so implementation could proceed. This decision is not evidence that the target builds or loads in a particular Rhino service release.
- McNeel's `Moving to .NET Core` guide, inspected at repository commit `d448ac8` on 2026-12-01, describes .NET 8 for Rhino 8.20 and recommends `net8.0` for Rhino 8 plugins. No exact Rhino/RhinoCommon installation is present in this sandbox.
- The project resolves RhinoCommon from `RhinoSystemDir` (or two configured default Windows paths) and marks the vendor reference `Private=false`. Do not copy or redistribute RhinoCommon with the plugin.
- The build target emits `JJ.JewelCad.RhinoPlugin.rhp` next to its managed dependencies. Keep the Contracts and framework dependencies available beside the plugin when deploying.

The following is a qualified-host instruction only; it has **not** been run:

```powershell
dotnet build .\src\Rhino\JJ.JewelCad.RhinoPlugin\JJ.JewelCad.RhinoPlugin.csproj `
  -p:RhinoSystemDir="C:\Program Files\Rhino 8\System"
```

See [`RhinoSdkVersionInfo.md`](../development/RhinoSdkVersionInfo.md) and [`RhinoCompatibilityReport.md`](../development/RhinoCompatibilityReport.md) for reference-only vendor evidence and the exact version gap.

## Plugin lifecycle and status command

`JJJewelCadPlugin.OnLoad` rejects a host whose major version is not 8, creates plugin-scoped logging/services, subscribes the document revision tracker, and starts the IPC listener. If startup fails, it stops partially initialized services and displays a generic message directing the user to redacted local diagnostics. `OnShutdown` stops the listener and unsubscribes the tracker on a best-effort basis.

`JJCADDESKSTATUS` reports the Rhino version and whether the local IPC listener is marked as running. Its presence in source is not evidence that the plugin loaded successfully; run it only after a qualified build and load test.

## Current local IPC protocol

The customer side is `NamedPipeRhinoClient`; the Rhino side is `RhinoIpcServer` and `RhinoIpcDispatcher`.

- The transport is a local byte-mode named pipe. The server permits one connected client instance and handles one negotiation plus one request per connection.
- Both ends request `PipeOptions.CurrentUserOnly`. This limits access to the current Windows user; it is **not** executable identity attestation, a cryptographic peer handshake, or protection from another process running as that same user.
- Hello negotiation exchanges the supported major/minor range. The plugin returns the selected protocol version, a random connection-scoped session ID, and a server nonce. The client nonce and server nonce are currently data fields only; neither side uses them to authenticate the peer or derive a secret.
- Each request is bound to the negotiated session and version. The client verifies response version, session ID, request ID, and correlation ID. Each new operation opens a new pipe connection/session.
- Frames use a 4-byte big-endian length followed by UTF-8 JSON. The configured maximum is 1,048,576 bytes. Both endpoints reject unknown JSON contract members; the server drops malformed, partial, or out-of-range frames without logging their contents.
- The envelope carries protocol version, request/correlation IDs, operation, expected document revision, deadline, session ID, and one typed payload. The dispatcher rejects unsupported operations, expired deadlines, incompatible major versions, and deadlines beyond its 30-second maximum. Normal desktop requests use a 3-second deadline; the server applies a 10-second timeout to one connection/request exchange.
- Rhino document operations are marshalled through `RhinoApp.InvokeOnUiThread`; the pipe listener does not perform RhinoCommon document mutations on its background thread.

The pipe name and protocol details are implementation constants, not a stable public API promise. Change protocol fields/operations only with coordinated desktop/plugin updates and contract review.

## Current operation allow-list

| Operation | Behavior | Current safeguards and limits |
|---|---|---|
| `document.snapshot.get` | Reports an explicit live document or the active document: runtime serial ID, name, revision, file basename, Rhino version, units, absolute tolerance, modified and active flags | Returns a disconnected/error result when the requested/active document is unavailable; does not send a full local path. |
| `document.list` | Returns up to 100 documents known to the plugin tracker, sorted by display name | The tracker seeds the active document on startup and observes document events afterward. A non-active document already open before plugin startup may not be in the initial known set until later discovered; this is not a durable all-documents inventory. |
| `objects.list` | Returns bounded object metadata and optional bounding boxes for a specified document | Page size is 1–200 with an offset bound; raw geometry bytes do not cross IPC. |
| `object.inspect` | Returns metadata for one object ID in a specified document | Requires a GUID and a live matching object. |
| `selection.get` / `selection.set` | Gets or changes selection for a specified document | Supports get, replace, add, remove, and clear; updates accept at most 500 unique object IDs and validate existence/selectability. |
| `document.changes.get` | Returns a cursor page from an in-memory document change feed | Limit is 1–200; tracker retains at most 2,048 events and at most 64 object IDs per event. The feed is volatile and may report truncated history. |
| `geometry.operation.execute` + `CreatePoint`, `CreateSphere`, or `CreateLine` | Creates one typed Rhino object in the exact target document | Requires a 64-hex approval identifier and exact expected document revision; finite coordinates are limited to absolute value `1,000,000`; sphere radius is positive and at most `1,000,000`; line length must exceed document tolerance; a Rhino undo record must open before geometry is created. |

Mutations run inside one Rhino undo record, close that record best-effort, attempt a view redraw, and return the created Rhino object ID and updated snapshot. If Rhino cannot open an undo record, the dispatcher refuses to create geometry. If finalizing a record fails after creation, the operation may already have changed the document; the failure is logged by event/type without payload and the client must refresh. The plugin accepts no generated source code, scripts, arbitrary commands, file paths, or model-selected endpoints.

## Approval and replay behavior

The application derives each per-step approval ID as lowercase SHA-256 hex from the user approval ID, plan ID, and step ID. The plugin validates only the 64-hex-character shape; it does not cryptographically verify the origin or contents of an approved plan. In-memory replay tracking stores completed approvals for the loaded plugin session, is bounded to 1,024 entries, and is not persisted across a Rhino/plugin restart. This mechanism is a duplicate-use guard, not an authorization system or substitute for explicit user approval and Windows process security.

## Document identity and revision behavior

The current document ID is `RhinoDoc.RuntimeSerialNumber`, which identifies the live document session and must not be treated as a durable project identifier. The revision tracker listens for document lifecycle, object add/delete/replace/undelete/attribute, document property, and selection events. Object/property mutations increment the revision; selection changes create feed events without incrementing the geometry revision. Plugin-owned mutations also record a revision/change event. This is a volatile change token, not a cryptographic document hash or a guarantee that every document-level setting/metadata change is represented. Event signatures and behavior remain unverified against an installed RhinoCommon assembly.

## Diagnostics, security, and failure limitations

- The JSON-lines diagnostics file is under the current user's LocalAppData, capped with a single rotated backup, and records event/time/category/level plus exception type only. It deliberately omits formatted messages, exception messages/stacks, IPC content, CAD geometry, credentials, and tokens. File-write failure is best-effort and must not block Rhino startup/shutdown.
- `PipeOptions.CurrentUserOnly` establishes a same-user OS boundary only. There is no signed-client check, peer executable attestation, mutual cryptographic authentication, or separately provisioned session secret.
- The one-time approval ID is not signed by the plugin and does not prove that a user reviewed a particular geometry payload. Do not rely on approval-ID shape alone for security decisions.
- A synchronous Rhino geometry mutation cannot be rolled back by cancellation after it starts. A pipe disconnect can leave the desktop unsure whether a request completed; callers must refresh the active document and must not blindly replay a mutation.
- Listener exceptions and malformed frames are contained without logging request/payload contents. Dedicated security review, recovery UX, and qualified Windows/Rhino testing remain outstanding.
- Only points, spheres, and lines are currently allow-listed. This is an integration scaffold, not a complete jewellery CAD modelling feature set.

## Installation and manual verification plan

No product build, installation, or manual check has been performed. When a qualified Windows/Rhino 8 host is available:

1. Build against the host's official RhinoCommon reference and record the exact Windows, .NET SDK, Rhino service release, and assembly version.
2. Install the `.rhp` and its managed dependencies through Rhino's supported plug-in management path; do not bundle RhinoCommon.
3. Load the plugin, run `JJCADDESKSTATUS`, and confirm listener startup/shutdown and dependency resolution.
4. Connect the companion; exercise hello negotiation, negotiated version, session/request/correlation binding, malformed/oversized frames, cancellation, pipe loss, and reconnect.
5. In disposable multi-document sessions, test snapshot/list, object paging/inspection, selection modes, change-feed cursor/truncation, and close/reopen behavior.
6. Execute explicitly approved point, sphere, and line operations; test stale document/revision rejection, tolerance and coordinate limits, undo-record failure, undo, redraw, approval replay, disconnect ambiguity, and plugin restart.
7. Verify diagnostics contain no prompts, file paths, geometry, credentials, raw exception message/stack, or IPC payload; record safe evidence and exact versions.

These are acceptance steps, not results. Request-specific Phases 04, 05, and 06 are authorized and in progress; this page does not mark any of them complete, does not authorize Phase 07, and does not change the separate PDF-derived P004/P009/P021/P022 status.
