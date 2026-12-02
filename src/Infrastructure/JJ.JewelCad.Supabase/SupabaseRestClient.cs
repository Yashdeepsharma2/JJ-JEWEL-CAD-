using System.Net.Http.Headers;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Infrastructure.Http;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Supabase;

public sealed class SupabaseRestClient
{
    private readonly HttpJsonClientFactory _factory;
    private readonly SupabaseOptions _options;
    private readonly IUserAccessTokenProvider _tokenProvider;

    public SupabaseRestClient(HttpJsonClientFactory factory, IOptions<SupabaseOptions> options, IUserAccessTokenProvider tokenProvider)
    {
        _factory = factory;
        _options = options.Value;
        _tokenProvider = tokenProvider;
    }

    public async Task<HttpRequestMessage> CreateAuthorizedRequestAsync(HttpMethod method, string path, CancellationToken cancellationToken)
    {
        if (!_options.IsConfigured) throw new InvalidOperationException("Supabase is not configured.");
        var uri = new Uri(new Uri(_options.ProjectUrl!.TrimEnd('/') + "/"), path.TrimStart('/'));
        var request = new HttpRequestMessage(method, uri);
        request.Headers.TryAddWithoutValidation("apikey", _options.PublicKey);
        var token = await _tokenProvider.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    public HttpJsonClient CreateHttpJsonClient() => _factory.Create("JewelCad.Supabase");
    public HttpClient CreateHttpClient() => _factory.CreateHttpClient("JewelCad.Supabase");
}
