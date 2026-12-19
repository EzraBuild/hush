using System.Text.Json;
using System.Text.Json.Serialization;
using Hush.Core.Diagnostics;

namespace Hush.Core.Settings;

/// <summary>Loads and saves <see cref="AppSettings"/>. Never throws: a bad file is kept aside and defaults are used.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;

    public SettingsStore(string? folder = null)
    {
        Folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Hush");
        _path = Path.Combine(Folder, "settings.json");
    }

    public string Folder { get; }

    /// <summary>Set when the last load had to fall back to defaults, with the reason in plain words.</summary>
    public string? LoadProblem { get; private set; }

    public AppSettings Load()
    {
        LoadProblem = null;
        if (!File.Exists(_path))
        {
            return new AppSettings();
        }

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Json);
            if (settings is not null)
            {
                return settings with { IgnoredApps = settings.IgnoredApps ?? [] };
            }

            LoadProblem = "Your settings file was empty, so Hush is using its defaults.";
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            LoadProblem = "Your settings file couldn't be read, so Hush is using its defaults. The old file was kept as settings.bad.json.";
            Log.Warn($"Settings file unreadable: {ex.Message}");
            try
            {
                File.Copy(_path, Path.Combine(Folder, "settings.bad.json"), overwrite: true);
            }
            catch (IOException)
            {
            }
        }

        return new AppSettings();
    }

    /// <summary>Writes to a temp file and swaps it in, so a crash mid-write never leaves a broken file.</summary>
    public bool Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Json));
            File.Move(temp, _path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Couldn't save settings", ex);
            return false;
        }
    }
}
