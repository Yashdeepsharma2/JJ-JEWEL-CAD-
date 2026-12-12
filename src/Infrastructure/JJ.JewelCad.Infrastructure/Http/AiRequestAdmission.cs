using System.Security.Cryptography;
using System.Text;

namespace JJ.JewelCad.Infrastructure.Http;

public sealed record AiSessionUsage(long Admitted, long Completed, long FailedOrCanceled, int Pending, int Active)
{
    public string Notice => "Process-local request counts only. Tokens, cost, account quota and project budgets are unknown; cancellation does not prove no provider charge.";
}

/// <summary>Bounded process-local admission; exact pending duplicates refuse, never replayed or coalesced across users.</summary>
public sealed class AiRequestAdmission
{
    public static AiRequestAdmission Shared { get; } = new();
    private readonly object _sync = new();
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _slots = new(2, 2);
    private long _admitted, _completed, _failed;
    private int _active;
    public AiSessionUsage Snapshot() { lock (_sync) return new(_admitted, _completed, _failed, _pending.Count, _active); }

    public async Task<Lease> AcquireAsync(string identity, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(identity) || identity.Length > 128) throw new ArgumentException("Bounded request fingerprint required.");
        token.ThrowIfCancellationRequested();
        lock (_sync)
        {
            if (_pending.Count >= 10 || !_pending.Add(identity)) throw new InvalidOperationException("AI request queue full or exact request already pending; no extra request sent.");
        }
        try { await _slots.WaitAsync(token).ConfigureAwait(false); }
        catch { lock (_sync) _pending.Remove(identity); throw; }
        lock (_sync) { _active++; _admitted++; }
        return new Lease(this, identity);
    }
    public static async Task<string> FingerprintAsync(HttpRequestMessage request, string provider, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(provider + "\n" + request.Method + "\n" + request.RequestUri));
        if (request.Content is not null)
        {
            // Requests are application-created buffered JSON; bound before buffering here as defence in depth.
            await request.Content.LoadIntoBufferAsync(24 * 1024 * 1024).WaitAsync(token).ConfigureAwait(false);
            var bytes = await request.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
            try { hash.AppendData(bytes); } finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    public sealed class Lease : IDisposable
    {
        private AiRequestAdmission? _owner;
        private readonly string _identity;
        private bool _succeeded;
        internal Lease(AiRequestAdmission owner, string identity) { _owner = owner; _identity = identity; }
        public void MarkCompleted() => _succeeded = true;
        public void Dispose()
        {
            var owner = Interlocked.Exchange(ref _owner, null);
            if (owner is null) return;
            lock (owner._sync) { owner._pending.Remove(_identity); owner._active--; if (_succeeded) owner._completed++; else owner._failed++; }
            owner._slots.Release();
        }
    }
}
