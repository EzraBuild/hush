using System.Net;
using System.Text;
using System.Text.Json;
using Hush.Core.Diagnostics;
using Hush.Core.Security;

namespace Hush.Core.Calendar;

public enum CalendarStatus
{
    /// <summary>No calendar link yet.</summary>
    NotConnected,

    /// <summary>Fetching for the first time.</summary>
    Loading,

    /// <summary>Up to date.</summary>
    Ready,

    /// <summary>Couldn't reach the calendar; showing the last copy (if any).</summary>
    Offline,

    /// <summary>The link was refused (reset, revoked or wrong): the user must paste a new one.</summary>
    LinkProblem,

    /// <summary>The link returned something that isn't a calendar.</summary>
    NotACalendar,
}

public sealed record CalendarState(CalendarStatus Status, string Message, IReadOnlyList<Meeting> Meetings, DateTimeOffset? FetchedAt)
{
    public static readonly CalendarState Disconnected = new(CalendarStatus.NotConnected, "No calendar connected.", [], null);
}

/// <summary>
/// Reads a private ICS link (Google "secret address", Outlook "publish calendar"), every 5 minutes.
/// The link and the last downloaded calendar are stored encrypted with DPAPI. The link is never logged.
/// </summary>
public sealed class CalendarService : IDisposable
{
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(5);
    private const int MaxBytes = 10 * 1024 * 1024;

    private readonly string _folder;
    private readonly HttpClient _http;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _refreshGate = new();
    private Task? _refreshing;

    // Bumped by Disconnect, so a download that finishes afterwards is thrown away instead of bringing the calendar back.
    // Checking it and writing a file happen under _files, as does Disconnect, so the two can't interleave.
    private int _generation;
    private readonly object _files = new();
    private Timer? _timer;
    private string? _ics;
    private CalendarState _state = CalendarState.Disconnected;

    public CalendarService(string? folder = null, HttpMessageHandler? handler = null, Func<DateTimeOffset>? clock = null)
    {
        _folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hush");
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(20);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"Hush/{AppInfo.Version}");
        _clock = clock ?? (() => DateTimeOffset.Now);
    }

    /// <summary>Raised after every refresh or change, on a worker thread.</summary>
    public event Action<CalendarState>? Changed;

    public CalendarState State => _state;

    public bool HasLink => File.Exists(LinkPath);

    private string LinkPath => Path.Combine(_folder, "calendar.link");

    private string CachePath => Path.Combine(_folder, "calendar.cache");

    /// <summary>Loads the cached calendar (so the next meeting shows at once), then refreshes on a timer.</summary>
    public void Start()
    {
        if (!HasLink)
        {
            Publish(CalendarState.Disconnected);
            return;
        }

        LoadCache();
        _timer = new Timer(_ => _ = RefreshAsync(), null, TimeSpan.Zero, RefreshEvery);
    }

    /// <summary>Checks a pasted link by downloading it; saves it (encrypted) only if it's a real calendar.</summary>
    public async Task<(bool Ok, string Message)> ConnectAsync(string pasted)
    {
        var (url, error) = IcsLink.Normalize(pasted);
        if (url is null)
        {
            return (false, error!);
        }

        var generation = _generation;
        var (ics, state) = await FetchAsync(url).ConfigureAwait(false);
        if (ics is null)
        {
            return (false, state.Message);
        }

        // Only keep a link whose calendar can actually be read.
        if (ParseSafely(ics) is null)
        {
            return (false, "That link returned a calendar Hush couldn't read. Check it's the private iCal link.");
        }

        try
        {
            lock (_files)
            {
                if (generation != _generation)
                {
                    return (false, "The calendar was removed while it was being checked.");
                }

                Directory.CreateDirectory(_folder);
                File.WriteAllBytes(LinkPath, Secrets.Protect(url.ToString()));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Error("Couldn't save the calendar link", ex);
            return (false, $"Hush couldn't save the link on this PC ({ex.Message}).");
        }

        Accept(ics, generation);
        _timer ??= new Timer(_ => _ = RefreshAsync(), null, RefreshEvery, RefreshEvery);
        Log.Info("Calendar connected");
        return (true, _state.Message);
    }

    /// <summary>Forgets the link and the cached calendar.</summary>
    public void Disconnect()
    {
        lock (_files)
        {
            _generation++;
            _timer?.Dispose();
            _timer = null;
            TryDelete(LinkPath);
            TryDelete(CachePath);
            _ics = null;
            Log.Info("Calendar disconnected");
            Publish(CalendarState.Disconnected);
        }
    }

    /// <summary>Downloads the calendar now. If a refresh is already running, waits for that one instead.</summary>
    public Task RefreshAsync()
    {
        lock (_refreshGate)
        {
            if (_refreshing is { IsCompleted: false })
            {
                return _refreshing;
            }

            _refreshing = RefreshCoreAsync();
            return _refreshing;
        }
    }

    private async Task RefreshCoreAsync()
    {
        var generation = _generation;
        var url = ReadLink();
        if (url is null)
        {
            Publish(HasLink
                ? new CalendarState(CalendarStatus.LinkProblem, "Your saved calendar link can't be read on this PC. Paste it again in Settings.", [], null)
                : CalendarState.Disconnected);
            return;
        }

        if (_state.Status == CalendarStatus.NotConnected)
        {
            Publish(new CalendarState(CalendarStatus.Loading, "Loading your calendar…", [], null));
        }

        var (ics, failure) = await FetchAsync(url).ConfigureAwait(false);
        if (generation != _generation)
        {
            return; // the calendar was removed while this was downloading
        }

        if (ics is not null)
        {
            Accept(ics, generation);
        }
        else
        {
            // Keep showing the last good meetings, and say why they may be stale.
            Publish(failure with { Meetings = _state.Meetings, FetchedAt = _state.FetchedAt });
        }
    }

    /// <summary>Re-reads the meetings for the current time (e.g. after midnight), without downloading.</summary>
    public void Recompute()
    {
        if (_ics is not null)
        {
            Publish(_state with { Meetings = ParseSafely(_ics) ?? _state.Meetings });
        }
    }

    private async Task<(string? Ics, CalendarState Failure)> FetchAsync(Uri url)
    {
        try
        {
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                Log.Warn($"Calendar link refused ({(int)response.StatusCode})");
                return (null, new CalendarState(CalendarStatus.LinkProblem, "Your calendar link no longer works (it may have been reset). Paste the new one in Settings.", [], null));
            }

            if (!response.IsSuccessStatusCode)
            {
                Log.Warn($"Calendar server error ({(int)response.StatusCode})");
                return (null, Offline($"The calendar server had a problem ({(int)response.StatusCode}). Hush will try again."));
            }

            var body = await ReadLimitedAsync(response).ConfigureAwait(false);
            if (body is null)
            {
                return (null, new CalendarState(CalendarStatus.NotACalendar, "That calendar is too big to read (over 10 MB).", [], null));
            }

            if (!body.TrimStart('\uFEFF', ' ', '\r', '\n', '\t').StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase))
            {
                return (null, new CalendarState(CalendarStatus.NotACalendar, "That link opened a web page, not a calendar. Use the private iCal link (Google: \"Secret address in iCal format\").", [], null));
            }

            return (body, _state);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            Log.Warn($"Calendar unreachable: {ex.GetType().Name}");
            return (null, Offline("You seem to be offline."));
        }
    }

    private CalendarState Offline(string why) => new(
        CalendarStatus.Offline,
        _state.FetchedAt is { } at ? $"{why} Showing your calendar from {at.ToLocalTime():HH:mm}." : $"{why} No calendar loaded yet.",
        [],
        null);

    private static async Task<string?> ReadLimitedAsync(HttpResponseMessage response)
    {
        if (response.Content.Headers.ContentLength > MaxBytes)
        {
            return null;
        }

        await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk).ConfigureAwait(false)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxBytes)
            {
                return null;
            }
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private void Accept(string ics, int generation)
    {
        var meetings = ParseSafely(ics);
        var now = _clock();
        lock (_files)
        {
            if (generation != _generation)
            {
                return; // removed meanwhile: write nothing, publish nothing
            }

            if (meetings is null)
            {
                Publish(new CalendarState(CalendarStatus.NotACalendar, "The calendar file couldn't be read.", _state.Meetings, _state.FetchedAt));
                return;
            }

            _ics = ics;
            SaveCache(ics, now);
            Log.Info($"Calendar refreshed: {meetings.Count} timed event(s) in the next 2 days");
            Publish(new CalendarState(CalendarStatus.Ready, $"Up to date ({now.ToLocalTime():HH:mm}).", meetings, now));
        }
    }

    private IReadOnlyList<Meeting>? ParseSafely(string ics)
    {
        try
        {
            var now = _clock();
            return CalendarParser.Parse(ics, now - NextMeeting.LateJoin, now.AddDays(2));
        }
        catch (NotACalendarException ex)
        {
            Log.Warn($"Calendar not readable: {ex.Message}");
            return null;
        }
    }

    private Uri? ReadLink()
    {
        try
        {
            var text = File.Exists(LinkPath) ? Secrets.Unprotect(File.ReadAllBytes(LinkPath)) : null;
            return text is null ? null : new Uri(text);
        }
        catch (Exception ex) when (ex is IOException or UriFormatException or UnauthorizedAccessException)
        {
            Log.Warn($"Calendar link unreadable: {ex.GetType().Name}");
            return null;
        }
    }

    private void SaveCache(string ics, DateTimeOffset at)
    {
        try
        {
            Directory.CreateDirectory(_folder);
            var json = JsonSerializer.Serialize(new CacheFile(at, ics));
            File.WriteAllBytes(CachePath, Secrets.Protect(json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't cache the calendar: {ex.Message}");
        }
    }

    private void LoadCache()
    {
        try
        {
            if (!File.Exists(CachePath) || Secrets.Unprotect(File.ReadAllBytes(CachePath)) is not { } json)
            {
                return;
            }

            var cache = JsonSerializer.Deserialize<CacheFile>(json);
            if (cache?.Ics is null)
            {
                return;
            }

            _ics = cache.Ics;
            var meetings = ParseSafely(cache.Ics) ?? [];
            Publish(new CalendarState(CalendarStatus.Ready, $"From {cache.At.ToLocalTime():HH:mm}; refreshing…", meetings, cache.At));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn($"Calendar cache unreadable: {ex.GetType().Name}");
        }
    }

    private void Publish(CalendarState state)
    {
        _state = state;
        Changed?.Invoke(state);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _http.Dispose();
    }

    private sealed record CacheFile(DateTimeOffset At, string Ics);
}
