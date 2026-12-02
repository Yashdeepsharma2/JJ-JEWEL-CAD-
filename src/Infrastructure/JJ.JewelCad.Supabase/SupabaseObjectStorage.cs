using System.Net.Http.Headers;
using JJ.JewelCad.Application.Abstractions;

namespace JJ.JewelCad.Supabase;

public sealed class SupabaseObjectStorage : IObjectStorage
{
    private readonly SupabaseRestClient _client;
    private const int BufferSize = 81920;

    public SupabaseObjectStorage(SupabaseRestClient client) => _client = client;

    public async Task UploadAsync(string bucket, string objectPath, Stream content, string contentType, bool overwrite, CancellationToken cancellationToken)
    {
        ValidatePath(bucket, objectPath);
        if (content is null || !content.CanRead) throw new ArgumentException("Readable content stream is required.", nameof(content));
        if (!MediaTypeHeaderValue.TryParse(contentType, out var mediaType)) throw new ArgumentException("Content type is invalid.", nameof(contentType));
        using var request = await _client.CreateAuthorizedRequestAsync(HttpMethod.Post, BuildObjectPath(bucket, objectPath), cancellationToken).ConfigureAwait(false);
        request.Headers.TryAddWithoutValidation("x-upsert", overwrite ? "true" : "false");
        request.Content = new StreamContent(content, BufferSize);
        request.Content.Headers.ContentType = mediaType;
        using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    public async Task<Stream> DownloadAsync(string bucket, string objectPath, long maximumBytes, CancellationToken cancellationToken)
    {
        ValidatePath(bucket, objectPath);
        if (maximumBytes is < 1 or > 250L * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        using var request = await _client.CreateAuthorizedRequestAsync(HttpMethod.Get, BuildObjectPath(bucket, objectPath), cancellationToken).ConfigureAwait(false);
        using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long size && size > maximumBytes) throw new InvalidDataException("Storage object exceeds the configured download limit.");
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var result = new MemoryStream();
        var buffer = new byte[BufferSize];
        int read;
        while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (result.Length + read > maximumBytes) throw new InvalidDataException("Storage object exceeded the configured download limit while streaming.");
            await result.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        result.Position = 0;
        return result;
    }

    public async Task DeleteAsync(string bucket, string objectPath, CancellationToken cancellationToken)
    {
        ValidatePath(bucket, objectPath);
        using var request = await _client.CreateAuthorizedRequestAsync(HttpMethod.Delete, BuildObjectPath(bucket, objectPath), cancellationToken).ConfigureAwait(false);
        using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // Binary storage requests bypass JSON deserialization but share the named factory pipeline.
        using var client = _client.CreateHttpJsonClient();
        return await client.SendRawAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
    }

    private static string BuildObjectPath(string bucket, string objectPath) =>
        "storage/v1/object/" + Uri.EscapeDataString(bucket) + "/" + string.Join("/", objectPath.Split('/').Select(Uri.EscapeDataString));

    private static void ValidatePath(string bucket, string objectPath)
    {
        if (string.IsNullOrWhiteSpace(bucket) || bucket.Length > 120 || bucket.Contains('/')) throw new ArgumentException("Bucket name is invalid.", nameof(bucket));
        if (string.IsNullOrWhiteSpace(objectPath) || objectPath.StartsWith('/') || objectPath.Contains('\\') || objectPath.Split('/').Any(part => part is "" or "." or ".."))
        {
            throw new ArgumentException("Storage object path is invalid.", nameof(objectPath));
        }
    }
}
