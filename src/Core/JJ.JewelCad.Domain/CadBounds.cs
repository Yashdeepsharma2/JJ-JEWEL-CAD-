namespace JJ.JewelCad.Domain;

public sealed class CadBounds
{
    public CadBounds(double minimumX, double minimumY, double minimumZ, double maximumX, double maximumY, double maximumZ)
    {
        var values = new[] { minimumX, minimumY, minimumZ, maximumX, maximumY, maximumZ };
        if (values.Any(value => double.IsNaN(value) || double.IsInfinity(value)))
            throw new DomainValidationException("Bounding-box coordinates must be finite.", nameof(minimumX));
        if (minimumX > maximumX || minimumY > maximumY || minimumZ > maximumZ)
            throw new DomainValidationException("Bounding-box minimum coordinates must not exceed maximum coordinates.", nameof(minimumX));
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
