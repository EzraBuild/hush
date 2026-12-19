namespace Hush.Core.Feedback;

/// <summary>
/// The mute and unmute sounds, made in code as a tiny WAV: no audio files ship with Hush. Short, quiet,
/// with soft edges so they don't click.
/// </summary>
public static class Tones
{
    private const int SampleRate = 44100;

    /// <summary>Falling two notes: "off".</summary>
    public static byte[] Muted { get; } = Make([(587.33, 70), (440.0, 90)], 0.12);

    /// <summary>Rising two notes: "on".</summary>
    public static byte[] Unmuted { get; } = Make([(440.0, 70), (587.33, 90)], 0.12);

    /// <summary>16-bit mono PCM WAV of the given (frequency Hz, length ms) notes at the given volume (0..1).</summary>
    public static byte[] Make(IReadOnlyList<(double Hz, int Ms)> notes, double volume)
    {
        var samples = new List<short>();
        foreach (var (hz, ms) in notes)
        {
            var count = SampleRate * ms / 1000;
            var fade = Math.Min(count / 4, SampleRate * 8 / 1000); // 8 ms fade in and out
            for (var i = 0; i < count; i++)
            {
                var envelope = Math.Min(1.0, Math.Min(i, count - 1 - i) / (double)Math.Max(1, fade));
                samples.Add((short)(Math.Sin(2 * Math.PI * hz * i / SampleRate) * envelope * volume * short.MaxValue));
            }
        }

        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        var dataBytes = samples.Count * 2;
        w.Write("RIFF"u8);
        w.Write(36 + dataBytes);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)1); // PCM
        w.Write((short)1); // mono
        w.Write(SampleRate);
        w.Write(SampleRate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(dataBytes);
        foreach (var s in samples)
        {
            w.Write(s);
        }

        w.Flush();
        return stream.ToArray();
    }
}
