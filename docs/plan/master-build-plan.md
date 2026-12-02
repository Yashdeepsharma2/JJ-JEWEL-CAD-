# JJ-JEWEL-CAD 100-Phase Master Build Plan (text extraction)

> Source: `JJ-JEWEL-CAD_100_Phases_10-15_Tasks_Each.pdf`. The PDF remains authoritative; page breaks are retained for traceability.

## Source page 1

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 1
JJ-JEWEL-CAD
100-PHASE MASTER BUILD PLAN
10 TASKS IN EVERY PHASE · 1,000 TRACKABLE TASKS
DIRECT INSTRUCTION TO THE AI AGENT
Build the complete JJ-JEWEL-CAD product according to this specification. Execute all 100 phases in order. Every phase
contains 9 implementation tasks plus a mandatory 10th completeness-sweep task. Do not move to the next phase while any
in-scope work, edge case, integration, test, bug fix, security check, documentation item or acceptance criterion remains
unfinished.
Product: JJ-JEWEL-CAD — AI-powered jewellery CAD platform
Applications: JJ-JEWEL-CAD.exe (customer), JJ-JEWEL-OWNER.exe (owner/admin)
CAD engine: genuine Rhino 8 + RhinoCommon plugin
Desktop: C# / .NET / WPF
Backend: Supabase
Deliverables: complete source code, tests, installers, Rhino plugin, backend migrations and documentation.
Never mark a mockup, placeholder, hard-coded fake response or nonfunctional button as complete. Verify current third-party APIs, SDK
capabilities, model licences, pricing and free-tier terms against official documentation. Never fabricate credentials or test results.

## Source page 2

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 2
Execution rules
• Maintain docs/plan/phase-tracker.md with all 100 phases, every task, status, dependencies, files changed, tests, evidence, blockers and completion
date.
• Each phase has exactly 10 numbered tasks in this plan. Task 10 is mandatory and must discover and finish all remaining work in that phase's scope.
• Statuses: Not Started, In Progress, Blocked, In Review, Complete. A blocked task must state the precise missing input and a practical next step.
• Build and test continuously. Run regression tests before closing each phase. Preserve all working code and avoid replacing working modules with
demos.
• Use original JJ-JEWEL-CAD code, UI and libraries. Do not copy MatrixGold proprietary source, icons, assets or protected libraries.
• Rhino 8 must be the real geometry engine. Verify supported embedding APIs; if embedding is unsupported, use a robust connected-window mode and
secure IPC rather than unsupported window hacks.
• AI must call typed, allow-listed Rhino tools. Never execute unrestricted model-generated code. Require approval for destructive or high-impact actions.
• Offline signed expiry can be enforced locally, but a fully disconnected PC cannot learn about a remote revocation until it reconnects. Implement and
document this honestly.
• AI providers and 3D models must be enabled only after verifying API availability, licence, commercial-use conditions, quotas, hardware and data
policies.
100 detailed development phases
PHASE 001 — Product discovery and requirements baseline and Product scope, exclusions and acceptance
criteria
Objective: Turn the product vision into a testable, signed-off requirements baseline. Prevent ambiguity about what is included in the first production release.
01. Interview/derive user workflows for jewellery CAD designers, owners and support staff; Separate mandatory launch features from optional
post-launch enhancements
02. Define user personas, roles, permissions and typical usage journeys; Define exact meaning of working feature versus prototype, mock or
placeholder
03. Document functional requirements for both desktop applications and Rhino plugin; Define production-readiness criteria for User EXE, Owner EXE
and Rhino plugin
04. Document non-functional requirements for performance, reliability, usability and maintainability; Define jewellery CAD accuracy and
manufacturing-review boundaries
05. Define supported Windows versions, Rhino 8 editions/builds and hardware assumptions; Define AI automation autonomy levels and user approval
gates
06. Define supported file formats, size limits, import/export expectations and units; Define provider/API availability assumptions and failure behaviour
07. Define AI use cases, model capabilities, privacy expectations and offline boundaries; Define licensing, privacy, security and legal acceptance criteria
08. Define licensing plans, one-PC binding, expiry, renewals and owner operations; Define measurable performance targets and supported project
sizes
09. Create requirement IDs, priorities, dependencies and acceptance criteria; Create traceability from every requirement to a phase, test and
deliverable
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 002 — Architecture and technical decision records
Objective: Choose a supportable architecture and record all material engineering decisions.
01. Create system context, container, component and deployment diagrams
02. Choose supported .NET target after checking Rhino 8 SDK compatibility
03. Choose WPF application architecture and dependency injection approach
04. Choose Rhino integration strategy using documented Rhino APIs
05. Choose secure local IPC protocol between desktop app and Rhino plugin
06. Choose AI adapter, model registry and orchestration boundaries
07. Choose Supabase access pattern and trusted backend responsibilities
08. Choose logging, telemetry, configuration and secret-storage approaches
09. Record alternatives, risks, rationale and migration path in architecture decision records
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the

## Source page 3

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 3
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 003 — Repository bootstrap and coding standards
Objective: Create the durable monorepo foundation used by all 100 phases.
01. Create Git repository and main solution file
02. Create global SDK and package version policy files
03. Create Directory.Build.props and central package management
04. Add .editorconfig, analyzers, nullable reference types and formatting rules
05. Add .gitignore and safe handling rules for secrets and generated files
06. Create README with setup, build and test instructions
07. Create license and third-party notices inventory
08. Create branch, commit and pull-request conventions
09. Create repository ownership and code review rules
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 004 — Shared domain and contracts foundation
Objective: Define stable contracts shared across the desktop apps, plugin, backend and AI.
01. Define core IDs, timestamps, result types and error model
02. Define user, project, document and device domain entities
03. Define geometry/document metadata DTOs without leaking Rhino SDK types into UI
04. Define AI provider, model and capability contracts
05. Define AI plan, task, execution and validation contracts
06. Define licensing, plan, activation and entitlement contracts
07. Define versioned IPC request/response envelopes
08. Define API versioning and backward compatibility rules
09. Add contract validation, serialization tests and schema documentation
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 005 — Application shell and startup lifecycle and Navigation, docking and workspace layout
Objective: Build the real WPF desktop foundation. Create the flexible main application workspace.
01. Create JJ.JewelCad.App WPF executable project; Implement main window regions for top menus, left tools, centre Rhino area and right AI panel
02. Create application bootstrapper and dependency injection container; Implement resizable splitters and minimum panel dimensions
03. Implement startup, shutdown and single-instance behaviour; Implement dock/undock or supported docking behaviour
04. Implement global exception handling and crash-safe shutdown; Implement saved workspace layouts and restore defaults
05. Implement splash/loading and first-run setup flow; Implement tabbed documents and active-project navigation
06. Implement application version and update metadata display; Implement panel visibility, pinning and reset-layout commands
07. Implement environment-specific configuration loading; Implement keyboard navigation and accessibility semantics
08. Implement graceful startup when Rhino or network is unavailable; Implement high-DPI scaling and multi-monitor behaviour
09. Add shell startup/shutdown integration tests and user-facing diagnostics; Test layout persistence, resizing, recovery and all supported display scales
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.

## Source page 4

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 4
PHASE 006 — Visual design system and themes
Objective: Create a consistent, original visual language inspired by professional CAD tools.
01. Define colour, typography, spacing, border and elevation tokens
02. Create light and dark themes with readable contrast
03. Create reusable buttons, menus, tooltips, tabs, cards and dialogs
04. Create icon guidelines and original icon assets
05. Create status, warning, error, success and progress visual states
06. Create empty, loading, offline and permission-denied states
07. Create consistent keyboard focus and accessibility visuals
08. Create theme switching and persisted user preference
09. Audit every screen for visual consistency, missing states and accessibility defects
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 007 — Menu bar and command routing
Objective: Implement the upper menu system and make every menu item functional.
01. Define File menu commands and document lifecycle actions
02. Define Edit menu commands and undo/redo routing
03. Define View menu commands and viewport controls
04. Define Curve, Surface, Solid and Transform menu groups
05. Define Jewellery, Gemstone, Setting and Library menu groups
06. Define AI menu commands and workspace actions
07. Implement command IDs, routing, enabled/disabled state and shortcuts
08. Implement contextual menus and command search
09. Verify every visible menu item has a real action, test and help text
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 008 — Ribbon and toolbar framework
Objective: Build reusable top and left toolbars for CAD workflows.
01. Implement ribbon tabs, groups and command buttons
02. Implement left vertical toolbar framework
03. Implement toolbar icon sizing, labels and tooltips
04. Implement command search and favourites
05. Implement context-sensitive toolbar states
06. Implement user-customisable toolbar arrangement where feasible
07. Implement toolbar configuration persistence and reset
08. Connect toolbar commands to application and Rhino plugin services
09. Audit all toolbar buttons for working handlers, keyboard support and tests
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 009 — Rhino 8 SDK feasibility and compatibility spike and Rhino plugin lifecycle and deployment
Objective: Prove the real Rhino 8 integration path before investing in advanced UI. Create a robust installable JJ Rhino plugin.
01. Inspect installed Rhino 8 version and SDK assemblies; Create plugin project and unique plugin identity

## Source page 5

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 5
02. Read current official Rhino 8 developer documentation; Implement plugin load, unload and shutdown lifecycle
03. Create minimal RhinoCommon plugin skeleton; Register commands and plugin metadata
04. Build and load a test plugin in Rhino 8; Implement version and Rhino compatibility checks
05. Verify document access, command invocation and viewport capture; Implement plugin settings and per-user configuration
06. Evaluate supported embedding/integration options and constraints; Implement plugin logging and diagnostic export
07. Measure startup, memory and command latency; Implement plugin installation, update and removal scripts
08. Record supported Rhino versions, deployment prerequisites and limitations; Test clean install, upgrade, repair and uninstall
09. Deliver a tested integration decision and fallback connected-window design; Resolve all remaining plugin lifecycle, signing, deployment and
compatibility issues
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 010 — Rhino document and viewport bridge
Objective: Connect JJ desktop to the genuine Rhino document and viewport.
01. Implement active Rhino instance discovery
02. Implement active document discovery and identity tracking
03. Implement document units and tolerance retrieval
04. Implement viewport state and active view retrieval
05. Implement viewport image capture for AI context
06. Implement object selection and highlighting bridge
07. Implement layer and object metadata retrieval
08. Implement document change notifications
09. Test reconnect, multiple documents, closed documents and stale document references
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 011 — Secure local IPC bridge
Objective: Provide authenticated communication between the desktop app and Rhino plugin.
01. Select named pipes or another supported local IPC mechanism
02. Define versioned request and response message envelopes
03. Implement local endpoint discovery and lifecycle
04. Authenticate the local client and validate caller identity where possible
05. Validate message sizes, schemas, IDs and timeouts
06. Implement cancellation and request correlation
07. Implement reconnect, heartbeat and stale-session handling
08. Add IPC audit logs and sensitive-data redaction
09. Fuzz and test malformed, oversized, replayed and interrupted IPC messages
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 012 — Rhino command execution service
Objective: Execute approved modelling operations through a typed command interface.
01. Define allow-listed Rhino tool registry
02. Define typed parameters and JSON schemas for every tool
03. Implement command validation before dispatch
04. Implement execution queue and single-document coordination

## Source page 6

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 6
05. Implement progress, completion and structured error events
06. Implement cancellation for cancellable operations
07. Implement document and object preconditions
08. Implement result summaries and affected-object identifiers
09. Test invalid arguments, timeouts, command failures and safe recovery
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 013 — Rhino geometry inspection services
Objective: Give AI reliable, structured knowledge of the current CAD model.
01. Retrieve object IDs, types, names and layer membership
02. Retrieve bounding boxes, dimensions and transforms
03. Retrieve curve, surface, Brep and mesh metadata
04. Retrieve units, tolerance and document settings
05. Calculate supported area, length, volume and mass properties
06. Detect invalid or deleted object references
07. Create compact model summaries suitable for AI context
08. Implement optional viewport snapshots and selected-object snapshots
09. Validate inspection accuracy against known Rhino test documents
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 014 — Rhino undo, checkpoints and document safety
Objective: Make automated modelling recoverable and safe.
01. Integrate Rhino undo records where supported
02. Create named AI operation checkpoints
03. Record pre-operation document state and affected object IDs
04. Implement rollback strategy for multi-step operations
05. Implement safe cancellation and partial-failure handling
06. Protect user edits from unintended overwrite
07. Prompt before destructive or irreversible actions
08. Persist execution history and recovery metadata
09. Test undo, rollback, app crash and Rhino crash scenarios
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 015 — File and document lifecycle integration
Objective: Handle Rhino projects and exports reliably.
01. Implement New, Open, Save and Save As workflows through Rhino
02. Implement dirty-document and unsaved-change prompts
03. Implement recent files and project metadata
04. Implement 3DM import and export workflows
05. Implement STL, OBJ and STEP import/export where Rhino supports them
06. Preserve units and document tolerance on import/export
07. Handle file locks, missing paths and permission errors
08. Implement autosave or recovery guidance where supported

## Source page 7

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 7
09. Test large files, corrupted files, cancelled dialogs and round-trip fidelity
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 016 — Rhino layers, materials and object metadata
Objective: Expose core document organisation and presentation features.
01. Read and create layers and nested layer paths
02. Set layer visibility, lock state and colour
03. Read and assign object names and user strings
04. Read and assign supported material properties
05. Manage object colour and display attributes
06. Synchronise selected object and layer in the JJ UI
07. Protect locked and hidden objects during AI operations
08. Implement layer/object filters and search
09. Test persistence, selection behaviour and metadata round trips
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 017 — Rhino modelling primitives and transforms and Rhino surface and solid operations
Objective: Provide the low-level geometry toolkit used by AI and jewellery tools. Expose advanced modelling operations with robust error handling.
01. Expose point, line, polyline and circle creation; Expose Brep and surface creation tools
02. Expose arc, ellipse and curve construction; Expose trim, split and join operations
03. Expose plane, box, sphere, cylinder and other supported primitives; Expose Boolean union, difference and intersection
04. Expose move, rotate, scale, mirror and array transforms; Expose fillet and blend operations where valid
05. Expose curve joining, splitting and simplification where supported; Expose cap, shell and offset operations where supported
06. Expose extrusion, revolve, sweep and loft tools; Expose surface continuity and validity inspection
07. Expose offsets and planar surface creation; Expose solid closure and naked-edge checks
08. Validate units, tolerances, orientation and input domains; Return structured reasons when an operation fails
09. Add geometry regression tests for all exposed primitives and transforms; Test edge cases, tolerances, invalid inputs and Rhino version differences
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 018 — Rhino mesh operations and conversions
Objective: Support mesh-based AI assets while preserving CAD quality boundaries.
01. Import supported mesh formats and inspect metadata
02. Check mesh normals, manifoldness and watertightness
03. Repair or report common mesh defects where safe
04. Reduce or subdivide mesh under explicit limits
05. Convert mesh to Brep only when appropriate and supported
06. Convert CAD geometry to mesh with controlled tolerances
07. Calculate mesh bounds, area and volume where valid
08. Tag mesh-derived geometry as non-native/manufacturing-review required
09. Test large meshes, memory use, conversion quality and export fidelity
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.

## Source page 8

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 8
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 019 — Rhino dimensions, measurements and annotations
Objective: Make exact sizing and design communication available to AI.
01. Read document units and tolerance
02. Measure curve lengths and radii
03. Measure object bounds and distances
04. Measure supported angles and diameters
05. Create dimension annotations and leaders
06. Create text and labels with supported Rhino APIs
07. Display ring size and design parameters in the application
08. Convert units safely and show unit labels everywhere
09. Validate measurement calculations against reference geometry
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 020 — Rhino viewport controls and presentation
Objective: Make live design progress visible and understandable.
01. Expose zoom, pan, rotate and named-view controls
02. Expose display mode selection
03. Capture viewport images at configurable resolution
04. Highlight objects created or modified by the AI
05. Show temporary construction geometry distinctly
06. Synchronise object selection from AI plan to Rhino
07. Implement safe viewport refresh and redraw throttling
08. Capture before/after previews for each execution step
09. Test viewport performance and behaviour across multiple views
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 021 — Jewellery domain model and measurement rules
Objective: Create jewellery-specific data models and reusable rules.
01. Define jewellery item, component, metal and gemstone entities
02. Define ring size systems and conversion rules
03. Define gemstone shape, dimensions, carat metadata and orientation
04. Define metal purity, density metadata and units
05. Define design parameters and manufacturing tolerances as configurable rules
06. Define component relationships and attachment points
07. Define jewellery-specific warnings and validation severity
08. Version jewellery schemas and library metadata
09. Validate domain models with realistic jewellery examples and expert review
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 022 — Ring design library
Objective: Create an original parametric ring component library.

## Source page 9

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 9
01. Define ring profile and shank parameter schema
02. Create standard shank profiles and editable templates
03. Create comfort-fit and flat-interior variants
04. Create tapered, split and bypass shank patterns
05. Create signet and cathedral base templates
06. Create ring size and circumference parameter mapping
07. Create thumbnails, tags and searchable metadata
08. Implement insert, edit, duplicate and save-to-library workflows
09. Validate every template for units, geometry validity and editability
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 023 — Prong and setting component library
Objective: Create reusable gemstone holding components.
01. Define prong parameter schema and supported styles
02. Create round, claw, tab, shared and other original prong templates
03. Define prong count, diameter, height, taper and placement
04. Create basket and gallery structures
05. Create bezel and partial bezel templates
06. Create channel and bar setting templates
07. Create stone-seat and clearance parameters
08. Add previews, categories, metadata and editable controls
09. Validate stone contact, prong engagement, collisions and manufacturability warnings
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 024 — Gemstone and diamond library
Objective: Create an accurate, searchable gemstone asset catalogue.
01. Define gemstone shape and dimension metadata
02. Create round brilliant and common fancy-shape profiles
03. Create calibrated stone size tables with source attribution
04. Create stone orientation and table/culet conventions
05. Create gem preview geometry and display materials
06. Create placement, rotation and spacing controls
07. Create user custom stone definitions
08. Add carat estimate metadata with clear approximation labels
09. Validate dimension tables, unit conversions and placement behaviour
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 025 — Pavé, channel and repeated stone layouts
Objective: Build reliable repeated gemstone placement tools.
01. Define pavé layout parameters and pattern types
02. Create row, grid and staggered placement algorithms
03. Create channel stone spacing and end constraints
04. Create shared-prong layout support

## Source page 10

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 10
05. Create stone collision and clearance checks
06. Create edge and boundary clipping rules
07. Preview and edit stone count and spacing
08. Optimise large placement sets for viewport performance
09. Test irregular boundaries, variable stones and incomplete layouts
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 026 — Pendant, necklace and chain library and Earring and bracelet library
Objective: Create editable necklace and pendant components. Create reusable earring and bracelet design elements.
01. Define pendant profile and attachment metadata; Define earring component and pair metadata
02. Create bail and loop components; Create stud, drop, hoop and hook templates
03. Create chain link and repeated-link templates; Create post, backing and hinge components
04. Create rope, twist and decorative chain variants; Define bracelet sizing and curvature controls
05. Create necklace curve and length controls; Create link and bangle templates
06. Create clasp and connector components; Create clasp, safety and connector components
07. Create gemstone and motif placement helpers; Create symmetry and pair-generation helpers
08. Create searchable previews and editable library entries; Add material, stone and dimension metadata
09. Validate closure, attachment strength warnings, units and exports; Validate symmetry, clearances, closure and editable parameters
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 027 — Jewellery library manager and content pipeline
Objective: Make libraries manageable, extensible and safe to update.
01. Create category tree, search, filters and favourites
02. Create component preview and detail panel
03. Create insert, replace, duplicate, rename and delete workflows
04. Create user library and shared library separation
05. Define library package format and schema version
06. Validate imported library packages and reject unsafe content
07. Implement thumbnails and preview generation
08. Implement backup, restore and migration of library content
09. Audit all library actions, permissions, missing assets and compatibility
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 028 — AI provider abstraction and credentials
Objective: Create provider-independent AI connectivity.
01. Define provider adapter interface and capability contract
02. Implement provider configuration storage without plaintext secrets
03. Integrate Windows DPAPI or equivalent secret protection
04. Implement API key add, edit, test, rotate and delete flows
05. Implement endpoint/base URL and custom header support safely
06. Implement timeout, cancellation and retry policy
07. Implement provider health status and diagnostics
08. Implement secure secret redaction in logs and crash reports

## Source page 11

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 11
09. Test invalid keys, expired keys, rate limits and network failures
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 029 — OpenAI provider integration
Objective: Integrate supported OpenAI APIs through a dedicated adapter.
01. Verify current official API documentation and supported endpoints
02. Implement authentication and endpoint configuration
03. Implement text and vision request paths supported by chosen models
04. Implement structured output and tool calling where supported
05. Implement streaming responses and cancellation
06. Implement file/image handling according to current API support
07. Map provider errors, rate limits and usage metadata
08. Add model selection and capability discovery where available
09. Test adapter against mocked responses and a real opt-in API key
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 030 — Google Gemini and Gemma integration
Objective: Integrate Gemini API and supported Gemma deployment paths.
01. Verify current official Gemini API and model catalogue
02. Implement Gemini authentication and configuration
03. Implement text, image and supported file input
04. Implement structured output and function/tool calling where supported
05. Implement streaming, cancellation and safety response mapping
06. Implement model discovery and capability metadata
07. Implement Gemma support through documented hosted or local endpoints
08. Map quota, free-tier and billing status without assumptions
09. Test multimodal prompts, invalid credentials and provider outages
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 031 — Anthropic Claude integration
Objective: Integrate Claude models with documented capabilities.
01. Verify current Anthropic API documentation and model catalogue
02. Implement authentication and model selection
03. Implement text and image input supported by models
04. Implement tool use and structured result mapping
05. Implement streaming and cancellation
06. Implement token and usage metadata handling
07. Map safety refusals, context limits and rate limits
08. Implement provider health checks and error diagnostics
09. Test adapter with mocks and real opt-in credentials
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.

## Source page 12

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 12
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 032 — DeepSeek integration
Objective: Integrate DeepSeek models through supported API routes.
01. Verify current official API and model identifiers
02. Implement API authentication and endpoint settings
03. Implement chat and supported reasoning modes
04. Implement structured output/tool calling only where supported
05. Implement streaming and cancellation
06. Map usage, context limits and provider errors
07. Implement capability metadata and model availability checks
08. Implement safe retry and rate-limit behaviour
09. Test normal, reasoning, malformed and unavailable responses
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 033 — Grok integration
Objective: Integrate xAI models through current supported APIs.
01. Verify current xAI API documentation and model IDs
02. Implement authentication and provider configuration
03. Implement supported text and vision requests
04. Implement supported tools and structured outputs
05. Implement streaming and cancellation
06. Map usage, context and rate limits
07. Implement model catalogue and capability metadata
08. Implement provider error and fallback handling
09. Test with mocked and opt-in live credentials
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 034 — OpenRouter integration
Objective: Provide access to multiple upstream models through one adapter.
01. Verify current OpenRouter API and model catalogue
02. Implement API key and endpoint configuration
03. Retrieve model metadata and provider availability
04. Filter models by vision, tools, context and other capabilities
05. Display upstream provider and routing information
06. Implement provider/model pinning where supported
07. Map costs, free-tier labels and rate-limit metadata
08. Implement fallback and error transparency
09. Test unavailable upstreams, model changes and cost metadata
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 035 — Cloudflare Workers AI integration
Objective: Integrate supported Cloudflare-hosted inference models.

## Source page 13

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 13
01. Verify current Workers AI API, account requirements and catalogue
02. Implement account, token and endpoint configuration
03. Retrieve available model identifiers where supported
04. Implement text and supported multimodal inference
05. Implement model capability metadata and task routing
06. Map quota, usage and billing information
07. Implement timeout, retry and error reporting
08. Document deployment and account prerequisites
09. Test unavailable models, invalid credentials and quota exhaustion
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 036 — Hugging Face integration
Objective: Support hosted inference and user-managed model endpoints.
01. Verify current Hugging Face inference products and API options
02. Implement token and endpoint configuration
03. Discover model cards and licence metadata where available
04. Filter by task, modality, hardware and availability
05. Support hosted inference endpoints where enabled
06. Support user-managed dedicated endpoints
07. Implement model loading/availability status
08. Display model licence and commercial-use caveats
09. Test missing inference providers, gated models and cold starts
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 037 — Generic OpenAI-compatible and local endpoints
Objective: Allow future providers and locally hosted models without code rewrites.
01. Implement configurable OpenAI-compatible endpoint adapter
02. Support custom base URL and model ID
03. Support optional custom headers with secure storage
04. Implement endpoint connectivity and schema test
05. Support local inference endpoints when configured
06. Implement endpoint capability declaration and manual overrides
07. Validate TLS, URL schemes and local-network policy
08. Add adapter diagnostics and request/response redaction
09. Test compatibility with multiple mock and local server implementations
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 038 — Model registry and automatic discovery
Objective: Create one catalogue for all providers and model versions.
01. Define provider/model registry schema
02. Store model ID, display name, provider and version metadata
03. Store capabilities, context limits and modalities
04. Store free/paid status with source and verification timestamp

## Source page 14

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 14
05. Implement automatic discovery where provider supports it
06. Implement manual model registration and override
07. Implement model availability refresh and stale metadata warning
08. Implement search, filter, favourites and default selection
09. Test registry migrations, duplicate IDs and provider catalogue changes
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 039 — Model capability and task router
Objective: Select models according to the job rather than brand name.
01. Define task categories: vision, reasoning, planning, coding and 3D generation
02. Define capability scoring and minimum requirements per task
03. Implement user-selected primary and backup models
04. Implement per-task model routing rules
05. Implement free-only and commercial-licence filters
06. Implement fallback when a model lacks a required modality
07. Display why a model was selected and its limitations
08. Track routing decisions and model performance
09. Test incompatible models, outages and user overrides
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 040 — 3D model generation adapter framework
Objective: Create a common interface for external 3D generation systems.
01. Define text-to-3D and image-to-3D job contracts
02. Define accepted input images, prompts and output formats
03. Implement asynchronous job submission and polling
04. Implement progress, cancellation and timeout handling
05. Implement secure result download and temporary storage
06. Implement output metadata and provenance
07. Implement format normalisation for supported mesh outputs
08. Implement provider quota and error mapping
09. Test mocked jobs, real opt-in service and interrupted downloads
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 041 — Microsoft TRELLIS family integration
Objective: Evaluate and integrate TRELLIS-family models where technically and legally supported.
01. Verify current repository, model weights and official usage instructions
02. Verify exact model version, licence and commercial-use conditions
03. Assess GPU, CUDA, VRAM and operating-system prerequisites
04. Create local inference environment instructions where supported
05. Implement input preprocessing and output postprocessing
06. Implement optional hosted endpoint adapter if available
07. Convert outputs to supported mesh interchange format
08. Record provenance, model version and limitations

## Source page 15

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 15
09. Benchmark quality, runtime, memory and jewellery suitability
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 042 — Hunyuan3D integration
Objective: Evaluate Tencent Hunyuan3D versions and their deployment constraints.
01. Verify current official model release and licence terms
02. Check commercial-use and redistribution restrictions
03. Assess GPU and runtime requirements
04. Implement local setup and dependency checks where permitted
05. Implement supported image/text input path
06. Implement asynchronous inference and progress reporting
07. Normalise generated mesh and texture outputs
08. Add quality checks and provenance metadata
09. Benchmark outputs and document jewellery CAD limitations
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 043 — Stable Fast 3D and TripoSR integration
Objective: Support lightweight image-to-3D model options.
01. Verify current repositories, weights and licences
02. Check commercial-use restrictions and attribution requirements
03. Implement environment and hardware detection
04. Implement image preprocessing and background handling
05. Implement inference adapter and progress reporting
06. Normalise mesh scale, orientation and file format
07. Implement preview and result comparison
08. Measure runtime, memory and geometry quality
09. Test representative jewellery references and document failure cases
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 044 — InstantMesh and additional 3D model evaluation
Objective: Provide an extensible evaluation path for new 3D generators.
01. Verify project maintenance, model weights and licence
02. Check commercial use, redistribution and hosted API terms
03. Create benchmark input/reference dataset
04. Implement adapter only where supportable
05. Normalise output mesh and texture metadata
06. Measure geometry quality and consistency
07. Measure runtime, GPU memory and failure rate
08. Add or reject model based on acceptance thresholds
09. Document supported status and remove stale or unsafe integrations
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.

## Source page 16

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 16
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 045 — Hosted 3D generation service adapters
Objective: Optionally connect paid/free hosted 3D services using customer credentials.
01. Evaluate Meshy, Tripo, Rodin and other candidates against current docs
02. Verify API availability, terms, pricing and data-retention policy
03. Define provider-specific adapter interface
04. Implement user-supplied API credential storage
05. Implement job creation, polling, cancellation and download
06. Display estimated cost/quota before paid operations where available
07. Implement data deletion and provider-side retention notices
08. Normalise outputs and record provenance
09. Test sandbox or opt-in live calls and clearly label unsupported services
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 046 — 3D asset import, inspection and normalisation
Objective: Bring generated or uploaded 3D assets into a controlled pipeline.
01. Implement safe import for STL, OBJ and supported formats
02. Inspect mesh count, polygon count, dimensions and bounds
03. Detect missing textures and material references
04. Detect non-manifold edges, holes and inverted normals
05. Normalise orientation and scale only with user-visible assumptions
06. Preserve original asset and create working copy
07. Create preview and asset metadata record
08. Set polygon/memory limits and malicious-file safeguards
09. Test malformed, oversized, multi-part and valid assets
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 047 — AI multimodal workspace shell
Objective: Build the right-side workspace as a production UI component.
01. Create AI panel layout, tabs and collapsible sections
02. Create provider and model selector controls
03. Create conversation message list and streaming response view
04. Create prompt editor with multiline and attachment support
05. Create upload progress, file chips and remove controls
06. Create plan, execution and result tabs
07. Create connection, offline, quota and error indicators
08. Persist workspace size and user preferences
09. Test keyboard, high DPI, long conversations and accessibility
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 048 — AI conversation and context manager
Objective: Maintain useful context across design conversations and projects.

## Source page 17

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 17
01. Define conversation, message, attachment and project context schemas
02. Implement create, rename, archive and delete conversations
03. Implement streaming response and message cancellation
04. Implement context-window budgeting and summarisation
05. Implement project-specific context separation
06. Implement user-controlled conversation export
07. Implement provider/model attribution per response
08. Implement retention and privacy controls
09. Test long threads, interrupted streams and context reconstruction
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 049 — Multi-image and reference ingestion
Objective: Allow several visual references and prompts in one design request.
01. Support multiple image selection and drag/drop
02. Validate image type, dimensions and file size
03. Generate thumbnails and previews
04. Preserve original image files and metadata
05. Allow user labels and reference ordering
06. Associate text notes with individual images
07. Prepare vision-compatible inputs for selected provider
08. Handle unsupported image formats and provider limits
09. Test mixed image sets, duplicates and very large images
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 050 — PDF and document ingestion
Objective: Extract usable design requirements from documents.
01. Implement PDF text extraction
02. Implement scanned PDF page rendering/OCR where available
03. Implement DOCX text and table extraction
04. Implement TXT and supported plain-text ingestion
05. Preserve page/paragraph source references
06. Extract dimensions, tables and design instructions
07. Show extracted content for user review
08. Handle encrypted, malformed and oversized documents safely
09. Test text PDFs, scanned PDFs, tables, password-protected and corrupted files
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 051 — 3DM, STL, OBJ and STEP ingestion
Objective: Understand CAD files without corrupting source documents.
01. Inspect 3DM metadata and document units through Rhino-supported APIs
02. Read supported object and geometry metadata
03. Inspect STL and OBJ meshes and materials
04. Use supported STEP import path through Rhino or licensed component

## Source page 18

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 18
05. Create isolated analysis copy and never overwrite source by default
06. Extract object counts, dimensions and bounding boxes
07. Generate viewport snapshots and object summaries
08. Report unsupported entities and import warnings
09. Test round-trip, corrupted files and large assemblies
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 052 — ZIP and project package ingestion
Objective: Safely handle multiple reference files as one submission.
01. Validate ZIP structure and archive size before extraction
02. Protect against path traversal and zip bombs
03. Enforce file count, nesting and decompressed-size limits
04. Extract to isolated temporary project directory
05. Classify supported and unsupported file types
06. Preserve folder structure and source names safely
07. Allow user to review package contents before analysis
08. Clean temporary files after retention period
09. Test malicious, nested, corrupt and valid packages
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 053 — Prompt composer and design brief
Objective: Help users express accurate jewellery design intent.
01. Create prompt templates for ring, pendant, earrings and other products
02. Add structured fields for metal, size, stones and setting
03. Allow free-form text alongside structured parameters
04. Support prompt refinement suggestions
05. Show assumptions and missing critical parameters
06. Allow user to approve or edit extracted brief
07. Save reusable design briefs
08. Validate units, numeric ranges and conflicting instructions
09. Test ambiguous, incomplete and multilingual prompts
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 054 — Design understanding and reference analysis
Objective: Convert user references into structured jewellery requirements.
01. Classify jewellery type and visible components
02. Detect approximate symmetry and repeated patterns
03. Identify gemstone shapes and likely setting styles with confidence scores
04. Estimate proportions while labelling them as estimates
05. Separate observed facts from AI assumptions
06. Link extracted findings to reference image regions where possible
07. Ask clarification questions for critical unknown dimensions
08. Generate editable design specification

## Source page 19

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 19
09. Test diverse styles, low-quality images and conflicting references
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 055 — Measurement extraction and unit intelligence
Objective: Make dimensions explicit and consistent before modelling.
01. Detect explicit measurements from text/PDF tables
02. Parse ring size systems and convert using documented tables
03. Convert mm, cm, inches and other supported units
04. Identify missing scale references in images
05. Ask for a known reference dimension when scale is unknown
06. Track precision, source and confidence for each measurement
07. Validate plausible jewellery dimensions without silently changing them
08. Display measurement summary for user approval
09. Test conversions, boundary values and contradictory dimensions
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 056 — Jewellery design planning engine
Objective: Generate a dependency-aware plan before touching geometry.
01. Define plan, step, dependency and precondition schemas
02. Break design brief into modelling stages
03. Identify required dimensions and missing information
04. Choose native CAD versus generated-mesh strategy
05. Estimate risk and mark destructive steps
06. Define expected objects and parameters for each step
07. Add validation checks and rollback points
08. Allow user edit, reorder, approve or reject plan steps
09. Test plan completeness, dependency ordering and ambiguous requests
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 057 — Task execution scheduler and state machine
Objective: Execute the AI plan reliably one step at a time.
01. Define queued, ready, running, awaiting approval, succeeded, failed and cancelled states
02. Implement dependency scheduling
03. Implement per-document execution lock
04. Implement pause and resume for safe operations
05. Implement retry rules and idempotency keys
06. Implement cancellation propagation
07. Persist task state and execution timestamps
08. Display task progress and current operation
09. Test concurrency, app restart and dependency failure
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.

## Source page 20

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 20
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 058 — AI tool schema and Rhino command mapping
Objective: Map AI intent to safe, typed CAD operations.
01. Define tool catalogue and versioned JSON schemas
02. Map design plan steps to approved Rhino tools
03. Validate required parameters and numeric ranges
04. Reject unknown tool names and unsafe operations
05. Add precondition and postcondition validators
06. Add tool documentation for AI prompting
07. Add result schemas and object references
08. Implement schema compatibility/version handling
09. Fuzz-test malformed arguments and prompt-injection attempts
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 059 — AI-generated code and script safety
Objective: Prevent unrestricted model output from becoming arbitrary execution.
01. Prefer typed tool calls over raw script execution
02. Define restricted script sandbox only if technically feasible
03. Block filesystem, process, network and reflection access in any script path
04. Validate code origin, content and permissions
05. Require explicit approval for privileged operations
06. Apply timeouts, resource limits and cancellation
07. Log code hash, authoring model and execution result
08. Create security tests for malicious code and prompt injection
09. Document prohibited execution paths and residual risks
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 060 — Automatic ring construction workflow
Objective: Build accurate parametric ring geometry through Rhino tools.
01. Define ring input parameters and ring-size conventions
02. Generate ring centreline/profile from approved parameters
03. Create shank geometry with configurable cross-section
04. Create shoulders and head/basket attachment points
05. Apply taper, comfort-fit and profile options
06. Join or combine geometry where valid
07. Create editable object names and layer organisation
08. Validate dimensions, closure and geometry quality
09. Test a library of ring sizes and varied design styles
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 061 — Automatic diamond and gemstone placement
Objective: Place calibrated gemstones with exact, inspectable parameters.

## Source page 21

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 21
01. Define gem geometry and placement contract
02. Support shape, size, orientation and table direction
03. Calculate placement points and transforms
04. Support rows, radial patterns and symmetric arrangements
05. Check overlap and minimum clearance
06. Create stone object metadata and layer grouping
07. Provide count, spacing and rotation controls
08. Validate placement against ring/pendant boundaries
09. Test round and fancy shapes, dense pavé and edge cases
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 062 — Automatic prong and stone-seat construction
Objective: Build gemstone retention features with validation warnings.
01. Calculate prong count and nominal locations from stone data
02. Generate prong geometry with configurable dimensions
03. Generate seats/cutters where appropriate
04. Check prong-to-stone contact and engagement
05. Check collision with neighbouring stones and metal
06. Support shared prongs and basket structures
07. Create editable prong parameters and object grouping
08. Warn on unverified structural/manufacturing assumptions
09. Test multiple stone sizes and setting styles
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 063 — Bezel, channel and pavé automation
Objective: Automate common setting systems beyond basic prongs.
01. Generate bezel walls and openings from stone geometry
02. Generate channel rails and boundaries
03. Create pavé patterns and spacing
04. Generate shared bars and bead/prong features where supported
05. Check wall thickness and stone clearances
06. Handle curved and tapered setting regions
07. Provide editable parameters and preview
08. Validate solids, collisions and minimum features
09. Test varied stone layouts and difficult boundaries
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 064 — Parametric modelling and dependency graph
Objective: Keep design parameters editable after initial generation.
01. Define parameter IDs, values, units and constraints
02. Define dependencies between ring, head, stones and settings
03. Implement recompute order and dirty-state tracking
04. Update dependent geometry after parameter changes

## Source page 22

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 22
05. Detect cyclic or invalid dependencies
06. Preserve user overrides where possible
07. Version parametric definitions
08. Expose parameter panel and change history
09. Test recompute correctness, performance and recovery
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 065 — Boolean, surface and solid refinement workflow
Objective: Refine generated CAD into clean editable geometry.
01. Select appropriate Boolean strategy based on geometry types
02. Prepare operands and tolerance checks
03. Run Boolean operations with diagnostics
04. Repair or report invalid Breps
05. Apply fillets and blends only when safe
06. Check solid closure and naked edges
07. Preserve original geometry until operation succeeds
08. Capture before/after comparison and rollback
09. Test failure cases and complex jewellery geometry
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 066 — Geometry validation and manufacturing checks
Objective: Provide clear technical checks without overstating manufacturability.
01. Check invalid Breps and non-manifold meshes
02. Check solid closure and naked edges
03. Check minimum wall thickness where measurable
04. Check stone-to-metal clearance and prong engagement
05. Check intersecting or floating components
06. Check dimensions against approved brief
07. Check mesh watertightness and normals for export
08. Generate severity-ranked warnings and evidence
09. Test validators against known-good and deliberately defective models
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 067 — Error diagnosis and automatic repair
Objective: Diagnose failed modelling operations and propose safe corrections.
01. Normalise Rhino and provider errors into a common error model
02. Capture failed tool parameters and document context
03. Classify geometry, parameter, API and connectivity failures
04. Generate repair suggestions with confidence and risk
05. Retry only idempotent or rollback-safe operations
06. Require approval for risky repair actions
07. Store repair attempt history
08. Verify repaired geometry after each attempt

## Source page 23

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 23
09. Test repeated failures, bad suggestions and recovery paths
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 068 — User correction and collaborative refinement
Objective: Let users correct AI work naturally and directly.
01. Allow natural-language correction requests in the active conversation
02. Map correction to affected plan steps and objects
03. Show proposed change before applying when material
04. Allow direct manual Rhino editing without AI interference
05. Detect document changes since last AI snapshot
06. Ask user whether to adopt, compare or discard external changes
07. Preserve user edits and update object references
08. Re-plan only affected downstream steps
09. Test corrections during and after automated execution
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 069 — Model synchronisation and change detection
Objective: Make the AI aware of the actual current Rhino model.
01. Create document snapshot metadata and revision IDs
02. Track object IDs and changed/deleted/added objects
03. Generate compact geometry and parameter summaries
04. Capture selected viewport snapshots on demand
05. Compare previous and current document state
06. Redact or omit sensitive project data per settings
07. Send sync payload only after user action or configured consent
08. Update AI context and invalidate stale plans
09. Test manual edits, renamed objects, deleted objects and document switches
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 070 — Design versioning and project history
Objective: Preserve every important iteration and decision.
01. Define project, revision and checkpoint model
02. Save AI plan versions and execution logs
03. Record user edits and sync events
04. Capture thumbnails and key geometry metadata
05. Compare revisions and highlight changed objects
06. Restore previous Rhino file or safe checkpoint
07. Export revision history for support
08. Implement retention and storage limits
09. Test recovery, branching and concurrent project changes
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.

## Source page 24

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 24
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 071 — AI workspace provider settings UI
Objective: Make model configuration understandable to normal users.
01. Create provider list and enable/disable controls
02. Create API key entry with masked display
03. Create model selector and custom model ID input
04. Create endpoint/base URL configuration
05. Create connection test and clear result display
06. Create default, primary and fallback model selection
07. Create per-task model assignment
08. Create usage, quota and cost indicators where available
09. Test settings persistence, validation and secret protection
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 072 — Free-model discovery and eligibility filters
Objective: Help users identify genuinely usable free options.
01. Define free, trial, open-weight, self-hosted and paid classifications
02. Record source URL and verification timestamp for claims
03. Check API access requirements and quota conditions
04. Check model licence and commercial-use restrictions
05. Distinguish free weights from free hosted inference
06. Display GPU and local hosting prerequisites
07. Allow user-defined free-only filter
08. Warn when provider changes quota or terms
09. Test stale metadata and avoid false free-tier claims
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 073 — AI usage, budget and rate-limit manager
Objective: Control costs and prevent runaway AI requests.
01. Track requests, tokens and provider usage metadata
02. Estimate cost only where provider pricing is known
03. Set optional per-project and per-user budgets
04. Warn before paid 3D generation or high-cost calls
05. Handle provider rate limits and retry-after guidance
06. Implement request queue and concurrency limits
07. Support cancellation and duplicate-request suppression
08. Show usage history and export
09. Test budget thresholds, missing pricing and quota exhaustion
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 074 — AI fallback and multi-agent orchestration
Objective: Coordinate multiple models transparently and safely.

## Source page 25

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 25
01. Define specialist roles such as vision, planner, CAD coder and reviewer
02. Implement primary/backup model routing
03. Pass only necessary context between agents
04. Validate outputs against typed schemas
05. Resolve conflicting recommendations and surface uncertainty
06. Prevent agent loops and excessive token consumption
07. Set per-task budgets and maximum agent hops
08. Record agent/model provenance in plan
09. Test provider outage, conflicting results and orchestration loop prevention
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 075 — AI response streaming and conversation UX
Objective: Deliver responsive and controllable AI interactions.
01. Implement streaming text updates
02. Support stop-generation and retry
03. Render code, dimensions, tables and structured plans safely
04. Show provider/model attribution
05. Show tool-call and execution status separately from prose
06. Support copy, edit and regenerate actions
07. Preserve conversation after network interruption
08. Handle long responses and context compaction
09. Test accessibility, latency, streaming errors and cancellation
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 076 — Project management and workspace persistence
Objective: Organise customer projects and AI design sessions.
01. Create, rename, duplicate and archive projects
02. Associate Rhino document, references, conversations and plans
03. Persist workspace layout and recent activity
04. Implement project search and filtering
05. Implement project backup and restore
06. Handle missing/moved source files
07. Implement local project metadata and cloud sync policy
08. Define project deletion and retention controls
09. Test multiple projects and interrupted sessions
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 077 — File storage, upload queue and cache
Objective: Manage local and cloud assets safely.
01. Create upload queue and progress state
02. Implement local temporary storage and cleanup
03. Implement content hashes and duplicate detection
04. Implement secure Supabase Storage upload where enabled

## Source page 26

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 26
05. Apply file size, type and quota limits
06. Encrypt sensitive local cached metadata where appropriate
07. Implement retry/resume for supported uploads
08. Implement deletion and retention workflows
09. Test offline, interrupted, duplicate and oversized uploads
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 078 — Supabase schema and migrations
Objective: Build the database foundation for accounts, plans and projects.
01. Create Supabase project configuration and local development setup
02. Create profiles and role tables
03. Create plans and entitlements tables
04. Create licences, devices and activations tables
05. Create audit events and usage records tables
06. Create project and asset metadata tables as required
07. Add indexes, constraints and foreign keys
08. Create ordered SQL migrations and seed data
09. Test clean database setup, upgrades and migration rollback
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 079 — Supabase authentication and account lifecycle
Objective: Implement secure customer and owner identity.
01. Configure supported authentication methods
02. Implement customer sign-in and sign-out
03. Implement email verification and password recovery if enabled
04. Implement owner/admin role separation
05. Implement session refresh and expiry
06. Implement account suspension and deletion policy
07. Enforce Row Level Security on user data
08. Test unauthorised access and cross-user data isolation
09. Document production auth configuration and recovery procedures
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 080 — Supabase storage and backend API
Objective: Provide trusted server-side operations and file storage.
01. Define private storage buckets and access policy
02. Implement signed upload/download URLs where appropriate
03. Implement trusted licence verification endpoint
04. Implement owner-only licence management endpoints
05. Implement server-side entitlement checks
06. Implement input validation and request throttling
07. Keep service-role keys exclusively server-side
08. Implement audit logging and backend observability

## Source page 27

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 27
09. Test RLS, endpoint permissions, file access and abuse cases
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 081 — Owner application shell and authentication
Objective: Build the separate administrative Windows application.
01. Create JJ.JewelCad.Owner WPF executable project
02. Create owner login screen and secure session lifecycle
03. Create role/permission-aware navigation
04. Create owner dashboard shell and status cards
05. Create environment and backend connection diagnostics
06. Create owner configuration and secret handling
07. Create audit-aware confirmation dialogs
08. Create crash handling and diagnostic export
09. Test owner login, logout, expiry and unauthorised access
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 082 — Owner dashboard and customer management
Objective: Give the owner a clear view of licence customers and account status.
01. Create customer list with search and filters
02. Create customer detail and account status view
03. Display active plans and bound devices
04. Display last sync and relevant activity
05. Display licence and activation history
06. Support account suspension and reactivation where permitted
07. Add pagination and export controls
08. Enforce role checks for every owner action
09. Test large customer lists and permission boundaries
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 083 — Plan and entitlement management
Objective: Allow owner to create and maintain subscription plans.
01. Create plan definitions and unique plan IDs
02. Configure duration, expiry and renewal rules
03. Configure feature entitlements and limits
04. Configure trial and promotional plan rules if desired
05. Create plan activation/deactivation workflow
06. Prevent unsafe changes to existing active entitlements
07. Display plan history and affected licences
08. Validate dates, prices and entitlements
09. Test new, changed, expired and retired plans
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.

## Source page 28

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 28
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 084 — Licence generation and secure key lifecycle
Objective: Generate and manage machine-bound licence keys securely.
01. Generate cryptographically secure random licence secrets
02. Display a key only at creation or controlled reveal
03. Store hashes or protected verification material server-side
04. Associate key with plan, customer and expiry
05. Implement activation, renewal, suspension and revocation states
06. Implement key search without exposing full secrets
07. Implement duplicate and collision prevention
08. Audit all owner key operations
09. Test key entropy, uniqueness, tampering and lifecycle transitions
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 085 — Machine fingerprint and device binding
Objective: Bind a licence to one PC while handling legitimate hardware changes.
01. Design privacy-conscious machine fingerprint inputs
02. Avoid relying on a single easily changed hardware identifier
03. Hash or protect fingerprint data before storage
04. Implement initial device registration
05. Reject second-device activation under one-device policy
06. Implement owner-controlled device reset/rebind
07. Handle hardware replacement and OS reinstall support cases
08. Detect suspicious fingerprint changes and log events
09. Test hardware changes, virtual machines and spoofing limitations
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 086 — Online licence verification and entitlements
Objective: Verify current licence status through the trusted backend.
01. Implement activation request and response contracts
02. Verify licence hash, status, device binding and plan
03. Return signed entitlement payload
04. Check feature entitlements on the client
05. Implement periodic verification and refresh
06. Handle server outage and invalid response safely
07. Prevent replay and tampered response acceptance
08. Audit verification outcomes
09. Test expired, revoked, suspended, wrong-device and valid licences
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 087 — Offline signed entitlement and clock rollback policy
Objective: Enforce expiry while offline as realistically as possible.

## Source page 29

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 29
01. Define signed offline entitlement claims and expiry timestamp
02. Sign entitlements on trusted backend with protected private key
03. Verify signatures using a public key embedded in client
04. Define maximum offline grace/refresh interval
05. Persist last trusted server time securely
06. Detect obvious system clock rollback and tampering
07. Enforce local expiry even without network
08. Reconcile revocation and plan changes on next connection
09. Document unavoidable offline revocation limits and test disconnected scenarios
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 088 — Renewal, suspension, revocation and audit
Objective: Complete the licence lifecycle and owner controls.
01. Implement renewal without losing licence history
02. Implement plan upgrade/downgrade rules
03. Implement suspension and reactivation
04. Implement immediate revocation on next online verification
05. Implement owner-authorised device reset
06. Create immutable or append-only audit event strategy
07. Record actor, timestamp, reason and target for admin actions
08. Notify client of changed entitlement on next sync
09. Test all lifecycle combinations and audit completeness
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 089 — Owner reporting, support and contact
Objective: Provide operational visibility and support information.
01. Create licence status and expiry reports
02. Create upcoming expiry and inactive-device views
03. Create activation and usage summaries
04. Export reports in a documented format
05. Add support/contact page with owner-provided details
06. Add customer troubleshooting and diagnostic bundle workflow
07. Redact secrets and personal data from support exports
08. Add owner action history and filters
09. Test report accuracy, export and privacy controls
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 090 — Security threat model and risk register
Objective: Review the whole product as an attackable commercial desktop system.
01. Create threat model for desktop apps, plugin, IPC, APIs and files
02. Identify trust boundaries and privileged operations
03. Assess API key theft and local secret exposure risks
04. Assess prompt injection and malicious model output

## Source page 30

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 30
05. Assess malicious 3D files and archive attacks
06. Assess licence tampering, replay and clock rollback
07. Assess Supabase RLS and owner account compromise
08. Prioritise mitigations and residual risks
09. Review threat model after major architecture changes
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 091 — Application and backend security hardening
Objective: Apply secure defaults across all components.
01. Enable compiler nullable checks and static analysis
02. Validate all user input and API payloads
03. Use least-privilege permissions and role checks
04. Protect secrets with OS-backed storage
05. Enforce TLS and safe endpoint configuration
06. Apply rate limits and abuse controls
07. Redact sensitive logs and diagnostics
08. Review dependency vulnerabilities and update policies
09. Run security tests and remediate all critical/high findings
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 092 — Privacy, consent and data retention
Objective: Give users control over design files and AI-provider sharing.
01. Create privacy notice describing provider data flow
02. Show which provider receives each prompt/file
03. Require consent before sending customer design files to external services
04. Allow local-only analysis where configured models support it
05. Define conversation, asset and log retention policies
06. Implement delete/export controls for user data
07. Minimise collected device and usage data
08. Document provider retention and training terms where known
09. Test consent enforcement, deletion and data isolation
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 093 — Performance and resource management
Objective: Keep the CAD application responsive on real designer workstations.
01. Set startup and idle-memory targets
02. Profile Rhino viewport and UI responsiveness
03. Profile large 3DM and mesh import
04. Implement background work and UI-thread dispatch correctly
05. Limit AI context size and image preprocessing cost
06. Optimise thumbnail and asset caching
07. Control mesh polygon counts and GPU memory use
08. Measure multi-model orchestration overhead

## Source page 31

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 31
09. Run performance benchmarks and resolve major regressions
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 094 — Reliability, crash recovery and diagnostics
Objective: Make long design sessions resilient to failures.
01. Implement global exception capture in both EXEs and plugin
02. Persist safe task state and checkpoints
03. Recover or explain interrupted AI execution
04. Detect Rhino process exit and reconnect safely
05. Handle network loss and provider outage
06. Implement log rotation and diagnostic bundles
07. Add health checks for core subsystems
08. Test power loss, process termination and corrupted state
09. Document recovery steps and verify no silent data loss
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 095 — Automated unit and contract testing
Objective: Create broad automated test coverage for deterministic components.
01. Test domain entities and business rules
02. Test unit conversion and ring size calculations
03. Test AI request/response contracts
04. Test model registry and routing decisions
05. Test licence token signature validation
06. Test IPC message schemas
07. Test file validation and archive safety
08. Test Supabase data-access contracts with local test setup
09. Set coverage goals and prevent flaky tests
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 096 — Rhino integration and CAD regression testing
Objective: Test against actual Rhino 8 rather than mocks alone.
01. Create repeatable Rhino 8 test environment
02. Test plugin load/unload and document lifecycle
03. Test each exposed geometry tool
04. Test Boolean and surface operations on known fixtures
05. Test unit and tolerance behaviour
06. Test undo and checkpoint recovery
07. Test mesh import/export and validation
08. Test AI command sequence against representative jewellery files
09. Record Rhino build and test environment for every run
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.

## Source page 32

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 32
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 097 — UI, accessibility and end-to-end testing
Objective: Verify real user journeys across the two applications.
01. Test first launch and setup
02. Test Rhino connect/disconnect and document switching
03. Test AI provider setup and model selection
04. Test multiple attachments and mixed prompts
05. Test plan approval and live execution
06. Test manual edit and Sync Model
07. Test owner licence generation and customer activation
08. Test keyboard navigation, contrast and high-DPI layouts
09. Run full regression suite and fix blocking defects
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 098 — Installer and update infrastructure
Objective: Package and maintain both applications and Rhino plugin.
01. Choose installer technology and signing strategy
02. Create User EXE installer with prerequisites
03. Create Owner EXE installer with restricted distribution
04. Package Rhino plugin and supported installation method
05. Implement version checks and upgrade paths
06. Implement repair and clean uninstall
07. Preserve user settings and projects during upgrade
08. Add code-signing readiness and checksum generation
09. Test fresh install, upgrade, rollback and uninstall on clean Windows machines
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 099 — Documentation and onboarding
Objective: Deliver usable documentation for developers, customers and owner.
01. Write developer setup and build guide
02. Write Rhino 8 SDK and plugin setup guide
03. Write user installation and activation guide
04. Write AI provider/API configuration guide
05. Write file upload and AI workflow guide
06. Write jewellery library and CAD tool guide
07. Write owner licence-management guide
08. Write troubleshooting, privacy and security documentation
09. Verify screenshots, version numbers and instructions against the actual release
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.
PHASE 100 — Release readiness and production deployment
Objective: Prepare the complete system for controlled release.

## Source page 33

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 33
01. Create release checklist and go/no-go criteria
02. Verify all 100 phase statuses and requirement traceability
03. Run clean build and complete automated test suite
04. Run manual acceptance tests on supported machines
05. Verify Supabase production migrations, RLS and backups
06. Verify API provider credentials are configured by the customer/owner
07. Verify installers, plugin packages, signatures and checksums
08. Prepare rollback, support and incident response plan
09. Resolve all remaining release blockers, known defects, incomplete features, documentation gaps and deployment tasks; publish only what has
passed acceptance
10. PHASE COMPLETENESS SWEEP — Inspect the entire phase scope and acceptance criteria. Identify and finish every remaining in-scope feature,
subtask, edge case, error path, integration, UI state, validation rule, test, security/privacy issue, performance issue, bug, migration, configuration item
and documentation gap. Run all relevant builds, automated tests, manual checks and regression tests; fix failures; attach evidence; update the
tracker. Do not mark this phase complete until nothing in its scope remains outstanding.
Exit gate: Tasks 01–10 complete; build succeeds; relevant tests pass; no unresolved critical/high defect in this phase; documentation and tracker updated.

## Source page 34

JJ-JEWEL-CAD | 100 Phases · 1,000 Tasks Page 34
Required monorepo / repository structure
Keep all applications, Rhino plugin, shared core, AI adapters, jewellery domain, licensing, backend, tests, installers and documentation in one
version-controlled monorepo. Preserve the boundaries below. Document any justified deviation in an Architecture Decision Record.
JJ-JEWEL-CAD/ |-- JJ-JEWEL-CAD.sln |-- global.json |-- Directory.Build.props |-- Directory.Packages.props |-- README.md |--
.editorconfig |-- .gitignore |-- LICENSES-AND-THIRD-PARTY-NOTICES.md | |-- src/ | |-- Desktop/ | | |-- JJ.JewelCad.App/ # Customer
WPF EXE | | |-- JJ.JewelCad.Owner/ # Owner WPF EXE | | |-- JJ.JewelCad.Shell/ # Shared shell/navigation/docking | | |--
JJ.JewelCad.UI/ # Controls, themes, icons | | | |-- Rhino/ | | |-- JJ.JewelCad.RhinoPlugin/ # Rhino 8 plugin entry point | | |--
JJ.JewelCad.RhinoBridge/ # Document and command bridge | | |-- JJ.JewelCad.RhinoTools/ # Allow-listed modelling tools | | |--
JJ.JewelCad.RhinoCompatibility/ # SDK/version adapters | | | |-- Core/ | | |-- JJ.JewelCad.Domain/ | | |-- JJ.JewelCad.Application/
| | |-- JJ.JewelCad.Contracts/ | | |-- JJ.JewelCad.Infrastructure/ | | |-- JJ.JewelCad.Security/ | | | |-- AI/ | | |--
JJ.JewelCad.Abstractions/ | | |-- JJ.JewelCad.Orchestration/ | | |-- JJ.JewelCad.ModelRegistry/ | | |-- JJ.JewelCad.DesignPlanner/ |
| |-- JJ.JewelCad.ToolCalling/ | | |-- JJ.JewelCad.ThreeDGeneration/ | | |-- JJ.JewelCad.Providers.OpenAI/ | | |--
JJ.JewelCad.Providers.Gemini/ | | |-- JJ.JewelCad.Providers.Anthropic/ | | |-- JJ.JewelCad.Providers.DeepSeek/ | | |--
JJ.JewelCad.Providers.Grok/ | | |-- JJ.JewelCad.Providers.OpenRouter/ | | |-- JJ.JewelCad.Providers.Cloudflare/ | | |--
JJ.JewelCad.Providers.HuggingFace/ | | |-- JJ.JewelCad.Providers.Generic/ | | | |-- Jewellery/ | | |-- JJ.JewelCad.Jewellery.Domain/
| | |-- JJ.JewelCad.Jewellery.Tools/ | | |-- JJ.JewelCad.Jewellery.Validation/ | | |-- JJ.JewelCad.Jewellery.Libraries/ | | | |--
Licensing/ | | |-- JJ.JewelCad.Licensing.Contracts/ | | |-- JJ.JewelCad.Licensing.Client/ | | |-- JJ.JewelCad.Licensing.Server/ | |
| |-- Backend/ | |-- supabase/config.toml | |-- supabase/migrations/ | |-- supabase/functions/ | |-- supabase/seed.sql | |-- api/ #
Optional trusted server API | |-- assets/ | |-- icons/ | |-- themes/ | |-- library-schemas/ | |-- sample-projects/ | |--
sample-reference-images/ | |-- tests/ | |-- JJ.JewelCad.Domain.Tests/ | |-- JJ.JewelCad.Application.Tests/ | |--
JJ.JewelCad.AI.Tests/ | |-- JJ.JewelCad.Security.Tests/ | |-- JJ.JewelCad.Licensing.Tests/ | |--
JJ.JewelCad.Rhino.IntegrationTests/ | |-- JJ.JewelCad.UI.Tests/ | |-- JJ.JewelCad.EndToEnd.Tests/ | |-- tools/ | |-- build/ | |--
packaging/ | |-- database/ | |-- diagnostics/ | |-- installers/ | |-- user/ | |-- owner/ | |-- rhino-plugin/ | |-- docs/ | |--
plan/phase-tracker.md | |-- architecture/ | |-- decisions/ | |-- api/ | |-- setup/ | |-- user-guide/ | |-- owner-guide/ | |--
security/ | |-- .github/workflows/
Cross-phase product requirements
• User application: MatrixGold-inspired original top menus and left toolbars; real Rhino 8 viewport; right-side AI workspace; original jewellery libraries;
multiple references/files; editable AI plans; live stepwise execution; correction chat; manual Rhino edits; Sync Model.
• AI providers: OpenAI, Gemini/Gemma, Claude, Grok, DeepSeek, OpenRouter, Cloudflare Workers AI, Hugging Face, Qwen, Llama, Mistral, Phi and
generic compatible/local endpoints where supported. Each provider must expose its own model list and capabilities; model names and access must
be refreshed and verified.
• 3D generation: evaluate TRELLIS, Hunyuan3D, Stable Fast 3D, TripoSR, InstantMesh and hosted options such as Meshy, Tripo or Rodin. Verify
licence, commercial use, API access, pricing, GPU needs and data policy before enabling.
• Inputs: multiple JPG/PNG/WEBP images with prompt; PDF, 3DM, STL, OBJ, STEP/STP, TXT, DOCX and ZIP when safely supported.
• AI workflow: understand reference → extract dimensions/assumptions → ask clarifying questions → create editable plan → execute one approved
step at a time in Rhino → validate → accept user corrections → sync current model → re-plan.
• Owner application: secure admin login, key generation, plan management, machine binding, expiry, renewal, suspend/revoke/delete, device reset,
audit history and reporting.
• Backend: Supabase PostgreSQL, Auth, Storage, migrations and RLS. Privileged service-role keys must remain server-side and never be embedded
in either EXE.
• Offline licensing: signed local entitlement, trusted expiry timestamp, clock rollback checks, defined offline grace/refresh policy and next-online
reconciliation. Clearly document that remote revocation cannot reach a fully offline PC until reconnection.
• Security: protect user API keys using Windows DPAPI or equivalent; validate files and archive extraction; redact logs; secure local IPC; use least
privilege; get consent before sending designs to external AI providers.
• Jewellery quality: AI-generated mesh is not automatically manufacturing-ready. Validate dimensions, solid closure, watertightness, wall thickness,
stone seats, prong engagement, clearances and export suitability; show warnings and require expert review where appropriate.
• Owner support details: +91 9509095161 (Call/WhatsApp), yashdeep.sharma2@gmail.com, jivanshijewellery.in.net.
Final production acceptance checklist
• JJ-JEWEL-CAD.exe installs and launches on supported Windows PCs.
• JJ-JEWEL-OWNER.exe is separate, secured and usable by the owner.
• The Rhino 8 plugin loads and communicates with the desktop application.
• Real Rhino 8 geometry operations appear in the Rhino viewport; no fake viewport or placeholder execution.
• Every visible menu, toolbar, library action and button performs its advertised operation.
• Users can configure multiple providers and select individual models for vision, reasoning, coding and 3D generation tasks.
• Users can submit mixed references and receive editable plans with clear assumptions and dimensions.
• AI executes only typed, allow-listed Rhino tools with validation, approval, logs, cancellation and rollback.
• Manual Rhino changes can be synchronised and downstream AI plans are updated safely.
• Owner can create and manage plans, licences, device bindings, expiry, renewal and revocation.
• Supabase RLS, server-side secrets, signed offline expiry and online reconciliation pass tests.
• Complete source code, tests, installers, Rhino plugin, backend migrations, deployment instructions, user guide and owner guide are delivered.
END OF 100-PHASE MASTER BUILD PLAN
