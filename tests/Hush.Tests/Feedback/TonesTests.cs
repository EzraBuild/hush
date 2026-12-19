using System.Text;
using Hush.Core.Feedback;

namespace Hush.Tests.Feedback;

public class TonesTests
{
    [Fact]
    public void Wav_header_is_valid_16_bit_mono_pcm()
    {
        var wav = Tones.Make([(440, 100)], 0.5);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal(wav.Length - 8, BitConverter.ToInt32(wav, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal(1, BitConverter.ToInt16(wav, 20)); // PCM
        Assert.Equal(1, BitConverter.ToInt16(wav, 22)); // mono
        Assert.Equal(44100, BitConverter.ToInt32(wav, 24));
        Assert.Equal(16, BitConverter.ToInt16(wav, 34));
        Assert.Equal(4410 * 2, BitConverter.ToInt32(wav, 40));
    }

    [Fact]
    public void Volume_is_respected_and_edges_fade_to_silence()
    {
        var wav = Tones.Make([(440, 100)], 0.25);
        var samples = Enumerable.Range(0, (wav.Length - 44) / 2).Select(i => BitConverter.ToInt16(wav, 44 + (i * 2))).ToList();
        Assert.Equal(0, samples[0]);
        Assert.True(Math.Abs((int)samples[^1]) < 200);
        Assert.InRange(samples.Max(s => Math.Abs((int)s)), 7000, (int)(0.25 * short.MaxValue) + 1);
    }

    [Fact]
    public void Mute_and_unmute_sounds_are_short_and_different()
    {
        Assert.NotEqual(Tones.Muted, Tones.Unmuted);
        var seconds = (Tones.Muted.Length - 44) / 2 / 44100.0;
        Assert.InRange(seconds, 0.1, 0.25);
    }
}
