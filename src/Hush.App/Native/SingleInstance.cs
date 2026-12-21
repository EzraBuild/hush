namespace Hush.App.Native;

/// <summary>Only one Hush runs per user. A second launch tells the first one and exits.</summary>
internal sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\Hush.SingleInstance";
    private const string SignalName = @"Local\Hush.Activate";
    private const string QuitName = @"Local\Hush.Quit";
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _signal;
    private readonly EventWaitHandle _quit;
    private readonly RegisteredWaitHandle? _wait;
    private readonly RegisteredWaitHandle? _quitWait;

    private SingleInstance(Mutex mutex, EventWaitHandle signal, EventWaitHandle quit, Action onSecondLaunch, Action onQuit)
    {
        _mutex = mutex;
        _signal = signal;
        _quit = quit;
        _wait = ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) => onSecondLaunch(), null, Timeout.Infinite, executeOnlyOnce: false);
        _quitWait = ThreadPool.RegisterWaitForSingleObject(_quit, (_, _) => onQuit(), null, Timeout.Infinite, executeOnlyOnce: true);
    }

    /// <summary>Returns null when another Hush is already running (after telling it).</summary>
    public static SingleInstance? TryClaim(Action onSecondLaunch, Action onQuit)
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
        var quit = new EventWaitHandle(false, EventResetMode.ManualReset, QuitName);
        return new SingleInstance(mutex, signal, quit, onSecondLaunch, onQuit);
    }

    /// <summary>Asks a running Hush to quit cleanly (Hush.exe --quit; also for the installer). True if one was running.</summary>
    public static bool AskRunningToQuit()
    {
        if (!EventWaitHandle.TryOpenExisting(QuitName, out var quit))
        {
            return false;
        }

        quit.Set();
        quit.Dispose();
        return true;
    }

    public void Dispose()
    {
        _wait?.Unregister(null);
        _quitWait?.Unregister(null);
        _signal.Dispose();
        _quit.Dispose();
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
