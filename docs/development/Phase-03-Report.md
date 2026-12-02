# Phase 03 — Customer Application UI Framework & Main Interface

**Report date:** 2026-12-01 (UTC)

**Status:** **IN PROGRESS — NOT VERIFIED COMPLETE**

**Branch:** `arena/1175af4c-jj-jewel-cad` (active)

**Base commit:** `491d4e8a13e3e0c01bbee9f744632b108cf0cc31`

## Scope and gate

The user explicitly authorized Phase 03 implementation despite incomplete Phase 01/02 gates, directed concurrent review of those earlier phases, and has separately authorized request-specific Phase 04 Rhino integration work. This report tracks the customer-app Phase 03 only; Phase 03 remains in progress and is not complete. The Phase 04 and Phase 05 authorizations do not mark Phase 01, Phase 02, Phase 03, Phase 04, Phase 05, or any PDF-derived P001–P100 phase complete. See `Phase-04-Report.md` and `Phase-05-Report.md` for those distinct scopes.

## Phase 03 source work completed so far

- Preserved the WPF customer target `net10.0-windows`; added an application manifest declaring PerMonitorV2 DPI awareness and enabled Windows targeting for build evaluation.
- Added a DI-registered WPF confirmation service, text-attachment picker, and JSON window-placement store. The store uses per-user LocalAppData, validates dimensions/positions/panel widths, rejects malformed/oversized settings, and replaces a temporary file on save.
- Integrated window placement restoration before showing the window, save-on-close for app and window preferences, off-screen-location fallback, resizable panels, and panel visibility persistence.
- Added reusable shared styles and Dark, Light, and High Contrast resource dictionaries. System mode follows Windows high-contrast state and the Windows app-theme preference.
- Replaced the minimal customer view with an MVVM workspace: File/View/Rhino/AI/Help menus; toolbar; checkable panel navigation; keyboard shortcuts; accessible control names; live status/error/progress and cancellation; resizable/collapsible panels; and a searchable, collapsible tool-category control.
- Tool categories expose only commands backed by existing services as runnable items. Phase 05 added *Create ring band*, *Regenerate ring band*, and *Inspect ring band* as runnable ring-studio tools; gemstone-setting and pavé entries remain explicitly disabled with “not implemented” explanations; point/sphere template buttons only prefill a brief and do not modify Rhino. (Note: this Phase 03 report records the Phase 03 baseline; the Phase 05 tool-library update is tracked in `Phase-05-Report.md`.)
- The center panel reports session/document/version/revision through the existing Rhino document-session service and states that the real viewport stays in Rhino. No Canvas, custom 3D drawing, or simulated Rhino viewport was added.
- Expanded the AI area as a truthful structured-plan workspace rather than general chat. It supports configured provider/model selection, protected-credential status, brief limits, up to four bounded UTF-8 `.txt`/`.md`/`.csv` attachments, one-request consent that includes attachment contents and document metadata, cancellation, session-only request/result history, exact typed-plan review, explicit checkbox plus confirmation-dialog approval, and user/document/revision revalidation before dispatch. Plan preparation clears stale approval state before asynchronous validation, distinguishes cancellation before a provider request from cancellation after request start, and always clears one-request consent. Provider output is still limited by the existing point/sphere typed-operation allow-list; no free-form response is fabricated.
- Added a Windows customer test project with placement-state validation, tool-category filtering/disabled-state tests, and `AsyncRelayCommand` busy/cancellation scenarios; added it to the solution. These C# tests remain unrun because the required .NET/Windows test host is unavailable.

## Honest feature boundaries

The app still does not embed a genuine Rhino viewport; Rhino remains the primary CAD application and the companion only displays real connection/document status. The current AI service supports typed CreatePoint/CreateSphere plans only, not a general conversational assistant or production jewellery generators. Attachments are text-only; images and PDFs are not supported. No provider is configured in the checked-in default appsettings. No provider response, Rhino geometry, execution success, or UI behavior has been verified in this environment.

## Phase 01/02 review and sweeps

Request-specific Phase 01 is In Progress with external verification pending. Phase 02 remains in progress and unverified. Current customer UI work overlaps earlier startup/architecture requirements, but neither source presence nor static checks satisfy the earlier exit gates. The existing requirements, ADRs, project setup, dependency boundaries, and source inventory are being rechecked alongside this UI work. Final phase sweeps remain open pending available checks and qualified host evidence.

## Verification record

| Check | Result | Evidence/limitation |
|---|---|---|
| Current-tree repository static validators | PASS | `python3 tools/validate_repository.py` runs Phase 01, 02, 03, Phase 04, Phase 05, and project-foundation validators; all passed on 2026-12-02. Static/document/source checks only; it does not compile C# or verify runtime behavior. |
| Direct Phase 03 static source/policy validator | PASS | `python3 tools/validate_phase03.py`; inventory/policy assertions include the new async-command test-source scenarios, but do not execute C# tests, compile, validate WPF bindings, or prove runtime behavior. |
| XML well-formedness of customer XAML, project files, and manifest | PASS (static) | Python `xml.etree.ElementTree` parsed all six customer XAML files (`App.xaml`, `MainWindow.xaml`, `Controls/ToolCategoryPanel.xaml`, and the three theme dictionaries), the customer and customer-test `.csproj` files, and `app.manifest` (nine files). This does not validate WPF bindings or MSBuild evaluation. |
| .NET environment and requested product commands | Blocked before execution | `command -v dotnet/msbuild/csc/powershell/Rhino.exe` found none. `dotnet --info`, solution/customer/owner/plugin builds, solution/customer tests, and customer launch attempts all returned shell exit 127: `dotnet: command not found`. No product build or C# test was executed. |
| WPF app launch, interaction, DPI/resizing, screen-reader/high-contrast checks | Not run | Requires Windows/WPF host. |
| Rhino plugin load, live IPC, real document mutation, geometry/undo behavior | Not run | Requires Rhino 8 and its matching RhinoCommon assembly. |
| AI/provider/credential/attachment/cancellation integration | Not run | Requires a configured non-production provider and qualified Windows host; no live key was supplied. |

## External blockers and next steps

The inspected host is Debian GNU/Linux 12 x86_64 and does not provide .NET SDK/MSBuild, Windows Desktop, Windows DPAPI, Rhino 8, or `RhinoCommon.dll`. This blocks product compilation, test execution, WPF launch, UI automation, monitor/DPI checks, plugin load, live IPC/geometry operations, and provider integration. The exact environment evidence is in `Environment-Setup.md` and `docs/plan/environment-assessment.md`.

1. Continue the request-specific Phase 03 source review and feasible Phase 01/02 review/sweeps; rerun static checks after subsequent source/document edits.
2. On a qualified Windows/Rhino host, execute the build, UI, DPI/resizing, accessibility, cancellation, attachment, Rhino, and automated-test checklist in `Build-Instructions.md`; the current sandbox cannot execute these commands.
3. Complete the Phase 01–03 completeness sweeps and record available evidence. Request-specific Phase 04 has separate authorization and is tracked in `Phase-04-Report.md`; this does not waive or complete any Phase 01–03 gate.
