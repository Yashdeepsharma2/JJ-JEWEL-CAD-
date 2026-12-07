namespace JJ.JewelCad.Domain;

public sealed class DomainValidationException : ArgumentException
{
    /// <summary>
    /// A validation failure with no single offending parameter — for example "the swept band is not a closed
    /// manifold", which is a property of the whole generated solid rather than of one input. This overload exists
    /// because roughly a dozen generators legitimately fail that way; without it they would have to pass a
    /// misleading parameter name to satisfy the compiler.
    /// </summary>
    public DomainValidationException(string message)
        : base(message)
    {
    }

    public DomainValidationException(string message, string parameterName)
        : base(message, parameterName)
    {
    }
}

/// <summary>Shared domain input validation for domain construction and application boundaries.</summary>
public static class Guard
{
    public static string Required(string? value, string parameterName, int maximumLength = 256)
    {
        if (value is null || string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException("A value is required.", parameterName);
        }

        var normalized = value.Trim();
        if (normalized.Length > maximumLength)
        {
            throw new DomainValidationException($"The value cannot exceed {maximumLength} characters.", parameterName);
        }

        return normalized;
    }

    /// <summary>
    /// Accepts only a 32-hex or GUID identifier. Component identity must survive regeneration, so free-form text is
    /// rejected at the boundary rather than being silently coerced into something that cannot be matched later.
    /// </summary>
    public static string StableId(string value, string parameterName)
    {
        var normalized = Required(value, parameterName, 80);
        var candidate = normalized.Replace("-", string.Empty);
        if (candidate.Length != 32 || !candidate.All(Uri.IsHexDigit))
        {
            throw new DomainValidationException(
                "The identifier must be a 32-hex or GUID identifier.", parameterName);
        }

        return normalized;
    }

    /// <summary>True for any real number (replaces double.IsFinite, which is not available on netstandard2.0).</summary>
    public static bool IsFiniteValue(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    public static double PositiveFinite(double value, string parameterName)
    {
        if (!IsFiniteValue(value) || value <= 0)
        {
            throw new DomainValidationException("The value must be finite and greater than zero.", parameterName);
        }

        return value;
    }
}
