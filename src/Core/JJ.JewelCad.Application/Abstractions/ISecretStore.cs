namespace JJ.JewelCad.Application.Abstractions;

public interface ISecretStore
{
    public Task SaveAsync(string key, ReadOnlyMemory<byte> secret, CancellationToken cancellationToken);
    public Task<byte[]?> ReadAsync(string key, CancellationToken cancellationToken);
    public Task DeleteAsync(string key, CancellationToken cancellationToken);
}
