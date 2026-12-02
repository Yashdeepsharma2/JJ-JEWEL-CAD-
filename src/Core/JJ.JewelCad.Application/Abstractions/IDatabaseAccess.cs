namespace JJ.JewelCad.Application.Abstractions;

public interface IDatabaseAccess
{
    Task<T?> GetAsync<T>(string resource, IReadOnlyDictionary<string, string> filters, CancellationToken cancellationToken);
    Task<IReadOnlyList<T>> QueryAsync<T>(string resource, IReadOnlyDictionary<string, string> filters, int limit, CancellationToken cancellationToken);
    Task<T> InsertAsync<T>(string resource, object value, string idempotencyKey, CancellationToken cancellationToken);
    Task<T> UpsertAsync<T>(string resource, string conflictColumn, object value, string idempotencyKey, CancellationToken cancellationToken);
    Task<T> UpdateAsync<T>(string resource, string resourceId, object value, string expectedRevision, CancellationToken cancellationToken);
}
