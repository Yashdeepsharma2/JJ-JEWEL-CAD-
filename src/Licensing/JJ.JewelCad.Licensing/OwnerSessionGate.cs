namespace JJ.JewelCad.Licensing;

/// <summary>UI-thread session epoch. Prevents late HTTP responses from reviving a locked/expired console; server remains authoritative.</summary>
public sealed class OwnerSessionGate : IDisposable
{
    private CancellationTokenSource _lifetime = new();
    private long _epoch;
    private bool _disposed;
    public string? Token { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public readonly record struct Ticket(long Epoch, string? Token, CancellationToken Cancellation);
    public Ticket Capture(DateTimeOffset now, bool requireSession)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (requireSession && (Token is null || ExpiresAt <= now)) { Lock(); throw new InvalidOperationException("owner.session_required"); }
        return new Ticket(_epoch, Token, _lifetime.Token);
    }
    public void Check(Ticket ticket, DateTimeOffset now, bool requireSession)
    {
        if (_disposed || ticket.Epoch != _epoch || ticket.Cancellation.IsCancellationRequested) throw new OperationCanceledException("Owner session changed.");
        if (requireSession && (Token is null || ticket.Token != Token || ExpiresAt <= now)) { Lock(); throw new InvalidOperationException("owner.session_required"); }
    }
    public void Unlock(Ticket ticket, string token, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        Check(ticket, now, false);
        if (token.Length != 64 || token.Any(c => !Uri.IsHexDigit(c)) || expiresAt <= now || expiresAt > now.AddMinutes(16)) throw new InvalidOperationException("owner.session_invalid");
        Lock(); Token = token; ExpiresAt = expiresAt;
    }
    public void Lock()
    {
        if (_disposed) return;
        _epoch++; Token = null; ExpiresAt = default;
        _lifetime.Cancel(); _lifetime.Dispose(); _lifetime = new CancellationTokenSource();
    }
    public void Dispose()
    {
        if (_disposed) return;
        Lock(); _disposed = true; _lifetime.Cancel(); _lifetime.Dispose();
    }
}
