using System.IO;
using System.Media;
using Hush.Core.Diagnostics;
using Hush.Core.Feedback;

namespace Hush.App.Feedback;

/// <summary>Plays the mute and unmute sounds (made in code, see <see cref="Tones"/>). Never blocks.</summary>
internal sealed class Sounds : IDisposable
{
    private readonly SoundPlayer _muted = new(new MemoryStream(Tones.Muted));
    private readonly SoundPlayer _unmuted = new(new MemoryStream(Tones.Unmuted));

    public Sounds()
    {
        _muted.Load();
        _unmuted.Load();
    }

    public void Play(bool muted)
    {
        try
        {
            (muted ? _muted : _unmuted).Play();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            Log.Warn($"Couldn't play the {(muted ? "mute" : "unmute")} sound: {ex.Message}");
        }
    }

    public void Dispose()
    {
        _muted.Dispose();
        _unmuted.Dispose();
    }
}
