using System.Windows.Threading;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

// WPF Application.LoadComponent shares a non-thread-safe PackagePart stream list across STA threads,
// and spawning/tearing down temporary STA threads without shutting down Dispatchers stalls headless CI.
[CollectionDefinition("WpfUi", DisableParallelization = true)]
public sealed class WpfUiTestCollection : ICollectionFixture<WpfUiFixture>
{
}

public sealed class WpfUiFixture : IDisposable
{
    private readonly Thread _thread;
    private readonly TaskCompletionSource<Dispatcher> _ready =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Dispatcher _dispatcher;
    private bool _disposed;

    public WpfUiFixture()
    {
        _thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            _ready.SetResult(dispatcher);
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "ClusterJAM.WpfUiTests"
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _dispatcher = _ready.Task.GetAwaiter().GetResult();
    }

    public Task RunAsync(Func<Task> action, TimeSpan? timeout = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var operation = _dispatcher.InvokeAsync(async () =>
        {
            await action();
            await Dispatcher.Yield(DispatcherPriority.Background);
        });
        return WaitWithTimeoutAsync(operation.Task.Unwrap(), timeout ?? TimeSpan.FromSeconds(45));
    }

    private static async Task WaitWithTimeoutAsync(Task task, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        var completed = await Task.WhenAny(task, Task.Delay(Timeout.Infinite, cts.Token)).ConfigureAwait(false);
        if (completed != task)
        {
            throw new TimeoutException($"WPF UI test timed out after {timeout.TotalSeconds:0} seconds.");
        }
        await task.ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        if (!_dispatcher.HasShutdownStarted)
        {
            _dispatcher.InvokeShutdown();
        }
        _thread.Join(TimeSpan.FromSeconds(5));
    }
}
