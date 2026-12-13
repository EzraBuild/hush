namespace Hush.App.Native;

/// <summary>Only one Hush runs per user. A second launch tells the first one and exits.</summary>
internal sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\Hush.SingleInstance";
    private const string SignalName = @"Local\Hush.Activate";
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _signal;
    private readonly RegisteredWaitHandle? _wait;

    private SingleInstance(Mutex mutex, EventWaitHandle signal, Action onSecondLaunch)
    {
        _mutex = mutex;
        _signal = signal;
        _wait = ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) => onSecondLaunch(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>Returns null when another Hush is already running (after telling it).</summary>
    public static SingleInstance? TryClaim(Action onSecondLaunch)
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            if (EventWaitHandle.TryOpenExisting(SignalName, out var existing))
            {
                existing.Set();
                existing.Dispose();
            }

            return null;
        }

        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, SignalName);
        return new SingleInstance(mutex, signal, onSecondLaunch);
    }

    public void Dispose()
    {
        _wait?.Unregister(null);
        _signal.Dispose();
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
