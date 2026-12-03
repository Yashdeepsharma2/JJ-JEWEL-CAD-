using JJ.JewelCad.Domain.Measurement;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

/// <summary>
/// Tests for the measurement engine's arithmetic, units and refusals.
///
/// Every expected value here is known independently of the code: a 3-4-5 triangle, a cube's volume, an inch's definition.
/// A test that asserts what the code happens to produce is not a test, and this phase produces numbers a workshop cuts metal
/// to.
/// </summary>
public sealed class MeasurementTests
{
    // ---------------------------------------------------------------- units

    [Fact]
    public void An_inch_is_exactly_twenty_five_point_four_millimetres()
    {
        Assert.Equal(25.4d, MeasurementUnits.Factor(MeasurementUnit.Inch, MeasurementUnit.Millimeter, QuantityDimension.Length), 12);
    }

    [Fact]
    public void A_centimetre_is_exactly_ten_millimetres()
    {
        Assert.Equal(10d, MeasurementUnits.Convert(1d, MeasurementUnit.Centimeter, MeasurementUnit.Millimeter, QuantityDimension.Length), 12);
    }

    [Fact]
    public void An_area_factor_is_the_square_of_the_linear_factor()
    {
        // 1 in² = 645.16 mm² exactly. If the area factor were the linear factor (25.4), every area would be 25.4x too small.
        Assert.Equal(645.16d, MeasurementUnits.Convert(1d, MeasurementUnit.SquareInch, MeasurementUnit.SquareMillimeter, QuantityDimension.Area), 10);
    }

    [Fact]
    public void A_volume_factor_is_the_cube_of_the_linear_factor()
    {
        Assert.Equal(16387.064d, MeasurementUnits.Convert(1d, MeasurementUnit.CubicInch, MeasurementUnit.CubicMillimeter, QuantityDimension.Volume), 8);
    }

    [Theory]
    [InlineData(MeasurementUnit.Inch)]
    [InlineData(MeasurementUnit.Centimeter)]
    [InlineData(MeasurementUnit.Meter)]
    [InlineData(MeasurementUnit.Micrometer)]
    public void Converting_there_and_back_returns_the_original_value(MeasurementUnit unit)
    {
        const double original = 17.25d;
        var there = MeasurementUnits.Convert(original, MeasurementUnit.Millimeter, unit, QuantityDimension.Length);
        var back = MeasurementUnits.Convert(there, unit, MeasurementUnit.Millimeter, QuantityDimension.Length);
        Assert.Equal(original, back, 12);
    }

    [Fact]
    public void A_conversion_between_dimensions_is_refused()
    {
        Assert.Throws<DomainValidationException>(() =>
            MeasurementUnits.Convert(1d, MeasurementUnit.Millimeter, MeasurementUnit.SquareMillimeter, QuantityDimension.Length));
    }

    [Fact]
    public void An_angle_does_not_convert()
    {
        Assert.Throws<DomainValidationException>(() =>
            MeasurementUnits.Convert(45d, MeasurementUnit.Degree, MeasurementUnit.Degree, QuantityDimension.Angle));
    }

    [Fact]
    public void A_count_does_not_convert()
    {
        Assert.Throws<DomainValidationException>(() =>
            MeasurementUnits.Convert(3d, MeasurementUnit.None, MeasurementUnit.None, QuantityDimension.Count));
    }

    // ---------------------------------------------------------------- precision

    [Fact]
    public void A_value_rounds_to_the_configured_places()
    {
        Assert.Equal("0.65", MeasurementPrecision.Default.Format(0.6549d, QuantityDimension.Length));
        Assert.Equal("0.80", MeasurementPrecision.Default.Format(0.8d, QuantityDimension.Length));
    }

    [Fact]
    public void A_count_never_prints_a_decimal()
    {
        Assert.Equal("3", MeasurementPrecision.Default.Format(3d, QuantityDimension.Count));
    }

    [Fact]
    public void A_count_cannot_be_configured_with_decimals()
    {
        // "2.5 stones" must be unrepresentable rather than merely discouraged.
        Assert.Throws<DomainValidationException>(() =>
            new MeasurementPrecision(lengthDecimals: 2, angleDecimals: 1, areaDecimals: 2, volumeDecimals: 2,
                countDecimals: 1, massDecimals: 2));
    }

    [Fact]
    public void Two_values_that_print_the_same_are_indistinguishable()
    {
        Assert.True(MeasurementPrecision.Default.PrintsTheSame(0.651d, 0.654d, QuantityDimension.Length));
        Assert.False(MeasurementPrecision.Fine.PrintsTheSame(0.651d, 0.654d, QuantityDimension.Length));
    }

    [Fact]
    public void Formatting_uses_an_invariant_decimal_point()
    {
        // A drawing crosses locales; a decimal comma would be read as a thousands separator in some workshops.
        var text = MeasurementPrecision.Default.Format(1.5d, QuantityDimension.Length);
        Assert.Contains(".", text, StringComparison.Ordinal);
        Assert.DoesNotContain(",", text, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- measurements carry provenance

    private static MeasurementSource Source => MeasurementSource.For("curve", "object 1, edge 0");

    [Fact]
    public void A_measurement_records_its_method_and_source()
    {
        var measurement = Measurement.Create(
            MeasurementKind.Length, 24.3d, MeasurementUnit.Millimeter, "Point3d.DistanceTo()", Source);

        Assert.Equal("Point3d.DistanceTo()", measurement.Method);
        Assert.Equal("curve", measurement.Source.GeometryKind);
        Assert.True(measurement.IsExact);
    }

    [Fact]
    public void A_measurement_with_no_method_is_refused()
    {
        Assert.Throws<DomainValidationException>(() =>
            Measurement.Create(MeasurementKind.Length, 1d, MeasurementUnit.Millimeter, "  ", Source));
    }

    [Fact]
    public void A_measurement_cannot_be_nan_or_infinite()
    {
        Assert.Throws<DomainValidationException>(() =>
            Measurement.Create(MeasurementKind.Length, double.NaN, MeasurementUnit.Millimeter, "m", Source));
        Assert.Throws<DomainValidationException>(() =>
            Measurement.Create(MeasurementKind.Length, double.PositiveInfinity, MeasurementUnit.Millimeter, "m", Source));
    }

    [Fact]
    public void An_angle_must_be_in_degrees()
    {
        Assert.Throws<DomainValidationException>(() =>
            Measurement.Create(MeasurementKind.Angle, 45d, MeasurementUnit.Millimeter, "m", Source));
    }

    [Fact]
    public void An_area_must_be_in_a_square_unit()
    {
        Assert.Throws<DomainValidationException>(() =>
            Measurement.Create(MeasurementKind.Area, 100d, MeasurementUnit.Millimeter, "m", Source));
    }

    [Fact]
    public void A_source_must_describe_what_was_measured()
    {
        Assert.Throws<DomainValidationException>(() => MeasurementSource.For("curve", "  "));
    }

    // ---------------------------------------------------------------- geometry

    [Fact]
    public void The_diagonal_of_a_unit_cube_is_root_three()
    {
        var origin = new MeasurementPoint3(0, 0, 0);
        var corner = new MeasurementPoint3(1, 1, 1);
        Assert.Equal(Math.Sqrt(3d), origin.DistanceTo(corner), 12);
    }

    [Fact]
    public void A_right_angle_is_ninety_degrees()
    {
        var first = new MeasurementVector3(1, 0, 0);
        var second = new MeasurementVector3(0, 1, 0);
        Assert.Equal(90d, GeometryMeasurements.AngleBetweenDegrees(first, second), 12);
    }

    [Fact]
    public void Antiparallel_directions_are_exactly_one_hundred_and_eighty_degrees()
    {
        var first = new MeasurementVector3(1, 0, 0);
        var second = new MeasurementVector3(-1, 0, 0);
        Assert.Equal(180d, GeometryMeasurements.AngleBetweenDegrees(first, second), 12);
    }

    [Fact]
    public void A_tiny_angle_is_recovered_by_the_atan2_form()
    {
        // A fraction of a degree on a taper. acos loses most of its significant digits here; atan2 does not.
        const double degrees = 0.001d;
        var radians = degrees * Math.PI / 180d;
        var first = new MeasurementVector3(1, 0, 0);
        var second = new MeasurementVector3(Math.Cos(radians), Math.Sin(radians), 0);

        Assert.Equal(degrees, GeometryMeasurements.AngleBetweenDegrees(first, second), 6);
    }

    [Fact]
    public void A_zero_length_direction_is_refused()
    {
        Assert.Throws<DomainValidationException>(() => new MeasurementVector3(0, 0, 0));
    }

    // ---------------------------------------------------------------- a known-answer volume

    [Fact]
    public void A_unit_cube_mesh_has_volume_one()
    {
        // A tetrahedron-decomposed cube of side 1. The expected value is 1 exactly.
        var vertices = new[]
        {
            new MeasurementPoint3(0, 0, 0), new MeasurementPoint3(1, 0, 0),
            new MeasurementPoint3(1, 1, 0), new MeasurementPoint3(0, 1, 0),
            new MeasurementPoint3(0, 0, 1), new MeasurementPoint3(1, 0, 1),
            new MeasurementPoint3(1, 1, 1), new MeasurementPoint3(0, 1, 1)
        };

        var triangles = new[]
        {
            0, 2, 1, 0, 3, 2,   // bottom
            4, 5, 6, 4, 6, 7,   // top
            0, 1, 5, 0, 5, 4,   // front
            1, 2, 6, 1, 6, 5,   // right
            2, 3, 7, 2, 7, 6,   // back
            3, 0, 4, 3, 4, 7    // left
        };

        var result = GeometryMeasurements.MeshVolume(vertices, triangles, isClosed: true, Source);

        Assert.True(result.Succeeded, result.Reason);
        Assert.Equal(1d, result.Value.Value, 12);
        Assert.Equal(MeasurementCertainty.Tessellated, result.Value.Certainty);
    }

    [Fact]
    public void An_open_mesh_has_no_volume()
    {
        var vertices = new[]
        {
            new MeasurementPoint3(0, 0, 0), new MeasurementPoint3(1, 0, 0), new MeasurementPoint3(0, 1, 0)
        };

        var result = GeometryMeasurements.MeshVolume(vertices, new[] { 0, 1, 2 }, isClosed: false, Source);

        Assert.False(result.Succeeded);
        Assert.Equal(MeasurementFailure.GeometryInvalid, result.Failure);
        Assert.NotNull(result.Reason);
    }

    [Fact]
    public void An_index_list_with_the_wrong_length_is_refused()
    {
        var vertices = new[] { new MeasurementPoint3(0, 0, 0), new MeasurementPoint3(1, 0, 0) };
        var result = GeometryMeasurements.MeshVolume(vertices, new[] { 0, 1 }, isClosed: true, Source);
        Assert.False(result.Succeeded);
    }

    // ---------------------------------------------------------------- a known-answer area

    [Fact]
    public void A_two_by_two_square_has_area_four()
    {
        // The regression test for the normalisation bug: the first implementation used a unit-length vector type for the
        // shoelace and reported this square as 1 mm².
        var square = new[]
        {
            new MeasurementPoint3(0, 0, 0), new MeasurementPoint3(2, 0, 0),
            new MeasurementPoint3(2, 2, 0), new MeasurementPoint3(0, 2, 0)
        };

        var result = GeometryMeasurements.PolygonArea(square, 1e-6, Source);

        Assert.True(result.Succeeded, result.Reason);
        Assert.Equal(4d, result.Value.Value, 12);
    }

    [Fact]
    public void A_square_standing_in_the_xz_plane_still_has_area_four()
    {
        // A 2D shoelace over x and y would report zero. The 3D form must not.
        var square = new[]
        {
            new MeasurementPoint3(0, 0, 0), new MeasurementPoint3(2, 0, 0),
            new MeasurementPoint3(2, 0, 2), new MeasurementPoint3(0, 0, 2)
        };

        var result = GeometryMeasurements.PolygonArea(square, 1e-6, Source);

        Assert.True(result.Succeeded, result.Reason);
        Assert.Equal(4d, result.Value.Value, 12);
    }

    [Fact]
    public void A_non_planar_boundary_is_refused_rather_than_projected()
    {
        var warped = new[]
        {
            new MeasurementPoint3(0, 0, 0), new MeasurementPoint3(2, 0, 0),
            new MeasurementPoint3(2, 2, 5), new MeasurementPoint3(0, 2, 0)
        };

        var result = GeometryMeasurements.PolygonArea(warped, 0.01, Source);

        Assert.False(result.Succeeded);
        Assert.Equal(MeasurementFailure.GeometryInvalid, result.Failure);
        Assert.Contains("not planar", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_collinear_boundary_is_refused()
    {
        var line = new[]
        {
            new MeasurementPoint3(0, 0, 0), new MeasurementPoint3(1, 0, 0),
            new MeasurementPoint3(2, 0, 0), new MeasurementPoint3(3, 0, 0)
        };

        var result = GeometryMeasurements.PolygonArea(line, 1e-6, Source);

        Assert.False(result.Succeeded);
    }

    // ---------------------------------------------------------------- derived diameter

    [Fact]
    public void A_diameter_derived_from_a_radius_records_the_derivation()
    {
        var radius = Measurement.Create(MeasurementKind.Radius, 8.5d, MeasurementUnit.Millimeter,
            "Curve.TryGetCircle()", Source);

        var result = GeometryMeasurements.DiameterFromRadius(radius);

        Assert.True(result.Succeeded);
        Assert.Equal(17d, result.Value.Value, 12);
        Assert.Contains("doubled", result.Value.Method, StringComparison.Ordinal);
    }

    [Fact]
    public void A_diameter_cannot_be_derived_from_an_area()
    {
        var area = Measurement.Create(MeasurementKind.Area, 100d, MeasurementUnit.SquareMillimeter, "m", Source);
        var result = GeometryMeasurements.DiameterFromRadius(area);
        Assert.False(result.Succeeded);
    }
}
