# AI jewellery pipeline dependency map — before implementation

Baseline: `1bfb719`. Existing code is preserved; no unrestricted scripts are introduced.

```text
CustomerMainViewModel / MainWindow Plan Review
  -> IAiProviderService -> AiPlanService -> configured HTTPS chat + ISecretStore
  -> DesignPlanService -> DesignPlanValidationService -> primitive GeometryOperation
  -> IGeometryOperationService -> NamedPipeRhinoClient -> RhinoIpcDispatcher
  -> Rhino AddPoint/AddSphere/AddLine

Existing jewellery routes (not connected to the provider schema):
  IRingBandModellingService / IRingDesignModellingService -> typed JewelleryModellingRequest
  IGemstoneModellingService -> GemstoneModellingRequest
  ISettingModellingService -> SettingModellingRequest
  -> named-pipe contracts -> host command services -> existing real geometry engines
```

Reuse: RingBandParameters/profile and RhinoRingBandGeometryEngine; GemstoneDefinition/dimensions/cut profiles and RhinoGemstoneGeometryEngine; SettingDefinition, ProngSettingConfiguration, ProngSettingGenerator, SettingEngine and RhinoSettingGeometryEngine. Preserve revision-bound requests, approval tokens, UI consent, secret storage, cancellation and error paths.

Gaps discovered BEFORE implementation: generic plans cannot represent jewellery; gemstone request has no world placement field; setting requests return no document revision for chaining; ring-design engine unions stone and metal into one Brep and uses older stone approximations, unsuitable for silently claiming a separate oval stone/setting. Prong generator resolves angles uniformly; six symmetric side prongs need explicit layout support. No host composite assembly transaction/material assignment for the new spec. Do not pretend three independent create calls at the origin form a connected ring.

Plan: implement narrow versioned ring specification, strict provider parser, deterministic typed compiler and edit validation first. Connect proposal generation without changing the legacy planner contract. Repair the WPF single-child defect. Full execution remains blocked until a reviewed composite host adapter applies placements, material assignment and stable IDs atomically. This map does not claim those missing links already exist.
