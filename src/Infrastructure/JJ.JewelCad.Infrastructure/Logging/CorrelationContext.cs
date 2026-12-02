using System.Diagnostics;

namespace JJ.JewelCad.Infrastructure.Logging;

public static class CorrelationContext
{
    private static readonly AsyncLocal<string?> CurrentId = new();
    public static string Current => CurrentId.Value ?? Activity.Current?.TraceId.ToString() ?? string.Empty;

    public static IDisposable Begin(string? correlationId = null)
    {
        var prior = CurrentId.Value;
        CurrentId.Value = string.IsNullOrWhiteSpace(correlationId) ? Guid.NewGuid().ToString("N") : correlationId.Trim();
        return new Scope(prior);
    }

    private sealed class Scope : IDisposable
    {
        private readonly string? _prior;
        private bool _disposed;
        public Scope(string? prior) => _prior = prior;
        public void Dispose()
        {
            if (_disposed) return;
            CurrentId.Value = _prior;
            _disposed = true;
        }
    }
}
