using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace JJ.JewelCad.Infrastructure.Http;

public sealed class HttpDiagnosticsHandler : DelegatingHandler
{
    private readonly ILogger<HttpDiagnosticsHandler> _logger;

    public HttpDiagnosticsHandler(ILogger<HttpDiagnosticsHandler> logger) => _logger = logger;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var host = request.RequestUri?.Host ?? "unknown";
        var method = request.Method.Method;
        var correlationId = request.Headers.TryGetValues(CorrelationHttpHandler.CorrelationHeader, out var values)
            ? values.FirstOrDefault()
            : Activity.Current?.TraceId.ToString();

        try
        {
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation(
                "HTTP {Method} {Host} returned {StatusCode} in {ElapsedMilliseconds}ms (correlation {CorrelationId})",
                method, host, (int)response.StatusCode, Stopwatch.GetElapsedTime(started).TotalMilliseconds, correlationId);
            return response;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogDebug("HTTP {Method} {Host} canceled (correlation {CorrelationId})", method, host, correlationId);
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "HTTP {Method} {Host} failed after {ElapsedMilliseconds}ms (correlation {CorrelationId})",
                method, host, Stopwatch.GetElapsedTime(started).TotalMilliseconds, correlationId);
            throw;
        }
    }
}
