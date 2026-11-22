using System.Globalization;
using System.Security.Cryptography;

namespace Axelay.Sound.Tests;

/// <summary>
/// Regression check for the chip moved out of the Spike E prototype (M7 step 2): started from a captured image as the prototype did
/// (snapshot, the game's final kick $00:864E, the logged commands written to port 0 at their logged times), the render equals the
/// prototype's output sample for sample. The hashes are of the prototype's WAV data (16-bit stereo, 32 kHz), taken before it was
/// retired. Image 4 is the title (Konami logo onward, 10.2 s), image 7 stage 1 (41.4 s, 396 commands). Skips without the capture.
/// </summary>
public class RenderRegressionTests
{
    private const double MasterClock = 21_477_272.7;   // NTSC main clock (the capture's clock column)

    [SkippableTheory]
    [InlineData(4, 325_468, "03af63dcabf4283757bb5b357a492b4701035060c938e2e95b19eaa619f39625")]
    [InlineData(7, 1_324_086, "76f9b086ca60d77e3ecb59cf0d119b4527a73100df4c3504838695f7deb76592")]
    public void RenderFromCapturedImageEqualsThePrototype(int image, int samples, string sha256)
    {
        var pcm = Render(image);
        Assert.Equal(samples, pcm.Length / 2);
        var bytes = new byte[pcm.Length * 2];
        Buffer.BlockCopy(pcm, 0, bytes, 0, bytes.Length);   // little-endian, as the WAV data chunk
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    /// <summary>The prototype's procedure for one upload image (tools/prototypes/spc-render/Program.cs, retired in M7 step 2).</summary>
    private static short[] Render(int image)
    {
        var rows = File.ReadAllLines(TestFiles.Capture(TestFiles.SoundStamp + ".csv")).Skip(1)
            .Select(l => l.Split(','))
            .Select(f => (Kind: f[0], Clock: long.Parse(f[2]), A: f[3], B: f[4]))
            .ToList();
        int i = rows.FindIndex(r => r.Kind == "upload" && r.B == image.ToString(CultureInfo.InvariantCulture));
        var up = rows[i];
        string prefix = TestFiles.Capture($"{TestFiles.SoundStamp}-{image}-spc.txt")[..^"spc.txt".Length];
        var state = File.ReadLines(prefix + "spc.txt").Select(l => l.Split(" = ")).ToDictionary(p => p[0], p => p[1]);
        int endIdx = rows.FindIndex(i + 1, r => r.Kind is "load" or "reset");
        var cmds = rows.Skip(i + 1).Take((endIdx < 0 ? rows.Count : endIdx) - i - 1).Where(r => r.Kind == "cmd").ToList();
        long endClock = endIdx >= 0 ? rows[endIdx].Clock : (cmds.Count > 0 ? cmds[^1].Clock : up.Clock) + (long)(MasterClock * 4);
        double seconds = (endClock - up.Clock) / MasterClock;

        var chip = SoundChip.FromSnapshot(File.ReadAllBytes(prefix + "spcram.bin"), File.ReadAllBytes(prefix + "dsp.bin"), state, TestFiles.BootRom());
        int entry = Convert.ToInt32(up.A, 16);
        int kick = (chip.PortIn[0] + 2) & 0xFF;
        chip.PortIn[2] = (byte)entry; chip.PortIn[3] = (byte)(entry >> 8); chip.PortIn[1] = 0; chip.PortIn[0] = (byte)kick;
        bool awaitingEcho = true;
        int next = 0;
        long total = (long)(seconds * SoundChip.ClockRate);
        while (chip.Clocks < total)
        {
            chip.Run(32);
            if (awaitingEcho && chip.PortOut[0] == kick) { chip.PortIn[0] = 0; awaitingEcho = false; }
            double now = chip.Clocks / (double)SoundChip.ClockRate;
            while (next < cmds.Count && (cmds[next].Clock - up.Clock) / MasterClock <= now)
            {
                chip.PortIn[0] = Convert.ToByte(cmds[next].A, 16);
                next++;
            }
        }
        Assert.False(awaitingEcho);
        return chip.TakeSamples();
    }
}
