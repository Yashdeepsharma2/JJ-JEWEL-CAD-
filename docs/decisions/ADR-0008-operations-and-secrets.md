# ADR-0008 — Logging, telemetry, configuration, and secret storage

- **Status:** Local redaction and Windows DPAPI source authored; Windows behavior, retention policy, and product/privacy review remain open.
- **Date:** 2026-12-01
- **Decision owners:** Engineering, security/privacy reviewers, product owner

## Context

The customer/owner executables and Rhino plugin need diagnostics for CAD/provider/network/licence failures. Logs and crash bundles must not expose API keys, licence keys, customer design contents, personal data, or privileged server credentials. The active branch contains a structured redacting logger, bounded JSON-lines audit storage, and a Windows CurrentUser DPAPI secret store. Static documentation validators pass; these Windows controls remain source-only and unverified because the sandbox lacks a Windows/.NET host.

## Decision

- Use structured local logs with stable component/correlation metadata and redaction before persistence. The source logger is configured for JSON output; the audit adapter uses bounded/rotating JSONL files. Exact retention defaults and export/delete UX remain subject to review.
- Do not log raw prompts, images, CAD files, API keys, bearer tokens, licence secrets, signing material, or full device fingerprints. Error payloads must be allow-listed/redacted before persistence.
- Remote telemetry is **off by default**. If introduced, document purpose/data/retention, obtain explicit opt-in, and make it independently disableable from AI provider calls.
- Keep non-secret defaults in versioned configuration and user preferences in an OS user profile. Customer and owner settings/token/secret directories are separated by application name. Configuration files must not contain secrets or imply provider consent.
- Protect customer provider credentials and auth tokens with Windows CurrentUser DPAPI; credentials are referenced by opaque secret identifiers. Supabase service-role and signing keys remain only in trusted server secret storage.
- Keep logs local by default. A diagnostic bundle is previewed and user-approved before export; design files are not automatically attached.
- The source uses Microsoft.Extensions.Logging and centralized package-version policy. Package restore/runtime compatibility is not verified.

## Alternatives considered

1. **Plaintext keys in JSON/appsettings:** rejected; source and local backups would expose credentials.
2. **Full prompt/file content in logs for debugging:** rejected; disproportionate privacy/IP exposure.
3. **Always-on remote analytics:** rejected until purpose, consent, data minimization, and retention are approved.
4. **Structured local diagnostics with redaction and opt-in export:** selected.

## Rationale

Local structured diagnostics help support without sending design data to another service by default. Windows CurrentUser DPAPI is the implemented at-rest protection for user credentials; server privileges remain outside the client trust boundary.

## Consequences and risks

- Redaction must happen before data reaches persistent logging and crash-reporting sinks; tests have been authored but not run.
- DPAPI protects secrets at rest but not from malware running as the same user or a compromised process.
- A local attacker can alter local logs; they are diagnostic records, not an immutable security audit trail.
- Retention duration, support-bundle fields, and telemetry consent copy require owner/privacy review.
- Source implementation is not evidence of successful encryption/decryption, bounded rotation, or zero secret leakage at runtime.

## Migration path

Keep the logging and secret-store interfaces in shared application/infrastructure boundaries. The Windows DPAPI adapter and separate app-specific stores now exist in source. The user has authorized verification; exercise them under real Windows user profiles when a qualified host is available, review migration/rotation and directory permissions, and keep server secrets in Supabase function secrets or a dedicated secret manager; never copy them into desktop configuration.

## Verification still required

Test redaction, rotation, retention, secret encryption/decryption, key replacement, corrupted settings recovery, consent, diagnostic preview, and installer upgrade on qualified Windows machines. Review data policy before enabling telemetry. No such verification has been run, and Phase 02 remains incomplete.
