using System.Collections.Concurrent;

namespace Finder.Shell;

/// <summary>
/// Pomocné STA vlákno pre volania Shellu. Shell COM objekty chcú STA a nesmú blokovať UI vlákno.
/// Úlohy na jednom vlákne idú za sebou. Ikony majú vlastné vlákno, aby ich nebrzdili pomalé miniatúry.
/// </summary>
public sealed class ShellThread
{
    public static ShellThread Default { get; } = new("Shell STA");
    public static ShellThread Icons { get; } = new("Shell icons STA");
    /// <summary>Preview handlery (Quick Look pre PDF, Office…): všetky volania jedného handlera na tom istom vlákne.</summary>
    public static ShellThread Preview { get; } = new("Shell preview STA");
    /// <summary>Miniatúry: najnovšia požiadavka prvá (LIFO), takže pri posúvaní sa najprv načíta to, čo je na obrazovke.</summary>
    public static ShellThread Thumbnails { get; } = new("Shell thumbnails STA", lifo: true);

    private readonly BlockingCollection<Action> _queue;

    private ShellThread(string name, bool lifo = false)
    {
        _queue = lifo ? new BlockingCollection<Action>(new ConcurrentStack<Action>()) : new BlockingCollection<Action>();
        var thread = new Thread(() =>
        {
            foreach (var work in _queue.GetConsumingEnumerable()) work();
        })
        {
            IsBackground = true,
            Name = name,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public Task<T> RunAsync<T>(Func<T> work, CancellationToken cancellationToken = default)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                tcs.TrySetCanceled(cancellationToken);
                return;
            }
            try
            {
                tcs.TrySetResult(work());
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });
        return tcs.Task;
    }

    public Task RunAsync(Action work, CancellationToken cancellationToken = default) =>
        RunAsync(() =>
        {
            work();
            return true;
        }, cancellationToken);
}
