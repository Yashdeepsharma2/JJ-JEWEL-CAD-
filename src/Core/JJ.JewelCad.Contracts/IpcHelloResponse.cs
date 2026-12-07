namespace JJ.JewelCad.Contracts;

/// <summary>Negotiated protocol version and connection-scoped identifier returned by Rhino.</summary>
public sealed class IpcHelloResponse
{
    public IpcHelloResponse(
        string requestId,
        string correlationId,
        bool succeeded,
        string? sessionId,
        int majorVersion,
        int minorVersion,
        string? serverNonce,
        ServiceError? error = null,
        IReadOnlyList<string>? capabilities = null)
    {
        Capabilities = capabilities is null ? null : Array.AsReadOnly(capabilities.ToArray());
        RequestId = requestId;
        CorrelationId = correlationId;
        Succeeded = succeeded;
        SessionId = sessionId;
        MajorVersion = majorVersion;
        MinorVersion = minorVersion;
        ServerNonce = serverNonce;
        Error = error;
    }

    public IReadOnlyList<string>? Capabilities { get; }
    public string RequestId { get; }
    public string CorrelationId { get; }
    public bool Succeeded { get; }
    public string? SessionId { get; }
    public int MajorVersion { get; }
    public int MinorVersion { get; }
    public string? ServerNonce { get; }
    public ServiceError? Error { get; }

    public string? Validate()
    {
        if (!IpcFeatureCapabilities.Valid(Capabilities) || (!Succeeded && Capabilities is not null)) return "Invalid hello capabilities.";
        if ((RequestId is null || string.IsNullOrWhiteSpace(RequestId)) || RequestId.Length > 160 || RequestId.Any(char.IsControl) ||
            (CorrelationId is null || string.IsNullOrWhiteSpace(CorrelationId)) || CorrelationId.Length > 160 || CorrelationId.Any(char.IsControl))
            return "The IPC hello response has invalid correlation fields.";
        if (Succeeded)
        {
            if (Error is not null || MajorVersion < 1 || MinorVersion < 0 ||
                (SessionId is null || string.IsNullOrWhiteSpace(SessionId)) || SessionId.Length > 128 || SessionId.Any(char.IsControl) ||
                (ServerNonce is null || string.IsNullOrWhiteSpace(ServerNonce)) || ServerNonce.Length > 128 || ServerNonce.Any(char.IsControl))
                return "The IPC hello response is internally inconsistent.";
            return null;
        }

        return Error is null || SessionId is not null || ServerNonce is not null
            ? "The failed IPC hello response is internally inconsistent."
            : null;
    }
}
