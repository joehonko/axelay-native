// stage4-shots.cs: M5 step 12n picture check (12m's version drew from the capture's scroll rows). Runs the port's stage 4 scroll
// (StageScroll, ScriptReader, Stage4Water: the replay of Stage4ScrollReplayTests, ship heights from the capture) from the setup step
// and draws each screenshot frame with PackView's SideViewScreen from the frame view: BG3's water on the main screen added onto the
// sub screen with the cave, BG2's ripple. No sprites, no HUD text (the game's own). Stand-in for what is not ported: the palette from
// the capture's c rows. The tile loads up to the position. The layer scrolls are the step's that started at or before G - 3, the
// ripple table of the one at or before G - 1 (as stage 2). Counts the pixels of lines 24-223 that match the screenshot at brightness 11
// (Mesen dims each 5-bit channel to floor(v x 11 / 15)). Writes pack-<frame>.png, sbs-<frame>.png (pack | shot), diff-<frame>.png.
// Usage: dotnet build tools/analysis/stage4-shots.cs -o <dir>
//        dotnet <dir>/stage4-shots.dll assets/base captures/stage4-20261107 <out dir> <frames...>
// Research aid; outputs are not committed.
#:project ../../src/Axelay.PackView/Axelay.PackView.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
using Axelay.Assets.Pack;
using Axelay.Assets.Png;
using Axelay.Core.Stage;
using Axelay.PackView;

var pack = Pack.Load(args[0]);
string dir = args[1], outDir = args[2];
var want = args[3..].Select(int.Parse).ToList();
var stage = pack.Stage("stage4");
var data = pack.SideScroll("stage4", stage)!;
var script = pack.ReadJson<ScriptFile>("stages/stage4/script.json");
var steps = new List<(int Frame, int ShipY, int Pos)>();
var colours = new SortedDictionary<int, List<(int, int)>>();
foreach (var file in Directory.GetFiles(dir, "stage-*.csv").OrderBy(p => int.Parse(Path.GetFileNameWithoutExtension(p)[6..])))
    foreach (var line in File.ReadLines(file))
    {
        var p = line.Split(',');
        if (p.Length < 3 || !int.TryParse(p[1], out int fr)) continue;
        switch (p[0])
        {
            case "l": steps.Add((fr, Convert.ToInt32(p[23].Substring(18, 2) + p[23].Substring(16, 2), 16), 0)); break;
            case "e": steps[^1] = steps[^1] with { Pos = Convert.ToInt32(p[18], 16) }; break;
            case "c": colours[fr] = p[2].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(kv => kv.Split(':')).Select(q => (int.Parse(q[0]), Convert.ToInt32(q[1], 16))).ToList(); break;
        }
    }
int[] ColoursAt(int g)
{
    var raw = new int[256];
    foreach (var (fr, list) in colours) { if (fr > g) break; foreach (var (i, c) in list) raw[i] = c; }
    return raw.Select(c => { int E(int q) => q << 3 | q >> 2; return unchecked((int)0xFF000000) | E(c & 31) << 16 | E((c >> 5) & 31) << 8 | E((c >> 10) & 31); }).ToArray();
}
List<TileLoadInfo> LoadsAt(int position)
{
    var result = new List<TileLoadInfo>();
    int copies = 0;
    foreach (var r in script.Records.Where(r => r.Kind == "command" && r.Position <= position && r.Type is 7 or 8))
    {
        int argument = r.Type == 7 ? 0x100 + copies++ : r.Argument;
        result.AddRange((stage.TileLoads ?? []).Where(l => l.Argument == argument));
    }
    return result;
}

int setup = steps.FindIndex(s => s.Frame >= 61163 && s.Pos == 0);
var setupData = new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
    data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel,
    SideView: true, TriggerOnBg1: true, FetchShift: data.FetchShift, Bg2StopDistance: data.Bg2StopDistance);
var scroll = new StageScroll(setupData);
var water = new Stage4Water(data.CameraStart!.Value, pack.Tables()!.SineE129, data.WaterColours!);
var reader = new ScriptReader(script.Records.Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList()) { Water = water };
var views = new List<(int Start, SideViewFrame View, int Pos)>();
for (int i = setup + 1; i < steps.Count; i++)
{
    scroll.Step();
    if (reader.StageRoutine != 0) { ushort y = (ushort)steps[i - 1].ShipY; water.StageRoutine(reader.StageRoutine, ref y, scroll.Bg2.Position); }
    reader.Step(scroll);
    views.Add((steps[i - 1].Frame + 1, water.Frame(scroll), steps[i].Pos));
}
SideViewFrame At(int g, int lag) => views.Last(v => v.Start <= g - lag).View;

int Dim(int c8) { int c5 = c8 >> 3; int d = c5 * 11 / 15; return d << 3 | d >> 2; }
bool Near(int a, int b) { for (int k = 0; k < 24; k += 8) if (Math.Abs(Dim((a >> k) & 255) - ((b >> k) & 255)) > 2) return false; return true; }
Directory.CreateDirectory(outDir);
foreach (int fr in want)
{
    var shot = PngCodec.Load(Path.Combine(dir, $"shot-{fr}.png"));
    int Lag = int.Parse(Environment.GetEnvironmentVariable("LAG") ?? "4");
    var layers = At(fr, Lag);
    var view = layers with { Water = layers.Water! with { Ripple = At(fr, int.Parse(Environment.GetEnvironmentVariable("RL") ?? "3")).Water!.Ripple, WaterLine = At(fr, int.Parse(Environment.GetEnvironmentVariable("RL") ?? "3")).Water!.WaterLine } };
    int Env(string n) => int.Parse(Environment.GetEnvironmentVariable(n) ?? "0");
    view = view with { Bg1HScroll = view.Bg1HScroll + Env("DX1"), Bg1VScroll = view.Bg1VScroll + Env("DY1"), Bg2HScroll = view.Bg2HScroll + Env("DX2"), Bg2VScroll = view.Bg2VScroll + Env("DY2") };
    int position = views.Last(v => v.Start <= fr - 3).Pos;
    var screen = SideViewScreen.Draw(pack, "stage4", view, LoadsAt(position), ColoursAt(fr - 3));
    int same = 0, dry = 0, drySame = 0, wet = 0, wetSame = 0;
    int line0 = view.Water!.WaterLine;
    for (int y = 24; y < 224; y++)
        for (int x = 0; x < 256; x++)
        {
            bool ok = Near(screen.ColorAt(x, y), shot.ColorAt(x, y));
            if (ok) same++;
            if (y < line0) { dry++; if (ok) drySame++; } else { wet++; if (ok) wetSame++; }
        }
    PngCodec.Save(Path.Combine(outDir, $"pack-{fr}.png"), screen);
    var sbs = new int[512 * 224];
    for (int y = 0; y < 224; y++) for (int x = 0; x < 256; x++) { sbs[y * 512 + x] = screen.ColorAt(x, y); sbs[y * 512 + 256 + x] = shot.ColorAt(x, y); }
    PngCodec.Save(Path.Combine(outDir, $"sbs-{fr}.png"), PngImage.CreateArgb(512, 224, sbs));
    var diff = new int[256 * 224];
    for (int y = 0; y < 224; y++) for (int x = 0; x < 256; x++) diff[y * 256 + x] = Near(screen.ColorAt(x, y), shot.ColorAt(x, y)) ? unchecked((int)0xFF000000) | (shot.ColorAt(x, y) >> 2 & 0x3F3F3F) : unchecked((int)0xFFFF00FF);
    PngCodec.Save(Path.Combine(outDir, $"diff-{fr}.png"), PngImage.CreateArgb(256, 224, diff));
    Console.WriteLine($"{fr}: water line {line0}, {same / (256.0 * 200):P1} of lines 24-223 match (above the water {(dry == 0 ? 0 : drySame / (double)dry):P1} of {dry}; below {(wet == 0 ? 0 : wetSame / (double)wet):P1} of {wet})");
}
