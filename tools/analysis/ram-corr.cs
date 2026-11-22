// ram-corr.cs: offline analysis of a log-wram-delta.lua capture (Spike C helper).
// Rebuilds work RAM frame by frame from the base snapshot plus the per-frame changes, then reports
//   1. byte addresses that count up by one almost every frame (frame counter candidates)
//   2. 16-bit values whose change per frame follows Left/Right (ship X candidates) and Up/Down (ship Y candidates)
// Usage: dotnet run tools/analysis/ram-corr.cs -- <delta file> [top N]
// Output is evidence for rom-notes.md (Hypothesis until checked in Mesen's debugger), never a proof.
using System.Globalization;

var path = args[0];
int top = args.Length > 1 ? int.Parse(args[1]) : 12;

byte[]? ram = null;
int size = 0;
var frames = new List<byte[]>();     // RAM at the end of each frame number (index = frame number)
var buttons = new List<string>();
int lastFrame = -1;

foreach (var line in File.ReadLines(path))
{
    if (line.StartsWith("# range"))
    {
        size = int.Parse(line.Split(' ')[3]);
        continue;
    }
    if (line.StartsWith("#")) continue;
    if (line.StartsWith("base,"))
    {
        var parts = line.Split(',');
        ram = Convert.FromHexString(parts[2]);
        continue;
    }
    if (!line.StartsWith("d,") || ram == null) continue;
    var f = line.Split(',', 4);
    int frame = int.Parse(f[1]);
    // frames without any change or input are not logged: they repeat the previous state
    while (lastFrame + 1 < frame)
    {
        frames.Add((byte[])ram.Clone());
        buttons.Add("............");
        lastFrame++;
    }
    if (f[3].Length > 0)
        foreach (var ch in f[3].Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = ch.Split(':');
            ram[int.Parse(kv[0], NumberStyles.HexNumber)] = byte.Parse(kv[1], NumberStyles.HexNumber);
        }
    frames.Add((byte[])ram.Clone());
    buttons.Add(f[2]);
    lastFrame = frame;
}
Console.WriteLine($"frames rebuilt: {frames.Count}, range size {size}");

// 1. frame counter candidates
var counters = new List<(int addr, double share)>();
for (int a = 0; a < size; a++)
{
    int up = 0;
    for (int i = 1; i < frames.Count; i++)
        if ((byte)(frames[i][a] - frames[i - 1][a]) == 1) up++;
    double share = up / (double)(frames.Count - 1);
    if (share > 0.5) counters.Add((a, share));
}
Console.WriteLine("\nframe counter candidates (+1 per frame, share of frames):");
foreach (var c in counters) Console.WriteLine($"  ${c.addr:X4}  {c.share:P1}");

// 2. directional candidates (16-bit little-endian words)
bool Held(int i, char c) => buttons[i].Contains(c);
void Report(string title, char neg, char pos)
{
    var rows = new List<(int addr, double pNeg, double pPos, double pIdle, int nNeg, int nPos, int nIdle)>();
    for (int a = 0; a + 1 < size; a++)
    {
        int nNeg = 0, nPos = 0, nIdle = 0, okNeg = 0, okPos = 0, okIdle = 0;
        for (int i = 1; i < frames.Count; i++)
        {
            int cur = frames[i][a] | frames[i][a + 1] << 8;
            int prev = frames[i - 1][a] | frames[i - 1][a + 1] << 8;
            int v = (short)(cur - prev);
            bool hn = Held(i, neg), hp = Held(i, pos);
            if (hn && !hp) { nNeg++; if (v < 0 && v > -64) okNeg++; }
            else if (hp && !hn) { nPos++; if (v > 0 && v < 64) okPos++; }
            else if (!hn && !hp) { nIdle++; if (v == 0) okIdle++; }
        }
        if (nNeg < 20 || nPos < 20) continue;
        rows.Add((a, okNeg / (double)nNeg, okPos / (double)nPos, okIdle / (double)Math.Max(1, nIdle), nNeg, nPos, nIdle));
    }
    Console.WriteLine($"\n{title}: word changes by -1..-63 when '{neg}' held, +1..+63 when '{pos}' held, 0 when neither");
    foreach (var r in rows.OrderByDescending(r => Math.Min(r.pNeg, r.pPos) * r.pIdle).Take(top))
        Console.WriteLine($"  ${r.addr:X4}  neg {r.pNeg:P0} (n={r.nNeg})  pos {r.pPos:P0} (n={r.nPos})  idle-unchanged {r.pIdle:P0} (n={r.nIdle})");
}
Report("X candidates (Left/Right)", 'L', 'R');
Report("Y candidates (Up/Down)", 'U', 'D');

// 3. optional series dump: dotnet run tools/analysis/ram-corr.cs -- <file> <top> series <hexaddr,hexaddr,...> <fromFrame> <toFrame>
if (args.Length >= 6 && args[2] == "series")
{
    var addrs = args[3].Split(',').Select(s => int.Parse(s, NumberStyles.HexNumber)).ToArray();
    int from = int.Parse(args[4]), to = Math.Min(int.Parse(args[5]), frames.Count - 1);
    Console.WriteLine("\nframe buttons      " + string.Join(" ", addrs.Select(a => $"${a:X4}(w)")));
    for (int i = from; i <= to; i++)
        Console.WriteLine($"{i,5} {buttons[i]} " + string.Join("  ", addrs.Select(a => $"{(frames[i][a] | frames[i][a + 1] << 8):X4}")));
}

// 4. segment analysis: runs of identical button states (default: at least 15 frames). Lists them, then for each
// 16-bit word the net change over each run; a word is a ship-axis candidate when its net change has the same
// sign across all runs of one direction and the opposite sign for the opposite direction.
// Enable with: ... -- <file> <top> segments [minLen]
if (args.Length >= 3 && args[2] == "segments")
{
    int minLen = args.Length > 3 ? int.Parse(args[3]) : 15;
    var segs = new List<(int start, int len, string b)>();
    int s = 0;
    for (int i = 1; i <= frames.Count; i++)
        if (i == frames.Count || buttons[i] != buttons[s])
        {
            if (i - s >= minLen) segs.Add((s, i - s, buttons[s]));
            s = i;
        }
    Console.WriteLine($"\nruns of >= {minLen} identical-button frames: {segs.Count}");
    foreach (var g in segs) Console.WriteLine($"  frames {g.start,5}..{g.start + g.len - 1,5} ({g.len,3})  {g.b}");

    var dirs = new Dictionary<string, (char neg, char pos)> { ["X"] = ('L', 'R'), ["Y"] = ('U', 'D') };
    foreach (var (axis, (neg, pos)) in dirs)
    {
        var negSegs = segs.Where(g => g.b.Contains(neg) && !g.b.Contains(pos) && !g.b.Contains(axis == "X" ? 'U' : 'L') && !g.b.Contains(axis == "X" ? 'D' : 'R')).ToList();
        var posSegs = segs.Where(g => g.b.Contains(pos) && !g.b.Contains(neg) && !g.b.Contains(axis == "X" ? 'U' : 'L') && !g.b.Contains(axis == "X" ? 'D' : 'R')).ToList();
        Console.WriteLine($"\n{axis} axis: {negSegs.Count} runs with only '{neg}', {posSegs.Count} runs with only '{pos}'");
        if (negSegs.Count == 0 || posSegs.Count == 0) continue;
        var scored = new List<(int a, double score, string detail)>();
        for (int a = 0; a + 1 < size; a++)
        {
            int Net(( int start, int len, string b) g) => (short)((frames[g.start + g.len - 1][a] | frames[g.start + g.len - 1][a + 1] << 8) - (frames[g.start][a] | frames[g.start][a + 1] << 8));
            var nn = negSegs.Select(g => Net(g)).ToList();
            var pp = posSegs.Select(g => Net(g)).ToList();
            double agree = (nn.Count(v => v < 0) + pp.Count(v => v > 0)) / (double)(nn.Count + pp.Count);
            double mag = (nn.Select(Math.Abs).Average() + pp.Select(Math.Abs).Average()) / 2;
            if (agree >= 0.8 && mag >= 1)
                scored.Add((a, agree + Math.Min(mag, 200) / 1000.0, $"agree {agree:P0}, mean |net| {mag:F1}, '{neg}' nets [{string.Join(",", nn)}], '{pos}' nets [{string.Join(",", pp)}]"));
        }
        foreach (var r in scored.OrderByDescending(r => r.score).Take(top))
            Console.WriteLine($"  ${r.a:X4}  {r.detail}");
    }
}

// 5. histogram of per-frame byte differences for the best counter candidate (shows lag frames: difference 0, or 2 after one)
if (counters.Count > 0)
{
    int ca = counters.OrderByDescending(c => c.share).First().addr;
    var hist = new SortedDictionary<int, int>();
    for (int i = 1; i < frames.Count; i++)
    {
        int d = (byte)(frames[i][ca] - frames[i - 1][ca]);
        hist[d] = hist.GetValueOrDefault(d) + 1;
    }
    Console.WriteLine($"\nper-frame change of ${ca:X4}: " + string.Join(", ", hist.Select(kv => $"+{kv.Key} x{kv.Value}")));
}

if (counters.Count > 0)
{
    int ca = counters.OrderByDescending(c => c.share).First().addr;
    var ranges = new List<string>();
    int st = -1, prevI = -1;
    for (int i = 1; i <= frames.Count; i++)
    {
        bool zero = i < frames.Count && frames[i][ca] == frames[i - 1][ca];
        if (zero && st < 0) st = i;
        if (!zero && st >= 0) { ranges.Add(st == i - 1 ? $"{st}" : $"{st}-{i - 1}"); st = -1; }
        prevI = i;
    }
    Console.WriteLine($"frames where ${ca:X4} did not change ({ranges.Count} ranges): " + string.Join(" ", ranges.Take(60)));
}
