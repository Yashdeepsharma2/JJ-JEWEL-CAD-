# Customer application shell — provisional Phase 005 prework

**Status:** This is a provisional shell/design proposal, not a visual sign-off or a completed PDF-plan P005. Separate WPF customer/owner source now exists for the user-selected `net10.0-windows` target, but it has not been built, launched, or usability-tested. P005's full acceptance gate remains open.
**Platform:** User-selected customer/owner WPF target: `net10.0-windows`. Rhino 8 plugin target: `net8.0`, with the user's explicit acceptance of the .NET 8 lifecycle risk. These are implementation choices, not compatibility evidence.
**Authority:** The master plan, requirements baseline, and ADR-0004 remain authoritative. This proposal and the current source do not close their build, security, product-review, or usability gates.

## 1. Product boundary and important interpretation

- Rhino 8 remains the user's foreground primary CAD window and owns the real document, viewport, and geometry operations. The customer WPF application is a separate companion/launcher; the owner application is a separate product process.
- Do not reparent Rhino windows, draw a mock viewport, or present a still image as an interactive CAD document. No viewport-hosting technology is selected.
- P005-T01's phrase **“centre Rhino area”** conflicts with the selected two-window arrangement if interpreted as embedding a viewport. This draft interprets the centre region as the **workspace and Rhino connection surface**: active-project/document context, connection state, and supported `Open Rhino` / `Focus Rhino` actions. It must not render or simulate Rhino geometry. The plan wording and this interpretation require product-owner review before P005 implementation.
- Production live Rhino status/metadata requires a reviewed, authenticated IPC boundary. Current source uses a `PipeOptions.CurrentUserOnly` named pipe with bounded, versioned frames, but does not attest the desktop executable or establish a cryptographic session; see [Rhino Plugin Development](Rhino-Plugin-Development.md). It must not load RhinoCommon or claim the Rhino document is connected when the plugin/session is absent.

## 2. Proposed workspace regions

```text
┌────────────────────────────────────────────────────────────────────┐
│ App menu / title / window controls                                  │
├────────────────────────────────────────────────────────────────────┤
│ Project and document context                 Rhino: Disconnected    │
├──────────────┬───────────────────────────────┬─────────────────────┤
│ Navigation   │ Workspace / connection area   │ AI Workspace        │
│              │                               │                     │
│ Workspace    │ Project, references, document │ Brief and plan      │
│ Projects     │ summary and next-step actions │ Provider/model state│
│ References   │ No simulated viewport        │ Approval state      │
│ Sync Model   │                               │                     │
│ Settings     │ Open Rhino / Focus Rhino      │                     │
├──────────────┴───────────────────────────────┴─────────────────────┤
│ Status: Rhino · network · save/recovery · app version              │
└────────────────────────────────────────────────────────────────────┘
```

This is a logical layout proposal, not a pixel-perfect or approved visual design. Exact menu names, panel minimums, widths, density, and docking mechanics remain for owner review and qualified Windows usability tests. Until measured, do not invent minimum dimensions or claim support for a particular display profile.

### Region responsibilities

| Region | Proposed responsibility | Must not do |
|---|---|---|
| Menu/title | App-level project, view, help, and window actions; show customer app identity/version | Expose owner-only commands in the customer app or imply Rhino is an embedded child window |
| Project/document context | Show the selected project and a document identity/revision only when obtained from a valid source | Treat a cached document name or stale connection as a live Rhino session |
| Navigation | Switch between workspace, projects, references, Sync Model, and settings | Hide persistent connection/recovery status behind a transient dialog |
| Workspace centre | Provide empty, project, document-summary, connection and recovery views | Render fake CAD geometry or silently mutate/open/save a Rhino document |
| AI Workspace | Preserve an editable brief/plan, explicit provider/model state, consent and approval state | Auto-send data, silently change providers, or dispatch an operation from generated text |
| Status region | Present Rhino, network, save/recovery and app-version state with text and accessible names | Rely on colour alone or imply availability from a decorative indicator |

The right panel's exact behavior while disconnected is open. Safe default proposal: keep local brief/project navigation usable, preserve drafts, and disable only actions that require a missing provider, authenticated service, or verified Rhino session; explain the reason and recovery action inline.

## 3. Startup and shutdown proposal

The intended startup flow is deliberately technology-neutral:

1. Start the customer shell without requiring Rhino or network availability.
2. Load and validate environment/user configuration; use a safe default layout if persisted layout data is absent or invalid. Do not load secrets from ordinary configuration files.
3. Detect whether another customer shell instance should be activated. A second launch should not silently create competing project/session state; the exact per-user/session scope and activation mechanism require security and Windows review.
4. Restore the last valid workspace only after validation; offer a recovery/default-layout path after a detected prior crash rather than repeatedly restoring a broken state.
5. Show explicit connection states: `Disconnected`, `Connecting`, `Connected`, `Unavailable`, or `Recovery required`. A connected state requires a current authenticated plugin session, not process discovery alone.
6. Show first-run setup as resumable tasks; do not block shell startup on optional account, provider, network, or Rhino setup.

### Orthogonal state model (proposal)

Keep shell lifecycle, Rhino connection, and network/provider availability as separate state dimensions. Avoid one combined enum that would multiply every Rhino, network, account, and provider combination into a new app state. The following labels are design vocabulary, not released wire/API values.

| Dimension | Proposed states | Transition rule |
|---|---|---|
| Shell lifecycle | `Starting`, `Ready`, `Recovery`, `Closing`, `Stopped` | `Starting` validates essential configuration and safe layout; recoverable layout/config issues enter `Recovery`; explicit recovery/reset returns to `Ready`; a controlled shutdown reaches `Stopped`. |
| Rhino link | `Disconnected`, `Discovering`, `Authenticating`, `Connected`, `Unavailable` | User action or an approved startup preference begins discovery; `Connected` is shown only after the authenticated plugin handshake and current document context are validated; process presence alone is insufficient. |
| Network/provider | Per-service `Available`, `Unavailable`, `NotConfigured` | A network/provider change updates only its service state; it does not force the shell or Rhino link into a global disconnected state. No silent provider fallback. |

On Rhino disconnect or failed authentication, immediately invalidate live document/session data, retain non-sensitive project drafts, and disable only commands requiring that session. On layout restore failure, use a safe default and surface reset/retry; do not loop on the same corrupt persisted state. On non-critical network/provider failure, keep the shell and local workflows available. Security-critical configuration failures must fail closed for the affected service and explain the safe recovery path.

### Duplicate launch and shutdown behavior (proposal)

The desired duplicate-launch behavior is activation of an existing shell instance rather than competing project state, but instance scope and the secure activation mechanism remain open. A second launch must not pass arbitrary commands, credentials, or untrusted document paths into a privileged workflow. Do not choose a mutex/IPC implementation before P004 contracts and Windows security review.

Shutdown should cancel or safely drain app-owned work, persist only validated shell preferences/layout, and report incomplete work. Closing the WPF companion must not implicitly close Rhino or discard a Rhino document; Rhino remains the document authority. No unreviewed auto-save or geometry mutation is introduced by shell shutdown.

Global exception handling should preserve a usable recovery path where possible and emit redacted diagnostics. Never log credentials, private CAD data, full prompts, stack traces in user-visible messages, or raw IPC/provider payloads. A crash bundle, if later implemented, must be previewable and user-approved under the privacy requirements.

## 4. Layout, configuration, accessibility, and recovery

- Treat saved layout as untrusted, versioned preference data: validate bounds/state before applying, fall back to defaults on corruption, and provide a visible reset-layout action. Storage format and exact location are undecided.
- Resizable/pinnable panels apply to the WPF companion only. They do not imply a Rhino dockable panel or supported viewport embedding. Collapse/reflow order and minimum panel dimensions require measurement at the supported window sizes.
- Environment-specific configuration must be explicit, validated, and secret-free. Do not ship production credentials or let a customer casually switch the release build to an unintended backend.
- The shell must remain usable with Rhino absent, the plugin disconnected, the network offline, or provider configuration incomplete. Errors should preserve local drafts and state what can still be done.
- Keyboard operation, logical focus order, visible focus, accessible names, screen-reader semantics, and non-colour status cues are first-class requirements. Test the requirement baseline's 100%, 150%, and 200% scaling and mixed-DPI/multi-monitor transitions on qualified Windows hardware; do not claim these have been tested here.
- Keep the app responsive during startup, layout restoration, network checks, and Rhino discovery. Measure against REQ-PERF-001 on the agreed reference machine; the Linux sandbox provides no cold-start or UI responsiveness evidence.

## 5. Provisional state and manual-check matrix

| Scenario | Expected shell behavior | Evidence still required |
|---|---|---|
| First launch, Rhino unavailable | Open the companion; show disconnected state and supported next steps; retain local workspace access | Qualified Windows startup test |
| Rhino running without plugin/session | Show not connected; do not infer document access from process presence | Real Rhino/plugin lifecycle test |
| Network/provider unavailable | Keep local views and drafts usable; show actionable offline/dependency state | Offline/provider failure tests |
| Invalid or missing layout | Use safe defaults and offer reset; do not crash/restart-loop | Persistence corruption/recovery tests |
| Second app launch | Activate the chosen existing instance or follow an approved alternative; avoid duplicate unsaved state | Single-instance/session security test |
| Prior crash during layout restore | Offer a safe/default workspace path; preserve recoverable local state | Crash/restart integration tests |
| Display scale/monitor changes | Keep controls visible, keyboard-accessible and recoverable without hidden panels | 100/150/200% and mixed-DPI Windows test matrix |
| Companion shutdown while Rhino is open | Close the shell without implicitly closing Rhino or mutating its document | Real two-process shutdown/reconnect tests |

## 6. Decisions and acceptance still open

- Resolve the “centre Rhino area” wording with the product owner while preserving the user-confirmed Rhino-primary/WPF-companion direction. If actual embedding is requested, require current official McNeel support documentation, an ADR change, and a real-host proof; do not implement an HWND workaround.
- Source contracts and a solution now exist, but this does not mark P004 or any PDF-plan prerequisite complete. Keep the plan's phase gates distinct from the separately user-authorized Phase 02 implementation work.
- The Rhino 8/.NET target choice is recorded in ADR-0002: WPF `net10.0-windows`, Rhino 8 plugin `net8.0`; the user accepted the .NET 8 lifecycle risk. Compatibility/load evidence still requires a qualified Windows/Rhino host and user authorization to verify.
- Choose supported startup/attach/focus, plugin discovery, single-instance scope, layout persistence location/versioning, panel dimensions, and docking behavior only after the relevant platform/API and owner reviews.
- Review the current shell and owner UI source against the requirements baseline; complete first-run/authentication/provider-consent and diagnostics workflows without assuming credentials, provider availability, or account policy.

WPF source exists, but this proposal has not been implemented as a complete/approved shell design. No WPF build, launch, UI automation, Windows host test, or Rhino test has been run.
