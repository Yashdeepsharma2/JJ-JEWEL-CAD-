namespace JJ.JewelCad.Domain.Packaging;

public enum TrackingRecordKind { Product, Inventory, Order, Package, Dispatch, ProductDocument }

/// <summary>Opaque internal lookup identifier, never a URL, credential or registered GS1 retail identifier.</summary>
public sealed class InternalTrackingCode
{
    public InternalTrackingCode(TrackingRecordKind kind, Guid id)
    {
        if (id == Guid.Empty || !Enum.IsDefined(typeof(TrackingRecordKind), kind))
            throw new DomainValidationException("Valid internal record kind and identity are required.");
        Kind = kind; Id = id;
    }
    public TrackingRecordKind Kind { get; }
    public Guid Id { get; }
    public string Payload => "JJ1:" + Kind.ToString().ToUpperInvariant() + ":" + Id.ToString("N").ToUpperInvariant();

    /// <summary>Strict parsing only. Caller must authenticate and authorize lookup; never open scanned input as a URL.</summary>
    public static bool TryParse(string? value, out InternalTrackingCode? code)
    {
        code = null;
        if (value is null || value.Length > 64) return false;
        var parts = value.Split(':');
        if (parts.Length != 3 || parts[0] != "JJ1" || parts[2].Length != 32 ||
            !Guid.TryParseExact(parts[2], "N", out var id) || id == Guid.Empty) return false;
        foreach (TrackingRecordKind kind in Enum.GetValues(typeof(TrackingRecordKind)))
        {
            if (parts[1] != kind.ToString().ToUpperInvariant()) continue;
            var candidate = new InternalTrackingCode(kind, id);
            if (candidate.Payload != value) return false;
            code = candidate; return true;
        }
        return false;
    }
}

public static class RetailBarcodeValidation
{
    /// <summary>Checksum syntax only. A valid check digit does NOT establish GS1 assignment or permission to use a code.</summary>
    public static bool HasValidCheckDigit(string? digits)
    {
        if (digits is null || (digits.Length != 12 && digits.Length != 13) || digits.Any(c => c < '0' || c > '9')) return false;
        var sum = 0;
        var weight = 3;
        for (var i = digits.Length - 2; i >= 0; --i)
        {
            sum += (digits[i] - '0') * weight;
            weight = weight == 3 ? 1 : 3;
        }
        return (10 - sum % 10) % 10 == digits[digits.Length - 1] - '0';
    }
}
