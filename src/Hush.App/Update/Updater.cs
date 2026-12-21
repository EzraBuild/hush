using Hush.Core.Diagnostics;
using Velopack;
using Velopack.Sources;

namespace Hush.App.Update;

/// <summary>What the updater last found.</summary>
internal sealed record UpdateStatus(string Message, string? ReadyVersion);

/// <summary>
/// Checks for updates (Velopack): a minute after start, then daily, and from the tray. Downloads in the
/// background; the update installs when you pick "Restart to update", or when Hush quits. Never fails silently.
/// Source: GitHub Releases of EzraBuild/hush, or HUSH_UPDATE_URL (a folder or URL) for testing.
/// </summary>
internal sealed class Updater : IDisposable
{
    private const string Repo = "https://github.com/EzraBuild/hush";
    private readonly UpdateManager? _manager;
    private readonly Timer _timer;
    private readonly bool _testFeed;
    private UpdateInfo? _ready;
    private bool _checking;

    public Updater()
    {
        var feed = Environment.GetEnvironmentVariable("HUSH_UPDATE_URL");
        _testFeed = !string.IsNullOrWhiteSpace(feed);
        try
        {
            _manager = _testFeed ? new UpdateManager(feed!.Trim()) : new UpdateManager(new GithubSource(Repo, accessToken: null, prerelease: false));
        }
        catch (Exception ex)
        {
            Log.Error("Updater couldn't start", ex);
        }

        _timer = new Timer(_ => _ = CheckAsync(manual: false));
    }

    /// <summary>A check finished (manual checks always report; automatic ones only when there's news).</summary>
    public event Action<UpdateStatus, bool>? Checked;

    /// <summary>True only in the installed app; a dev build can't update itself.</summary>
    public bool CanUpdate => _manager?.IsInstalled == true;

    public string? ReadyVersion => _ready?.TargetFullRelease.Version.ToString();

    public void Start(bool enabled)
    {
        if (!enabled || !CanUpdate)
        {
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
            return;
        }

        // A test feed checks almost at once, so the installer smoke test doesn't wait a minute.
        _timer.Change(_testFeed ? TimeSpan.FromSeconds(5) : TimeSpan.FromMinutes(1), TimeSpan.FromHours(24));
    }

    public async Task CheckAsync(bool manual)
    {
        if (_checking)
        {
            return;
        }

        _checking = true;
        try
        {
            if (_manager is null || !_manager.IsInstalled)
            {
                Report(new UpdateStatus("Updates work in the installed Hush, not in a development build.", null), manual);
                return;
            }

            if (_ready is not null)
            {
                Report(new UpdateStatus($"Hush {ReadyVersion} is ready. Restart Hush to update.", ReadyVersion), manual);
                return;
            }

            var info = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
            if (info is null)
            {
                Log.Info($"No update (running {_manager.CurrentVersion})");
                Report(new UpdateStatus($"Hush {_manager.CurrentVersion} is up to date.", null), manual);
                return;
            }

            Log.Info($"Update {info.TargetFullRelease.Version} found; downloading");
            await _manager.DownloadUpdatesAsync(info).ConfigureAwait(false);
            _ready = info;
            Log.Info($"Update {ReadyVersion} downloaded");
            Report(new UpdateStatus($"Hush {ReadyVersion} is ready. Restart Hush to update.", ReadyVersion), true);
        }
        catch (Exception ex)
        {
            // e.g. no network, GitHub rate limit, or the repository isn't public yet.
            Log.Warn($"Update check failed: {ex.GetType().Name}: {ex.Message}");
            Report(new UpdateStatus("Couldn't check for updates. Hush will try again later.", null), manual);
        }
        finally
        {
            _checking = false;
        }
    }

    /// <summary>Quits now, installs the downloaded update and starts the new version.</summary>
    public void RestartToUpdate()
    {
        if (_manager is not null && _ready is not null)
        {
            Log.Info($"Restarting to update to {ReadyVersion}");
            _manager.ApplyUpdatesAndRestart(_ready.TargetFullRelease);
        }
    }

    /// <summary>Call as Hush quits: a downloaded update installs after the process exits (no restart).</summary>
    public void ApplyOnExit()
    {
        if (_manager is not null && _ready is not null)
        {
            Log.Info($"Installing {ReadyVersion} after Hush quits");
            _manager.WaitExitThenApplyUpdates(_ready.TargetFullRelease, silent: true, restart: false);
        }
    }

    private void Report(UpdateStatus status, bool show) => Checked?.Invoke(status, show);

    public void Dispose() => _timer.Dispose();
}
