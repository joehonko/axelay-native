using Axelay.Assets.Pack;
using Axelay.Core.Flow;
using Axelay.Core.Sound;
using Axelay.Core.Stage;

namespace Axelay.Game.Tests;

// temporary research probe (M9 step 5 refinement): the classic game's sound requests around each boss, no buttons, lives held
public class SoundAroundBossProbe
{
    [Fact(Skip = "research probe; run by hand (writes %TEMP%/axelay-boss-sound.txt)")]
    public void Log()
    {
        string? folder = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && folder == null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "assets", "base", "manifest.json"))) folder = Path.Combine(d.FullName, "assets", "base");
        var pack = Pack.Load(folder!);
        var lines = new List<string>();
        for (int stage = 1; stage <= 6; stage++)
        {
            var s = new StageSession(pack, "stage1", powerOn: true, holdLives: true);
            s.Flow.StartAtPlay(stage - 1);
            var targets = BossRush.Targets(stage - 1);
            var seen = new HashSet<int>();
            var gone = new Dictionary<int, int>();
            for (int i = 0; i < 40000 && s.Flow.InPlay; i++)
            {
                s.Step(i % 2 == 0 ? Axelay.Core.Player.Pad.B : Axelay.Core.Player.Pad.None);
                var ev = s.TakeSoundEvents();
                var present = targets.Where(t => s.Run.Enemies.PoolA.Slots.Concat(s.Run.Enemies.PoolB.Slots).Any(r => !r.IsFree && r.Kind == t)).ToList();
                foreach (var t in present) if (seen.Add(t)) lines.Add($"stage {stage} step {i}: boss {t:X2} appears");
                foreach (var t in seen) if (!present.Contains(t) && !gone.ContainsKey(t)) { gone[t] = i; lines.Add($"stage {stage} step {i}: boss {t:X2} gone"); }
                var interesting = ev.Where(e => e.Kind != SoundEventKind.Push || e.Value >= 0x40).ToList();
                if (interesting.Count > 0) lines.Add($"stage {stage} step {i}: {string.Join(" ", interesting.Select(e => e.Kind == SoundEventKind.Push ? $"{e.Value:X2}" : $"{e.Kind}:{e.Value:X4}"))}");

            }
        }
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "axelay-boss-sound.txt"), lines);
    }
}
