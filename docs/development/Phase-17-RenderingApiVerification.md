# Phase 17 — Rendering API Verification

**Purpose.** Task 8.2 requires the rendering engine, SDK interfaces and licensing to be verified *before* implementation. This
document records what could be verified, what could not, and — the part that matters — which claims in the Phase 17 source
depend on each answer.

**Method.** McNeel publishes the source of `rhino3dm` (the OpenNURBS + file-format binding). `raw.githubusercontent.com` and
`api.nuget.org` are unreachable from this environment; `api.github.com` is reachable, so the reference source is read through
the code-search and contents APIs with `Accept: application/vnd.github.raw`.

**Bottom line.** The document-level material model (`Rhino.DocObjects.Material`) is verified in detail and is what this phase
builds on. The **live render engine** (`Rhino.Render`, the RDK content pipeline, `RenderWindow`, `RenderParams`) is present in
the published source but compiled only when `RHINO_SDK` is defined, and `rhino3dm` defines `RHINO3DM_BUILD` instead. It is
therefore **not inspectable here**, and no Phase 17 source may claim it works.

---

## 1. What the inspectable binding actually compiles

`src/dotnet/Rhino3dm.csproj` defines:

```
<DefineConstants>$(DefineConstants);RHINO3DM_BUILD</DefineConstants>
```

It does **not** define `RHINO_SDK`. Every block guarded by `#if RHINO_SDK` is therefore excluded from the binding this
environment can inspect. This single fact separates "verified" from "authored" throughout Phase 17.

## 2. `Rhino.DocObjects.Material` — verified

Source: `src/dotnet/rhino/rhinosdkmaterial.cs` (1,850 lines). The class is `public sealed class Material : ModelComponent` and
the members below are declared outside any `RHINO_SDK` guard, so they are present in the binding.

| Member | Verified signature | Phase 17 use |
|---|---|---|
| `DiffuseColor` | `public System.Drawing.Color DiffuseColor { get; set; }` | Base colour of a metal or gemstone appearance |
| `AmbientColor` / `EmissionColor` / `SpecularColor` | `public System.Drawing.Color` | Legacy shading slots; used only where the engine still reads them |
| `ReflectionColor` | `public System.Drawing.Color` | Metal tint of the reflected highlight |
| `Reflectivity` | `public double Reflectivity { get; set; }` | Polished versus matte metals |
| `Shine` | `public double Shine { get; set; }` | Highlight tightness. `public static double MaxShine` gives the ceiling |
| `Transparency` | `public double Transparency { get; set; }` | Gemstone body transparency |
| `TransparentColor` | `public System.Drawing.Color` | The colour transmitted through the stone |
| `IndexOfRefraction` | `public double IndexOfRefraction { get; set; }` | Gemstone refraction constant |
| `FresnelIndexOfRefraction` | `public double` | Fresnel variant of the above |
| `RefractionGlossiness` | `public double RefractionGlossiness { get; set; }` | Clarity of the transmitted image |
| `ReflectionGlossiness` | `public double ReflectionGlossiness { get; set; }` | Sharpness of reflections |
| `FresnelReflections` | `public bool` | Enables Fresnel-weighted reflection |
| `AlphaTransparency` | `public bool` | Whether `Transparency` maps to alpha |
| `IsPhysicallyBased` | `public bool IsPhysicallyBased { get; }` | Whether the PBR path is active |
| `PhysicallyBased` | `public PhysicallyBasedMaterial PhysicallyBased { get; }` | PBR sub-object (declared in a file this check could not read — see §4) |
| `SetBitmapTexture(string)` / `SetBitmapTexture(Texture)` / `SetBitmapTexture(string, Bitmap)` | `public bool SetBitmapTexture(...)` | Image-based textures (Task 4) |
| `GetBitmapTexture()` / `GetTextures()` / `GetTexture(...)` | `public Texture` / `public Texture[]` | Reading back a mapped texture for diagnostics |
| `SetBumpTexture(string)` / `SetBumpTexture(Texture)` / `SetBumpTexture(string, Bitmap)` | `public bool SetBumpTexture(...)` | Bump-style surface detail (Task 4.5) |
| `SetTransparencyTexture(...)` / `SetEnvironmentTexture(...)` | `public bool` | Transparency and environment textures |
| `SetUserString(string, string)` / `GetUserString(string)` / `UserStringCount` / `GetUserStrings()` | `public bool` / `public string` | **Persistence of the material's provenance and physical link** — see §5 |
| `CommitChanges()` | `public bool CommitChanges()` | Committing a modified document material |
| `Name` | `override string Name` | Display name |
| `RenderMaterialInstanceId` | `public Guid RenderMaterialInstanceId { get; set; }` | Link from the legacy material to an RDK render material |
| `RDKMaterialID` | `public Guid RDKMaterialID { get; }` | RDK identity |
| `UseCount` / `IsDefaultMaterial` / `IsDocumentControlled` | `public int` / `bool` / `bool` | Material health and default detection |
| `CompareAppearance(Material, Material)` | `public static int CompareAppearance(...)` | Before/after comparison (Task 5.7) |
| `Default()` | `public void Default()` | Restore-to-default (Task 5.4) |
| `CopyFrom(Material)` | `public void CopyFrom(Material)` | Duplication (Task 1.6) |

## 3. Document plumbing — verified

The adapter that applies a material needs more than the material itself. These were each read before use:

| Member | Verified signature | Source |
|---|---|---|
| `RhinoDoc.Materials` | `public MaterialTable Materials => m_material_table ?? (m_material_table = new MaterialTable(this))` | `rhinosdkdoc.cs:2118` |
| `RhinoDoc.Objects.FindId` | `public override RhinoObject FindId(Guid id)` | `rhinosdkdoc.cs:6614` |
| `ObjectManager.ModifyAttributes` | `public bool ModifyAttributes(RhinoObject obj, ObjectAttributes newAttributes, bool quiet)` | `rhinosdkdoc.cs:9863` |
| `RhinoObject.Attributes` | `public virtual ObjectAttributes Attributes` | `rhinosdkobject.cs:1062` |
| `ObjectAttributes.Duplicate()` | `public ObjectAttributes Duplicate()` | `rhinosdkobjectattributes.cs:125` |
| `ObjectAttributes.MaterialIndex` | `public int MaterialIndex` | `rhinosdkobjectattributes.cs:998` |
| `ObjectAttributes.MaterialSource` | `public ObjectMaterialSource MaterialSource` | `rhinosdkobjectattributes.cs:1013` |
| `ObjectMaterialSource.MaterialFromLayer` / `MaterialFromObject` | enum members, both used in `rhinosdkmaterial.cs:71–74` | `rhinosdkmaterial.cs` |
| `MaterialTable.Add(Material)` | `public int Add(Material material)` → returns the new position | `rhinosdkmaterial.cs:1728` |
| `MaterialTable` indexer | `public Material this[int index]` | `rhinosdkmaterial.cs:1639` |

**A defect this caught.** My first version assigned `material.Index = document.Materials.Add(material)`. `Material.Index` is
`public int Index { get { return m_material_index; } }` — **get-only**, assigned by the table. That assignment does not
compile (CS0200). The table's `Add` returns the position, so the correct form adds and then re-reads through the indexer. This
is the third compile error this project has found by reading a signature instead of assuming one, and the only reason it was
caught is that the member list was pulled from the source first.

## 4. `MaterialTable` of a document

`public sealed class MaterialTable` is present. In RhinoCommon a document exposes it as `RhinoDoc.Materials`. The exact
`RhinoDoc.Materials` property is **not** in the inspectable binding (it is SDK-side), so it is recorded in §4.

## 5. What cannot be verified here

These are referenced in the published source but **inside `#if RHINO_SDK`**, or in files the contents API would not serve.
They are therefore *authored, not verified*, and every use in Phase 17 source is marked as such.

| API | Where it appears | Why it cannot be verified | Consequence for Phase 17 |
|---|---|---|---|
| `Rhino.Render.RenderContent` | `src/dotnet/RDK/rdk_content.cs` (`namespace Rhino.Render`, `public abstract class RenderContent : IDisposable`) | The RDK tree is RhinoCommon-only; `RHINO_SDK` is not defined in the rhino3dm build | The RDK content pipeline is **not** driven directly. Materials are set through `Material` and its user strings |
| `Rhino.Render.RenderMaterial` | referenced from `Material.RenderMaterial` inside `#if RHINO_SDK` | SDK-gated | Not called |
| `Rhino.Render.RenderWindow` | `src/dotnet/rhino/rhinosdkplugin.cs`, `NotifyIntermediateUpdate(RenderWindow rw)` | SDK-gated | No live render *window* is opened |
| `RenderParams` | **zero** hits in the published binding | Absent entirely | No `RenderParams` call is authored at all |
| `ViewCaptureSettings` | `GetPrintWindow(ref ViewCaptureSettings)` in `rhinosdkget.cs`; the type itself is not in a file this check could read | Partially visible, type unread | Not used. See the correction below: the capture route that *is* verified does not need it |
| `PhysicallyBasedMaterial` | returned by `Material.PhysicallyBased`, declared in a file not served | Declaration unread | Only touched through `IsPhysicallyBased` + `PhysicallyBased` property access; no member of it is assumed |
| Rhino 8 *rendering plug-in* invocation (Rhino Render / Raytraced) | Not in any binding | It is a Rhino application feature, not a library type | **No code path claims to press "Render"** |

### Why this matters rather than being pedantry

The brief asks for "photorealistic rendering" using "verified Rhino 8 capabilities". Two different things could be meant, and
they have very different verification status:

1. **Assigning realistic materials and configuring the scene so Rhino's own renderer produces a photorealistic image.** This
   needs only `Material` and documented scene types — verified above.
2. **This code driving the render engine itself** — starting a render job, receiving progress, cancelling, writing a PNG.
   This needs `Rhino.Render`, which is not inspectable here.

Phase 17 implements (1) completely and prepares (2) behind an explicit refusal. It does not implement a fake renderer and does
not report success for a render it did not perform. A rendered image is only ever produced by Rhino, and this code either
receives one from a verified host call or says it cannot.

### Correction (Phase 18): viewport capture **is** available, and Phase 17 was wrong to say otherwise

This document originally recorded viewport capture as unavailable. That was incorrect, and it is worth recording precisely
because it changed a deliverable.

`RhinoView` is in `src/dotnet/rhino/rhinosdkview.cs` in the published binding, and it declares:

| Member | Signature | Verified at |
|---|---|---|
| `CaptureToBitmap()` | `public System.Drawing.Bitmap CaptureToBitmap()` | `rhinosdkview.cs:310` |
| `CaptureToBitmap(Size)` | `public System.Drawing.Bitmap CaptureToBitmap(System.Drawing.Size size)` | `rhinosdkview.cs:321` |
| `CaptureToBitmap(Size, bool, bool, bool)` | portal size plus grid/axes flags | `rhinosdkview.cs:344` |
| `CaptureToBitmap(Size, DisplayModeDescription)` | sized capture through a named display mode | `rhinosdkview.cs:384` |
| `CaptureToBitmap(Size, DisplayPipelineAttributes)` | sized capture with explicit pipeline attributes | `rhinosdkview.cs:412` |
| `Redraw()` | `public void Redraw()` | `rhinosdkview.cs:190` |
| `ActiveViewport` | `public virtual RhinoViewport ActiveViewport` | `rhinosdkview.cs:488` |

and `RhinoViewport` (`src/dotnet/rhino/rhinosdkviewport.cs`) declares the camera setters:

| Member | Signature | Verified at |
|---|---|---|
| `SetCameraLocation` | `public void SetCameraLocation(Point3d cameraLocation, bool updateTargetLocation)` | `rhinosdkviewport.cs:430` |
| `SetCameraTarget` | `public void SetCameraTarget(Point3d targetLocation, bool updateCameraLocation)` | `rhinosdkviewport.cs:390` |
| `SetCameraLocations` | `public void SetCameraLocations(Point3d targetLocation, Point3d cameraLocation)` | `rhinosdkviewport.cs:405` |
| `CameraLocation` / `CameraTarget` / `CameraUp` / `CameraAngle` | getters | `rhinosdkviewport.cs:1506 / 356 / 1535 / 333` |

**What this means.** A camera animation can be *previewed in the genuine Rhino viewport* (set camera, redraw) and a frame can be
*captured to a bitmap*, then encoded to PNG. That is exactly the frame-by-frame path an image-sequence export needs, and it was
available in Phase 17 all along.

**What is still not verified.** `CaptureToBitmap` returns `System.Drawing.Bitmap`, so a PNG encoder is ours to supply rather than
Rhino's. The `DisplayModeDescription` overload needs a display mode that this binding does not let us enumerate, so the sized
overload without a mode is the one used. And none of this has been *executed* — it is signature-verified from published source,
which is a weaker claim than a run, and Phase 18 records it as such.

**Why the error happened.** The Phase 17 check searched for `ViewCaptureSettings` and `RenderWindow`, found neither in a readable
form, and generalised from that to "viewport capture is unavailable" without searching for the capture method itself. The lesson
is the same one Phase 16 recorded about the hidden-line API: *"we cannot do this" is a claim that needs the same checking as any
other*, and this document made that mistake twice. The search that would have found it — `CaptureToBitmap` against the published
repo — takes one query.

### Correction (Phase 19): render settings, lights and masking **are** available

§5 generalised a second time, and this correction supersedes it in three places. The rule from the previous correction applied
and was not applied: a claim that something is absent needs the same evidence as a claim that it is present.

| §5 claim | Status after Phase 19 | Evidence |
|---|---|---|
| `RenderParams` absent, so no render settings can be set | **Superseded.** `RhinoDoc.RenderSettings` is declared and readable. | `rhinosdkdoc.cs`: `public RenderSettings RenderSettings { get; set; }`. `Rhino.Render.RenderSettings` declares `TransparentBackground`, `ShadowmapLevel`, `ScaleBackgroundToFit`, `GroundPlane`, `Sun`, `Skylight`, `SafeFrame`, `RenderChannels`, `LinearWorkflow` and `Dithering`. |
| No way to control the scene's lighting | **Superseded.** A document's lights are a first-class table. | `rhinosdkdoc.cs`: `public LightTable Lights`. `LightTable`: `Add(Geometry.Light)`→`int`, `Modify`, `Delete(int, bool)`, `Find(Guid, bool)`→`int`, `FindIndex(int)`, `Count`, `Sun`, `Skylight`. |
| No masking or per-object inclusion | **Superseded for channels.** `RenderChannels.Mode` and `CustomList` exist. | Verified in the same `RenderSettings` declaration. What is *not* verified is per-light throwing masks; see below. |

**What this unblocks.** Phase 19 applies a studio's lights to the document, sets the ground plane and skylight, and captures the
viewport. That is real scene configuration on real geometry, and it is why `RhinoRenderCommandService`'s blanket refusal is now
narrower than it claims.

**What remains genuinely absent**, and is therefore refused rather than offered:

| Still absent | Consequence |
|---|---|
| Depth of field / focus control | No focal distance or aperture member was found on `RhinoViewport`. A DOF control would be a number nothing reads. |
| Sample count, ray-tracing depth, denoising | No such member was found on `RenderSettings` or on `ViewCapture`. `RenderTier.High` supersamples by capturing at 2× and downscaling, and says so; it does not change a sample count. |
| Creating a `RenderContent` from a file path | The RDK content pipeline is still RhinoCommon-only and was not inspectable. |
| A video encoder | None. Image sequences only. |
| A synchronous render-to-file call | `Rhino.Render` exposes no callable job-completion member in the inspected surface. `RhinoApp.RunScript` is synchronous only from inside a script-runner command, which this plugin does not get to be. |

**What "render" means in Phase 19, stated precisely.** It is a *viewport capture*: the real geometry, the real materials, the real
lights and ground plane the document holds, rendered by Rhino's viewport display pipeline at a chosen resolution and written by
this code. It is not a Rhino Render or Raytraced engine render, because that engine's job control was not inspectable. The UI says
"viewport capture" and never "ray-traced", and the phase report records the distinction rather than blurring it.

**Not executed.** Every member above is signature-verified from McNeel's published source. None has been run: there is no Rhino and
no .NET toolchain in this environment. A signature check is a weaker claim than a run, and `RhinoRenderSceneService` is written to
report a failure at the point of use rather than assume success — which is the only honest posture available without a host to test
against.

---

## 6. Persistence strategy, and why user strings

A material's *appearance* lives in Rhino's material. A material's **provenance** — which physical `JewelleryMaterial` it
represents, which gemstone preset, which version — must survive a save and reopen, and must never be inferred from the colour.

`Material.SetUserString(string, string)` / `GetUserString(string)` are verified, so the provenance is stored as user strings on
the material itself:

```
jj.material.physicalId       -> "jj.metal.gold.yellow.18"
jj.material.physicalVersion  -> "1"
jj.material.appearanceId     -> "jj.appearance.metal.gold.yellow.polished"
jj.material.appearanceVersion-> "2"
jj.material.category         -> "Metal"
jj.material.schema           -> "1"
```

This is the same rule Phase 10 applied to solids: identity travels with the object, not in a side file that can be lost. It
also means a material shared between two documents carries its own provenance rather than depending on a catalogue both must
agree on.

**A stored hex colour does not prove an alloy.** The physical link is an *id and version*; the appearance is a separate record
with its own id and version. Phase 17's whole separation of concerns rests on those being two different fields.

## 7. Licensing

Nothing in this phase bundles, ships, or redistributes a render engine, an HDR environment, or a texture. Materials are
numeric appearance parameters plus optional user-supplied image paths. Task 4.1's texture inputs are *paths chosen by the
user*; no texture is copied into the repository, and the domain never embeds image data. This keeps the redistribution
obligation where it belongs — with whoever supplies the texture — and is recorded here so a later phase cannot quietly add a
bundled HDR without re-reading this paragraph.

## 8. Verification state summary

| Area | State |
|---|---|
| `Material` colour / reflectivity / shine / transparency / IOR / glossiness | **Signature-verified** from published source |
| `Material` texture setters and getters | **Signature-verified** |
| `Material` user-string persistence | **Signature-verified** |
| `Material.Default`, `CopyFrom`, `CompareAppearance` | **Signature-verified** |
| `MaterialTable` existence | **Signature-verified** |
| `RhinoDoc.Materials`, `FindId`, `ModifyAttributes` | **Signature-verified** |
| `ObjectAttributes.MaterialIndex` / `MaterialSource` / `Duplicate` | **Signature-verified** |
| `Material.Index` is **get-only** (assigned by the table) | **Signature-verified** — caught a real compile error |
| `RhinoDoc.Materials` property | **Authored** — SDK-gated |
| `PhysicallyBasedMaterial` members | **Authored** — declaration unread; not assumed |
| `Rhino.Render.*` (RDK, RenderMaterial, RenderWindow) | **Not available** — SDK-gated |
| `RenderParams` | **Absent** from the published binding |
| Live render job start / progress / cancel | **Not available** — application feature, not a library type |
| Viewport capture | **Signature-verified in Phase 18** — `RhinoView.CaptureToBitmap`, `Redraw`, `RhinoViewport.SetCameraLocation/Target`. Phase 17 wrongly recorded this as unavailable; see the correction in §5 |
| Anything executed | **Nothing.** No Rhino 8, no .NET SDK in this environment |
