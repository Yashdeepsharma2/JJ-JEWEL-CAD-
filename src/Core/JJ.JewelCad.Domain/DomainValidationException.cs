namespace JJ.JewelCad.Domain;

public sealed class DomainValidationException : ArgumentException
{
    public DomainValidationException(string message, string parameterName)
        : base(message, parameterName)
    {
    }
}

internal static class Guard
{
    public static string Required(string value, string parameterName, int maximumLength = 256)
    {
        if (string.IsNullOrWhiteSpace(value))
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
