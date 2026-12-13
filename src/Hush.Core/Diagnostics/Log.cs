using System.Text;

namespace Hush.Core.Diagnostics;

/// <summary>
/// A small local log at %LOCALAPPDATA%\Hush\logs\hush.log, so failures are never silent. Rolls at 1 MB.
/// Never log calendar links, window titles or anything a user says.
/// </summary>
public static class Log
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly object Gate = new();
    private static string? _path;

    public static string Folder { get; private set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hush", "logs");

    /// <summary>Raised for every warning or error, so the UI can surface it.</summary>
    public static event Action<string>? Problem;

    public static void UseFolder(string folder)
    {
        lock (Gate)
        {
            Folder = folder;
            _path = null;
        }
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message)
    {
        Write("WARN", message);
        Problem?.Invoke(message);
    }

    public static void Error(string message, Exception? ex = null)
    {
        Write("ERROR", ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}");
        Problem?.Invoke(message);
    }

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                if (_path is null)
                {
                    Directory.CreateDirectory(Folder);
                    _path = Path.Combine(Folder, "hush.log");
                }

                var info = new FileInfo(_path);
                if (info.Exists && info.Length > MaxBytes)
                {
                    File.Move(_path, Path.Combine(Folder, "hush.old.log"), overwrite: true);
                }

                File.AppendAllText(_path, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {message}{Environment.NewLine}", Encoding.UTF8);
            }
        }
        catch (IOException)
        {
            // Logging must never take the app down.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
