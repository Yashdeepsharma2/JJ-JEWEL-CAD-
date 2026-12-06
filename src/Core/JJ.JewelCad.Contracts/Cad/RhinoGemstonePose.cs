namespace JJ.JewelCad.Contracts.Cad;

/// <summary>V1 absolute millimetre placement with Z-axis rotation only. No arbitrary matrix/scale/script input.</summary>
public sealed class RhinoGemstonePose
{
    public RhinoGemstonePose(double xMm, double yMm, double zMm, double rotationZDegrees)
    { XMm = xMm; YMm = yMm; ZMm = zMm; RotationZDegrees = rotationZDegrees; }
    public double XMm { get; }
    public double YMm { get; }
    public double ZMm { get; }
    public double RotationZDegrees { get; }
    public string? Validate() => Valid(XMm, 100) && Valid(YMm, 100) && Valid(ZMm, 100) && Valid(RotationZDegrees, 180) ? null :
        "Placement must be finite: XYZ within ±100 mm, Z rotation within ±180 degrees.";
    private static bool Valid(double value, double max) => !double.IsNaN(value) && !double.IsInfinity(value) && Math.Abs(value) <= max;
}
