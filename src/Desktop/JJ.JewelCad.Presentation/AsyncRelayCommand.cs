using System.Windows.Input;

namespace JJ.JewelCad.Presentation;

public sealed class AsyncCommandFailedEventArgs : EventArgs
{
    public AsyncCommandFailedEventArgs(Exception exception) => Exception = exception;
    public Exception Exception { get; }
}

public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<CancellationToken, Task> _execute;
    private readonly Func<bool>? _canExecute;
    private CancellationTokenSource? _running;
    private bool _notifyingCanExecute;

    public AsyncRelayCommand(Func<CancellationToken, Task> execute, Func<bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;
    public event EventHandler<AsyncCommandFailedEventArgs>? ExecutionFailed;
    public bool IsRunning => Volatile.Read(ref _running) is not null;
    public bool CanCancel => IsRunning;
    public Func<bool>? AccessGuard { get; set; }
    public bool CanExecute(object? parameter) => !IsRunning && (AccessGuard?.Invoke() ?? true) && (_canExecute?.Invoke() ?? true);

    /// <summary>
    /// Runs the command and returns a task that completes when it finishes.
    ///
    /// Separated from <see cref="Execute"/> because <see cref="ICommand.Execute"/> must be <c>async void</c>, which is
    /// unobservable: a caller - a test, or a shutdown path - has no way to know when the work is done, and an exception surfaces
    /// later on the dispatcher's context. This method is the observable form, and <see cref="Execute"/> is a thin wrapper over it.
    /// </summary>
    public async Task ExecuteAsync(object? parameter = null)
    {
        if (!CanExecute(parameter)) { return; }
        var cancellation = new CancellationTokenSource();
        if (Interlocked.CompareExchange(ref _running, cancellation, null) is not null)
        {
            cancellation.Dispose();
            return;
        }

        RaiseCanExecuteChanged();
        try
        {
            await _execute(cancellation.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // User-requested cancellation is an expected outcome.
        }
        catch (Exception exception)
        {
            ExecutionFailed?.Invoke(this, new AsyncCommandFailedEventArgs(exception));
        }
        finally
        {
            Interlocked.CompareExchange(ref _running, null, cancellation);
            cancellation.Dispose();
            RaiseCanExecuteChanged();
        }
    }

    public async void Execute(object? parameter) => await ExecuteAsync(parameter).ConfigureAwait(true);

    public void Cancel()
    {
        try { Volatile.Read(ref _running)?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    public void RaiseCanExecuteChanged()
    {
        // Dependent command handlers may synchronously notify one another. A nested
        // notification for this command is already covered by the current broadcast.
        if (_notifyingCanExecute) return;
        _notifyingCanExecute = true;
        try { CanExecuteChanged?.Invoke(this, EventArgs.Empty); }
        finally { _notifyingCanExecute = false; }
    }
}
