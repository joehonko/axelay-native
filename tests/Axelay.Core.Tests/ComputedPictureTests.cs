using System.Text.Json;
using Axelay.Core.Tests.Replay;

namespace Axelay.Core.Tests;

/// <summary>M13: enemies that pick their sprite definition by calculation (a base plus a heading, height or flicker) must find every
/// definition in the base pack's frames.json. A missing one is drawn as a blank placeholder tile (SpriteDefinitions), the stray tile the
/// user saw on stage 6's ceiling turret. The ranges are the reachable ones of the Core handlers named.</summary>
public class ComputedPictureTests
{
    public static TheoryData<string, int, int, int> Ranges => new()
    {
        { "stage 6 ceiling turret $1B (Step1B)", 0xC84B, 0xC85B, 4 },
        { "stage 6 floor turret $1B (Step1B)", 0xC863, 0xC873, 4 },
        { "stage 6 turret wrecks", 0xC85F, 0xC85F, 4 },
        { "stage 6 turret wrecks", 0xC877, 0xC877, 4 },
        { "stage 6 hull parts", 0xC4FB, 0xC54F, 4 },
        { "stage 6 carrier shot $33 (StepShot33)", 0xC95F, 0xC963, 4 },
        { "stage 6 rocket $1C / $E2 headings (Step1C, StepE2)", 0xC96F, 0xC9AB, 4 },
        { "stage 6 path flyer headings", 0xCA23, 0xCA5F, 4 },
        { "stage 6 arm pieces", 0xCBD7, 0xCBE3, 4 },
        { "stage 6 headings at $CAB7", 0xCAB7, 0xCAF3, 4 },
        { "stage 6 drone $BD idle", 0xD2EF, 0xD30B, 4 },
        { "stage 3 pod $38 rising", 0xB487, 0xB4A3, 4 },
        { "stage 3 pool A $3F flyer (Step3F)", 0xB517, 0xB55F, 4 },
    };

    [SkippableTheory]
    [MemberData(nameof(Ranges))]
    public void EveryComputedPictureIsInThePack(string what, int first, int last, int step)
    {
        string file = Path.Combine(ShipCapture.RepoRoot(), "assets", "base", "frames.json");
        Skip.IfNot(File.Exists(file), "no base pack");
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var have = new HashSet<string>();
        foreach (var d in doc.RootElement.GetProperty("definitions").EnumerateArray())
            have.Add(d.GetProperty("address").GetString()!);
        var missing = new List<string>();
        for (int a = first; a <= last; a += step)
            if (!have.Contains($"$01:{a:X4}")) missing.Add($"${a:X4}");
        Assert.True(missing.Count == 0, $"{what}: missing {string.Join(" ", missing)}");
    }
}
