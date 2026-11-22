// stage2-shots.cs: M5 step 3 picture check. Runs the port's side-view scroll (StageScroll, ScriptReader, SideViewPicture: the
// replay of Stage2ScrollReplayTests) over captures/stage2-* from the setup step and draws each screenshot frame with PackView's
// SideViewScreen from the frame view: the layer scrolls of the step that started three frames earlier, the stars of the step that
// started one frame earlier (docs/stage2-findings.md section 9, timing). Stand-ins for enemy code not ported yet: the palette
// request $0B from the l rows, $0602 under it from the l rows, $0604 from the s rows (or VBAND=<v> where there are none), the
// column offsets from the VRAM dump of the same frame (BG3 $5C20). The script's tile loads and palette lists up to the position.
// Counts the pixels that match the screenshot (Mesen dims each 5-bit channel to floor(v x 11 / 15) at brightness 11). Writes
// pack-<frame>.png, sbs-<frame>.png (pack | shot) and diff-<frame>.png (magenta = differs).
// Usage: dotnet build tools/analysis/stage2-shots.cs -o <dir>
//        dotnet <dir>/stage2-shots.dll assets/base captures/stage2-20261025 <out dir> <frames...>
// MODE7=<file> (M5 step 8d): draws the boss's mode-7 picture from the port's views at the screenshot frames, written by the stage 2
// replay with AXELAY_MODE7_VIEWS=<file> (Stage2StageRunReplayTests).
// Research aid; outputs are not committed.
#:project ../../src/Axelay.PackView/Axelay.PackView.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
using Axelay.Assets.Pack;
using Axelay.Assets.Png;
using Axelay.Core;
using Axelay.Core.Stage;
using Axelay.PackView;
var pack = Pack.Load(args[0]); string dir = args[1], outDir = args[2];
var want = args[3..].Select(int.Parse).ToHashSet();
var stage = pack.Stage("stage2");
var data = pack.SideScroll("stage2", stage)!;
var script = pack.ReadJson<ScriptFile>("stages/stage2/script.json").Records;
var stageLoads = stage.TileLoads!;
IEnumerable<TileLoadInfo> LoadsAt(int pos) => script.Where(r => r.Kind == "command" && r.Type == 8 && r.Position <= pos).Select(r => stageLoads.FirstOrDefault(l => l.Argument == r.Argument)).Where(l => l != null)!;
var enemies = pack.Enemies()!;
var basePal = pack.ReadJson<PaletteFile>("palettes/stage2.json").Raw;
int[] ColoursAt(int pos)
{
    var raw = basePal.ToArray();
    foreach (var r in script.Where(r => r.Kind == "command" && r.Type == 5 && r.Position <= pos))
    {
        var v = enemies.Tables![$"paletteList{r.Argument:X2}"].Values;
        for (int i = 0; i < v.Count;) { int off = v[i], n = v[i + 1]; for (int k = 0; k < n; k++) { int at = off + k; if (at < 512) raw[at / 2] = at % 2 == 0 ? (raw[at / 2] & 0xFF00) | v[i + 2 + k] : (raw[at / 2] & 0xFF) | v[i + 2 + k] << 8; } i += 2 + n; }
    }
    return raw.Select(c => { int r5 = c & 31, g5 = (c >> 5) & 31, b5 = (c >> 10) & 31; int E(int q) => q << 3 | q >> 2; return unchecked((int)0xFF000000) | E(r5) << 16 | E(g5) << 8 | E(b5); }).ToArray();
}

// the capture: per step (l/e rows) the frame, $D2, $0602, $080C, $1E22-check values, $56; per frame the s rows
var steps = new List<(int Frame, int D2, int W602, int Pos, ushort Rng)>();
var sRows = new Dictionary<int, int>();
var colourRows = new Dictionary<int, List<(int Index, int Colour)>>();   // "c" rows by step frame: palette entries the step changed
for (int n = 6; File.Exists(Path.Combine(dir, $"stage-{n}.csv")); n++)
    foreach (var line in File.ReadLines(Path.Combine(dir, $"stage-{n}.csv")))
    {
        var p = line.Split(',');
        if (p[0] == "l") steps.Add((int.Parse(p[1]), Convert.ToInt32(p[15], 16), Convert.ToInt32(p[22], 16), 0, Convert.ToUInt16(p[28], 16)));
        else if (p[0] == "e") steps[^1] = steps[^1] with { Pos = Convert.ToInt32(p[18], 16) };
        else if (p[0] == "s") sRows[int.Parse(p[1])] = int.Parse(p[2]);
        else if (p[0] == "c") colourRows[int.Parse(p[1])] = p[2].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(q => q.Split(':')).Select(q => (int.Parse(q[0]), Convert.ToInt32(q[1], 16))).ToList();
    }
int setup = steps.FindIndex(s => s.Frame > 17700 && s.Pos == 0);
var setupData = new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
    data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel, SideView: true);
var scroll = new StageScroll(setupData);
var picture = new SideViewPicture();
picture.SetUp(new Rng(steps[setup - 1].Rng));
var reader = new ScriptReader(script.Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList()) { Picture = picture };
int? vband = Environment.GetEnvironmentVariable("VBAND") is { } vb ? int.Parse(vb) : null;

// frame views after each step; a picture at frame G takes the layers from the step that started at or before G - 3 (the f row of G - 1: the NMI at the end of a frame writes the next picture's registers) and the
// stars from the one that started at or before G - 1 (a step starts the frame after the previous step was logged)
var views = new List<(int Start, SideViewFrame View, int Pos)>();
for (int i = setup + 1; i < steps.Count; i++)
{
    var s = steps[i];
    scroll.Step();
    if (reader.StageRoutine != 0) picture.StageRoutine(reader.StageRoutine, new Rng(s.Rng), reader.PaletteRequest);   // the twinkle from the step's logged random state
    int before = reader.PaletteRequest;
    reader.Step(scroll);
    if (reader.PaletteRequest == before && s.D2 != before && (s.D2 is 0x0B or 0x03 || before == 0x0B)) reader.PaletteRequest = s.D2;
    if (reader.PaletteRequest == SideViewPicture.PlanetRequest) picture.SplitWord = s.W602;
    views.Add((steps[i - 1].Frame + 1, picture.Frame(scroll, reader.PaletteRequest), s.Pos));
}
SideViewFrame At(int g, int lag) => views.Last(v => v.Start <= g - lag).View;

// MODE7=<file>: the boss's mode-7 views the stage 2 replay wrote at the screenshot frames (AXELAY_MODE7_VIEWS, Stage2StageRunReplayTests)
var mode7Views = new Dictionary<int, Axelay.Core.Enemies.Mode7View>();
if (Environment.GetEnvironmentVariable("MODE7") is { Length: > 0 } m7file)
    foreach (var l in File.ReadLines(m7file))
    {
        var q = l.Split(' ');
        int I(int k) => int.Parse(q[k]);
        mode7Views[I(0)] = new(new(I(1), I(2), I(3), I(4)), Axelay.Core.Enemies.Stage2BossPicture.CentreX, Axelay.Core.Enemies.Stage2BossPicture.CentreY,
            I(5), I(6), Convert.FromBase64String(q[9]), I(7), I(8) < 0 ? null : I(8));
    }

int Brightness = int.Parse(Environment.GetEnvironmentVariable("BRIGHT") ?? "11");
int Dim(int c8) { int c5 = c8 >> 3; int d = c5 * Brightness / 15; return d << 3 | d >> 2; }
bool Near(int a, int b) { for (int s = 0; s < 24; s += 8) if (Math.Abs(Dim((a >> s) & 255) - ((b >> s) & 255)) > 2) return false; return true; }
Directory.CreateDirectory(outDir);
foreach (int fr in want.Order())
{
    var shot = PngCodec.Load(Path.Combine(dir, $"shot-{fr}.png"));
    var layers = At(fr, 3);
    var view = layers with { Stars = At(fr, 1).Stars };
    if (view.Band is { } band)
    {
        int v = sRows.TryGetValue(fr, out int sv) ? sv : vband ?? band.VScroll;
        view = view with { Band = band with { VScroll = v } };
        var dump = Path.Combine(dir, $"vram-{fr}.bin");
        if (band.OffsetPerTile && File.Exists(dump))
        {
            var vram = File.ReadAllBytes(dump);
            view = view with { ColumnOffsets = Enumerable.Range(0, 32).Select(c => (ushort)(vram[2 * (0x5C20 + c)] | vram[2 * (0x5C20 + c) + 1] << 8)).ToArray() };
        }
    }
    if (mode7Views.TryGetValue(fr, out var m7)) view = view with { Mode7 = m7 };
    int pos = views.Last(v => v.Start <= fr - 3).Pos;
    var screen = SideViewScreen.Draw(pack, "stage2", view, LoadsAt(pos), Environment.GetEnvironmentVariable("PACKPAL") == "1" ? ColoursAt(pos) : CapturedColours(fr - 3));
    int same = 0;
    for (int y = 0; y < 224; y++) for (int x = 0; x < 256; x++) if (Near(screen.ColorAt(x, y), shot.ColorAt(x, y))) same++;
    PngCodec.Save(Path.Combine(outDir, $"pack-{fr}.png"), screen);
    var sbs = new int[512 * 224];
    for (int y = 0; y < 224; y++) for (int x = 0; x < 256; x++) { sbs[y * 512 + x] = screen.ColorAt(x, y); sbs[y * 512 + 256 + x] = shot.ColorAt(x, y); }
    PngCodec.Save(Path.Combine(outDir, $"sbs-{fr}.png"), PngImage.CreateArgb(512, 224, sbs));
    var diff = new int[256 * 224];
    for (int y = 0; y < 224; y++) for (int x = 0; x < 256; x++) diff[y * 256 + x] = Near(screen.ColorAt(x, y), shot.ColorAt(x, y)) ? unchecked((int)0xFF000000) | (shot.ColorAt(x, y) >> 2 & 0x3F3F3F) : unchecked((int)0xFFFF00FF);
    PngCodec.Save(Path.Combine(outDir, $"diff-{fr}.png"), PngImage.CreateArgb(256, 224, diff));
    Console.WriteLine($"{fr}: bg1 {view.Bg1HScroll} bg2 {view.Bg2HScroll}/{view.Bg2VScroll} stars {(view.Stars != null)} gradient {view.Gradient} " +
        $"band {(view.Band is { } bd ? $"{bd.FirstLine}-{bd.EndLine} v {bd.VScroll}{(view.ColumnOffsets != null ? " offsets" : "")}" : "-")}: {same / (256.0 * 224):P1} of pixels match");
}

// the palette buffer as the capture's c rows leave it at the step logged at or before frame g (from the pack's palette at the
// setup; stand-in for the colour changes not ported yet, step 9); PACKPAL=1 uses the pack's palette and the script's lists instead
int[] CapturedColours(int g)
{
    var raw = basePal.ToArray();
    foreach (var s in steps.Skip(setup).TakeWhile(s => s.Frame <= g))
        if (colourRows.TryGetValue(s.Frame, out var changes)) foreach (var (i, c) in changes) raw[i] = c;
    return raw.Select(c => { int r5 = c & 31, g5 = (c >> 5) & 31, b5 = (c >> 10) & 31; int E(int q) => q << 3 | q >> 2; return unchecked((int)0xFF000000) | E(r5) << 16 | E(g5) << 8 | E(b5); }).ToArray();
}
