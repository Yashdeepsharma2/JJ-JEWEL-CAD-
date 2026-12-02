# ADR-0003 — WPF MVVM and dependency injection

- **Status:** Source implementation authored; build, package compatibility, and UI verification remain open.
- **Date:** 2026-12-01
- **Decision owners:** Engineering and product owner

## Context

The customer and owner programs require independent screens, asynchronous provider/Rhino operations, and testable command handlers. WPF is mandatory. The user selected `net10.0-windows` for both applications. WPF app, presentation, and hosting source now exists, but no build, launch, or UI verification has been run because the current sandbox lacks the .NET/Windows toolchain.

## Decision

Use WPF with **MVVM**, separate application composition roots, and constructor-injected application services. Views own presentation and accessibility; ViewModels expose state/commands; application use cases own business workflow; infrastructure adapters implement ports. Keep UI state out of domain entities.

The customer and owner executables have separate hosts, configuration, service registrations, settings and per-user secret/token directories. Shared views/components are limited to genuinely shared non-privileged functionality; owner permission checks remain server-side.

The current source uses `Microsoft.Extensions.Hosting`/dependency-injection infrastructure and shared hand-authored command/observable primitives. Package versions are centralized; their restore/runtime compatibility remains unverified.

## Alternatives considered

1. **Code-behind as the main architecture:** acceptable for trivial view-only behavior, but rejected for core workflow because it makes command routing, state restoration, and tests difficult.
2. **A large third-party MVVM framework:** deferred; current source uses small hand-authored presentation primitives until a specific need is established.
3. **Hand-built service locator:** rejected because hidden dependencies make tests and permission boundaries hard to reason about.

## Rationale

MVVM is native to WPF, makes keyboard/accessibility state explicit, and supports deterministic tests around ViewModels and application use cases. Separate composition roots isolate customer and owner workflows without duplicating the entire application core.

## Consequences and risks

- ViewModels must not call RhinoCommon, provider APIs, or Supabase directly.
- Long-running work must be asynchronous and cancellable; UI-thread access is explicit.
- Navigation, splitters, theme, layout and state persistence require further product work and Windows UI tests.
- The .NET 10 WPF target is a user-approved implementation choice, not a successful build or support qualification.

## Migration path

The customer and owner WPF composition roots now exist in source. Continue with small, framework-native ViewModels/commands and add libraries only when their target compatibility and maintenance value are established. Keep ViewModel tests independent of WPF rendering where possible. Do not mark the shell complete until product scope, accessibility, startup/shutdown, and qualified Windows behavior are accepted.

## Verification still required

When a qualified Windows host is available, build and launch both WPF EXEs on the supported target; test command routing, startup/shutdown, DI scope separation, keyboard navigation, DPI, and service registration. The user has authorized verification, but none of these product checks has been run; this ADR does not mark Phase 02 complete.
