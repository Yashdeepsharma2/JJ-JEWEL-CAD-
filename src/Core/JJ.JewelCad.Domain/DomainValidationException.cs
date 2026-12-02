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

    public static double PositiveFinite(double value, string parameterName)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0)
        {
            throw new DomainValidationException("The value must be finite and greater than zero.", parameterName);
        }

        return value;
    }
}
