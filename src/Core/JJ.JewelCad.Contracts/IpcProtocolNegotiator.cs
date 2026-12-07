namespace JJ.JewelCad.Contracts;

/// <summary>Pure protocol-range negotiation shared by the desktop and Rhino adapters.</summary>
public static class IpcProtocolNegotiator
{
    public static IpcHelloResponse Negotiate(
        IpcHelloRequest request,
        int serverMajorVersion,
        int serverMinorVersion,
        string sessionId,
        string serverNonce,
        IReadOnlyList<string>? supportedCapabilities = null)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (serverMajorVersion < 1 || serverMinorVersion < 0) throw new ArgumentOutOfRangeException(nameof(serverMajorVersion));
        if ((sessionId is null || string.IsNullOrWhiteSpace(sessionId)) || string.IsNullOrWhiteSpace(serverNonce))
            throw new ArgumentException("A connection session and nonce are required.");

        if (!IpcFeatureCapabilities.Valid(supportedCapabilities)) throw new ArgumentException("Invalid server capability list.");
        var requestError = request.Validate();
        if (requestError is not null)
            return Failure(request, "ipc.hello.invalid", requestError);

        var range = request.SupportedProtocols;
        if (serverMajorVersion < range.MinimumMajorVersion || serverMajorVersion > range.MaximumMajorVersion ||
            serverMinorVersion < range.MinimumMinorVersion)
        {
            return Failure(request, "ipc.version.unsupported", "The desktop and Rhino plugin have no compatible IPC protocol version.");
        }

        var selectedMinor = Math.Min(serverMinorVersion, range.MaximumMinorVersion);
        return new IpcHelloResponse(
            request.RequestId,
            request.CorrelationId,
            true,
            sessionId,
            serverMajorVersion,
            selectedMinor,
            serverNonce,
            capabilities: request.RequestedCapabilities is null ? null :
                request.RequestedCapabilities.Where(f => supportedCapabilities?.Contains(f, StringComparer.Ordinal) == true).ToArray());
    }

    private static IpcHelloResponse Failure(IpcHelloRequest request, string code, string message) =>
        new(request.RequestId, request.CorrelationId, false, null, 0, 0, null, new ServiceError(code, message));
}
