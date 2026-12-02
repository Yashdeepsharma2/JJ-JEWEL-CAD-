# ADR-0004 — Rhino-primary launch with a WPF companion

- **Status:** User-confirmed product direction; source implementation is unverified and product acceptance remains open.
- **Date:** 2026-12-01
- **Decision owners:** Product owner and engineering

## Context

The user confirmed the default experience as **“Rhino main + WPF companion.”** Rhino 8 must own the actual document, interactive viewport, and geometry operations. The original mandatory technology requirement also requires a separate C# WPF customer executable, so choosing Rhino as the primary CAD window does not remove that executable. The current branch contains a WPF customer source project and a RhinoCommon plugin source project, but no build, launch, plugin-load, or runtime verification has been run because the current sandbox lacks the product toolchain and host.

## Decision

1. **Rhino 8 is the foreground primary CAD window** in the normal design workflow. It owns the live viewport, active document, and all real RhinoCommon geometry operations.
2. The separate **JJ-JEWEL-CAD WPF customer application is the companion/launcher**. It hosts AI Workspace, provider/model settings, project/reference management, editable plans, approval, correction, licensing status, and Sync Model; it can be side-by-side or opened on demand.
3. The WPF app may launch or attach to Rhino and request that Rhino become foreground only through a supported, tested Windows/Rhino path. Users must also be able to open Rhino directly and connect the WPF companion to the running plugin.
4. The C# RhinoCommon plugin source now includes the status command, versioned/current-user named pipe, document/object/selection/change operations, and a bounded allow-list of typed point/sphere/line operations. `PipeOptions.CurrentUserOnly` is not executable identity attestation or cryptographic peer authentication; production security hardening and Windows/Rhino verification remain open.
5. Do not reparent Rhino windows, fake a viewport, or imply that an image snapshot is interactive. A Rhino-native dockable panel is not required by this selected arrangement; if considered later, it must use a documented Rhino UI API and remain compatible with the WPF-companion requirement.
6. The separate owner WPF executable remains separate and does not gain customer CAD authority.

## Alternatives considered

1. **WPF shell in foreground with Rhino as a secondary window:** rejected as the default because the user selected Rhino as the primary CAD window. It remains a possible fallback only if product-owner approval changes.
2. **Embed/reparent the complete Rhino window or viewport into WPF:** rejected unless official Rhino 8 documentation explicitly supports the required hosting API and a real integration test passes; undocumented HWND hacks are not acceptable.
3. **Rhino plugin only, no customer WPF executable:** not selected because it conflicts with the original mandatory C# WPF customer application requirement.
4. **Rhino-primary plus separate WPF companion/launcher:** selected by the user; preserves the genuine Rhino viewport and the required WPF app.

## Rationale

Rhino is the real CAD workspace designers already use; keeping its own window avoids replacing or simulating the viewport. The WPF companion preserves the requested C# WPF application for AI orchestration and product workflows. A strict IPC boundary keeps RhinoCommon out of the WPF process.

## Consequences and risks

- The product is a coordinated two-window workflow, not a single WPF window containing Rhino. Side-by-side layout, z-order, focus, startup/reconnect, and multi-monitor behavior must be tested.
- “Launch Rhino and foreground it” is a user-visible requirement, not a verified implementation. Auto-load, process discovery, plug-in activation, and foreground behavior depend on documented APIs and Windows/Rhino testing.
- If the supported plug-in activation/foreground path cannot be automated, the UI must provide an honest manual `Open/Focus Rhino` flow rather than a fake connected viewport.
- The WPF companion remains an independently installable customer EXE; it cannot be silently dropped to simplify the architecture.
- Official viewport embedding is not part of the selected experience. If later requested, it requires a new ADR and a real proof before implementation.

## Migration path

The initial WPF companion, Rhino plugin, and local IPC source now exist. Continue with separate processes and plain IPC contracts. First prove manual Rhino launch/plugin connection and current-user pipe behavior; then add supported launch/attach/focus behavior behind a service. Preserve direct Rhino-first startup as a fallback. Keep document/geometry commands in RhinoCommon and AI orchestration in WPF.

## Acceptance evidence still required

On a qualified Windows x64 host with licensed Rhino 8: launch the JJ workflow and verify Rhino opens/comes to the foreground; launch Rhino directly and verify the WPF companion attaches; confirm real geometry appears in Rhino's viewport; test disconnect/reconnect, focus, multi-monitor layout, Rhino exit, and no-plugin/no-license states. Verify all launch/plugin APIs against current official Rhino 8 documentation. No build, launch, plugin load, IPC check, or geometry operation has been run for the source; the product direction is accepted, but implementation remains unverified.
