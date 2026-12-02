namespace JJ.JewelCad.Application.Abstractions;

public interface IObjectStorage
{
    Task UploadAsync(string bucket, string objectPath, Stream content, string contentType, bool overwrite, CancellationToken cancellationToken);
    Task<Stream> DownloadAsync(string bucket, string objectPath, long maximumBytes, CancellationToken cancellationToken);
    Task DeleteAsync(string bucket, string objectPath, CancellationToken cancellationToken);
}
