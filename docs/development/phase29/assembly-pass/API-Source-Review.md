# Rhino API source audit — not compilation/runtime evidence

Official McNeel rhino3dm branch 8.x, commit `ae6555d7b11389b453c31d5087ee5f8519eae808`; fetched through GitHub contents API. No code/assets copied; signatures/return semantics inspected only.

- `src/dotnet/opennurbs/opennurbs_brep.cs`: CreateBooleanUnion(IEnumerable<Brep>, double), CreateBooleanIntersection(Brep, Brep, double); null means failure. SolidOrientation and Flip APIs inspected. Source: https://github.com/mcneel/rhino3dm/blob/ae6555d7b11389b453c31d5087ee5f8519eae808/src/dotnet/opennurbs/opennurbs_brep.cs
- `src/dotnet/rhino/rhinosdkdoc.cs`: BeginUndoRecord, EndUndoRecord(uint) returns bool; ModifyAttributes(Guid,ObjectAttributes,bool); Replace(Guid,GeometryBase,bool ignoreModes). Brep-specific third bool is a DIFFERENT splitKinkySurfaces option; new assembly service explicitly casts to GeometryBase to select intended overload. EndUndoRecord false/throw is reported as uncertain state, not success. Source: https://github.com/mcneel/rhino3dm/blob/ae6555d7b11389b453c31d5087ee5f8519eae808/src/dotnet/rhino/rhinosdkdoc.cs
- `src/dotnet/opennurbs/opennurbs_cylinder.cs`: Cylinder(Circle,double), ToBrep(bool,bool) for explicit capped support primitives. Source: https://github.com/mcneel/rhino3dm/blob/ae6555d7b11389b453c31d5087ee5f8519eae808/src/dotnet/opennurbs/opennurbs_cylinder.cs
- `src/dotnet/rhino/rhinosdkobject.cs`: RhinoObject IsReference, IsLocked, IsHidden inspected for fail-closed editability checks. Source: https://github.com/mcneel/rhino3dm/blob/ae6555d7b11389b453c31d5087ee5f8519eae808/src/dotnet/rhino/rhinosdkobject.cs

Actual installed Rhino8 assemblies may differ. Source API review cannot establish C# build, plugin load, Eto UI, successful Booleans, object-ID persistence or rollback behavior.
