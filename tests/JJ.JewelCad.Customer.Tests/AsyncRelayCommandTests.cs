using JJ.JewelCad.Presentation;
using Xunit;

namespace JJ.JewelCad.Customer.Tests;

public sealed class AsyncRelayCommandTests
{
    [Fact]
    public async Task Execute_DisablesCommandUntilWorkCompletes()
    {
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var command = new AsyncRelayCommand(async cancellationToken =>
        {
            started.TrySetResult(true);
            await release.Task.WaitAsync(cancellationToken);
        });
        var canExecuteChangedCount = 0;
        command.CanExecuteChanged += (_, _) => canExecuteChangedCount++;

        Assert.True(command.CanExecute(null));
        command.Execute(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.True(command.IsRunning);
        Assert.False(command.CanExecute(null));
        Assert.Equal(1, canExecuteChangedCount);

        release.TrySetResult(true);
        await WaitUntilAsync(() => !command.IsRunning);

        Assert.True(command.CanExecute(null));
        Assert.Equal(2, canExecuteChangedCount);
    }

    [Fact]
    public async Task Cancel_TreatsRequestedCancellationAsExpectedCompletion()
    {
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var command = new AsyncRelayCommand(async cancellationToken =>
        {
            started.TrySetResult(true);
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        });
        var failures = new List<Exception>();
        command.ExecutionFailed += (_, args) => failures.Add(args.Exception);

        command.Execute(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(command.IsRunning);

        command.Cancel();
        await WaitUntilAsync(() => !command.IsRunning);

        Assert.Empty(failures);
        Assert.True(command.CanExecute(null));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            if (condition()) return;
            await Task.Delay(10);
        }

        Assert.True(condition(), "The asynchronous command did not reach the expected state within two seconds.");
    }
}
