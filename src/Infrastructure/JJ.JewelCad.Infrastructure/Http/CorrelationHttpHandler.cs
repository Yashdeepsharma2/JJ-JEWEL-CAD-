using System.Diagnostics;

namespace JJ.JewelCad.Infrastructure.Http;

public sealed class CorrelationHttpHandler : DelegatingHandler
{
    public const string CorrelationHeader = "X-Correlation-ID";

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!request.Headers.Contains(CorrelationHeader))
        {
            var id = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
            request.Headers.TryAddWithoutValidation(CorrelationHeader, id);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
