using Axelay.Core.Sound;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// M7 step 3: what the original asked of the sound side, per logic step (tools/mesen/log-stage.lua and log-flow.lua "snd" rows:
/// every call of the push $00:9C0E with its byte, the queue reset $00:9BD2, the loads $00:809A and $00:8115), from the captures in
/// captures/pushes-*/ (git-ignored; captures/pushes-20261119/run-stages.sh and run-flow.sh). The "upload" rows (the receiver starting)
/// are not compared: the port's host does that part.
/// </summary>
public static class SoundCapture
{
    /// <summary>One snd row as a request (null for the rows not compared).</summary>
    public static SoundEvent? Event(string[] f) => f[2] switch
    {
        "push" => new SoundEvent(SoundEventKind.Push, Convert.ToInt32(f[3], 16)),
        "reset" => new SoundEvent(SoundEventKind.Reset, 0),
        "load" => new SoundEvent(SoundEventKind.Load, Convert.ToInt32(f[3], 16)),
        "defer" => new SoundEvent(SoundEventKind.LoadDeferred, Convert.ToInt32(f[3], 16)),
        _ => null,
    };

    /// <summary>The newest captures/pushes-*/&lt;relative&gt; file, or null.</summary>
    public static string? Find(string relative)
    {
        var captures = Path.Combine(ShipCapture.RepoRoot(), "captures");
        if (!Directory.Exists(captures)) return null;
        return Directory.GetDirectories(captures, "pushes-*").OrderByDescending(Path.GetFileName)
            .Select(d => Path.Combine(d, relative)).FirstOrDefault(File.Exists);
    }

    /// <summary>A log-stage sound capture's steps: by the l row's frame, the requests made before it since the l row before (the step's,
    /// and between steps the idle loop's). Null when none of the files has a sound capture.</summary>
    public static StageSounds? ForStage(IEnumerable<string> stageFiles)
    {
        var steps = new Dictionary<int, List<SoundEvent>>();
        bool any = false;
        var twice = new HashSet<int>();
        foreach (var file in stageFiles)
        {
            var dir = Path.GetFileName(Path.GetDirectoryName(file)!);
            var sound = Find(Path.Combine(dir, Path.GetFileName(file)));
            if (sound == null) continue;
            any = true;
            var pending = new List<SoundEvent>();
            int last = -1;
            foreach (var line in File.ReadLines(sound))
            {
                if (line.StartsWith("snd,"))
                {
                    if (Event(line.Split(',')) is { } e) pending.Add(e);
                }
                else if (line.StartsWith("l,"))
                {
                    int frame = int.Parse(line.AsSpan(2, line.IndexOf(',', 2) - 2));
                    if (!steps.TryAdd(frame, pending)) twice.Add(frame);   // two steps logged at one frame (a step that ran over): not compared
                    pending = [];
                    last = frame;
                }
            }
            // the segment's last step ran without the original's buttons (its f row is not in the file the rerun replays): not compared
            if (last >= 0) steps.Remove(last);
            foreach (int f in twice) steps.Remove(f);
        }
        return any ? new StageSounds(steps) : null;
    }

    /// <summary>A log-flow sound capture's steps: by the frame of the s row a step leads to (the state after it), the requests made between
    /// that s row and the one before (the step that ran from the earlier row). Null without the file.</summary>
    public static Dictionary<int, List<SoundEvent>>? ForFlow(string run)
    {
        var file = Find(Path.Combine("flow", run, "flow.csv"));
        if (file == null) return null;
        var steps = new Dictionary<int, List<SoundEvent>>();
        var twice = new HashSet<int>();
        var pending = new List<SoundEvent>();
        foreach (var line in File.ReadLines(file))
        {
            if (line.StartsWith("snd,"))
            {
                if (Event(line.Split(',')) is { } e) pending.Add(e);
            }
            else if (line.StartsWith("s,"))
            {
                int frame = int.Parse(line.AsSpan(2, line.IndexOf(',', 2) - 2));
                if (!steps.TryAdd(frame, pending)) twice.Add(frame);
                pending = [];
            }
        }
        foreach (int f in twice) steps.Remove(f);
        return steps;
    }

    /// <summary>Whether <paramref name="part"/> is <paramref name="whole"/> with some entries left out (in order).</summary>
    public static bool IsSubsequence(IReadOnlyList<SoundEvent> part, IReadOnlyList<SoundEvent> whole)
    {
        int k = 0;
        foreach (var e in whole) if (k < part.Count && part[k] == e) k++;
        return k == part.Count;
    }

    public static string Show(IEnumerable<SoundEvent> events) => "[" + string.Join(", ", events) + "]";

    private static SoundTables? _tables;

    /// <summary>The base pack's sound tables as the game's host builds them (sets by their bank-$01 list address).</summary>
    public static SoundTables Tables() => _tables ??= Build();

    private static SoundTables Build()
    {
        var root = Path.Combine(ShipCapture.RepoRoot(), "assets", "base");
        if (!File.Exists(Path.Combine(root, "sound.json"))) return SoundTables.None;
        var s = Axelay.Assets.Pack.Pack.Load(root).Sound()!.File;
        static int List(string set) => Convert.ToInt32(set[^4..], 16);   // "$01:801B"
        return new SoundTables([.. s.Stages.OrderBy(t => t.Index).Select(t => (List(t.Set), t.Music, t.Fourth))],
            s.Script.ToDictionary(t => t.Argument, t => List(t.Set)), [.. s.Songs.Select(t => (t.Id, t.Music, List(t.Set)))]);
    }
}

/// <summary>
/// The per-step comparison of a stage replay's sound requests (<see cref="StageRun.Sound"/>'s <see cref="SoundQueue.Requested"/>) with a
/// sound capture: exact on steps where only ported code ran; on steps where a stand-in or an adoption stood for code not ported, the
/// port's requests must still appear in the original's in order (the missing ones are that code's).
/// </summary>
public sealed class StageSounds(Dictionary<int, List<SoundEvent>> steps)
{
    public int Compared { get; private set; }
    public int Events { get; private set; }
    public int Excused { get; private set; }
    public List<string> Mismatches { get; } = [];

    /// <summary>The requests the stand-ins' steps had that the port did not make, counted by command.</summary>
    public SortedDictionary<string, int> Missing { get; } = [];

    public void Check(int frame, IReadOnlyList<SoundEvent> port, bool standInRan)
    {
        if (!steps.TryGetValue(frame, out var original)) return;
        Compared++;
        Events += original.Count;
        if (port.SequenceEqual(original)) return;
        if (standInRan && SoundCapture.IsSubsequence(port, original))
        {
            Excused++;
            foreach (var e in original.Except(port)) Missing[e.ToString()] = Missing.GetValueOrDefault(e.ToString()) + 1;
            return;
        }
        if (Mismatches.Count < 20) Mismatches.Add($"frame {frame}: original {SoundCapture.Show(original)}, port {SoundCapture.Show(port)}" + (standInRan ? " (stand-ins ran)" : ""));
    }

    public string Summary() => $"sound: {Compared} steps compared ({Events} requests), {Excused} with stand-ins excused" +
        (Missing.Count > 0 ? " (missing there: " + string.Join(", ", Missing.Select(m => $"{m.Key} x{m.Value}")) + ")" : "") +
        $", {Mismatches.Count} mismatches" + (Mismatches.Count > 0 ? ":\n  " + string.Join("\n  ", Mismatches) : "");
}
