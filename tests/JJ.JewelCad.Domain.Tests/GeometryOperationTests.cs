using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class GeometryOperationTests
{
    [Fact]
    public void CreateSphere_RejectsNonPositiveAndNonFiniteRadius()
    {
        Assert.Throws<DomainValidationException>(() => GeometryOperation.CreateSphere(0, 0, 0, 0));
        Assert.Throws<DomainValidationException>(() => GeometryOperation.CreateSphere(0, 0, 0, -1));
        Assert.Throws<DomainValidationException>(() => GeometryOperation.CreateSphere(0, 0, 0, double.NaN));
        Assert.Throws<DomainValidationException>(() => GeometryOperation.CreateSphere(0, 0, 0, double.PositiveInfinity));
    }

    [Fact]
    public void CreatePoint_RejectsCoordinatesOutsideTheSupportedRange()
    {
        Assert.Throws<DomainValidationException>(() => GeometryOperation.CreatePoint(1_000_001, 0, 0));
        Assert.Throws<DomainValidationException>(() => GeometryOperation.CreatePoint(double.NegativeInfinity, 0, 0));
    }

    [Fact]
    public void CreateLine_RejectsCoincidentEndpointsAndPreservesTypedCoordinates()
    {
        Assert.Throws<DomainValidationException>(() => GeometryOperation.CreateLine(1, 2, 3, 1, 2, 3));

        var operation = GeometryOperation.CreateLine(1, 2, 3, 4, 5, 6);

        Assert.Equal(GeometryOperationKind.CreateLine, operation.Kind);
        Assert.Equal(4d, operation.EndX);
        Assert.Equal(5d, operation.EndY);
        Assert.Equal(6d, operation.EndZ);
    }
}
