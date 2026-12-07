namespace JJ.JewelCad.Application.Abstractions;

public interface IEdgeFunctionClient
{
    public Task<TResponse> InvokeAsync<TRequest, TResponse>(string functionName, TRequest request, string idempotencyKey, CancellationToken cancellationToken);
}
