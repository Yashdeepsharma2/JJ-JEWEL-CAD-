namespace JJ.JewelCad.Application.Abstractions;

public interface IFileExchangeService
{
    public Task<byte[]> ImportAsync(string path, long maximumBytes, CancellationToken cancellationToken);
    public Task ExportAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);
}
