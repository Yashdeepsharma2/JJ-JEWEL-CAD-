using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Contracts;

/// <summary>Converts raw Rhino document-space values once, at the host response boundary.</summary>
public static class RhinoMeasurementUnitConversion
{
    public static RhinoMeasurementDto FromDocumentUnits(RhinoMeasurementDto raw, string documentUnits)
    {
        if (raw is null) throw new ArgumentNullException(nameof(raw));
        // Even dimensionless outputs require a known model scale for a coherent result/tolerance.
        var scale = LengthUnitConverter.FromDocumentUnits(1d, documentUnits).Millimeters;
        var power = raw.Kind switch
        {
            RhinoMeasurementKind.Length or RhinoMeasurementKind.CurveLength or RhinoMeasurementKind.ArcLength or
            RhinoMeasurementKind.Radius or RhinoMeasurementKind.Diameter or RhinoMeasurementKind.Extent or
            RhinoMeasurementKind.Coordinate => 1,
            RhinoMeasurementKind.Area => 2,
            RhinoMeasurementKind.Volume => 3,
            RhinoMeasurementKind.Angle or RhinoMeasurementKind.Count or RhinoMeasurementKind.Mass => 0,
            _ => throw new ArgumentOutOfRangeException(nameof(raw), "Unknown measurement dimension.")
        };
        var unit = raw.Kind switch
        {
            RhinoMeasurementKind.Area => "mm²",
            RhinoMeasurementKind.Volume => "mm³",
            RhinoMeasurementKind.Angle => "°",
            RhinoMeasurementKind.Count => "count",
            RhinoMeasurementKind.Mass => "g",
            _ => "mm"
        };
        var value = raw.Value * Math.Pow(scale, power);
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException("Measurement unit conversion overflowed; no result can be reported.");
        return new RhinoMeasurementDto(raw.Id, raw.Kind, value, unit, raw.Method, raw.Certainty,
            raw.ObjectId, raw.Reference, raw.GeometryKind, raw.ComponentId, raw.Label, raw.Note,
            raw.ModelX, raw.ModelY, raw.ModelZ);
        // ModelX/Y/Z remain document-space reference coordinates, not measured mm values.
    }
}
