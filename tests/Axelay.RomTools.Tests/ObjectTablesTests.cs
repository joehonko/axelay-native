namespace Axelay.RomTools.Tests;

/// <summary>Object tables read from the ROM (docs/ship-findings.md section 6) against the headless capture's RAM dumps.</summary>
public class ObjectTablesTests
{
    private const string GroundDump = "ship-20261012/ground-20261017-005615-120.bin";

    /// <summary>Stage 1's ground table built from the ROM equals the $7E:FC00-$FFFF the game used (dump 120 frames after
    /// the save-state load; unchanged at frame 3000).</summary>
    [SkippableFact]
    public void Stage1GroundEqualsTheCapturedTable()
    {
        var table = ObjectTables.Stage1Ground(TestFiles.Rom());
        Assert.Equal(File.ReadAllBytes(TestFiles.Capture(GroundDump)), table);
        Assert.Equal(77, table.Count(b => b == 1));
        Assert.DoesNotContain((byte)2, table);
    }

    [SkippableFact]
    public void MotionTablesAreSineShaped()
    {
        var t = ObjectTables.Read(TestFiles.Rom());
        Assert.All(new[] { t.SineE129, t.SineE329, t.SineE529 }, s =>
        {
            Assert.Equal(256, s.Length);
            Assert.Equal(0, s[0]);
            Assert.True(s[64] > 0 && s[192] < 0, $"{s[64]} {s[192]}");
            Assert.Equal(s[64], -s[192]);
        });
        Assert.Equal(256, t.Perspective.Length);
    }
}
