// ship-find.cs: matches on-screen sprite positions (OAM) with work-RAM values in a log-wram-delta.lua capture that
// includes sprite rows and save-state loads (Spike C helper).
//   1. rebuilds RAM and OAM per frame (a new "epoch" starts after each save-state load)
//   2. over runs of one held direction, finds the sprites whose X (Left/Right) or Y (Up/Down) moves the right way
//   3. correlates the best sprite's position with every RAM byte/word (Pearson r) to name the variable behind it
// Usage: dotnet run tools/analysis/ship-find.cs -- <delta file> [top N]
// Results are Hypothesis until confirmed in Mesen's debugger.
using System.Globalization;

var path = args[0];
int top = args.Length > 1 ? int.Parse(args[1]) : 8;

var fr = new List<(int epoch, byte[] ram, byte[] oam, string btn)>();
byte[] ram = Array.Empty<byte>(), oam = Array.Empty<byte>();
string btn = "............";
int epoch = 0, cur = -1;
bool curHas = false;

void Emit()
{
    if (curHas) fr.Add((epoch, (byte[])ram.Clone(), (byte[])oam.Clone(), btn));
    curHas = false;
    btn = "............";
}
void Advance(int to)
{
    // frames not mentioned in the log repeat the previous state
    if (cur >= 0) Emit();
    for (int f = cur + 1; f < to; f++) { curHas = true; Emit(); }
    cur = to; curHas = true;
}

foreach (var line in File.ReadLines(path))
{
    if (line.StartsWith("# state loaded at frame"))
    {
        int n = int.Parse(line.Split(' ')[^1]);
        if (cur >= 0) { Emit(); for (int f = cur + 1; f < n; f++) { curHas = true; Emit(); } }
        cur = n - 1;      // next real line is frame n or later
        epoch++;
        continue;
    }
    if (line.StartsWith("#")) continue;
    if (line.StartsWith("base,")) { ram = Convert.FromHexString(line.Split(',')[2]); continue; }
    if (line.StartsWith("obase,")) { oam = Convert.FromHexString(line.Split(',')[1]); continue; }
    var p = line.Split(',', 4);
    if (p[0] != "d" && p[0] != "o") continue;
    int frame = int.Parse(p[1]);
    if (frame != cur) Advance(frame);
    string changes;
    if (p[0] == "d") { btn = p[2]; changes = p[3]; }
    else changes = line.Split(',', 3)[2];
    foreach (var ch in changes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
    {
        var kv = ch.Split(':');
        int idx = int.Parse(kv[0], NumberStyles.HexNumber);
        byte val = byte.Parse(kv[1], NumberStyles.HexNumber);
        if (p[0] == "d") ram[idx] = val; else oam[idx] = val;
    }
}
Emit();
Console.WriteLine($"frames {fr.Count}, epochs {epoch + 1}");

bool Visible(byte[] o, int i) => o[i * 4 + 1] < 0xE0;
int SpX(byte[] o, int i) => o[i * 4] | (((o[0x200 + i / 4] >> ((i % 4) * 2)) & 1) << 8);
int SpY(byte[] o, int i) => o[i * 4 + 1];

// runs of identical buttons inside one epoch
var runs = new List<(int s, int e, string b)>();
for (int s = 0, i = 1; i <= fr.Count; i++)
    if (i == fr.Count || fr[i].btn != fr[s].btn || fr[i].epoch != fr[s].epoch)
    {
        if (i - s >= 25) runs.Add((s, i - 1, fr[s].btn));
        s = i;
    }
Console.WriteLine($"runs of >= 25 identical frames: {runs.Count}");
foreach (var r in runs.Where(r => r.b != "............")) Console.WriteLine($"  frames {r.s}..{r.e} {r.b}");

(bool ok, int v) FirstVis(int sprite, int from, int to, bool y, int step)
{
    for (int f = from; f != to; f += step)
        if (Visible(fr[f].oam, sprite)) return (true, y ? SpY(fr[f].oam, sprite) : SpX(fr[f].oam, sprite));
    return (false, 0);
}

void Axis(string name, char neg, char pos, bool isY, string other)
{
    var nr = runs.Where(r => r.b.Contains(neg) && !r.b.Contains(pos) && !r.b.Any(c => other.Contains(c))).ToList();
    var pr = runs.Where(r => r.b.Contains(pos) && !r.b.Contains(neg) && !r.b.Any(c => other.Contains(c))).ToList();
    Console.WriteLine($"\n== {name}: {nr.Count} '{neg}'-only runs, {pr.Count} '{pos}'-only runs");
    if (nr.Count == 0 || pr.Count == 0) return;
    var res = new List<(int sp, double score, string det)>();
    for (int sp = 0; sp < 128; sp++)
    {
        List<int> Nets(List<(int s, int e, string b)> rs)
        {
            var l = new List<int>();
            foreach (var r in rs)
            {
                var a = FirstVis(sp, r.s + 3, Math.Min(r.s + 15, r.e), isY, 1);
                var b = FirstVis(sp, r.e, Math.Max(r.e - 12, r.s), isY, -1);
                if (a.ok && b.ok) l.Add(b.v - a.v);
            }
            return l;
        }
        var nn = Nets(nr); var pp = Nets(pr);
        if (nn.Count < Math.Max(1, nr.Count / 2) || pp.Count < Math.Max(1, pr.Count / 2)) continue;
        double agree = (nn.Count(v => v < 0) + pp.Count(v => v > 0)) / (double)(nn.Count + pp.Count);
        double mag = (nn.Select(Math.Abs).Average() + pp.Select(Math.Abs).Average()) / 2;
        if (agree >= 0.8 && mag >= 4) res.Add((sp, agree * 10 + Math.Min(mag, 100) / 100.0, $"agree {agree:P0}, mean |net| {mag:F0} px, '{neg}' [{string.Join(",", nn)}], '{pos}' [{string.Join(",", pp)}]"));
    }
    var best = res.OrderByDescending(r => r.score).Take(top).ToList();
    foreach (var r in best) Console.WriteLine($"  sprite #{r.sp}: {r.det}");
    if (best.Count == 0) return;

    // correlate the best sprite's coordinate with RAM, separately inside each save-state segment (epoch):
    // a real variable must follow the sprite closely in every segment where the sprite moves, with the same slope
    int sp0 = best[0].sp;
    int size = fr[0].ram.Length;
    var perEpoch = new List<(List<int> idx, double[] ys, double my, double sy)>();
    foreach (var grp in Enumerable.Range(0, fr.Count).Where(f => Visible(fr[f].oam, sp0)).GroupBy(f => fr[f].epoch))
    {
        var idx = grp.ToList();
        var ys = idx.Select(f => (double)(isY ? SpY(fr[f].oam, sp0) : SpX(fr[f].oam, sp0))).ToArray();
        double my = ys.Average(), sy = Math.Sqrt(ys.Select(v => (v - my) * (v - my)).Sum());
        if (idx.Count >= 30 && ys.Max() - ys.Min() >= 8) perEpoch.Add((idx, ys, my, sy));
    }
    Console.WriteLine($"  correlating sprite #{sp0} {(isY ? "Y" : "X")} with RAM in {perEpoch.Count} segments where it moves");
    var cands = new List<(string what, double minR, string det)>();
    for (int a = 0; a + 1 < size; a++)
        foreach (var kind in new[] { "word", "hi", "lo" })
        {
            double minR = 1; var slopes = new List<double>(); bool bad = false;
            foreach (var e in perEpoch)
            {
                var xs = e.idx.Select(f => kind == "word" ? (double)(fr[f].ram[a] | fr[f].ram[a + 1] << 8) : kind == "hi" ? fr[f].ram[a + 1] : fr[f].ram[a]).ToArray();
                double mx = xs.Average(), sx = Math.Sqrt(xs.Select(v => (v - mx) * (v - mx)).Sum());
                if (sx < 1e-9) { bad = true; break; }
                double cov = 0; for (int k = 0; k < xs.Length; k++) cov += (xs[k] - mx) * (e.ys[k] - e.my);
                double r = cov / (sx * e.sy);
                minR = Math.Min(minR, Math.Abs(r));
                slopes.Add(cov / (sx * sx));
            }
            if (bad || perEpoch.Count == 0) continue;
            if (slopes.Any(s => Math.Sign(s) != Math.Sign(slopes[0]))) continue;
            cands.Add(($"${a:X4} {kind}", minR, $"slopes [{string.Join(",", slopes.Select(s => s.ToString("F4")))}]"));
        }
    Console.WriteLine("  RAM values that follow it in every segment (lowest |r| over segments, slope = sprite px per RAM unit):");
    foreach (var c in cands.OrderByDescending(c => c.minR).Take(top))
        Console.WriteLine($"    {c.what,-12} min|r|={c.minR:F4} {c.det}");
}
Axis("X axis", 'L', 'R', false, "UD");
Axis("Y axis", 'U', 'D', true, "LR");
