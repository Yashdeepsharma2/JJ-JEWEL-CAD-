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

    public AsyncRelayCommand(Func<CancellationToken, Task> execute, Func<bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;
    public event EventHandler<AsyncCommandFailedEventArgs>? ExecutionFailed;
    public bool IsRunning => Volatile.Read(ref _running) is not null;
    public bool CanCancel => IsRunning;
    public bool CanExecute(object? parameter) => !IsRunning && (_canExecute?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter)) return;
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

    public void Cancel()
    {
        try { Volatile.Read(ref _running)?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
