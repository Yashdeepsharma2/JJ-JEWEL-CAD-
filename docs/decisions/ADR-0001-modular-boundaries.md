# ADR-0001 — Modular clients and explicit component boundaries

- **Status:** Source structure materialized for Phase 02; build, test, and product review remain open.
- **Date:** 2026-12-01
- **Decision owners:** Product owner and engineering

## Context

The product has two WPF executables, a Rhino-hosted plugin, shared business rules, AI adapters, and a trusted Supabase backend. RhinoCommon must not leak into WPF/domain code, and vendor or licensing failures must not collapse unrelated areas of the product. The current branch contains a solution, project files, customer/owner WPF source, shared libraries, and a Rhino plugin project. Current-tree repository validators pass static checks; `dotnet` build/test/launch attempts could not start because the executable is unavailable in this Debian sandbox. Project-reference resolution, Windows runtime behavior, and host compatibility therefore remain unverified.

## Decision

Use a **modular monolith for the desktop processes**, with explicit ports/adapters and separate deployment boundaries:

- Customer WPF executable and owner WPF executable are distinct apps with separate session/permission boundaries.
- Shared contracts, domain, application use cases, infrastructure, AI, licensing, and Windows security are library projects consumed by desktop composition roots.
- RhinoCommon references are isolated to the Rhino plugin. Desktop communicates with Rhino through plain contracts over local IPC; no cross-runtime in-process load is attempted.
- AI provider adapters expose bounded application ports; generated tool output is validated against a fixed allow-list before dispatch.
- Supabase is the trusted cloud boundary; privileged operations and signing remain server-side.
- User-selected targets are WPF `net10.0-windows` and Rhino 8 plugin `net8.0`. The user explicitly accepted the .NET 8 lifecycle risk. These target choices allow implementation to proceed; they do not prove compatibility.

## Alternatives considered

1. **Single project with all code and direct references:** rejected because it makes RhinoCommon/WPF coupling, testing, and owner/client separation unsafe.
2. **Microservices for every subsystem:** rejected because it adds deployment and operational complexity without a demonstrated scale need.
3. **Load RhinoCommon in the customer WPF process:** rejected because it risks unsupported runtime/UI coupling and bypasses Rhino's document/command lifecycle.

## Rationale

The modular monolith supports simple desktop packaging while maintaining test seams and security boundaries. Keeping Rhino as the geometry host ensures modelling operations go through genuine RhinoCommon APIs. Separate executables make owner-only workflows easier to isolate and audit.

## Consequences and risks

- Project boundaries and DTOs must be maintained; avoid circular references and RhinoCommon types in shared projects.
- The plugin and desktop use different target frameworks; IPC is the compatibility boundary, but its real host behavior remains unverified.
- The current IPC source uses a current-user named-pipe boundary; it does not attest the signed customer executable or provide cryptographic peer authentication. See ADR-0005.
- Every provider, storage adapter, and privileged API needs a failure/error contract.
- A monorepo does not itself provide security; CI, RLS, code review, and integration testing remain required.

## Migration path

The initial project graph is present in `JJ-JEWEL-CAD.sln`. Keep the modular boundaries and evolve contracts/operations with coordinated client/plugin changes. Verification is authorized, but the current sandbox lacks the .NET/Windows/Rhino toolchain; validate the actual reference graph and host compatibility on a qualified Windows/Rhino environment. Extract a service from the modular monolith only when a measured operational need justifies it.

## Verification still required

Build and test the solution on the selected Windows/.NET/Rhino toolchain, exercise DI registration, and load the plugin against the official RhinoCommon assembly. This ADR records source architecture, not a passing build or Phase 02 completion.
