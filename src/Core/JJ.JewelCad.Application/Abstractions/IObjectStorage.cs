namespace JJ.JewelCad.Application.Abstractions;

public interface IObjectStorage
{
    public Task UploadAsync(string bucket, string objectPath, Stream content, string contentType, bool overwrite, CancellationToken cancellationToken);
    public Task<Stream> DownloadAsync(string bucket, string objectPath, long maximumBytes, CancellationToken cancellationToken);
    public Task DeleteAsync(string bucket, string objectPath, CancellationToken cancellationToken);
}
