namespace JJ.JewelCad.Contracts;

public sealed class RhinoProfileVertex
{
    public RhinoProfileVertex(double radialFraction, double axialFraction)
    {
        RadialFraction = radialFraction;
        AxialFraction = axialFraction;
    }

    public double RadialFraction { get; }
    public double AxialFraction { get; }
}
