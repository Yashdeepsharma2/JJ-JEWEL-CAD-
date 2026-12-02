using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using JJ.JewelCad.Infrastructure.Configuration;

namespace JJ.JewelCad.Infrastructure.Http;

public sealed class SafeRetryHandler : DelegatingHandler
{
    private const int MaximumBufferedRetryBodyBytes = 1_048_576;
    private readonly HttpPipelineOptions _options;
    private readonly ILogger<SafeRetryHandler> _logger;

    public SafeRetryHandler(IOptions<HttpPipelineOptions> options, ILogger<SafeRetryHandler> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (_options.MaximumRetries == 0 || !IsRetrySafe(request))
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }

        var snapshot = await TryCreateSnapshotAsync(request, cancellationToken).ConfigureAwait(false);
        if (snapshot is null)
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }

        for (var attempt = 0; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            HttpResponseMessage? response = null;
            try
            {
                using var replay = snapshot.CreateRequest();
                response = await base.SendAsync(replay, cancellationToken).ConfigureAwait(false);
                if (!IsTransient(response.StatusCode) || attempt >= _options.MaximumRetries)
                {
                    return response;
                }

                var delay = GetDelay(response, attempt);
                response.Dispose();
                _logger.LogInformation("Retrying safe HTTP request after status {StatusCode}; attempt {Attempt}", (int)response.StatusCode, attempt + 1);
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException) when (attempt < _options.MaximumRetries && !cancellationToken.IsCancellationRequested)
            {
                var delay = GetDelay(null, attempt);
                _logger.LogInformation("Retrying safe HTTP request after transport failure; attempt {Attempt}", attempt + 1);
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static bool IsRetrySafe(HttpRequestMessage request)
    {
        if (request.Method == HttpMethod.Get || request.Method == HttpMethod.Head || request.Method == HttpMethod.Options ||
            request.Method == HttpMethod.Put || request.Method == HttpMethod.Delete)
        {
            return true;
        }

        return (request.Method == HttpMethod.Post || request.Method.Method.Equals("PATCH", StringComparison.OrdinalIgnoreCase)) &&
               request.Headers.Contains("Idempotency-Key");
    }

    private static bool IsTransient(System.Net.HttpStatusCode statusCode) =>
        statusCode == System.Net.HttpStatusCode.RequestTimeout || (int)statusCode == 429 ||
        statusCode == System.Net.HttpStatusCode.InternalServerError ||
        statusCode == System.Net.HttpStatusCode.BadGateway ||
        statusCode == System.Net.HttpStatusCode.ServiceUnavailable ||
        statusCode == System.Net.HttpStatusCode.GatewayTimeout;

    private TimeSpan GetDelay(HttpResponseMessage? response, int attempt)
    {
        var maximum = TimeSpan.FromSeconds(_options.MaximumBackoffSeconds);
        var requested = response?.Headers.RetryAfter?.Delta;
        if (response?.Headers.RetryAfter?.Date is DateTimeOffset retryDate)
        {
            requested = retryDate - DateTimeOffset.UtcNow;
        }

        if (requested is TimeSpan serverDelay && serverDelay > TimeSpan.Zero)
        {
            return serverDelay > maximum ? maximum : serverDelay;
        }

        var backoffMs = Math.Min(
            _options.InitialBackoffMilliseconds * Math.Pow(2, Math.Min(attempt, 8)),
            maximum.TotalMilliseconds);
        var jitter = Random.Shared.NextDouble() * Math.Min(backoffMs * 0.25, 500);
        return TimeSpan.FromMilliseconds(Math.Min(backoffMs + jitter, maximum.TotalMilliseconds));
    }

    private static async Task<RequestSnapshot?> TryCreateSnapshotAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        byte[]? body = null;
        var contentHeaders = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        if (request.Content is not null)
        {
            if (request.Content.Headers.ContentLength is not long contentLength || contentLength > MaximumBufferedRetryBodyBytes)
            {
                return null;
            }

            body = await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            if (body.Length > MaximumBufferedRetryBodyBytes) return null;
            foreach (var header in request.Content.Headers)
            {
                contentHeaders[header.Key] = header.Value.ToArray();
            }
        }

        return new RequestSnapshot(request.Method, request.RequestUri, request.Version, request.VersionPolicy,
            request.Headers.ToDictionary(x => x.Key, x => x.Value.ToArray(), StringComparer.OrdinalIgnoreCase), body, contentHeaders);
    }

    private sealed record RequestSnapshot(
        HttpMethod Method,
        Uri? Uri,
        Version Version,
        HttpVersionPolicy VersionPolicy,
        Dictionary<string, string[]> Headers,
        byte[]? Body,
        Dictionary<string, string[]> ContentHeaders)
    {
        public HttpRequestMessage CreateRequest()
        {
            var request = new HttpRequestMessage(Method, Uri) { Version = Version, VersionPolicy = VersionPolicy };
            foreach (var header in Headers) request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            if (Body is not null)
            {
                request.Content = new ByteArrayContent(Body);
                foreach (var header in ContentHeaders) request.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            return request;
        }
    }
}
