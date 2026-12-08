using System;

namespace JJ.JewelCad.RhinoInside.Windows.Policy;

public enum HostLifetimeState
{
    NotStarted,
    Starting,
    Running,
    Failed,
    Disposed
}

/// <summary>
/// One native initialization attempt per process. Reinitializing a partially torn down native
/// runtime is intentionally refused until runtime-specific restart safety has been established.
/// All transitions belong to the WPF UI thread; this class does not create worker threads.
/// </summary>
public sealed class HostLifetimePolicy
{
    public HostLifetimeState State { get; private set; }
    public string? FailureCode { get; private set; }
    public bool CanStart => State == HostLifetimeState.NotStarted;

    public void BeginStart()
    {
        if (!CanStart)
            throw new InvalidOperationException("A native runtime was already started or attempted. Restart the application before retrying.");
        State = HostLifetimeState.Starting;
    }

    public void MarkRunning()
    {
        if (State != HostLifetimeState.Starting)
            throw new InvalidOperationException("Native startup completion is out of order.");
        State = HostLifetimeState.Running;
    }

    public void MarkFailed(string code)
    {
        if (State != HostLifetimeState.Starting && State != HostLifetimeState.Running)
            throw new InvalidOperationException("No native startup/running session to fail.");
        if (string.IsNullOrWhiteSpace(code) || code.Length > 80)
            throw new ArgumentException("Bounded failure code required.", nameof(code));
        foreach (var character in code)
            if (!(char.IsLetterOrDigit(character) || character is '_' or '.'))
                throw new ArgumentException("Failure code must not contain exception values or paths.", nameof(code));
        FailureCode = code;
        State = HostLifetimeState.Failed;
    }

    public void MarkDisposed()
    {
        if (State == HostLifetimeState.Disposed) return;
        if (State == HostLifetimeState.NotStarted)
            throw new InvalidOperationException("No native session was started.");
        State = HostLifetimeState.Disposed;
    }
}
