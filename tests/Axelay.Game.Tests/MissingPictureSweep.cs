using Axelay.Assets.Pack;
using Axelay.Core.Player;

namespace Axelay.Game.Tests;

// research probe (M13): play every stage at every level with fire held and a few movement patterns, and list the sprite
// definitions the pack lacks (SpriteDefinitions.Missing: drawn as a blank placeholder). Run by hand.
public class MissingPictureSweep
{
    [Fact(Skip = "research probe; run by hand (writes %TEMP%/axelay-missing.txt)")]
    public void Log()
    {
        string? folder = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && folder == null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "assets", "base", "manifest.json"))) folder = Path.Combine(d.FullName, "assets", "base");
        var pack = Pack.Load(folder!);
        var lines = new List<string>();
        Pad[] moves = [Pad.None, Pad.Up, Pad.Down, Pad.Left, Pad.Right];
        for (int stage = 1; stage <= 6; stage++)
            for (int level = 0; level <= 3; level++)
                for (int pattern = 0; pattern < 3; pattern++)
                {
                    var s = new StageSession(pack, "stage1", powerOn: true, holdLives: true);
                    s.Flow.SetPracticeLevel(level);
                    s.Flow.StartAtPlay(stage - 1);
                    var seen = new HashSet<int>(s.Run.Sprites.Definitions.Missing);
                    for (int i = 0; i < 40000 && s.Flow.InPlay; i++)
                    {
                        // pattern 0 stays put; 1 sweeps up and down; 2 wanders all ways
                        Pad move = pattern switch
                        {
                            0 => Pad.None,
                            1 => (i / 90 % 2 == 0) ? Pad.Up : Pad.Down,
                            _ => moves[i / 37 % moves.Length],
                        };
                        s.Step(move | (i % 2 == 0 ? Pad.B : Pad.None));
                        s.Run.Ship.Lives = 3;
                        foreach (int m in s.Run.Sprites.Definitions.Missing)
                            if (seen.Add(m)) lines.Add($"stage {stage} level {level} pattern {pattern} step {i}: missing {m:X4}");
                    }
                }
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "axelay-missing.txt"), lines);
    }
}
