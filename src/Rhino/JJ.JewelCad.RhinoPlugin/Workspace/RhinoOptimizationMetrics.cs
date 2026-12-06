using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;
/// <summary>Actual single-solid Rhino metrics, never dimensions inferred from appearance or model metadata.</summary>
internal static class RhinoOptimizationMetrics
{
    internal static SolidGeometryMetrics Measure(RhinoDoc document,Brep solid)
    {
        if(!solid.IsValid||!solid.IsSolid||solid.SolidOrientation!=BrepSolidOrientation.Outward)throw new DomainValidationException("Optimization requires valid, closed, outward Brep geometry; no automatic repair/flip.");
        if(document.ModelUnitSystem is not (UnitSystem.Millimeters or UnitSystem.Centimeters or UnitSystem.Meters or UnitSystem.Inches or UnitSystem.Feet))throw new DomainValidationException("Unsupported/custom/unknown document units; no assumed conversion.");
        var scale=RhinoMath.UnitScale(document.ModelUnitSystem,UnitSystem.Millimeters);
        using var volume=VolumeMassProperties.Compute(solid);using var area=AreaMassProperties.Compute(solid);var box=solid.GetBoundingBox(true);
        if(volume is null||area is null||!box.IsValid)throw new DomainValidationException("Rhino could not measure complete solid metrics.");
        return SolidGeometryMetrics.FromDocumentUnits(volume.Volume,area.Area,box.Max.X-box.Min.X,box.Max.Y-box.Min.Y,box.Max.Z-box.Min.Z,scale);
    }
}
