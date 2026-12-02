# Licences and third-party notices

**Inventory status:** Initial register; no application package, RhinoCommon reference, provider SDK, or third-party asset has yet been selected for the product solution. Do not treat this register as a release licence or legal approval.

## JJ-JEWEL-CAD product code

- Product/source-code distribution licence has not been supplied or approved. Do not add a permissive/open-source licence header or claim a specific proprietary licence until the product owner decides.
- Product identity and owner contact details are recorded in the master build plan. This document does not grant rights to third-party IP.
- Use original UI, icons, jewellery libraries, and geometry. Do not copy MatrixGold source, icons, assets, or protected libraries.

## Planned dependency inventory

| Component | Planned use | Version / licence / commercial terms | Status / verification |
|---|---|---|---|
| .NET SDK and Windows Desktop targeting pack | Build C# WPF customer/owner applications | Not selected; target and redistribution terms must be verified for the chosen .NET release. | Blocked pending Phase 02 compatibility decision and Windows host. |
| Rhino 8 / RhinoCommon | Genuine CAD document and geometry engine | Requires a valid Rhino 8 licence; exact plugin SDK/runtime compatibility not yet verified. | Blocked pending Rhino 8 host and official SDK evidence. |
| Supabase | Auth, PostgreSQL, Storage, RLS, trusted functions | Cloud service plan/terms must be reviewed before production; current project is Free development only. | Project provisioned; no database/client package or migration selected. |
| AI provider REST APIs | Text, vision, planning, tool-call responses | Per-provider API terms, model rights, pricing/quota, retention, and commercial use must be checked at integration time. | No provider enabled or credential used. |
| 3D-generation models/services | Optional image/text-to-3D candidates | Exact versions, weights, licences, hosted API terms, hardware, cost, output rights, and data policies required before enablement. | Evaluation only; nothing enabled. |
| NuGet and other packages | .NET infrastructure, tests, UI and parsing | Package/version/license/security review required before adding a reference. | No product package references selected. |
| Original sample CAD/assets | Tests and library fixtures | Must be authored or have documented rights and attribution. | No sample assets added. |

## Release process

For every added dependency or asset, record its exact version/hash, source URL, SPDX/licence text, attribution, commercial-use permission, transitive dependencies, known vulnerabilities, and review date. Include required notices in installers. Remove or disable any component whose terms or provenance cannot be verified. A qualified reviewer must approve release licensing and notices before distribution.
