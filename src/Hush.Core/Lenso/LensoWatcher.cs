using System.Diagnostics;
using System.Text.Json;
using Hush.Core.Diagnostics;

namespace Hush.Core.Lenso;

/// <summary>What lenso's receiver reports.</summary>
public sealed record LensoState(bool Running, bool CameraInUse, bool Streaming)
{
    public static readonly LensoState Off = new(false, false, false);
}

/// <summary>
/// Knows when the lenso virtual camera is in use, so the bar can say LENSO. lenso's receiver writes its control
/// port to %LOCALAPPDATA%\Lenso\runtime.json and answers GET /api/status on 127.0.0.1. Hush reads only the port
/// and process ID from that file (never the token: lenso lets local non-browser requests read the status), and
/// asks only while the receiver process is running. No lenso, no requests.
/// </summary>
public sealed class LensoWatcher : IDisposable
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(5);

    private readonly string _runtimeFile;
    private readonly HttpClient _http;
    private readonly Timer _timer;
    private readonly object _gate = new();
    private LensoState _state = LensoState.Off;
    private bool _checking;

    public LensoWatcher(string? folder = null, HttpMessageHandler? handler = null)
    {
        _runtimeFile = Path.Combine(folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lenso"), "runtime.json");
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(2);
        _timer = new Timer(_ => _ = CheckAsync());
    }

    /// <summary>Raised when the state changes, on a worker thread.</summary>
    public event Action<LensoState>? Changed;

    public LensoState State => _state;

    public void Start() => _timer.Change(TimeSpan.Zero, Every);

    /// <summary>The port and process ID from runtime.json, or null if lenso isn't running.</summary>
    public static (int Port, int? Pid)? ReadRuntime(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("port", out var port) || !port.TryGetInt32(out var p) || p is <= 0 or > 65535)
            {
                return null;
            }

            int? pid = root.TryGetProperty("pid", out var pidElement) && pidElement.TryGetInt32(out var id) ? id : null;
            return (p, pid);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>camera.in_use and streaming from /api/status. Missing fields count as false.</summary>
    public static (bool CameraInUse, bool Streaming) ReadStatus(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var inUse = root.TryGetProperty("camera", out var camera) && camera.ValueKind == JsonValueKind.Object
                && camera.TryGetProperty("in_use", out var use) && use.ValueKind == JsonValueKind.True;
            var streaming = root.TryGetProperty("streaming", out var s) && s.ValueKind == JsonValueKind.True;
            return (inUse, streaming);
        }
        catch (JsonException)
        {
            return (false, false);
        }
    }

    public async Task CheckAsync()
    {
        lock (_gate)
        {
            if (_checking)
            {
                return;
            }

            _checking = true;
        }

        try
        {
            Publish(await ReadAsync().ConfigureAwait(false));
        }
        finally
        {
            lock (_gate)
            {
                _checking = false;
            }
        }
    }

    private async Task<LensoState> ReadAsync()
    {
        string json;
        try
        {
            if (!File.Exists(_runtimeFile))
            {
                return LensoState.Off;
            }

            json = await File.ReadAllTextAsync(_runtimeFile).ConfigureAwait(false);
        }
        catch (IOException)
        {
            return LensoState.Off;
        }

        if (ReadRuntime(json) is not { } runtime || (runtime.Pid is { } pid && !IsAlive(pid)))
        {
            return LensoState.Off; // left behind by a receiver that has stopped
        }

        try
        {
            var body = await _http.GetStringAsync(new Uri($"http://127.0.0.1:{runtime.Port}/api/status")).ConfigureAwait(false);
            var (inUse, streaming) = ReadStatus(body);
            return new LensoState(true, inUse, streaming);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return LensoState.Off;
        }
    }

    private static bool IsAlive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    private void Publish(LensoState state)
    {
        if (state == _state)
        {
            return;
        }

        _state = state;
        Log.Info($"lenso: {(state.Running ? $"running, camera {(state.CameraInUse ? "in use" : "idle")}" : "not running")}");
        Changed?.Invoke(state);
    }

    public void Dispose()
    {
        _timer.Dispose();
        _http.Dispose();
    }
}
