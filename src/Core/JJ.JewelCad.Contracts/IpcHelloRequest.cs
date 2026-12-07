namespace JJ.JewelCad.Contracts;

/// <summary>The first frame on every desktop-to-Rhino pipe connection.</summary>
public sealed class IpcHelloRequest
{
    public IpcHelloRequest(string requestId, string correlationId, string clientNonce, IpcProtocolVersionRange supportedProtocols, IReadOnlyList<string>? requestedCapabilities = null)
    {
        if (!IpcFeatureCapabilities.Valid(requestedCapabilities)) throw new ArgumentException("Invalid requested capability list.");
        RequestedCapabilities = requestedCapabilities is null ? null : Array.AsReadOnly(requestedCapabilities.ToArray());
        RequestId = Require(requestId, nameof(requestId), 160);
        CorrelationId = Require(correlationId, nameof(correlationId), 160);
        ClientNonce = Require(clientNonce, nameof(clientNonce), 128);
        SupportedProtocols = supportedProtocols ?? throw new ArgumentNullException(nameof(supportedProtocols));
    }

    public IReadOnlyList<string>? RequestedCapabilities { get; }
    public string RequestId { get; }
    public string CorrelationId { get; }
    public string ClientNonce { get; }
    public IpcProtocolVersionRange SupportedProtocols { get; }

    public string? Validate()
    {
        if (!IpcFeatureCapabilities.Valid(RequestedCapabilities)) return "Invalid requested capability list.";
        if (!IsBounded(RequestId, 160) || !IsBounded(CorrelationId, 160) || !IsBounded(ClientNonce, 128))
            return "The IPC hello contains an invalid bounded field.";
        if (SupportedProtocols is null) return "The IPC hello omitted supported protocol versions.";
        if (SupportedProtocols.MinimumMajorVersion < 1 || SupportedProtocols.MaximumMajorVersion < SupportedProtocols.MinimumMajorVersion ||
            SupportedProtocols.MinimumMinorVersion < 0 || SupportedProtocols.MaximumMinorVersion < SupportedProtocols.MinimumMinorVersion)
            return "The IPC hello protocol range is invalid.";
        return null;
    }

    private static string Require(string value, string parameter, int maximumLength)
    {
        if (!IsBounded(value, maximumLength)) throw new ArgumentException("Invalid IPC hello field.", parameter);
        return value;
    }

    private static bool IsBounded(string? value, int maximumLength) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= maximumLength && !value.Any(char.IsControl);
}
