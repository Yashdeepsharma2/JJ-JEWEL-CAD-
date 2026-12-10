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

### McNeel source references and native picking adaptation

The embedded host's resolver-before-JIT and owner-window lifecycle were reviewed
against `mcneel/rhino.inside`, Rhino 8 branch commit
`69c582bf7f10735b27ba07afd41e6a70b7a7534f`:
https://github.com/mcneel/rhino.inside/tree/69c582bf7f10735b27ba07afd41e6a70b7a7534f .
This review does not change the pinned NuGet version or establish binary equivalence
between that package and the reviewed branch.

License text from that source revision:

```text
MIT License

Copyright (c) 2025 Robert McNeel & Associates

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

Native point/sub-object picking in `EmbeddedRhinoView.Pick` adapts the pattern in
`rhino.inside/dotnet/SampleWinFormsApp/MainForm.cs`, from the Rhino 8 sample branch,
commit `8462fc3487f8b7a58595ef73f6a5c09f92717f60`:
https://github.com/mcneel/rhino-developer-samples/blob/8462fc3487f8b7a58595ef73f6a5c09f92717f60/rhino.inside/dotnet/SampleWinFormsApp/MainForm.cs .
JJ modifications add input-intent filtering, additive selection, protected-object
filtering, context checks, hit-count refusal and native reference disposal. The
sample's `Modified=false` suppression and pre-Rhino-7.3 workaround are NOT adopted.
No whole repository, sample assets or Rhino runtime binaries are vendored.

Sample repository license text:

```text
Copyright (c) 1993-2018 Robert McNeel & Associates. All Rights Reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software.

THIS SOFTWARE IS PROVIDED "AS IS" WITHOUT EXPRESS OR IMPLIED WARRANTY. ALL IMPLIED WARRANTIES OF FITNESS FOR ANY PARTICULAR PURPOSE AND OF MERCHANTABILITY ARE HEREBY DISCLAIMED.

openNURBS and Rhinoceros are a registered trademarks of Robert McNeel & Associates.
```

These notices are included through the existing installer notices file. Proprietary
Rhino runtime licensing and validation are separate from permission to reuse sample source.

### Opt-in Rhino.Testing developer harness (not shipped in installers)

`tools/JJ.JewelCad.RhinoChecks` adapts the setup-fixture/configuration pattern from
https://github.com/mcneel/Rhino.Testing/tree/bb43d79bf29057bf2e2f4cb3a0748154ef29ea97 .
The synthetic geometry/persistence assertions and runner are authored for JJ.
No upstream binaries, sample geometry files, artwork or complete source tree are vendored.

Test-only pinned packages: `Rhino.Testing` 8.0.27-beta, `NUnit` 3.14.0,
`NUnit3TestAdapter` 4.6.0 and `Microsoft.NET.Test.Sdk` 17.9.0, following the
reviewed upstream example. These are private tooling dependencies, not new
Customer/Owner dependencies. Exact restored artifacts/transitive dependency and
vulnerability/license review remain pending; the source revision above is not
claimed identical to the pinned NuGet artifact. Local proprietary Rhino SDK/runtime
assemblies remain installation prerequisites, not repository content.

Upstream source license:

```text
MIT License

Copyright (c) 2024 Robert McNeel & Associates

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

### Opt-in McNeel setup-rhino3d CI action

The manual `rhino-native-checks.yml` workflow invokes, rather than vendors,
https://github.com/mcneel/setup-rhino3d/tree/095a5ff63cdb7dc8383e229fc40ffa779915b0af .
Reviewed files: `action.yml`, `README.md`, `src/main.js`, `src/utilities.js` and
`LICENSE`. The action executes its upstream bundled `dist/index.js`; a full bundle,
transitive dependency and security audit is not claimed. The exact action commit
is pinned; the separately downloaded latest Rhino 8 installer is **not** pinned.
Installed assembly versions and SHA-256 hashes are recorded for run provenance.

The action is MIT-licensed; downloaded Rhino is proprietary and subject to its
own terms. This integration does not grant runtime redistribution or license
rights. No installer/runtime binaries are copied into this repository or its
artifacts. The existing required notices are retained below for the CI dependency:

```text
MIT License

Copyright (c) 2024 Robert McNeel & Associates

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

### Optional McNeel Compat interoperability tooling

`tools/ci/Check-RhinoApiCompatibility.ps1` is an independently authored invocation
and evidence wrapper for the CLI contract/selected-reference behavior reviewed at
https://github.com/mcneel/compat/tree/21d97b006a7e66b44597ed6b360d42c95062660d .
Reviewed `README.md`, `src/Compat/Compat.csproj`, `Program.cs` and
`CustomAssemblyResolver.cs`. No upstream test DLLs, Rhino binaries, fixtures,
source tree or Mono.Cecil fork are vendored. Source inspection showed old .NET
7/Framework targets and a Rhino-specific `Mono.Cecil` package; we do not silently
retarget/build that dependency tree or substitute a different Cecil package.

A trusted operator must supply a suitable managed `Compat.dll` or managed
`Compat.exe` and its dependencies. Recorded tool identity/hash does not prove it
was built from the reviewed source revision. Runtime prerequisites and complete
binary/transitive security/license validation remain the operator's responsibility.
This utility is not shipped with Customer/Owner. Upstream license retained for
provenance (no proprietary Rhino runtime license rights implied):

```text
Copyright (c) 2015 Robert McNeel & Associates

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

### Optional standalone rhino3dm file-inspection tool

`tools/inspect_3dm.py` uses the separately installed Python package `rhino3dm`
**8.35.0**, pinned in `tools/requirements-rhino3dm.txt`. Source revision/tag:
https://github.com/mcneel/rhino3dm/tree/ba1663a0f5d3d435243007debf35fc62d583118b
(`8.35.0`). The installed Linux CPython wheel was exercised with real generated
synthetic files; this is not an audit of all platform wheels/transitive components,
a vulnerability clearance or native-parser safety certification. No runtime/wheel,
upstream repository, sample model or binary is vendored or shipped with desktop apps.

The inspection/report/worker-budget code is authored for JJ using the public
File3dm API. It is a standalone Python utility, not a replacement for the C# engine
and not a RhinoCommon dependency loaded into the desktop host. Retain upstream
package notices when distributing the optional installed dependency.

Upstream source license:

```text
MIT License

Copyright (c) 2023 Robert McNeel & Associates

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

### RhinoAI source-pattern review — local grounding only

Reviewed https://github.com/mcneel/RhinoAI/tree/ed8a6aa4257363f90d38acc5f1dc244d53c64e48 :
`Tools/GetContextTool.ai.cs`, `Tools/GetSelectionTool.cs`, `Server/ToolRegistry.ai.cs`,
`Server/ToolResultFormatter.ai.cs`, `DocumentServices.cs` (under `rhino/plugin`) and
`LICENSE`. The read-only, explicit pull/context and structured result patterns
inform JJ's independently authored `LocalAiContext` and native local-preview action.
No upstream transport, reflection registry, scripting engine, assistant connector,
provider code, binary, plugin assets or complete repository are imported.
This is not an MCP implementation or a source/binary compatibility claim.

Upstream license retained for source provenance:

```text
MIT License

Copyright (c) 2026 Robert McNeel & Associates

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

### GhCanvasViewport — embedded viewport interaction pattern

Reviewed https://github.com/mcneel/GhCanvasViewport/tree/14382809135fe793b09b869810859f554890424a
(`CanvasViewport.cs`, `CanvasViewportControl.cs`, project, README and LICENSE).
JJ independently adapts right-click-versus-navigation intent and a per-native-view
context menu. No Grasshopper plugin, binary, polling timer, GH_HACK preview-name
workaround, docking widget or old Rhino SDK dependency is imported. JJ uses explicit
pending/cancel state rather than the upstream Point.Empty sentinel; dragging out
and back cannot become a click. Native menu items reuse existing guarded JJ view
operations and do not change geometry. Upstream MIT notice follows:

```text
MIT License

Copyright (c) 2018 Robert McNeel & Associates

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

### InputOverlay — modifier feedback concept

Reviewed https://github.com/mcneel/InputOverlay/tree/948678dfa0d39ecb7875903b2bf9849b829dbad4
(`README.md`, `windows/Program.cs`, `mac/main.swift`, LICENSE). JJ independently
implements tile-local, event-driven textual modifier intent using its existing
selection policy. No overlay drawing code, icons, settings storage, standalone
installer, process detection, global polling, native input hooks or topmost window
is imported. Upstream notice retained for concept/source-review provenance:

```text
MIT License

Copyright (c) 2026 Robert McNeel & Associates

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

### glTF-IO review-informed offline preview exporter

Source reviewed: https://github.com/mcneel/glTF-IO/tree/8d066f24b1f74423490ab97c8931842a0478e642
particularly `RhinoDocGltfConverter.cs` (explicit model-unit to metre conversion),
`RhinoGeometryGltfConverter.cs` (float vertex buffers) and importer `GltfUtils.cs`
(axis convention). JJ's `tools/export_mesh_preview.py` is independently authored
and imports none of those classes or their dependencies. It uses the separately
credited rhino3dm Python library. Upstream notice retained for provenance:

```text
Copyright 2021 STYKKA APS

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```
