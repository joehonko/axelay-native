using Axelay.Core.Objects;

/// <summary>
/// The sprite sweep (AXELAY_OAM_SWEEP=1, M5 steps 12ad and 12z9): over a whole capture run, compares the capture's sprite buffer
/// (b rows) with the port's sprites step by step. By sprite word (tile and attributes): what the capture shows more often than the
/// port (missing pictures) and the reverse; by position (12z9): of the sprites whose word both show, how many sit at the same
/// place (exact) or within <see cref="Near"/> pixels, so a sprite in the wrong place no longer counts as present.
/// Options: AXELAY_OAM_SWEEP_SHIFT (step distance, default per stage: <see cref="DefaultShift"/>), _PAIR (two steps added on each side, for the flicker phase),
/// _WORD=&lt;hex&gt; (the steps where one word's count differs), _NEAR (pixels, default 2), _PLACE=&lt;hex&gt; (the steps where one word's
/// sprites are not at the capture's places).
/// </summary>
sealed class OamSweep
{
    public const int Near = 2;
    public int Shift { get; }

    /// <summary>The step distance between the port's view and the capture's buffer that lines the run up (M5 step 12z9, found by
    /// trying 0-5: the one with all words in place): 1 for stages 1, 3 and 5, 3 for the side views 2 and 6 (their view shows the
    /// sprites two steps older), 4 for stage 4 (its run starts a step later). AXELAY_OAM_SWEEP_SHIFT overrides it.</summary>
    public static int DefaultShift(string stage) => stage switch { "stage2" or "stage6" => 3, "stage4" => 4, _ => 1 };

    public OamSweep(int shift = 1) => Shift = int.TryParse(Environment.GetEnvironmentVariable("AXELAY_OAM_SWEEP_SHIFT"), out var s) ? s : shift;
    readonly bool pair = Environment.GetEnvironmentVariable("AXELAY_OAM_SWEEP_PAIR") == "1";
    readonly int near = int.TryParse(Environment.GetEnvironmentVariable("AXELAY_OAM_SWEEP_NEAR"), out var n) ? n : Near;
    readonly int? watched = Environment.GetEnvironmentVariable("AXELAY_OAM_SWEEP_WORD") is { Length: > 0 } w ? System.Convert.ToInt32(w, 16) : null;
    readonly int? placeWatched = Environment.GetEnvironmentVariable("AXELAY_OAM_SWEEP_PLACE") is { Length: > 0 } p ? System.Convert.ToInt32(p, 16) : null;
    readonly int? dumpAt = int.TryParse(Environment.GetEnvironmentVariable("AXELAY_OAM_SWEEP_DUMP"), out var d) ? d : null;
    readonly int listFrom = int.TryParse(Environment.GetEnvironmentVariable("AXELAY_OAM_SWEEP_FROM"), out var lf) ? lf : 0;   // the per-step listings start at this frame
    int watchedShown, placeShown, steps;
    List<(int X, int Y, int Word)> lastTheirs = [], lastMine = [];
    readonly Dictionary<int, int> theirsTotal = [], mineTotal = [], matchedTotal = [], exactTotal = [], nearTotal = [];
    readonly Dictionary<int, (int Total, int Steps, int First, int Last)> missing = [], extra = [], misplaced = [];
    readonly Dictionary<int, int> alive = [];
    readonly Dictionary<int, Dictionary<int, int>> with = [];

    bool ended;

    /// <summary>Whether a step of the capture in this mode ($32) counts: play (6) up to the stage's clear ($0B); the setup (5), the
    /// weapon select (4), the ending ($0C) and the next stage a capture runs on into do not.</summary>
    public bool Counts(int mode)
    {
        if (mode == 0x0B) ended = true;
        return !ended && mode == 6;
    }

    public static OamSweep? FromEnvironment() => Environment.GetEnvironmentVariable("AXELAY_OAM_SWEEP") == "1" ? new OamSweep() : null;

    /// <summary>The visible sprites of a b row's buffer (hex: 512 bytes of entries, then the high table), X 0-511, Y 0-255.</summary>
    public static List<(int X, int Y, int Word)> Capture(string[] row)
    {
        var bytes = System.Convert.FromHexString(row[2] + row[3]);
        int entries = bytes.Length >= 544 ? 128 : 16;
        var list = new List<(int, int, int)>();
        for (int k = 0; k < entries; k++)
        {
            int y = bytes[k * 4 + 1];
            if (y is >= 224 and <= 240) continue;   // 240 = -16: off the top, as the port's Y > -16
            int x = bytes[k * 4] | (bytes[entries * 4 + k / 4] >> (2 * (k % 4)) & 1) << 8;
            if (x is >= 256 and <= 496) continue;   // off the sides (X 256-511 is -256..-1): not on screen
            int high = bytes[entries * 4 + k / 4] >> (2 * (k % 4));
            list.Add((bytes[k * 4] | (high & 1) << 8, y, bytes[k * 4 + 2] | bytes[k * 4 + 3] << 8));
        }
        return list;
    }

    /// <summary>The port's visible sprites in the buffer's units (X 0-511, Y 0-255), filtered as <see cref="Capture"/> (the port's Y is
    /// 0-255 too: 241-255 are the lines just above the top, which the hardware wraps; the old filter Y &lt; 224 dropped them).</summary>
    public static List<(int X, int Y, int Word)> Port(IEnumerable<OamEntry>? sprites) =>
        [.. (sprites ?? []).Where(s => (s.Y & 0xFF) is < 224 or > 240 && (s.X & 0x1FF) is < 256 or > 496).Select(s => (s.X & 0x1FF, s.Y & 0xFF, (int)s.Word))];

    /// <summary>One step: the capture's sprites, the port's, the enemy kinds alive (pool A + 0x100, pool B) and a note for the
    /// per-step listings.</summary>
    public void Compare(int frame, List<(int X, int Y, int Word)> theirsList, List<(int X, int Y, int Word)> mineList, IReadOnlyList<int> kinds, Func<string> note)
    {
        steps++;
        if (pair)
        {
            (var t0, var m0) = (lastTheirs, lastMine);
            (lastTheirs, lastMine) = (theirsList, mineList);
            theirsList = [.. theirsList, .. t0];
            mineList = [.. mineList, .. m0];
        }
        if (dumpAt == frame || watched is { } wd0 && frame >= listFrom && watchedShown < 40 && theirsList.Count(q => q.Word == wd0) != mineList.Count(q => q.Word == wd0))   // AXELAY_OAM_SWEEP_DUMP=<frame> (or each listed step of _WORD): the sprites only one side has (X,Y,word)
        {
            var t = theirsList.ToList(); var m = mineList.ToList();
            foreach (var q in theirsList) if (m.Remove(q)) t.Remove(q);
            Console.WriteLine($"dump {frame}: capture {theirsList.Count}, port {mineList.Count}; only the capture: {string.Join(" ", t.Select(q => $"{q.X},{q.Y},{q.Word:X4}"))}; only the port: {string.Join(" ", m.Select(q => $"{q.X},{q.Y},{q.Word:X4}"))}; {note()}");
        }
        var theirs = theirsList.GroupBy(s => s.Word).ToDictionary(g => g.Key, g => g.Count());
        var mine = mineList.GroupBy(s => s.Word).ToDictionary(g => g.Key, g => g.Count());
        if (watched is { } wd && frame >= listFrom && theirs.GetValueOrDefault(wd) != mine.GetValueOrDefault(wd) && watchedShown++ < 40)
            Console.WriteLine($"word {wd:X4} at {frame}: capture {theirs.GetValueOrDefault(wd)} port {mine.GetValueOrDefault(wd)}; {note()}");
        foreach (var (word, c) in theirs) theirsTotal[word] = theirsTotal.GetValueOrDefault(word) + c;
        foreach (var (word, c) in mine) mineTotal[word] = mineTotal.GetValueOrDefault(word) + c;
        foreach (var k in kinds) alive[k] = alive.GetValueOrDefault(k) + 1;
        foreach (var (word, c) in theirs) if (c > mine.GetValueOrDefault(word)) { if (!with.TryGetValue(word, out var wk)) with[word] = wk = []; foreach (var k in kinds) wk[k] = wk.GetValueOrDefault(k) + 1; }
        void Add(Dictionary<int, (int Total, int Steps, int First, int Last)> tally, int word, int c) =>
            tally[word] = tally.TryGetValue(word, out var t) ? (t.Total + c, t.Steps + 1, t.First, frame) : (c, 1, frame, frame);
        foreach (var (word, c) in theirs) if (c > mine.GetValueOrDefault(word)) Add(missing, word, c - mine.GetValueOrDefault(word));
        foreach (var (word, c) in mine) if (c > theirs.GetValueOrDefault(word)) Add(extra, word, c - theirs.GetValueOrDefault(word));

        // positions: per word, the sprites both show (the smaller count), how many of them sit at the capture's places exactly and
        // within the tolerance (greedy pairing; X wraps at 512, Y at 256)
        foreach (var (word, c) in theirs)
        {
            int both = Math.Min(c, mine.GetValueOrDefault(word));
            if (both == 0) continue;
            var t = theirsList.Where(s => s.Word == word).ToList();
            var m = mineList.Where(s => s.Word == word).ToList();
            int exact = 0;
            for (int a = t.Count - 1; a >= 0; a--)
                if (m.FindIndex(q => q.X == t[a].X && q.Y == t[a].Y) is var j and >= 0) { exact++; m.RemoveAt(j); t.RemoveAt(a); }
            int close = exact;
            int Dist(int d, int mod) => Math.Min(Math.Abs(d) % mod, mod - Math.Abs(d) % mod);
            for (int a = t.Count - 1; a >= 0; a--)
                if (m.FindIndex(q => Dist(q.X - t[a].X, 512) <= near && Dist(q.Y - t[a].Y, 256) <= near) is var j and >= 0) { close++; m.RemoveAt(j); t.RemoveAt(a); }
            matchedTotal[word] = matchedTotal.GetValueOrDefault(word) + both;
            exactTotal[word] = exactTotal.GetValueOrDefault(word) + Math.Min(exact, both);
            nearTotal[word] = nearTotal.GetValueOrDefault(word) + Math.Min(close, both);
            if (close < both)
            {
                Add(misplaced, word, both - close);
                if (placeWatched == word && placeShown++ < 40)
                    Console.WriteLine($"place {word:X4} at {frame}: capture {string.Join(" ", t.Select(q => $"{q.X},{q.Y}"))} port {string.Join(" ", m.Select(q => $"{q.X},{q.Y}"))}; {note()}");
            }
        }
    }

    string KindOf(int word) => with.TryGetValue(word, out var wk) && wk.Count > 0 && wk.OrderByDescending(k => k.Value).First().Key is var top
        ? (top >= 0x100 ? "A" : "B") + (top & 0xFF).ToString("X2") : "-";

    public void Report()
    {
        foreach (var g in missing.Where(p => p.Key != 0xF0F0 && p.Key != 0 && with.ContainsKey(p.Key) && with[p.Key].Count > 0).GroupBy(p => with[p.Key].OrderByDescending(k => k.Value).ThenBy(k => alive[k.Key]).First().Key).OrderByDescending(g => g.Sum(p => p.Value.Total)))
            Console.WriteLine($"kind {(g.Key >= 0x100 ? "A" : "B")}{g.Key & 0xFF:X2} alive {alive[g.Key]} missing {g.Sum(p => p.Value.Total)}: {string.Join(" ", g.OrderByDescending(p => p.Value.Total).Take(14).Select(p => $"{p.Key:X4}x{p.Value.Steps}@{p.Value.First}-{p.Value.Last}"))}");
        foreach (var (name, tally) in new[] { ("only the capture", missing), ("only the port", extra) })
        {
            Console.WriteLine($"{name}: {tally.Count} words, word total steps first-last");
            foreach (var (word, t) in tally.OrderByDescending(p => p.Value.Total).Take(120)) Console.WriteLine($"  {word:X4} {t.Total} {t.Steps} {t.First}-{t.Last}");
        }
        Console.WriteLine("net (capture total, port total) per word, capture ahead by 10 % or more:");
        foreach (var (word, c) in theirsTotal.Where(p => p.Key is not (0xF0F0 or 0) && p.Value - mineTotal.GetValueOrDefault(p.Key) > Math.Max(8, p.Value / 10)).OrderByDescending(p => p.Value - mineTotal.GetValueOrDefault(p.Key)).Take(150))
            Console.WriteLine($"  {word:X4} {c} {mineTotal.GetValueOrDefault(word)} kind {KindOf(word)}");
        Console.WriteLine($"net (port total, capture total) per word, port ahead by 10 % or more:");
        foreach (var (word, c) in mineTotal.Where(p => p.Key is not (0xF0F0 or 0) && p.Value - theirsTotal.GetValueOrDefault(p.Key) > Math.Max(8, p.Value / 10)).OrderByDescending(p => p.Value - theirsTotal.GetValueOrDefault(p.Key)).Take(60))
            Console.WriteLine($"  {word:X4} {c} {theirsTotal.GetValueOrDefault(word)}");
        Console.WriteLine($"placed (both show the word, exact place, within {near} px) per word, misplaced by 10 % or more:");
        foreach (var (word, m) in matchedTotal.Where(p => p.Key is not (0xF0F0 or 0) && p.Value - nearTotal[p.Key] > Math.Max(8, p.Value / 10)).OrderByDescending(p => p.Value - nearTotal[p.Key]).Take(80))
            Console.WriteLine($"  {word:X4} {m} {exactTotal[word]} {nearTotal[word]} kind {KindOf(word)} steps {misplaced[word].Steps} {misplaced[word].First}-{misplaced[word].Last}");
        int all = theirsTotal.Where(p => p.Key is not (0xF0F0 or 0)).Sum(p => p.Value), allMine = mineTotal.Where(p => p.Key is not (0xF0F0 or 0)).Sum(p => p.Value);
        int both = matchedTotal.Where(p => p.Key is not (0xF0F0 or 0)).Sum(p => p.Value), ex = exactTotal.Where(p => p.Key is not (0xF0F0 or 0)).Sum(p => p.Value), ne = nearTotal.Where(p => p.Key is not (0xF0F0 or 0)).Sum(p => p.Value);
        Console.WriteLine($"sweep summary: {steps} steps, capture {all} sprites, port {allMine}, same word {both} ({100.0 * both / Math.Max(1, all):F1} %), exact place {ex} ({100.0 * ex / Math.Max(1, both):F1} % of those), within {near} px {ne} ({100.0 * ne / Math.Max(1, both):F1} %)");
    }
}
