namespace Axelay.Game;

/// <summary>The audio output filters (M9 step 4). Off hands the chip's samples on untouched.</summary>
public enum AudioFilter { Off, Clear, Wide }

public static class AudioFilters
{
    public static string Label(AudioFilter f) => f switch
    {
        AudioFilter.Off => "off (original)",
        AudioFilter.Clear => "clear (treble lift)",
        AudioFilter.Wide => "wide (clear + stereo room)",
        _ => f.ToString(),
    };

    public static AudioFilter Next(AudioFilter f, int step) =>
        (AudioFilter)(((int)f + step + 3) % 3);
}

/// <summary>
/// The host's output stage after the sound chip (M9 step 4; the chip and its pushes stay exact). Framework-free and deterministic:
/// the same samples in the same chunks give the same samples out, and chunking does not matter (every state is carried across calls).
/// <list type="bullet">
/// <item><b>Clear</b>: a high shelf (+4.5 dB from about 3 kHz up). The console's gaussian interpolation and the 32 kHz rate leave the
/// top dull; this puts a part of it back. Gain stays below 1.7, and the output is limited softly so a loud mix cannot clip hard.</item>
/// <item><b>Wide</b>: Clear, then the side signal (left minus right) is raised by 1.35 and a small Schroeder room (four combs and two
/// all-passes with different lengths for left and right, 12 % wet) is mixed in. A mono sound gets some width from the room only.</item>
/// </list>
/// </summary>
public sealed class OutputStage
{
    public const int SampleRate = 32000;

    private readonly Shelf _shelfL = new(SampleRate, 3000, 4.5), _shelfR = new(SampleRate, 3000, 4.5);
    private readonly Room _roomL = new([1117, 1277, 1423, 1553], [225, 556]);
    private readonly Room _roomR = new([1151, 1303, 1459, 1597], [241, 579]);

    public AudioFilter Mode { get; set; }

    /// <summary>The filtered copy of interleaved stereo samples (the same array when the mode is Off).</summary>
    public short[] Process(short[] input)
    {
        if (Mode == AudioFilter.Off) return input;
        var output = new short[input.Length];
        for (int i = 0; i + 1 < input.Length; i += 2)
        {
            double l = _shelfL.Next(input[i]), r = _shelfR.Next(input[i + 1]);
            if (Mode == AudioFilter.Wide)
            {
                double mid = (l + r) * 0.5, side = (l - r) * 0.5 * 1.35;
                l = mid + side; r = mid - side;
                double m = (l + r) * 0.5;
                double wetL = _roomL.Next(m), wetR = _roomR.Next(m);
                l = l * 0.88 + wetL * 0.12 * 2; r = r * 0.88 + wetR * 0.12 * 2;
            }
            output[i] = Limit(l); output[i + 1] = Limit(r);
        }
        return output;
    }

    /// <summary>Linear below 24000, then bent towards the 32767 ceiling, so peaks round off instead of wrapping.</summary>
    private static short Limit(double x)
    {
        const double knee = 24000, top = 32767;
        double a = Math.Abs(x);
        if (a > knee) a = knee + (top - knee) * Math.Tanh((a - knee) / (top - knee));
        return (short)Math.Round(Math.CopySign(a, x));
    }

    /// <summary>A high shelf biquad (RBJ cookbook, slope 1).</summary>
    private sealed class Shelf
    {
        private readonly double _b0, _b1, _b2, _a1, _a2;
        private double _x1, _x2, _y1, _y2;

        public Shelf(double rate, double freq, double gainDb)
        {
            double a = Math.Pow(10, gainDb / 40), w = 2 * Math.PI * freq / rate, cos = Math.Cos(w);
            double alpha = Math.Sin(w) / 2 * Math.Sqrt(2), sq = 2 * Math.Sqrt(a) * alpha;
            double a0 = (a + 1) - (a - 1) * cos + sq;
            _b0 = a * ((a + 1) + (a - 1) * cos + sq) / a0;
            _b1 = -2 * a * ((a - 1) + (a + 1) * cos) / a0;
            _b2 = a * ((a + 1) + (a - 1) * cos - sq) / a0;
            _a1 = 2 * ((a - 1) - (a + 1) * cos) / a0;
            _a2 = ((a + 1) - (a - 1) * cos - sq) / a0;
        }

        public double Next(double x)
        {
            double y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
            return y;
        }
    }

    /// <summary>Four damped feedback combs in parallel, then two all-passes in series.</summary>
    private sealed class Room
    {
        private readonly double[][] _comb;
        private readonly double[] _damp;
        private readonly int[] _pos;
        private readonly double[][] _all;
        private readonly int[] _allPos;

        public Room(int[] combs, int[] allpass)
        {
            _comb = combs.Select(n => new double[n]).ToArray();
            _damp = new double[combs.Length];
            _pos = new int[combs.Length];
            _all = allpass.Select(n => new double[n]).ToArray();
            _allPos = new int[allpass.Length];
        }

        public double Next(double x)
        {
            double sum = 0;
            for (int c = 0; c < _comb.Length; c++)
            {
                var buf = _comb[c];
                double y = buf[_pos[c]];
                _damp[c] = y * 0.7 + _damp[c] * 0.3;   // low-pass in the loop: the tail darkens as it dies
                buf[_pos[c]] = x + _damp[c] * 0.72;
                if (++_pos[c] == buf.Length) _pos[c] = 0;
                sum += y;
            }
            sum *= 0.25;
            for (int a = 0; a < _all.Length; a++)
            {
                var buf = _all[a];
                double d = buf[_allPos[a]], y = d - sum * 0.5;
                buf[_allPos[a]] = sum + d * 0.5;
                if (++_allPos[a] == buf.Length) _allPos[a] = 0;
                sum = y;
            }
            return sum;
        }
    }
}
