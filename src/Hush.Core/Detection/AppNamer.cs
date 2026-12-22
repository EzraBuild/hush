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

    public AppNamer()
        : this(Win32Process.StartTime, Lookup)
    {
    }

    internal AppNamer(Func<uint, long?> startTime, Func<uint, AppIdentity> lookup)
    {
        _startTime = startTime;
        _lookup = lookup;
    }

    public AppIdentity Identify(uint processId)
    {
        var started = _startTime(processId);
        lock (_gate)
        {
            // Same process (same start time), or one that has just exited (start time unreadable): use the name we have.
            if (_cache.TryGetValue(processId, out var cached) && (started is null || cached.Started == started))
            {
                return cached.Identity;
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
