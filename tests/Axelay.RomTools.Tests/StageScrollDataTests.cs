namespace Axelay.RomTools.Tests;

/// <summary>Stage 1's scroll data read from the ROM against the M2 captures (docs/scroll-findings.md).</summary>
public class StageScrollDataTests
{
    private const string ScrollCapture = "scroll-20261011/scroll-20261011-205332.csv";

    /// <summary>The curves the game built in RAM ($7E:EC00/$EE00, the capture's "c" row) equal the ROM-derived ones,
    /// in the HDMA layout the game uses: $20 + sky word, $E0 + lines 32-127, $E0 + lines 128-223, 0.</summary>
    [SkippableFact]
    public void CurvesEqualTheCapturedOnes()
    {
        var data = StageScrollData.Stage1(TestFiles.Rom());
        var row = File.ReadLines(TestFiles.Capture(ScrollCapture)).First(l => l.StartsWith("c,")).Split(',');
        Assert.Equal(Layout(data, data.CurveBg1), Convert.FromHexString(row[2]));
        Assert.Equal(Layout(data, data.CurveBg2), Convert.FromHexString(row[3]));
        Assert.Equal((32, 454), (data.SkyLines, data.SkyScroll));
    }

    [SkippableFact]
    public void SpeedsAndRampsAreTheOnesSeenInStage1()
    {
        var data = StageScrollData.Stage1(TestFiles.Rom());
        Assert.Equal(0x0800, data.StartSpeed);
        Assert.Equal((0x00C0, 0x0800, 0x1D0), (data.Bg1SpeedAfterTrigger, data.Bg2SpeedAfterTrigger, data.TriggerDistance));
        Assert.Equal(new SpeedRamp(0x0080, -1), data.Ramps[0]);   // script command 25, argument 0: BG2 8 -> 0.5 px per step
        Assert.Equal(9, data.Ramps.Length);
        Assert.Equal(7, data.BrightnessBase);
    }

    /// <summary>The haze table copied into RAM equals the snapshot's channel 3 table and the headless capture's copy; per
    /// line: nothing on the sky lines, white from intensity 31 down to 0 on lines 32-63, then intensity 0.</summary>
    [SkippableFact]
    public void HazeEqualsTheCapturedTable()
    {
        var rom = TestFiles.Rom();
        var romBytes = Enumerable.Range(0, 36).Select(i => rom.Byte(0x01, 0x861A + i)).ToArray();
        var snapshot = File.ReadAllBytes(TestFiles.Capture(TestFiles.SnapshotPrefix + "-hdma-ch3.bin"));
        Assert.Equal(romBytes, snapshot.Take(36).ToArray());
        var haze = StageScrollData.Stage1(rom).Haze;
        for (int l = 0; l < 224; l++)
            Assert.Equal(l < 32 ? 0x00 : l < 64 ? 0xFF - (l - 32) : 0xE0, haze[l]);
    }

    /// <summary>The backdrop table is read straight from ROM by HDMA; the snapshot's channel 5 table holds the same bytes.</summary>
    [SkippableFact]
    public void BackdropEqualsTheSnapshotTable()
    {
        var rom = TestFiles.Rom();
        var snapshot = File.ReadAllBytes(TestFiles.Capture(TestFiles.SnapshotPrefix + "-hdma-ch5.bin"));
        var romBytes = Enumerable.Range(0, 76).Select(i => rom.Byte(0x1E, 0xFAB7 + i)).ToArray();
        Assert.Equal(romBytes, snapshot.Take(76).ToArray());
        var backdrop = StageScrollData.Stage1(rom).Backdrop;
        Assert.Equal(snapshot[1] | snapshot[2] << 8, backdrop[0]);
        Assert.Equal(backdrop[36], backdrop[223]);   // the last colour stays after the table ends
    }

    /// <summary>Stage 3's scroll inputs as the ROM holds them (stage3-findings.md section 9; the replay in
    /// Stage3ScrollReplayTests checks them against the capture): BG2 starts at $0300, the trigger measures BG1, the speeds after
    /// it are entry 2 of $01:8E7B, the sideways scroll is held to 255 pixels with 256 added, and the curves are stage 1's.</summary>
    [SkippableFact]
    public void Stage3ScrollInputsAreTheOnesSeenInStage3()
    {
        var rom = TestFiles.Rom();
        var data = StageScrollData.Stage3(rom);
        Assert.Equal((0x0800, 0x0300), (data.StartSpeed, data.Bg2StartSpeed));
        Assert.Equal((0x0100, 0x0078, 0x1D0), (data.Bg1SpeedAfterTrigger, data.Bg2SpeedAfterTrigger, data.TriggerDistance));
        Assert.True(data.TriggerOnBg1);
        Assert.Equal((255, 256), (data.HorizontalRange, data.HorizontalBase));
        Assert.Equal(StageScrollData.Stage1(rom).CurveBg1, data.CurveBg1);
        Assert.Equal(0x28C6 & 0x7FFF, data.Backdrop[0]);   // the sky table's first colour ($1E:FB04)
        Assert.Equal(0x6739, data.Backdrop[39]);
        Assert.Equal(0, data.Backdrop[40]);
        Assert.Equal((0xE0, 0xFF, 0xFF, 0xE0), (data.Haze[0], data.Haze[31], data.Haze[32], data.Haze[63]));   // up and down over lines 0-63
    }

    /// <summary>Stage 5's scroll inputs as the ROM holds them (stage5-findings.md section 9; Stage5ScrollReplayTests checks them against the
    /// capture): stage 1's trigger (BG2 travelled $1D0, $00:FA41), the speeds after it are entry 4 of $01:8E7B, the sky table is $1E:FB59, the
    /// haze $01:86A6 (66 bytes, then zeros) and the colour rings are 5 words each.</summary>
    [SkippableFact]
    public void Stage5ScrollInputsAreTheOnesSeenInStage5()
    {
        var rom = TestFiles.Rom();
        var data = StageScrollData.Stage5(rom);
        Assert.Equal((0x0800, 0x1D0, false), (data.StartSpeed, data.TriggerDistance, data.TriggerOnBg1));
        Assert.Equal(StageScrollData.Stage1(rom).CurveBg1, data.CurveBg1);
        Assert.Equal((0xEF, 0xE0, 0), (data.Haze[32], data.Haze[47], data.Haze[48]));   // falling over lines 32-47 (the capture's $7E:F400), then 0
        Assert.Equal(0, data.Haze[223]);
        var (pulse, forward, reverse) = StageScrollData.Stage5Colours(rom);
        Assert.Equal([0x0032, 0x004E, 0x002A, 0x0007, 0x0044], pulse);
        Assert.Equal([0x059F, 0x08DA, 0x0055, 0x0090, 0x006F], forward);
        Assert.Equal([0x057E, 0x091D, 0x00B9, 0x0075, 0x0031], reverse);
    }

    private static byte[] Layout(StageScrollTables data, int[] curve)
    {
        var b = new byte[0x186];
        b[0] = (byte)data.SkyLines; b[1] = (byte)data.SkyScroll; b[2] = (byte)(data.SkyScroll >> 8); b[3] = 0xE0; b[0xC4] = 0xE0;
        for (int l = 32; l < 224; l++)
        {
            int o = l < 128 ? 4 + 2 * (l - 32) : 0xC5 + 2 * (l - 128);
            b[o] = (byte)curve[l]; b[o + 1] = (byte)(curve[l] >> 8);
        }
        return b;
    }
}
