# AI jewellery implementation checkpoint

## Acceptance: NOT MET
No live AI response, WPF run, C# test run, Rhino ring or scoped host edit is claimed. This checkpoint implements source foundations, not the complete vertical slice. See [dependency map](Dependency-Map.md), written before source changes, and [actual launch errors](Build-Attempts.json).

## Changed architecture / API
- `Domain/AiDesign/JewelleryDesignSpecification`: immutable V1 millimetre contract. Ring, oval centre, prong setting only. Includes identity, material/purity, profile/taper, centre dimensions/transform, prong and seat dimensions, assumptions/unknowns/confidence. Other categories/settings/sides are intentionally unsupported, not silently approximated. Bezel/channel/pavé remain existing independent engines, not supported AI-spec combinations yet.
- `JewellerySpecificationCompiler.Compile(spec, assumptionsApproved)`: validates existing shank/stone/setting parameters and emits a three-node dependency DAG plus explicit execution blockers. Stone depth is converted into validated cut proportions instead of ignoring the requested height. Engine defaults still define facet/table/crown/girdle proportions and rounded tips/rail; these require explicit review before any executable schema release.
- `JewelleryScopedEdit.ValidateProposal`: checks design identity, expected document revision and field allow-list. Stone changes recompile the dependent setting. No host regeneration or approval authority is provided by this pure validator.
- `JewellerySpecificationJson`: closed JSON boundary, all properties required, no duplicate/unknown fields, integer enums, fences or executable fallback. Constructor bounds apply on deserialization.
- `JewelleryProposalService`: DI-registered **proposal-only** OpenAI-compatible chat-completions adapter using existing secret store and HTTP error mapping. Enabled endpoint/model selection, explicit consent, HTTPS, one concurrent request, cancellation, 45-second deadline, no automatic paid retries. Configured is not authenticated/reachable/operational. No credentials committed or network requests attempted. No distributed/per-minute rate limiter yet; caller sees busy rejection and existing HTTP 429 diagnostics.
- WPF Border now has one child (a StackPanel preserves both views). This fixes the structural defect only: export still shares rendering visibility/height pending dedicated workspace integration.
- Corrected existing `GalleryRail` undefined reference to positional property `AddGalleryRail` in configuration validation (source inspection, not a successful compilation).

## Traceability and status
| Requirement | Status | Evidence / remaining work |
|---|---|---|
| Dependency inspection before changes | IMPLEMENTED BUT NOT RUNTIME VERIFIED | Dependency-Map.md |
| Versioned bounded ring specification | SOURCE CODE ONLY | AiDesign; no serialization/runtime verification |
| Secure configured provider proposal adapter | SOURCE CODE ONLY | Protocol stated; no authorized request, auth/timeout integration tests still missing |
| Strict parser and typed compiler | SOURCE CODE ONLY | No script operations; compiler deliberately returns blockers |
| Scoped edit identity/revision/scope checks | SOURCE CODE ONLY | Pure checks only, no stale-host atomic commit |
| Prompt → UI review → approval → composite host execution | NOT IMPLEMENTED | Existing primitive plan path remains unchanged |
| Separate editable oval gemstone, connected setting and gold shank | NOT IMPLEMENTED | Needs composite host transaction, orientation/unit conversion, assembly/clearance checks and component material handling |
| Six side prongs / stable object identity | NOT IMPLEMENTED | Current setting generator uses uniform angles; compiler DAG keys are logical paths, not IPC component GUIDs; gemstone/setting factories still assign fresh IDs |
| Build, C# tests, WPF launch, Rhino host acceptance | BLOCKED BY EXTERNAL DEPENDENCY | Four launch attempts failed before process start: dotnet/Rhino missing |
| Live authorized provider, text-ring and scoped-edit demonstration | BLOCKED BY EXTERNAL DEPENDENCY | No credential/authorized provider selected, no Rhino; UI/host implementation also incomplete |
| New independent tests | SOURCE CODE ONLY | 6 domain tests and 5 parser theory cases authored, not executed |
| Repository Python static gate | IMPLEMENTED AND RUNTIME VERIFIED | Static-Validation.txt; Python only, not product runtime |
| Non-core business expansion | OUT OF PRODUCT SCOPE | Preserved unchanged; existing shared registrations not yet isolated |

## Phase sweep
The complete 01–27 evidence matrix remains [Phase-01-27-Status.md](../../audits/current-repository/Phase-01-27-Status.md). This checkpoint changes only AI proposal foundations and two source defects; it does not upgrade any phase to runtime verified. Phases 01–20 and reusable project/recovery work in 21 retain prior unverified/blocked statuses; non-core 22–26 remain OUT OF PRODUCT SCOPE; 27 remains NOT IMPLEMENTED. No phase advancement is authorized by these static results.

## Next feasible work (not an external-only blocker)
1. Extend schema to explicit cut/layout/setting family contracts and signed reviewed assumptions; reject unsupported intent robustly rather than relying on model instruction.
2. Add provider fake-handler tests for auth rejection, timeout, cancellation, throttling and strict JSON round trip. These would be mocks, not live evidence.
3. Add proposal/review UI alongside—not inside—the legacy point/sphere plan executor, with explicit approval hash and revision-bound component IDs.
4. Implement composite IPC payload and Rhino transaction with separate stone/metal, explicit side-prong positions, aligned transforms, verified connected metal, material assignment, rollback and post-mutation revision. Reuse existing engines; do not use old union-of-stones-and-metal path.
5. Add atomic scoped host regeneration preserving unrelated objects and last-known-good recovery; execute builds and acceptance on a Windows/Rhino8 host. No `.3dm` evidence can be produced honestly here.
