# Contributing to JJ-JEWEL-CAD

## Work sequence

- Follow `docs/plan/phase-tracker.md` in phase/task order. Record each task's actual files, tests, evidence, blockers, and status. Never call a mock, proposal, or untested path complete.
- Keep Rhino 8/RhinoCommon as the real geometry authority. Do not add a fake viewport, execute unrestricted model-generated code, or bypass user approvals.
- Preserve the user's selected arrangement: Rhino 8 is the primary CAD window; the C# WPF customer app is a companion/launcher. Keep the separate C# WPF owner app.
- Do not select a .NET target, package version, Rhino integration API, or provider capability without the required compatibility/evidence review.

## Naming convention

- Production folders use concise capability/domain names: `Rhino`, `Licensing`, `AI`, `DesignPlan`, `SyncModel`, `Geometry`.
- Main C# source files use the primary type or one operation: `RhinoSession.cs`, `ActivateLicense.cs`, `ExecutePlanStep.cs`, `SyncModel.cs`. Names should identify a responsibility, not read like a sentence.
- Public methods use clear verb-object names and async suffixes where applicable: `ConnectRhinoAsync`, `ActivateLicenseAsync`, `ExecutePlanStepAsync`, `SyncModelAsync`.
- Interfaces use `I` plus a capability name, for example `IRhinoSession` or `ILicenseVerifier`.
- Test files and scenario fixtures may use descriptive phrase names (for example, `GivenExpiredLicense_WhenOffline_ThenAccessIsBlockedTests.cs`). Test names may be long when they improve failure diagnostics.
- Preserve filenames and folder paths explicitly required by the master plan, standard tool conventions (`README.md`, `.editorconfig`), or public APIs.

## Code and security

- C# is the primary product language. Keep RhinoCommon references isolated to Rhino-host projects; keep WPF out of domain/contracts.
- Use nullable reference types, explicit async/cancellation, structured errors, and typed DTOs. AI tool calls must be allow-listed and schema-validated.
- Never commit API keys, service-role keys, signing keys, licence secrets, customer CAD files, or local database passwords. Use the approved OS secret store for Windows credentials and server-side secrets for privileged keys.
- Treat provider responses, prompts, archives, CAD files, meshes, and IPC as untrusted input. Add bounded parsing and negative/security tests.
- Do not add third-party packages/assets/models without recording their version, source, licence, commercial terms, and verification date in `LICENSES-AND-THIRD-PARTY-NOTICES.md`.

## Tests and evidence

- Run focused tests, full regression tests, and a build for each phase when the required toolchain exists. Record exact OS, SDK, Rhino build, and test output.
- Unit-test deterministic logic; use real Rhino 8, Supabase/RLS, and opt-in provider integration tests where required. Do not claim an integration pass from mocks.
- Tests that depend on absent credentials/SDKs must be marked Blocked with the missing input and a practical next step.
- Keep docs validators separate from product build/test results.

## Branches and changes

- Work only on the active Arena branch. Do not create, rename, or switch branches for this session.
- Prefer small commits titled with a phase/task prefix, such as `P003-T05: ignore generated outputs`.
- Pull requests should state scope, related requirements/tasks, tests/evidence, security/privacy impact, and known blockers. Do not merge/push unless explicitly requested.
- A change that alters the requirements baseline, support matrix, file limits, licensing, privacy, or window arrangement must update the relevant requirement, traceability, ADR, and tracker entries.
