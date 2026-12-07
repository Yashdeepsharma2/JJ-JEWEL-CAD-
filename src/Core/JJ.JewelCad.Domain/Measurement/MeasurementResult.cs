namespace JJ.JewelCad.Domain.Measurement;

/// <summary>Why a measurement could not be produced.</summary>
public enum MeasurementFailure
{
    /// <summary>Nothing was wrong with the request; there is no failure.</summary>
    None = 0,

    /// <summary>The geometry named does not exist, or no longer does.</summary>
    GeometryMissing = 1,

    /// <summary>The geometry exists but is not the kind the measurement needs: asking a mesh for a radius.</summary>
    UnsupportedGeometry = 2,

    /// <summary>The geometry is the right kind but does not have the property: a circle is needed and this curve is not one.</summary>
    PropertyNotPresent = 3,

    /// <summary>The geometry is invalid — an open Brep asked for a volume, a self-intersecting region asked for an area.</summary>
    GeometryInvalid = 4,

    /// <summary>The request itself was malformed: fewer than two points, a zero-length direction, a negative tolerance.</summary>
    InvalidRequest = 5,

    /// <summary>The calculation did not converge or exceeded its budget.</summary>
    CalculationFailed = 6
}

/// <summary>
/// The outcome of a measurement: either a measurement, or a failure that says what could not be done and why.
///
/// Deliberately not an exception and deliberately not a nullable <see cref="Measurement"/>. A caller cannot accidentally use a
/// failed result as a value, and a failure carries a machine-readable reason plus a sentence a user can act on. The whole
/// point is that "the radius of a thing that has no radius" is a reportable fact about the request, not an error to swallow
/// and not a zero to print.
/// </summary>
public sealed class MeasurementResult
{
    private MeasurementResult(Measurement? measurement, MeasurementFailure failure, string? reason, string? guidance)
    {
        Measurement = measurement;
        Failure = failure;
        Reason = reason;
        Guidance = guidance;
    }

    /// <summary>The measurement, when <see cref="Succeeded"/>; otherwise null.</summary>
    public Measurement? Measurement { get; }

    /// <summary>Why the measurement failed, or <see cref="MeasurementFailure.None"/> when it succeeded.</summary>
    public MeasurementFailure Failure { get; }

    /// <summary>A sentence naming what could not be measured and what was found instead.</summary>
    public string? Reason { get; }

    /// <summary>What the user could do about it, when there is something.</summary>
    public string? Guidance { get; }

    public bool Succeeded => Measurement is not null;

    /// <summary>Present exactly when <see cref="Succeeded"/>; throws otherwise, so an unchecked failure cannot become a figure.</summary>
    public Measurement Value => Measurement
        ?? throw new InvalidOperationException($"The measurement failed ({Failure}): {Reason}");

    public static MeasurementResult Ok(Measurement measurement) =>
        new(measurement ?? throw new ArgumentNullException(nameof(measurement)), MeasurementFailure.None, null, null);

    public static MeasurementResult Fail(MeasurementFailure failure, string reason, string? guidance = null)
    {
        if (failure == MeasurementFailure.None)
            throw new DomainValidationException("A failure result must name a failure.", nameof(failure));
        if ((reason is null || string.IsNullOrWhiteSpace(reason)))
            throw new DomainValidationException("A failure result must say why.", nameof(reason));

        return new MeasurementResult(null, failure, reason, guidance);
    }

    /// <summary>
    /// Chains a second calculation on a successful result, or passes the failure through unchanged.
    ///
    /// This exists so a derived measurement — a diameter from a radius, say — cannot quietly turn a failure into a value. If
    /// the radius was not available, the diameter is not available, and the original reason survives.
    /// </summary>
    public MeasurementResult Then(Func<Measurement, MeasurementResult> next)
    {
        if (next is null) throw new ArgumentNullException(nameof(next));
        return Succeeded ? next(Measurement!) : this;
    }

    /// <summary>Runs a calculation that may throw a validation failure, converting it into a failed result.</summary>
    public static MeasurementResult Catch(Func<MeasurementResult> calculation, string method)
    {
        if (calculation is null) throw new ArgumentNullException(nameof(calculation));
        try
        {
            return calculation();
        }
        catch (DomainValidationException exception)
        {
            return Fail(MeasurementFailure.CalculationFailed, $"{method} could not be completed: {exception.Message}");
        }
    }

    public override string ToString() => Succeeded ? Measurement!.ToString() : $"failed ({Failure}): {Reason}";
}
