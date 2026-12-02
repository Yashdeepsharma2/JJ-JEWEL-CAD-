namespace JJ.JewelCad.Application.Abstractions;

public interface IFileExchangeService
{
    Task<byte[]> ImportAsync(string path, long maximumBytes, CancellationToken cancellationToken);
    Task ExportAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);
}
