using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Contracts;
using Microsoft.Extensions.Logging;

namespace JJ.JewelCad.RhinoPlugin;

internal sealed class RhinoIpcServer : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        MaxDepth = 32,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private readonly RhinoPluginOptions _options;
    private readonly RhinoIpcDispatcher _dispatcher;
    private readonly ILogger<RhinoIpcServer> _logger;
    private readonly CancellationTokenSource _shutdown = new();
    private Task? _listener;
    private int _started;

    public RhinoIpcServer(RhinoPluginOptions options, RhinoIpcDispatcher dispatcher, ILogger<RhinoIpcServer> logger)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        ValidateOptions(_options);
    }

    public bool IsRunning => Volatile.Read(ref _started) == 1 && !_shutdown.IsCancellationRequested;
    public string PipeName => _options.PipeName;

    public void Start()
    {
        if (_shutdown.IsCancellationRequested) throw new InvalidOperationException("A stopped Rhino IPC listener cannot be restarted.");
        if (Interlocked.Exchange(ref _started, 1) != 0) return;
        _listener = Task.Run(ListenAsync);
    }

    public async Task StopAsync(TimeSpan maximumWait)
    {
        if (Interlocked.Exchange(ref _started, 0) == 0) return;
        _shutdown.Cancel();
        if (_listener is null) return;
        try { await _listener.WaitAsync(maximumWait).ConfigureAwait(false); }
        catch (TimeoutException) { _logger.LogWarning(new EventId(2201, "ListenerStopTimeout"), "Rhino IPC listener did not stop within the shutdown budget."); }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested) { }
    }

    public void Dispose()
    {
        if (!_shutdown.IsCancellationRequested) _shutdown.Cancel();
        _shutdown.Dispose();
    }

    private async Task ListenAsync()
    {
        while (!_shutdown.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(
                    _options.PipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_shutdown.Token).ConfigureAwait(false);
                _logger.LogInformation(new EventId(2200, "PipeClientConnected"), "A current-user Rhino IPC client connected.");
                await HandleClientAsync(pipe, _shutdown.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
            {
                break;
            }
            catch (IOException exception)
            {
                _logger.LogWarning(new EventId(2202, "PipeIoFailure"), exception, "A bounded Rhino IPC pipe operation failed.");
                if (!await DelayBeforeRetryAsync().ConfigureAwait(false)) break;
            }
            catch (Exception exception)
            {
                _logger.LogError(new EventId(2203, "ListenerFailure"), exception, "Rhino IPC listener recovered from an unexpected failure.");
                if (!await DelayBeforeRetryAsync().ConfigureAwait(false)) break;
            }
        }
    }

    private async Task<bool> DelayBeforeRetryAsync()
    {
        try
        {
            await Task.Delay(150, _shutdown.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
            return false;
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken shutdownToken)
    {
        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(shutdownToken);
        requestTimeout.CancelAfter(TimeSpan.FromSeconds(RhinoPluginOptions.RequestTimeoutSeconds));
        var cancellationToken = requestTimeout.Token;
        try
        {
            var hello = await ReadFrameAsync<IpcHelloRequest>(pipe, cancellationToken).ConfigureAwait(false);
            if (hello is null || hello.Validate() is not null)
            {
                _logger.LogWarning(new EventId(2210, "InvalidHello"), "A malformed IPC hello was dropped.");
                return;
            }

            var sessionId = Guid.NewGuid().ToString("N");
            var serverNonce = CreateNonce();
            var helloResponse = IpcProtocolNegotiator.Negotiate(
                hello,
                IpcEnvelope<RhinoToolRequest>.CurrentMajorVersion,
                IpcEnvelope<RhinoToolRequest>.CurrentMinorVersion,
                sessionId,
                serverNonce,
                new[] { IpcFeatureCapabilities.ExplicitChannelCount });
            var helloValidation = helloResponse.Validate();
            if (helloValidation is not null)
            {
                _logger.LogError(new EventId(2211, "InvalidNegotiationResult"), "The IPC version negotiator produced an invalid response.");
                return;
            }

            await WriteFrameAsync(pipe, helloResponse, cancellationToken).ConfigureAwait(false);
            if (!helloResponse.Succeeded)
            {
                _logger.LogWarning(new EventId(2212, "ProtocolNegotiationRejected"), "The IPC client and Rhino plugin have no compatible protocol version.");
                return;
            }

            var request = await ReadFrameAsync<IpcEnvelope<RhinoToolRequest>>(pipe, cancellationToken).ConfigureAwait(false);
            if (request is null)
            {
                _logger.LogWarning(new EventId(2213, "MissingRequestFrame"), "A negotiated IPC session ended before sending a request.");
                return;
            }

            var requestValidation = request.Validate();
            if (requestValidation is not null ||
                !string.Equals(request.SessionId, helloResponse.SessionId, StringComparison.Ordinal) ||
                request.MajorVersion != helloResponse.MajorVersion || request.MinorVersion != helloResponse.MinorVersion)
            {
                _logger.LogWarning(new EventId(2214, "SessionBindingRejected"), "An IPC request failed session or version binding checks.");
                return;
            }

            if (IpcFeatureCapabilities.RequiresExplicitChannelCount(request.Operation, request.Payload) &&
                !IpcFeatureCapabilities.SupportsExplicitChannelCount(helloResponse))
            {
                var refused = new IpcResponse<RhinoToolResponse>(request.MajorVersion, request.MinorVersion,
                    request.RequestId, request.CorrelationId, false,
                    error: new ServiceError("setting.channel.capability_unverified", "Explicit channel counts were not negotiated for this connection. No geometry operation dispatched."),
                    sessionId: helloResponse.SessionId);
                await WriteFrameAsync(pipe, refused, cancellationToken).ConfigureAwait(false);
                return;
            }
            var response = await _dispatcher.DispatchAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.Validate() is not null || !string.Equals(response.SessionId, helloResponse.SessionId, StringComparison.Ordinal))
            {
                _logger.LogError(new EventId(2215, "InvalidResponse"), "Rhino produced an invalid IPC response; the frame was not written.");
                return;
            }

            await WriteFrameAsync(pipe, response, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation(new EventId(2216, "PipeRequestCanceled"), "A disconnected or expired Rhino IPC request was canceled.");
        }
        catch (JsonException)
        {
            _logger.LogWarning(new EventId(2217, "MalformedJsonFrame"), "A malformed JSON frame was dropped without logging its payload.");
        }
        catch (InvalidDataException exception)
        {
            _logger.LogWarning(new EventId(2218, "InvalidFrameLength"), exception, "An invalid IPC frame was dropped.");
        }
        catch (EndOfStreamException)
        {
            _logger.LogInformation(new EventId(2219, "PipeDisconnected"), "The IPC peer disconnected during a frame.");
        }
        catch (IOException exception)
        {
            _logger.LogInformation(new EventId(2220, "PipeDisconnected"), exception, "The IPC peer disconnected during a request.");
        }
    }

    private async Task<TMessage?> ReadFrameAsync<TMessage>(Stream stream, CancellationToken cancellationToken)
    {
        var prefix = new byte[IpcFrameCodec.LengthPrefixBytes];
        await stream.ReadExactlyAsync(prefix, cancellationToken).ConfigureAwait(false);
        var messageLength = IpcFrameCodec.ReadLengthPrefix(prefix, _options.MaximumMessageSizeBytes);
        CryptographicOperations.ZeroMemory(prefix);

        var bytes = new byte[messageLength];
        try
        {
            await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
            JJ.JewelCad.Ipc.IpcJsonFrameValidator.Validate(bytes);
            return JsonSerializer.Deserialize<TMessage>(bytes, JsonOptions);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private async Task WriteFrameAsync<TMessage>(Stream stream, TMessage message, CancellationToken cancellationToken)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
        var prefix = Array.Empty<byte>();
        try
        {
            if (bytes.Length is < 1 || bytes.Length > _options.MaximumMessageSizeBytes)
                throw new InvalidDataException("IPC response exceeded the configured frame limit.");
            prefix = IpcFrameCodec.CreateLengthPrefix(bytes.Length);
            await stream.WriteAsync(prefix, cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            if (prefix.Length > 0) CryptographicOperations.ZeroMemory(prefix);
        }
    }

    private static string CreateNonce()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        try { return Convert.ToBase64String(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static void ValidateOptions(RhinoPluginOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.PipeName) || options.PipeName.Length > 100 ||
            options.PipeName.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '-' or '_')))
            throw new ArgumentException("Rhino IPC pipe name is invalid.", nameof(options));
        if (options.MaximumMessageSizeBytes is < 1024 or > 1_048_576)
            throw new ArgumentOutOfRangeException(nameof(options), "Rhino IPC message size must be between 1 KiB and 1 MiB.");
    }
}
