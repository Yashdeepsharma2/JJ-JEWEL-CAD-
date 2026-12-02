namespace JJ.JewelCad.Contracts;

public sealed class RhinoBoundingBox
{
    public RhinoBoundingBox(double minimumX, double minimumY, double minimumZ, double maximumX, double maximumY, double maximumZ)
    {
        MinimumX = minimumX;
        MinimumY = minimumY;
        MinimumZ = minimumZ;
        MaximumX = maximumX;
        MaximumY = maximumY;
        MaximumZ = maximumZ;
    }

    public double MinimumX { get; }
    public double MinimumY { get; }
    public double MinimumZ { get; }
    public double MaximumX { get; }
    public double MaximumY { get; }
    public double MaximumZ { get; }
}
