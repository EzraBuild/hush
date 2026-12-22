using System.Diagnostics;
using Hush.Core.Interop;

namespace Hush.Core.Detection;

/// <summary>Who a process is, for the bar.</summary>
public sealed record AppIdentity(string Name, string? ExeName, bool IsBrowser);

/// <summary>
/// Names processes. Cached per process (ID plus start time: Windows reuses IDs), because a process that has exited
/// can't be asked any more.
/// </summary>
public sealed class AppNamer
{
    private readonly Dictionary<uint, (long? Started, AppIdentity Identity)> _cache = new();
    private readonly object _gate = new();
    private readonly Func<uint, long?> _startTime;
    private readonly Func<uint, AppIdentity> _lookup;
    private readonly Func<uint, bool> _isRunning;

    public AppNamer()
        : this(Win32Process.StartTime, Lookup, IsRunning)
    {
    }

    internal AppNamer(Func<uint, long?> startTime, Func<uint, AppIdentity> lookup, Func<uint, bool>? isRunning = null)
    {
        _startTime = startTime;
        _lookup = lookup;
        _isRunning = isRunning ?? (_ => false);
    }

    public AppIdentity Identify(uint processId)
    {
        var started = _startTime(processId);
        lock (_gate)
        {
            // Same process (same start time): use the name we have.
            if (_cache.TryGetValue(processId, out var cached) && started is not null && cached.Started == started)
            {
                return cached.Identity;
            }
        }

        // Start time unreadable: if the process has exited, the cached name is the best we'll get. A live process we
        // can't read (protected) may be a new one on a reused PID, so it's looked up again.
        if (started is null && !_isRunning(processId))
        {
            lock (_gate)
            {
                if (_cache.TryGetValue(processId, out var gone))
                {
                    return gone.Identity;
                }
            }
        }

        var identity = _lookup(processId);
        lock (_gate)
        {
            if (_cache.Count > 256)
            {
                _cache.Clear();
            }

            _cache[processId] = (started, identity);
        }

        return identity;
    }

    /// <summary>Whether a process with this id still exists. "Access denied" (any protected process) counts as running.</summary>
    internal static bool IsRunning(uint processId)
    {
        Process process;
        try
        {
            process = Process.GetProcessById((int)processId);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return false; // not in the process list
        }

        using (process)
        {
            try
            {
                return !process.HasExited;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
            {
                return true; // listed, but we may not open it
            }
        }
    }

    private static AppIdentity Lookup(uint processId)
    {
        var (path, family) = Win32Process.Query(processId);
        var exe = path is null ? null : Path.GetFileName(path);

        // An unpackaged WebView2 helper records audio for its host app: walk up to the host.
        var hops = 0;
        while (family is null && string.Equals(exe, "msedgewebview2.exe", StringComparison.OrdinalIgnoreCase) && hops++ < 4)
        {
            var parent = Win32Process.ParentOf(processId);
            if (parent is null or 0)
            {
                break;
            }

            processId = parent.Value;
            (path, family) = Win32Process.Query(processId);
            exe = path is null ? null : Path.GetFileName(path);
        }

        string? description = null;
        if (path is not null)
        {
            try
            {
                description = FileVersionInfo.GetVersionInfo(path).FileDescription;
            }
            catch (Exception ex) when (ex is FileNotFoundException or UnauthorizedAccessException or IOException)
            {
            }
        }

        return new AppIdentity(AppNames.Resolve(family, exe, description), exe, family is null && AppNames.IsBrowser(exe));
    }
}
