namespace JJ.JewelCad.Application.Abstractions;

public interface IDatabaseAccess
{
    public Task<T?> GetAsync<T>(string resource, IReadOnlyDictionary<string, string> filters, CancellationToken cancellationToken);
    public Task<IReadOnlyList<T>> QueryAsync<T>(string resource, IReadOnlyDictionary<string, string> filters, int limit, CancellationToken cancellationToken);
    public Task<T> InsertAsync<T>(string resource, object value, string idempotencyKey, CancellationToken cancellationToken);
    public Task<T> UpsertAsync<T>(string resource, string conflictColumn, object value, string idempotencyKey, CancellationToken cancellationToken);
    public Task<T> UpdateAsync<T>(string resource, string resourceId, object value, string expectedRevision, CancellationToken cancellationToken);
}
