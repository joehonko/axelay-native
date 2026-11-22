using Axelay.Game;
using Xunit;

namespace Axelay.Game.Tests;

public class OutputStageTests
{
    private static short[] Sine(double freq, int frames, double amp = 8000, bool mono = true)
    {
        var s = new short[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            short v = (short)(amp * Math.Sin(2 * Math.PI * freq * i / OutputStage.SampleRate));
            s[i * 2] = v; s[i * 2 + 1] = mono ? v : (short)0;
        }
        return s;
    }

    private static double Rms(short[] s, int channel, int from)
    {
        double sum = 0; int n = 0;
        for (int i = from; i < s.Length / 2; i++) { double v = s[i * 2 + channel]; sum += v * v; n++; }
        return Math.Sqrt(sum / n);
    }

    [Fact]
    public void Off_returns_the_same_samples()
    {
        var input = Sine(1000, 4000);
        var stage = new OutputStage { Mode = AudioFilter.Off };
        Assert.Same(input, stage.Process(input));
    }

    [Fact]
    public void Clear_lifts_the_treble_and_leaves_the_bass()
    {
        double Gain(double freq)
        {
            var input = Sine(freq, 8000);
            var output = new OutputStage { Mode = AudioFilter.Clear }.Process(input);
            return Rms(output, 0, 2000) / Rms(input, 0, 2000);
        }
        Assert.InRange(Gain(150), 0.97, 1.03);
        Assert.InRange(Gain(10000), 1.5, 1.8);
    }

    [Theory]
    [InlineData(AudioFilter.Clear)]
    [InlineData(AudioFilter.Wide)]
    public void Chunking_does_not_change_the_result(AudioFilter mode)
    {
        var input = Sine(440, 5000, 12000, mono: false);
        var whole = new OutputStage { Mode = mode }.Process(input);
        var chunked = new OutputStage { Mode = mode };
        var parts = new List<short>();
        for (int i = 0; i < input.Length; i += 1068)   // a video frame at 32 kHz is about 532 sample pairs
            parts.AddRange(chunked.Process(input[i..Math.Min(i + 1068, input.Length)]));
        Assert.Equal(whole, parts.ToArray());
    }

    [Fact]
    public void Wide_makes_a_mono_sound_stereo_but_keeps_it_stable()
    {
        var input = Sine(600, 16000, 10000);
        var output = new OutputStage { Mode = AudioFilter.Wide }.Process(input);
        bool differs = false;
        for (int i = 8000; i < 16000; i++) if (output[i * 2] != output[i * 2 + 1]) { differs = true; break; }
        Assert.True(differs);
        Assert.All(output, v => Assert.InRange((int)v, -32768, 32767));
        Assert.InRange(Rms(output, 0, 8000) / Rms(input, 0, 8000), 0.7, 2.0);
    }

    [Fact]
    public void Loud_input_is_limited_not_wrapped()
    {
        var input = Sine(5000, 4000, 32000);
        var output = new OutputStage { Mode = AudioFilter.Clear }.Process(input);
        Assert.True(output.Max() <= 32767 && output.Min() >= -32768);
        Assert.True(output.Max() > 24000);
    }

    [Fact]
    public void Silence_stays_silent()
    {
        var output = new OutputStage { Mode = AudioFilter.Wide }.Process(new short[4000]);
        Assert.All(output, v => Assert.Equal(0, v));
    }

    [Fact]
    public void Setting_survives_a_bad_value_and_round_trips()
    {
        var s = new Settings { AudioFilter = (AudioFilter)99 }.Sanitised();
        Assert.Equal(AudioFilter.Off, s.AudioFilter);
        var path = Path.Combine(Path.GetTempPath(), $"axelay-as-{Guid.NewGuid():N}.json");
        try
        {
            new Settings { AudioFilter = AudioFilter.Wide }.Save(path);
            Assert.Equal(AudioFilter.Wide, Settings.Load(path).AudioFilter);
            Assert.Equal(AudioFilter.Off, new Settings().AudioFilter);
        }
        finally { File.Delete(path); }
    }
}
