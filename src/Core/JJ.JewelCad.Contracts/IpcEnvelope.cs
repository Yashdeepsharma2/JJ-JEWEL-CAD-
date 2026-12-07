namespace JJ.JewelCad.Contracts;

/// <summary>Versioned, session-bound envelope for one typed request on a local IPC connection.</summary>
public sealed class IpcEnvelope<TPayload>
{
    public IpcEnvelope()
    {
    }

    public IpcEnvelope(string requestId, string correlationId, string operation, string documentRevision, DateTimeOffset deadline, TPayload payload)
        : this(CurrentMajorVersion, CurrentMinorVersion, requestId, correlationId, operation, documentRevision, deadline, "unbound", payload)
    {
    }

    public IpcEnvelope(int majorVersion, int minorVersion, string requestId, string correlationId, string operation, string documentRevision, DateTimeOffset deadline, TPayload payload)
        : this(majorVersion, minorVersion, requestId, correlationId, operation, documentRevision, deadline, "unbound", payload)
    {
    }

    public IpcEnvelope(
        int majorVersion,
        int minorVersion,
        string requestId,
        string correlationId,
        string operation,
        string documentRevision,
        DateTimeOffset deadline,
        string sessionId,
        TPayload payload)
    {
        if (majorVersion < 1 || minorVersion < 0) throw new ArgumentOutOfRangeException(nameof(majorVersion));
        MajorVersion = majorVersion;
        MinorVersion = minorVersion;
        RequestId = Require(requestId, nameof(requestId), 160);
        CorrelationId = Require(correlationId, nameof(correlationId), 160);
        Operation = Require(operation, nameof(operation), 100);
        DocumentRevision = Require(documentRevision, nameof(documentRevision), 160);
        SessionId = Require(sessionId, nameof(sessionId), 128);
        Deadline = deadline;
        Payload = payload;
    }

    public const int CurrentMajorVersion = 1;

    /// <summary>
    /// The highest protocol minor version this build speaks. Bumped per feature: 10 added the typed text operations,
    /// 11 added manufacturing validation.
    ///
    /// A client and a host negotiate the highest version both understand, so raising this is safe against an older host:
    /// the negotiation settles on the older number and the per-operation gates then refuse only the operations the older
    /// host genuinely cannot perform.
    /// </summary>
    public const int CurrentMinorVersion = 16;

    public int MajorVersion { get; set; }
    public int MinorVersion { get; set; }
    public string RequestId { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;
    public string DocumentRevision { get; set; } = string.Empty;
    public DateTimeOffset Deadline { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public TPayload Payload { get; set; } = default!;

    /// <summary>Re-check fields after JSON deserialization, which does not run the validating overload.</summary>
    public string? Validate()
    {
        if (MajorVersion < 1 || MinorVersion < 0) return "IPC protocol version is invalid.";
        if (!IsBounded(RequestId, 160) || !IsBounded(CorrelationId, 160) || !IsBounded(Operation, 100) ||
            !IsBounded(DocumentRevision, 160) || !IsBounded(SessionId, 128))
            return "IPC envelope contains an invalid bounded field.";
        if (Deadline == default) return "IPC request deadline is missing.";
        if (Payload is null) return "IPC request payload is missing.";
        return null;
    }

    private static string Require(string value, string parameter, int maximumLength)
    {
        if (!IsBounded(value, maximumLength)) throw new ArgumentException("Invalid IPC field.", parameter);
        return value;
    }

    private static bool IsBounded(string? value, int maximumLength) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= maximumLength && !value.Any(char.IsControl);
}
