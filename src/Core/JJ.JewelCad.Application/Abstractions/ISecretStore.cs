namespace JJ.JewelCad.Application.Abstractions;

public interface ISecretStore
{
    Task SaveAsync(string key, ReadOnlyMemory<byte> secret, CancellationToken cancellationToken);
    Task<byte[]?> ReadAsync(string key, CancellationToken cancellationToken);
    Task DeleteAsync(string key, CancellationToken cancellationToken);
}
