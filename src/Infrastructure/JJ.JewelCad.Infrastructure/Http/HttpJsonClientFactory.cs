using Microsoft.Extensions.DependencyInjection;

namespace JJ.JewelCad.Infrastructure.Http;

public sealed class HttpJsonClientFactory
{
    private readonly IHttpClientFactory _factory;

    public HttpJsonClientFactory(IHttpClientFactory factory) =>
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));

    public HttpJsonClient Create(string clientName) => new(CreateHttpClient(clientName));

    public HttpClient CreateHttpClient(string clientName)
    {
        if (string.IsNullOrWhiteSpace(clientName)) throw new ArgumentException("HTTP client name is required.", nameof(clientName));
        return _factory.CreateClient(clientName);
    }
}
