namespace JJ.JewelCad.Domain;

public enum GeometryOperationKind
{
    CreatePoint,
    CreateSphere,
    CreateLine
}

public sealed class GeometryOperation
{
    private GeometryOperation(GeometryOperationKind kind, double x, double y, double z, double radius, double endX = 0, double endY = 0, double endZ = 0)
    {
        Kind = kind;
        X = x;
        Y = y;
        Z = z;
        Radius = radius;
        EndX = endX;
        EndY = endY;
        EndZ = endZ;
    }

    public GeometryOperationKind Kind { get; }
    public double X { get; }
    public double Y { get; }
    public double Z { get; }
    public double Radius { get; }
    public double EndX { get; }
    public double EndY { get; }
    public double EndZ { get; }

    public static GeometryOperation CreatePoint(double x, double y, double z)
    {
        ValidateCoordinate(x, nameof(x));
        ValidateCoordinate(y, nameof(y));
        ValidateCoordinate(z, nameof(z));
        return new GeometryOperation(GeometryOperationKind.CreatePoint, x, y, z, 0);
    }

    public static GeometryOperation CreateSphere(double x, double y, double z, double radius)
    {
        ValidateCoordinate(x, nameof(x));
        ValidateCoordinate(y, nameof(y));
        ValidateCoordinate(z, nameof(z));
        Guard.PositiveFinite(radius, nameof(radius));
        if (radius > 1_000_000) throw new DomainValidationException("Sphere radius is outside the supported range.", nameof(radius));
        return new GeometryOperation(GeometryOperationKind.CreateSphere, x, y, z, radius);
    }

    public static GeometryOperation CreateLine(double startX, double startY, double startZ, double endX, double endY, double endZ)
    {
        ValidateCoordinate(startX, nameof(startX));
        ValidateCoordinate(startY, nameof(startY));
        ValidateCoordinate(startZ, nameof(startZ));
        ValidateCoordinate(endX, nameof(endX));
        ValidateCoordinate(endY, nameof(endY));
        ValidateCoordinate(endZ, nameof(endZ));
        var deltaX = endX - startX;
        var deltaY = endY - startY;
        var deltaZ = endZ - startZ;
        if (deltaX * deltaX + deltaY * deltaY + deltaZ * deltaZ <= 0)
            throw new DomainValidationException("Line endpoints must be different.", nameof(endX));
        return new GeometryOperation(GeometryOperationKind.CreateLine, startX, startY, startZ, 0, endX, endY, endZ);
    }

    private static void ValidateCoordinate(double value, string name)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) > 1_000_000)
        {
            throw new DomainValidationException("Coordinate is outside the supported range.", name);
        }
    }
}
