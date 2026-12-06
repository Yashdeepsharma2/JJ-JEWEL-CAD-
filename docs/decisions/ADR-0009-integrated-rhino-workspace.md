# ADR 0009 — Rhino-hosted integrated workspace

Status: accepted target; implementation incomplete, runtime not verified.
Date: 2026-12-01.

Supersedes the **final product-shell interpretation** of ADR0004, not its existing companion/IPC implementation. Rhino 8 is the visible main CAD host, with native viewport center, JJ tools at top, AI Workshop left and jewellery properties right. Use native Rhino dock panels, not an imitation viewport or unsupported WPF embedding. Eto panels run inside the plugin's runtime; existing net10 WPF services cannot be referenced by the net8 plugin without a reviewed compatibility bridge. Preserve current companion services and approval contracts until reuse is implemented.

Evidence: McNeel rhino-developer-samples branch 8 at `8462fc3487f8b7a58595ef73f6a5c09f92717f60`, `rhinocommon/cs/SampleCsEto/Commands/SampleCsEtoPanelCommand.cs` and `Views/SampleCsEtoPanel.cs`: panel registration/open/close, GUID, uint document constructor, IPanel visibility lifecycle. Additional Rhino8 source: rhino3dm branch 8.x at `ae6555d7b11389b453c31d5087ee5f8519eae808`, `src/dotnet/rhino/rhinosdkpanels.cs`, native docking registration and allowed constructors. Sample target net7/net48 is not proof of installed Rhino8/net8 compatibility; test exact installed runtime/binaries.

Native docking/resizing/theme/DPI/layout management is delegated to Rhino. Programmatic side placement, custom layout presets, top ribbons and persistence have not been implemented or verified. Until then, users manually dock the AI panel left and property panel right. Never overwrite the user's Rhino layout on plugin load. No startup auto-opening panels or geometry mutation.

Security: host commands are typed, fixed actions. No RunScript gateway, AI command text or arbitrary plugin invocation. New unfinished generation/edit commands stay disabled, labelled unavailable. Native document state is read only and never sent to AI implicitly.
