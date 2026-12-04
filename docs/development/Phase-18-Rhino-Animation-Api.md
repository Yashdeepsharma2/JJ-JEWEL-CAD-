# Phase 18 — Rhino animation API verification

**What this document is.** A record of exactly which Rhino API members Phase 18 relies on, where each was found, and what has
and has not been executed. It exists because the previous phase's equivalent document contained a wrong claim, and the correction
to it is the reason this one is written differently.

**The rule applied here.** A member is listed as *signature-verified* only when its declaration was read in the published
`mcneel/rhino3dm` source. It is never listed as *tested*. Nothing in this environment can run Rhino: there is no .NET SDK, no
Windows, no `RhinoCommon.dll`, and no way to invoke a viewport. Every claim below is a claim about a signature, not about
behaviour.

---

## 1. Why the previous document was wrong, and what changed

The Phase 17 document originally stated that viewport capture was unavailable in the Rhino 8 SDK. That was false, and it was false
in a way worth recording: it was inferred from an absence of documentation rather than established by reading the source. When the
source was read during Phase 18, `RhinoView.CaptureToBitmap` was there, with five overloads.

The correction is written into `Phase-17-RenderingApiVerification.md`. The lesson applied to this document is that absence of a
member in a place where it was expected is not evidence of absence from the API, and that a claim about what an SDK can do has one
acceptable source: the declaration.

This matters for the phase brief directly. The brief required investigating the real Rhino SDK before claiming anything about
export, and forbade claiming video export works. Both requirements are met below by reading the source and reporting what is and is
not there.

---

## 2. Verified members

All line references are to `ref = 9.x`, fetched through
`api.github.com/repos/mcneel/rhino3dm/contents/<path>?ref=9.x` with `Accept: application/vnd.github.raw`.

### 2.1 Viewport capture — `src/dotnet/rhino/rhinosdkview.cs`

| Member | Declaration | Line |
|---|---|---|
| `RhinoView.CaptureToBitmap` | `System.Drawing.Bitmap CaptureToBitmap(System.Drawing.Size size)` | 310–412 (block, 5 overloads) |
| `RhinoView.Redraw` | `void Redraw()` | 190 |
| `RhinoView.ActiveViewport` | `RhinoViewport ActiveViewport => MainViewport` | 488 |

The overloads differ in whether they include a grid, axes, or both, and whether the target is a size or a rectangle. Phase 18 uses
the `Size` overload, which returns a `Bitmap` the caller owns and must dispose.

### 2.2 Camera — `src/dotnet/rhino/rhinosdkviewport.cs`

| Member | Declaration | Line |
|---|---|---|
| `RhinoViewport.SetCameraLocation` | `void SetCameraLocation(Point3d location, bool updateTargetLocation)` | 430 |
| `RhinoViewport.SetCameraTarget` | `void SetCameraTarget(Point3d target, bool updateCameraLocation)` | 390 |
| `RhinoViewport.SetCameraLocations` | `void SetCameraLocations(Point3d target, Point3d camera)` | 405 |
| `RhinoViewport.SetCameraDirection` | `void SetCameraDirection(Vector3d direction, Point3d? location)` | 454 |
| `RhinoViewport.CameraLocation` | getter | 1506 |
| `RhinoViewport.CameraTarget` | getter | 356 |
| `RhinoViewport.CameraUp` | getter | 1535 |
| `RhinoViewport.CameraAngle` | getter | 333 |

Two things are worth noting. **The setters return `void`, not `bool`.** A caller cannot ask whether the camera move succeeded, so
Phase 18 reads the getters back after setting rather than trusting a return value that does not exist. And `SetCameraLocations`
sets target and camera in one call, which is the right primitive for a camera animation frame — two separate calls would briefly
leave the camera in an intermediate pose that a capture could catch.

### 2.3 Object transform — `src/dotnet/rhino/rhinosdkdoc.cs`, `rhinosdkobjectattributes.cs`

| Member | Declaration | Location |
|---|---|---|
| `RhinoDoc.Transform` | `Guid Transform(RhinoObject obj, Transform xform, bool deleteOriginal)` | rhinosdkdoc.cs:11122 |
| `RhinoDoc.Transform` | `Guid Transform(Guid objectId, Transform xform, bool deleteOriginal)` | rhinosdkdoc.cs:11151 |
| `RhinoDoc.Transform` | `Guid Transform(ObjRef objref, Transform xform, bool deleteOriginal)` | rhinosdkdoc.cs:11093 |
| `ObjectAttributes.SetObjectFrame` | `void SetObjectFrame(Transform xform)` | rhinosdkobjectattributes.cs:1154 |
| `ObjectAttributes.ObjectFrame` | `Plane ObjectFrame()` | rhinosdkobjectattributes.cs:1139 |

**This is the most consequential finding in the phase.** `RhinoDoc.Transform` *deletes the original and creates a new object*,
returning a new `Guid`. For an animation that poses the same objects every frame, that is unusable: the object identity a design
component is tracked by would change on every frame, and undo would have to reconstruct the whole history.

`ObjectAttributes.SetObjectFrame` writes a display frame instead. The geometry is untouched, the object's `Guid` is unchanged, and
clearing the frame back to identity restores the design exactly. Phase 18 therefore applies poses through the object frame and
never through `RhinoDoc.Transform`. The reset path is the same call with `Transform.Identity`.

> The method that was *going* to be used, `GeometryBase.SetUserTransform`, does not exist in the SDK. It was written from memory
> into the first draft of `RhinoAnimationCommandService` and would not have compiled. It was found and removed by checking every
> member reference against the declarations; the seam is recorded in §5.

---

## 3. What the SDK does not have: video

The brief required investigating video export before claiming it, and specified that video must never be claimed until a file has
been generated and tested.

**Finding.** There is no video encoder in RhinoCommon. The SDK exposes still-image capture; there is no frame encoder, no container
writer, no codec negotiation, and no member that writes a moving image. A search of the published source for video, encoder and
codec members produced nothing in the animation or capture areas.

**Consequence for this phase.** Video export is **not implemented and not offered**. There is no video button, greyed or otherwise.
A greyed button would imply a capability waiting behind a build flag or a licence; the honest statement is that the capability does
not exist in this SDK and this build does not add one.

Producing MP4 would require adding an external encoder dependency and proving it produces a correct file — a test that cannot be
run in this environment. It is left undone and reported as undone, not approximated.

**What is offered instead.** A numbered PNG image sequence, at a resolution the user chooses, written to a directory the user
chooses. `AnimationFrameRenderer.ExportDescription` states this on the export panel and in the same words in the documentation, so
the screen and the manual cannot drift into claiming video.

---

## 4. What is not verified, and how the code behaves without it

| Question | Status | How the code handles the uncertainty |
|---|---|---|
| Does `CaptureToBitmap` return a usable bitmap on a real Rhino 8 viewport? | **Not executed.** | Capture is a reported capability. The first failure records the reason and every later request is refused with it, rather than retrying a call that throws 240 times during a recording. |
| Do object frames survive a viewport redraw before a capture? | **Not executed.** | The capture path calls `Redraw()` before `CaptureToBitmap`. If a frame does not appear, the capture is refused; an empty PNG is never written in its place. |
| Does `Transform.Rotation(angle, axis, pivot)` rotate about the pivot in the direction the domain expects? | **Signature-verified; behaviour not executed.** | A joint carries its own pivot and axis, so the host never guesses a hinge line. A wrong sign would be visible as a lid opening the wrong way, not as a silent failure — and is the first thing to check on a machine with Rhino. |
| Does `ObjectAttributes.ObjectFrame()` return `Plane.Unset` for an object that has no frame? | **Documented in the source; not executed.** | `HasCustomFrame` treats both unset and identity as untouched, so a reset reports only objects that actually moved. |

Every row above is why the phase status is `IMPLEMENTED BUT NOT FULLY VERIFIED` rather than `COMPLETED AND VERIFIED`.

---

## 5. How the claims in this document were checked

The failures of this kind that this phase actually caught are worth recording, because they are the failures that a
documentation-only check would have missed.

1. `GeometryBase.SetUserTransform` / `GetUserTransform` — **invented**. Written into the first draft of the capture service from
   memory. Removed after reading `rhinosdkobject.cs` and `rhinosdkobjectattributes.cs` and finding no such member.
2. `RhinoDoc.Transform` — **wrong tool**, not a wrong signature. It exists and the signature was correct, but it deletes and
   recreates objects. Found by reading the method's own documentation comment while checking the call.
3. `AnimationPlayback.Start` — **invented**. `AnimationPlayback` is a static class operating on `AnimationTimeline`; there is no
   `Start`, no instance, and no `_playback` field. The view model was rewritten to hold state on the timeline value via `Seek` and
   `WithState`.
4. `ExplodedView.Distance` — **wrong name**; the member is `DistanceMm`. Also `ExplosionSequence.Build` takes no distance argument,
   so the call was redesigned rather than renamed.

Each was caught by a static sweep that extracts every `Type.Member` reference in the new files and checks the member exists in the
domain declarations, plus `tools/check_csharp_arity.py` for call-site arity. The arity check found a real defect too: an
`AnimationSample` construction passing five arguments to a six-parameter constructor, because a nullable value had been added to
that record earlier in the phase and one call site was not updated.

This is the pattern the project now uses: **write the code, then check every reference against a declaration, then say what was
checked.** Not the reverse.

---

## 6. Summary

| Capability | Signature verified | Executed here | Offered to the user |
|---|---|---|---|
| Viewport capture to `Bitmap` | Yes, 5 overloads | No | Yes, gated on a capability report |
| Camera set and read | Yes | No | Not yet used by the desktop (see report) |
| Object display frame | Yes | No | Yes |
| Object transform (delete and recreate) | Yes | No | **No, by design** — destroys object identity |
| Video export | **No such API** | No | **No** |

The honest one-line summary: **the capture path is written against verified signatures and refuses honestly when it cannot
capture; it has never run inside Rhino, and the phase says so everywhere the capability is surfaced.**
