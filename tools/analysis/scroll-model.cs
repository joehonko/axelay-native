#:project ../../src/Axelay.Assets/Axelay.Assets.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
// scroll-model.cs: M2 research check (docs/scroll-findings.md). A plain C# model of stage 1's scrolling as read from the
// ROM, compared with headless Mesen captures:
//   1. curves: the per-line base curves $7E:EC00/$EE00 rebuilt from the ROM tables $1B:F8D2 (BG1) and $1B:FA92 (BG2)
//   2. tables: the per-line vscroll tables $7E:F000/$F200 = curve + (layer position & $1FF)          (log-scroll "t" rows)
//   3. counters: 24-bit position accumulators += speed per logic step, position word = -(accumulator >> 8),
//      row counters $0808 = position/2 (BG1), $080A = position/4 (BG2)                             (log-scroll "s" rows)
//   4. fetches: map offsets of the metatile fetches predicted from the row counters                (log-scroll "m" rows)
//   5. placement: which map row sits in which tilemap metatile row, from the VRAM copies of the M1 capture
//      log-map-position (mappos) and the base pack's maps (StageGrid)
//   6. closed form for the renderer: the pack map row on each screen line, checked to be a row the game has loaded
// Usage: dotnet build tools/analysis/scroll-model.cs -o <dir>; dotnet <dir>/scroll-model.dll <rom> <log-scroll csv, e.g.
//        captures/scroll-20261011/scroll-20261011-205332.csv>
//        <mappos folder> <pack folder>
// Research aid; the port's code is written separately in Axelay.Core.
// Timing note: log-scroll writes an "s" row labelled N after the game's work whose "m" rows are labelled N - 1 (the frame
// counter is advanced at the start of the end-of-frame event); the model labels its predictions the same way.
using Axelay.Assets.Pack;

var rom = File.ReadAllBytes(args[0]);
var scrollCsv = File.ReadAllLines(args[1]).Skip(1).Select(l => l.Split(',')).ToList();
string mapposDir = args[2], packDir = args[3];

int Off(int bank, int addr) => (bank & 0x7F) * 0x8000 + (addr - 0x8000);
int RomWord(int bank, int addr) => rom[Off(bank, addr)] | (rom[Off(bank, addr) + 1] << 8);
static int Hex(string s) => Convert.ToInt32(s, 16);
static byte[] HexBytes(string s) => Convert.FromHexString(s);

// ---- 1. curves -------------------------------------------------------------------------------------------------------
// Routine $00:ACD1 (stage start): header = 32 lines of $01C6 (the sky), then two runs of 96 lines (repeat flag $E0);
// line L (32-223) = (ROM word at table + 2L - L) & $1FF, where the routine's counter $90 starts at 32 = line number.
int[] Curve(int tableAddr) => Enumerable.Range(0, 224).Select(l => l < 32 ? 0 : (RomWord(0x1B, tableAddr + 2 * l) - l) & 0x1FF).ToArray();
var curve1 = Curve(0xF8D2);
var curve2 = Curve(0xFA92);

// Table layout (HDMA, write-twice mode): [0]=$20 [1-2]=$01C6 [3]=$E0, lines 32-127 at 4+2(L-32), [$C4]=$E0,
// lines 128-223 at $C5+2(L-128), [$185]=0.
byte[] Layout(Func<int, int> line)
{
    var b = new byte[0x186];
    b[0] = 0x20; b[1] = 0xC6; b[2] = 0x01; b[3] = 0xE0; b[0xC4] = 0xE0;
    for (int l = 32; l < 224; l++)
    {
        int o = l < 128 ? 4 + 2 * (l - 32) : 0xC5 + 2 * (l - 128);
        int v = line(l) & 0xFFFF;
        b[o] = (byte)v; b[o + 1] = (byte)(v >> 8);
    }
    return b;
}

var cRows = scrollCsv.Where(r => r[0] == "c").ToList();
foreach (var c in cRows)
{
    bool ok1 = HexBytes(c[2]).AsSpan().SequenceEqual(Layout(l => curve1[l]));
    bool ok2 = HexBytes(c[3]).AsSpan().SequenceEqual(Layout(l => curve2[l]));
    Console.WriteLine($"1. curves at frame {c[1]}: BG1 {(ok1 ? "equal" : "DIFFERENT")}, BG2 {(ok2 ? "equal" : "DIFFERENT")} to the ROM-built curves");
}
Console.WriteLine($"   ({cRows.Count} curve row(s) in the capture: a new row is written whenever a curve changes)");

// ---- 2. tables -------------------------------------------------------------------------------------------------------
var sRows = scrollCsv.Where(r => r[0] == "s").ToDictionary(r => int.Parse(r[1]));
int tSame = 0, tPrev = 0, tTwo = 0, tBad = 0;
var tBadFrames = new List<int>(); var tTwoFrames = new List<int>();
foreach (var t in scrollCsv.Where(r => r[0] == "t"))
{
    int f = int.Parse(t[1]);
    var got1 = HexBytes(t[2]); var got2 = HexBytes(t[3]);
    bool Match(int frame)
    {
        if (!sRows.TryGetValue(frame, out var s)) return false;
        int p1 = Hex(s[4]) & 0x1FF, p2 = Hex(s[5]) & 0x1FF;
        return got1.AsSpan().SequenceEqual(Layout(l => curve1[l] + p1)) && got2.AsSpan().SequenceEqual(Layout(l => curve2[l] + p2));
    }
    if (Match(f - 1)) tPrev++; else if (Match(f)) tSame++; else if (Match(f - 2)) { tTwo++; tTwoFrames.Add(f); } else { tBad++; tBadFrames.Add(f); }
}
Console.WriteLine($"2. tables: {tPrev} copies equal curve + (position & $1FF) of the previous s row (the game builds them before advancing), {tSame} of the same row, {tTwo} of two rows back, {tBad} none"
    + (tBad > 0 ? $" (frames {string.Join(" ", tBadFrames.Take(12))})" : ""));

// ---- 3. counters -----------------------------------------------------------------------------------------------------
// s row: [2] $0036, [3] $003E, [4] $1E22, [5] $1E26, [6] $1E30, [7] words $0800-$0842, then scrolls, ship, sums.
int W(string[] s, int addr) => Hex(s[7].Split(' ')[(addr - 0x800) / 2]);
long Acc(string[] s, int lo) => (long)W(s, lo) + ((long)(W(s, lo + 2) & 0xFF) << 16);
int stepsTotal = 0, accOk = 0, accBad = 0, posOk = 0, posBad = 0, rowOk = 0, rowBad = 0, noStepMove = 0;
var accBadList = new List<string>();
var accBadFrames = new SortedSet<int>(); var rowBadFrames = new SortedSet<int>();
foreach (var (f, s) in sRows.OrderBy(k => k.Key))
{
    if (f < 2 || !sRows.TryGetValue(f - 1, out var p)) continue;
    int steps = (Hex(s[2]) - Hex(p[2])) & 0xFFFF;
    for (int layer = 0; layer < 2; layer++)
    {
        int accAddr = layer == 0 ? 0x812 : 0x818, spdAddr = layer == 0 ? 0x810 : 0x816, posAddr = layer == 0 ? 0x80C : 0x80E;
        long d = (Acc(s, accAddr) - Acc(p, accAddr)) & 0xFFFFFF;
        long spd = W(s, spdAddr), spdPrev = W(p, spdAddr);
        if (steps == 0) { if (d != 0) noStepMove++; }
        else if (d == steps * spd || d == steps * spdPrev) accOk++;
        else { accBad++; accBadFrames.Add(f); if (accBadList.Count < 2) accBadList.Add($"f{f} L{layer + 1} d={d:X} spd={spd:X}/{spdPrev:X} steps={steps}"); }
        int pos = (int)(-(Acc(s, accAddr) >> 8) & 0xFFFF);
        if (pos == W(s, posAddr) && pos == Hex(s[layer == 0 ? 4 : 5])) posOk++; else posBad++;
        int prevPos = W(p, posAddr), row = layer == 0 ? ((-prevPos) & 0xFFFF) >> 1 & 0x3FFF : ((-prevPos) & 0xFFFF) >> 2 & 0x3FFF;
        if (row == W(s, layer == 0 ? 0x808 : 0x80A)) rowOk++; else { rowBad++; rowBadFrames.Add(f); }
    }
    stepsTotal += steps;
}
Console.WriteLine($"3. accumulators: {accOk} layer-frames advance by steps x speed, {accBad} do not, {noStepMove} moved without a logic step"
    + (accBad > 0 ? " e.g. " + string.Join("; ", accBadList) : ""));
Console.WriteLine($"   position word = -(accumulator >> 8) = $1E22/$1E26: {posOk} ok, {posBad} not");
Console.WriteLine($"   row counter = previous position/2 (BG1), /4 (BG2), 14 bits: {rowOk} ok, {rowBad} not" + (rowBad > 0 ? $" (frames {Ranges(rowBadFrames)})" : ""));
if (accBad > 0) Console.WriteLine($"   accumulator exceptions at frames {Ranges(accBadFrames)}");
if (tTwo > 0) Console.WriteLine($"   tables two rows back at frames {string.Join(" ", tTwoFrames)}");

// ---- 4. fetches ------------------------------------------------------------------------------------------------------
// BG1 ($00:FACA) per counter value a: Y = a & $7F; A2 = $0820 - ((a & $FF80) << 1); skipped when A2 <= 0;
//   A2 ^= Y & $70; if (Y & 8) A2 -= $80; X = (A2 | (Y & 7) << 1) + $082C ($082C = 0 for BG1 in stage 1).
// BG2 ($00:EC11): X = $0820 - ((a & $FFF8) << 1); skipped when negative; X |= (a & 7) << 1.
var mRows = scrollCsv.Where(r => r[0] == "m").Select(r => (Frame: int.Parse(r[1]), Layer: int.Parse(r[2]), X: Hex(r[3]))).ToList();
int fOk = 0, fBad = 0;
var fBadList = new List<string>();
for (int layer = 1; layer <= 2; layer++)
{
    var got = mRows.Where(m => m.Layer == layer).ToList();
    var predicted = new List<(int Frame, int X)>();
    foreach (var (f, s) in sRows.OrderBy(k => k.Key))
    {
        if (!sRows.TryGetValue(f - 1, out var p)) continue;
        int cntAddr = layer == 1 ? 0x808 : 0x80A, baseAddr = layer == 1 ? 0x828 : 0x82A;
        int from = W(p, cntAddr), to = W(s, cntAddr), mapBase = W(s, baseAddr);
        for (int a = from; a != to; a = (a + 1) & 0x3FFF)
        {
            if (layer == 1)
            {
                int y = a & 0x7F, a2 = (short)(mapBase - ((a & 0xFF80) << 1));
                if (a2 <= 0) continue;
                a2 ^= y & 0x70;
                if ((y & 8) != 0) a2 -= 0x80;
                predicted.Add((f - 1, (a2 | (y & 7) << 1) & 0xFFFF));
            }
            else
            {
                int x = (short)(mapBase - ((a & 0xFFF8) << 1));
                if (x < 0) continue;
                predicted.Add((f - 1, x | (a & 7) << 1));
            }
        }
    }
    int n = Math.Min(got.Count, predicted.Count);
    for (int i = 0; i < n; i++)
    {
        if (got[i].X == predicted[i].X && got[i].Frame == predicted[i].Frame) fOk++;
        else { fBad++; if (fBadList.Count < 8) fBadList.Add($"L{layer} #{i}: got f{got[i].Frame} {got[i].X:X4}, model f{predicted[i].Frame} {predicted[i].X:X4}"); }
    }
    Console.WriteLine($"4. BG{layer} fetches: {got.Count} logged, {predicted.Count} predicted");
}
Console.WriteLine($"   fetch by fetch (frame and map offset): {fOk} equal, {fBad} differ" + (fBad > 0 ? " e.g. " + string.Join("; ", fBadList) : ""));

// ---- 5. placement in the tilemap -------------------------------------------------------------------------------------
var pack = Pack.Load(packDir);
var stage = pack.Stage("stage1");
var grids = stage.Layers.Select(l => pack.Layer("stage1", l)).ToArray();
var posLines = File.ReadAllLines(Directory.GetFiles(mapposDir, "mappos-*.csv").Single()).Skip(1).Select(l => l.Split(',')).ToList();
var posS = posLines.Where(r => r[0] == "s").ToDictionary(r => int.Parse(r[1]), r => r[2].Split(' ').Select(Hex).ToArray());
string stampOf = Path.GetFileNameWithoutExtension(Directory.GetFiles(mapposDir, "mappos-*.csv").Single())["mappos-".Length..];
for (int li = 0; li < 2; li++)
{
    var grid = grids[li];
    int first = stage.Layers[li].FirstRowRead, width = grid.WidthInTiles;
    var hist = new Dictionary<int, int>();
    var window = new Dictionary<int, int>();
    int rowsChecked = 0, matched = 0, ambiguous = 0;
    foreach (var d in posLines.Where(r => r[0] == "d"))
    {
        int frame = int.Parse(d[1]);
        var vram = File.ReadAllBytes(Path.Combine(mapposDir, $"vram-{stampOf}-{d[2]}.bin"));
        int counter = posS[frame][li == 0 ? 4 : 5];                     // $0808 / $080A at the end of that frame
        int newest = li == 0 ? (counter - 1) >> 4 : (counter - 1) >> 3; // last stage row fetched (16 or 8 fetches per row)
        for (int t = 0; t < 16; t++)
        {
            int Entry(int x, int y) => li == 0
                ? Word(vram, ((y & 32) != 0 ? 0x800 : 0) + ((x & 32) != 0 ? 0x400 : 0) + (y & 31) * 32 + (x & 31))
                : Word(vram, 0x1000 + ((y & 32) != 0 ? 0x400 : 0) + (y & 31) * 32 + x);
            var hits = new List<int>();
            bool flat = true;
            int e0 = Entry(0, t * 4);
            for (int y = 0; y < 4 && flat; y++) for (int x = 0; x < width; x++) if (Entry(x, t * 4 + y) != e0) { flat = false; break; }
            if (flat) continue;
            rowsChecked++;
            for (int r = 0; r < grid.RowCount; r++)
            {
                bool eq = true;
                for (int y = 0; y < 4 && eq; y++)
                    for (int x = 0; x < width; x++)
                        if (Entry(x, t * 4 + y) != (grid.EntryAt(x, r * 4 + y) & 0xFFFF)) { eq = false; break; }
                if (eq) hits.Add(r);
            }
            if (hits.Count == 0) continue;
            matched++;
            if (hits.Count > 1) { ambiguous++; continue; }
            int n = first - hits[0];                                     // stage order: 0 = first row read
            int k = ((t + n) % 16 + 16) % 16;
            hist[k] = hist.GetValueOrDefault(k) + 1;
            window[n - newest] = window.GetValueOrDefault(n - newest) + 1;
        }
    }
    Console.WriteLine($"5. BG{li + 1}: {rowsChecked} non-flat tilemap metatile rows in {posLines.Count(r => r[0] == "d")} VRAM copies, {matched} match a map row ({ambiguous} several)");
    Console.WriteLine($"   (tilemap row + stage row) mod 16: " + string.Join(", ", hist.OrderByDescending(h => h.Value).Select(h => $"{h.Key}: {h.Value}")));
    Console.WriteLine($"   stage row - newest fetched row: " + string.Join(", ", window.OrderBy(h => h.Key).Select(h => $"{h.Key}: {h.Value}")));
}

// ---- 6. closed form for the renderer ---------------------------------------------------------------------------------
// From 2 and 5: tilemap y = (L + curve[L] + (P & $1FF)) & 511 holds stage row n with (y / 32 + n) % 16 = 14, P = position
// word (negative). So the pack's map pixel row is Y(L) = 32 * firstRowRead + 64 + L + curve[L] + P (P as a negative int;
// the constant was measured: -448 + 512, one tilemap height),
// if that row is one the game has loaded: n = firstRowRead - Y / 32 must lie in [newest - 15, newest].
for (int li = 0; li < 2; li++)
{
    int first = stage.Layers[li].FirstRowRead, inWindow = 0, outside = 0;
    var offsets = new Dictionary<int, int>(); var outLines = new SortedDictionary<int, int>();
    var outFrames = new SortedSet<int>();
    var curve = li == 0 ? curve1 : curve2;
    foreach (var (f, s) in sRows.OrderBy(k => k.Key))
    {
        if (f < 100 || !sRows.TryGetValue(f - 1, out var p) || Hex(s[2]) - Hex(p[2]) != 1) continue;  // past the fly-in, one step
        int pos = (short)W(p, li == 0 ? 0x80C : 0x80E);              // the tables are built from the previous position
        int counter = W(s, li == 0 ? 0x808 : 0x80A), newest = li == 0 ? (counter - 1) >> 4 : (counter - 1) >> 3;
        for (int l = 32; l < 224; l++)
        {
            int y = 32 * first + 64 + l + curve[l] + pos;
            int n = first - (int)Math.Floor(y / 32.0);
            if (n >= newest - 15 && n <= newest) inWindow++; else { outside++; outFrames.Add(f); outLines[l] = outLines.GetValueOrDefault(l) + 1; }
            // the row the tilemap really shows: n' = 14 - t (mod 16) inside the loaded window; offset of the formula
            int yt = (l + curve[l] + (pos & 0x1FF)) & 511, t = yt >> 5;
            int nw = newest - ((newest - (14 - t)) % 16 + 16) % 16;
            int yw = 32 * (first - nw) + (yt & 31);
            offsets[yw - y] = offsets.GetValueOrDefault(yw - y) + 1;
        }
    }
    Console.WriteLine($"6. BG{li + 1} closed form Y(L) = 32 x {first} + 64 + L + curve[L] + position: {inWindow} line-frames on loaded rows, {outside} not"
        + (outside > 0 ? $" (lines: {string.Join(", ", outLines.Select(o => $"{o.Key}: {o.Value}"))})" : ""));
    Console.WriteLine("   offset to the row really shown: " + string.Join(", ", offsets.OrderByDescending(o => o.Value).Take(6).Select(o => $"{o.Key}: {o.Value}")));
}

static int Word(byte[] v, int word) => v[word * 2] | (v[word * 2 + 1] << 8);
static string Ranges(IEnumerable<int> frames)
{
    var parts = new List<string>();
    int? start = null, prev = null;
    foreach (int f in frames)
    {
        if (prev is int p && f == p + 1) { prev = f; continue; }
        if (start is int s0) parts.Add(s0 == prev ? $"{s0}" : $"{s0}-{prev}");
        start = prev = f;
    }
    if (start is int s1) parts.Add(s1 == prev ? $"{s1}" : $"{s1}-{prev}");
    return string.Join(" ", parts);
}
