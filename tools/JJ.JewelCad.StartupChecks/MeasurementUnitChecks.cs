using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.RingStudio;

internal static class MeasurementUnitChecks
{
    public static void Run()
    {
        foreach (var (units, scale) in new[]
        {
            ("Millimeters", 1d), ("Centimeters", 10d), ("Meters", 1000d),
            ("Inches", 25.4d), ("Feet", 304.8d)
        })
        {
            foreach (RhinoMeasurementKind kind in Enum.GetValues(typeof(RhinoMeasurementKind)))
            {
                var raw = new RhinoMeasurementDto("m1", kind, 2d, "raw", "fixture",
                    RhinoMeasurementCertainty.Tessellated, "object", "reference", "mesh", "component",
                    "label", "note", 3, 4, 5);
                var result = RhinoMeasurementUnitConversion.FromDocumentUnits(raw, units);
                var power = kind switch
                {
                    RhinoMeasurementKind.Area => 2, RhinoMeasurementKind.Volume => 3,
                    RhinoMeasurementKind.Angle or RhinoMeasurementKind.Count or RhinoMeasurementKind.Mass => 0,
                    _ => 1
                };
                Near(result.Value, 2 * Math.Pow(scale, power));
                if (result.Certainty != raw.Certainty || result.ObjectId != raw.ObjectId ||
                    result.Reference != raw.Reference || result.Note != raw.Note ||
                    result.ModelX != 3 || result.ModelY != 4 || result.ModelZ != 5)
                    throw new InvalidOperationException("Conversion lost provenance/reference coordinates.");
                var expectedUnit = kind switch
                {
                    RhinoMeasurementKind.Area => "mm²", RhinoMeasurementKind.Volume => "mm³",
                    RhinoMeasurementKind.Angle => "°", RhinoMeasurementKind.Mass => "g",
                    RhinoMeasurementKind.Count => "count", _ => "mm"
                };
                if (result.Unit != expectedUnit) throw new InvalidOperationException("Wrong dimensional unit label.");
            }
        }
        var one = new RhinoMeasurementDto("m", RhinoMeasurementKind.Length, 1, "raw", "fixture", RhinoMeasurementCertainty.Exact);
        foreach (var units in new[] { "None", "CustomUnits", "Unset", "", "unknown" })
            Refuse(() => RhinoMeasurementUnitConversion.FromDocumentUnits(one, units));
        var huge = new RhinoMeasurementDto("m", RhinoMeasurementKind.Volume, double.MaxValue, "raw", "fixture", RhinoMeasurementCertainty.Exact);
        Refuse(() => RhinoMeasurementUnitConversion.FromDocumentUnits(huge, "Meters"));
        // Ring-size tables are source-supplied and copied: caller edits must not change dimensions.
        var table = new Dictionary<string, double> { ["example"] = 18 };
        var standard = new RingSizeStandard("fixture", "Synthetic test, not a certified size chart", table);
        table["example"] = 25;
        Near(standard.Diameter("example").Millimeters, 18);
        Near(standard.Circumference("example").Millimeters, 18 * Math.PI);
        Refuse(() => standard.Diameter("missing"));
        foreach (var scale in new[] { RingSizeScale.IsoCircumferenceMillimeters, RingSizeScale.UsCanada })
        {
            var size = RingSize.FromInnerDiameter(Length.From(18, LengthUnit.Millimeters), scale);
            Near(size.ToInnerDiameter(LengthUnit.Millimeters).Millimeters, 18);
        }
        Console.WriteLine("PASS: 5 document scales x 12 quantities, units/provenance, unknown/overflow refusal, ring-size round-trips and source-table isolation.");
    }

    private static void Near(double actual, double expected)
    {
        if (Math.Abs(actual - expected) > 1e-10 * Math.Max(1d, Math.Abs(expected)))
            throw new InvalidOperationException("Measurement conversion mismatch.");
    }

    private static void Refuse(Action action)
    {
        try { action(); }
        catch (DomainValidationException) { return; }
        throw new InvalidOperationException("Unknown scale, overflow or absent ring-size label accepted.");
    }
}
