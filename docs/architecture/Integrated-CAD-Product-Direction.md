# Standing product direction: integrated Rhino 8 jewellery CAD

User-confirmed requirement, 2026-12-01. This is the reference for interpreting future ambiguous workflow/phase requests. Flag a conflict and ask before changing this direction; do not silently replace it with a standalone chatbot, mock viewport or ERP workflow.

## Product shell

JJ-JEWEL-CAD is a MatrixGold-style **integrated jewellery CAD environment**, with its own jewellery tools and controls. MatrixGold is a workflow/layout reference, not a requirement to embed, copy or depend on MatrixGold itself.

- **Top — JJ-JEWEL-CAD menus and toolbars:** Ring, Gemstone, Setting, Prongs, Surface, Tools, Render.
- **Left — AI Workshop:** AI provider, model selection, text prompt, image input, design plan, Approve & Create; subsequent scoped design-edit requests.
- **Center — actual Rhino 8:** genuine Rhino viewport, 3D jewellery modelling and editable CAD geometry. Not a screenshot, browser imitation or separately generated preview represented as Rhino geometry.
- **Right — jewellery design panels:** Properties, Layers, Objects, Gemstones, Parameters, Settings.

This is a conceptual layout; proportions, docking and visual design may be refined during implementation without changing the integrated environment requirement.

## Shared modelling workflow

AI Workshop, top jewellery tools, right panels and Rhino must operate on the **same active document, selection, component identities and revision state**. AI is a modelling participant, not merely an advisory chatbot.

Example brief: “Create an oval diamond ring with six prongs and a tapered gold shank.”

1. Understand text/image input and derive a structured jewellery specification.
2. Surface missing critical dimensions and explicit assumptions for review.
3. Show design plan and obtain approval before geometry mutation.
4. Invoke JJ-JEWEL-CAD typed jewellery tools and RhinoCommon / allow-listed Rhino command adapters to construct genuine geometry in the Rhino 8 document.
5. Show real editable components in the actual viewport; synchronize properties, layers, objects and parameters.
6. Support approved scoped edits to that same design, retaining unrelated geometry and rejecting stale revisions.

User mention of Rhino commands/tools does **not** authorize unrestricted AI-generated scripts or arbitrary command strings. Preserve typed operations, validation, approval, secret storage and revision checks.

## Hosting consequence and current gap

The target visible CAD shell must be Rhino-hosted/integrated (Rhino plugin menus/toolbars and docked panels are the preferred implementation route), with the actual Rhino working area in the center. WPF may supply compatible panel content or companion/admin/configuration workflows; a separate WPF main window communicating over IPC alone does not satisfy the final integrated-shell acceptance criterion.

Do not assume embedding Rhino into an arbitrary WPF window is supported. Verify Rhino 8 panel/docking and Windows integration APIs before implementation. Existing companion UI and typed IPC are preserved until a tested migration/reuse plan is available; do not delete or rewrite them wholesale.

## Evidence boundary

This document records the required target, not a shipped interface. Current proposal/compiler source is not evidence that the integrated shell, image pipeline, live provider, real ring generation or scoped Rhino edit works. Acceptance requires a real Rhino 8 demonstration with editable jewellery components and synchronized AI/manual controls.
