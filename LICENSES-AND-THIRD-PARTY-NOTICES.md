# Licences and third-party notices

**Inventory status:** Partial register. The planned inventory below is historical; the machine-identity dependency addition records System.Management 10.0.0. This is not a complete transitive dependency audit, release licence or legal approval.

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

## Machine identity dependency addition

`System.Management` **10.0.0** is referenced by the Windows security project to read WMI System UUID
and motherboard serial data. Official source: https://github.com/dotnet/runtime/tree/v10.0.0/src/libraries/System.Management .
The .NET runtime v10.0.0 source license is MIT; the text below is reproduced from
https://github.com/dotnet/runtime/blob/v10.0.0/LICENSE.TXT . This records the new dependency, not a full
transitive dependency, security or commercial-distribution approval of the product.

```text
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### Experimental Rhino.Inside adapter (excluded from default Customer builds)

The opt-in `JJ.JewelCad.RhinoInside.Windows` project references the official `Rhino.Inside` NuGet package, version 8.0.6-beta. Upstream: https://github.com/mcneel/rhino.inside (repository license: MIT). Exact pinned-package contents and transitive notices still require verification before distribution. The adapter references locally installed proprietary RhinoCommon/RhinoWindows SDK assemblies with `Private=false`; no redistribution grant is implied and those assemblies are not copied from the uploaded MatrixGold archives. Rhino runtime use remains subject to the applicable McNeel license. This entry is not a completed dependency/license audit or authorization to ship the experimental host.
