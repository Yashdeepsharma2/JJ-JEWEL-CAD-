namespace JJ.JewelCad.Contracts;

public sealed class IpcResponse<TPayload>
{
    public IpcResponse()
    {
    }

    public IpcResponse(string requestId, string correlationId, bool succeeded, TPayload? payload = default, ServiceError? error = null, string? sessionId = null)
        : this(IpcEnvelope<TPayload>.CurrentMajorVersion, IpcEnvelope<TPayload>.CurrentMinorVersion, requestId, correlationId, succeeded, payload, error, sessionId)
    {
    }

    public IpcResponse(
        int majorVersion,
        int minorVersion,
        string requestId,
        string correlationId,
        bool succeeded,
        TPayload? payload = default,
        ServiceError? error = null,
        string? sessionId = null)
    {
        if (majorVersion < 1 || minorVersion < 0) throw new ArgumentOutOfRangeException(nameof(majorVersion));
        if ((requestId is null || string.IsNullOrWhiteSpace(requestId))) throw new ArgumentException("Request ID is required.", nameof(requestId));
        if ((correlationId is null || string.IsNullOrWhiteSpace(correlationId))) throw new ArgumentException("Correlation ID is required.", nameof(correlationId));
        if (succeeded == (error is not null)) throw new ArgumentException("Exactly one success payload or error must be provided.");
        if (succeeded && payload is null) throw new ArgumentException("A successful response must contain a payload.", nameof(payload));
        if (!succeeded && payload is not null) throw new ArgumentException("A failed response cannot contain a payload.", nameof(payload));

        MajorVersion = majorVersion;
        MinorVersion = minorVersion;
        RequestId = requestId;
        CorrelationId = correlationId;
        Succeeded = succeeded;
        Payload = payload;
        Error = error;
        SessionId = (sessionId is null || string.IsNullOrWhiteSpace(sessionId)) ? "unbound" : sessionId;
    }

    public int MajorVersion { get; set; }
    public int MinorVersion { get; set; }
    public string RequestId { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public bool Succeeded { get; set; }
    public TPayload? Payload { get; set; }
    public ServiceError? Error { get; set; }
    public string SessionId { get; set; } = string.Empty;

    public string? Validate()
    {
        if (MajorVersion < 1 || MinorVersion < 0) return "IPC response protocol version is invalid.";
        if ((RequestId is null || string.IsNullOrWhiteSpace(RequestId)) || RequestId.Length > 160 || RequestId.Any(char.IsControl) ||
            (CorrelationId is null || string.IsNullOrWhiteSpace(CorrelationId)) || CorrelationId.Length > 160 || CorrelationId.Any(char.IsControl) ||
            (SessionId is null || string.IsNullOrWhiteSpace(SessionId)) || SessionId.Length > 128 || SessionId.Any(char.IsControl))
            return "IPC response contains an invalid correlation field.";
        if (Succeeded == (Error is not null)) return "IPC response must contain either a success payload or an error.";
        if (Succeeded && Payload is null) return "Successful IPC response payload is missing.";
        if (!Succeeded && Payload is not null) return "Failed IPC response must not contain a payload.";
        if (Error is not null && Error.Validate() is not null) return "IPC error details are invalid.";
        return null;
    }
}
