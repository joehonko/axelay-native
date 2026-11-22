// sound-silence.cs (M7 step 4): replays captures/sound-20261011 from power-on through SoundPort (boot, the logged reloads and
// commands at their frames) and reports, per second, how many output samples are not 0, plus the DSP's main registers at a few
// points; then the same for the snapshot (image 4) the render test starts from. Finds why the power-on path played silence.
// Build: dotnet build tools/analysis/sound-silence.cs -o tools/analysis/bin/sound-silence ; run: dotnet tools/analysis/bin/sound-silence/sound-silence.dll
#:project ../../src/Axelay.Sound/Axelay.Sound.csproj
#:project ../../src/Axelay.Assets/Axelay.Assets.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
using System.Globalization;
using Axelay.Assets.Pack;
using Axelay.Sound;

string root = Directory.GetCurrentDirectory();
string stamp = Path.Combine(root, "captures", "sound-20261011", "sound-20261011-015431");
var rows = File.ReadAllLines(stamp + ".csv").Skip(1).Select(l => l.Split(','))
    .Select(f => (Kind: f[0], Frame: int.Parse(f[1], CultureInfo.InvariantCulture), A: f[3], B: f[4])).ToList();
rows = rows.Skip(rows.FindIndex(r => r.Kind == "reset") + 1).ToList();
var bank = Pack.Load(Path.Combine(root, "assets", "base")).Sound()!;
var port = new SoundPort(bank);
port.Boot();
string Regs(Dsp d) => $"FLG={d.Read(0x6C):X2} MVOL={d.Read(0x0C):X2}/{d.Read(0x1C):X2} EVOL={d.Read(0x2C):X2}/{d.Read(0x3C):X2} KON={d.Read(0x4C):X2} KOF={d.Read(0x5C):X2} DIR={d.Read(0x5D):X2} ENDX={d.Read(0x7C):X2} V0VOL={d.Read(0x00):X2}/{d.Read(0x01):X2} V0ENVX={d.Read(0x08):X2}";
Console.WriteLine($"after boot: samples {port.Chip.SampleCount} {Regs(port.Chip.Dsp)} pc ${port.Chip.Cpu.Pc:X4}");
int first = rows[0].Frame - 1, last = Math.Min(rows[^1].Frame, first + 60 * 40);
long nonzero = 0, total = 0; int sec = 0;
for (int frame = first; frame <= last; frame++)
{
    foreach (var r in rows.Where(r => r.Frame == frame))
    {
        if (r.Kind == "load") { port.LoadSet("$01:" + r.A); Console.WriteLine($"frame {frame}: load $01:{r.A}"); }
        else if (r.Kind == "cmd") port.Push(Convert.ToByte(r.A, 16));
    }
    port.Step();
    var s = port.Chip.TakeSamples();
    total += s.Length; nonzero += s.Count(v => v != 0);
    if ((frame - first) % 60 == 59)
    {
        Console.WriteLine($"sec {sec++}: nonzero {nonzero}/{total} {Regs(port.Chip.Dsp)} pc ${port.Chip.Cpu.Pc:X4}");
        nonzero = total = 0;
    }
}
Console.WriteLine($"sent {port.Sent.Count}: {string.Join(" ", port.Sent.Take(20).Select(x => x.Command.ToString("X2")))}");
var st = File.ReadLines(stamp + "-4-spc.txt").Select(l => l.Split(" = ")).ToDictionary(p => p[0], p => p[1]);
var snap = SoundChip.FromSnapshot(File.ReadAllBytes(stamp + "-4-spcram.bin"), File.ReadAllBytes(stamp + "-4-dsp.bin"), st, bank.BootRom);
Console.WriteLine($"snapshot 4: {Regs(snap.Dsp)}");

// The step-3 try as described: boot, 3 steps, set $80FC at once, then the title music $76 (with and without the $78 before it).
foreach (var (label, cmds, wait) in new[] { ("76 at once", new byte[] { 0x76 }, 0), ("76 after 10", new byte[] { 0x76 }, 10),
    ("78 76", new byte[] { 0x78, 0x76 }, 10), ("72 then 76", new byte[] { 0x72, 0x76 }, 10), ("73 then 76", new byte[] { 0x73, 0x76 }, 10) })
{
    var p = new SoundPort(bank);
    p.Boot();
    for (int i = 0; i < 3; i++) p.Step();
    p.LoadSet("$01:80FC");
    for (int i = 0; i < wait; i++) p.Step();
    foreach (var c in cmds) p.Push(c);
    p.Chip.TakeSamples();
    long nz = 0, tot = 0, lr = 0;
    for (int i = 0; i < 600; i++) { p.Step(); var s = p.Chip.TakeSamples(); tot += s.Length; nz += s.Count(v => v != 0); for (int k = 0; k < s.Length; k += 2) if (s[k] != s[k + 1]) lr++; }
    Console.WriteLine($"{label}: sent {string.Join(" ", p.Sent.Select(x => x.Command.ToString("X2")))} nonzero {nz}/{tot} left!=right {lr} {Regs(p.Chip.Dsp)}");
}

foreach (var name in new[] { bank.File.BootSet, "$01:8171", "$01:80FC", "$01:80E1" })
    Console.WriteLine($"{name}: " + string.Join(" ", bank.Set(name).Select(b => $"${b.Destination:X4}+{b.Data.Length:X}")));
{
    var p = new SoundPort(bank);
    p.Boot();
    for (int i = 0; i < 3; i++) p.Step();
    p.LoadSet("$01:8171");
    for (int i = 0; i < 30; i++) p.Step();
    p.LoadSet("$01:80FC");
    for (int i = 0; i < 10; i++) p.Step();
    p.Push(0x76);
    long nz = 0, tot = 0;
    for (int i = 0; i < 600; i++) { p.Step(); var s = p.Chip.TakeSamples(); tot += s.Length; nz += s.Count(v => v != 0); }
    Console.WriteLine($"logo set first, then 80FC, 76: nonzero {nz}/{tot} {Regs(p.Chip.Dsp)}");
}

foreach (var stop in new byte[] { 0x76, 0x78, 0x00 })
{
    var p = new SoundPort(bank);
    p.Boot();
    for (int i = 0; i < 3; i++) p.Step();
    p.LoadSet("$01:80FC");
    for (int i = 0; i < 10; i++) p.Step();
    p.Push(0x6E); p.Push(0x63);
    var line = new List<string>();
    for (int i = 0; i < 900; i++)
    {
        if (i == 300 && stop != 0) p.Push(stop);
        p.Step();
        var s = p.Chip.TakeSamples();
        if (i % 60 == 59) line.Add($"{s.Max(v => Math.Abs((int)v))}");
    }
    Console.WriteLine($"6E 63, then {stop:X2} at step 300: peak per second " + string.Join(" ", line));
}

// The SOUND option (M7 step 4c): $72 or $73 before the intro music, and $73 then $72 while it plays: how often left != right.
foreach (var (label, before, during) in new[] { ("none", (byte)0, (byte)0), ("72", (byte)0x72, (byte)0), ("73", (byte)0x73, (byte)0), ("73 then 72 at 300", (byte)0x73, (byte)0x72) })
{
    var p = new SoundPort(bank);
    p.Boot();
    for (int i = 0; i < 3; i++) p.Step();
    p.LoadSet("$01:80FC");
    for (int i = 0; i < 10; i++) p.Step();
    if (before != 0) p.Push(before);
    p.Push(0x6E); p.Push(0x63);
    var line = new List<string>();
    long differ = 0, all = 0;
    for (int i = 0; i < 600; i++)
    {
        if (i == 300 && during != 0) p.Push(during);
        p.Step();
        var s = p.Chip.TakeSamples();
        for (int k = 0; k < s.Length; k += 2) { all++; if (s[k] != s[k + 1]) differ++; }
        if (i % 100 == 99) { line.Add($"{differ}/{all}"); differ = all = 0; }
    }
    Console.WriteLine($"SOUND {label}: left != right per 100 steps " + string.Join(" ", line));
}

// What $72 and $73 change in the sound chip's memory (the same run with neither, $72 or $73 after the set; RAM after 60 steps).
byte[] RamAfter(byte cmd)
{
    var p = new SoundPort(bank);
    p.Boot();
    for (int i = 0; i < 3; i++) p.Step();
    p.LoadSet("$01:80FC");
    for (int i = 0; i < 10; i++) p.Step();
    p.Push(cmd == 0 ? (byte)0x3E : cmd);   // something in every run, so the timing is the same
    for (int i = 0; i < 60; i++) p.Step();
    return (byte[])p.Chip.Ram.Clone();
}
var r0 = RamAfter(0); var r2 = RamAfter(0x72); var r3 = RamAfter(0x73);
for (int a = 0; a < 0x10000; a++)
    if (r2[a] != r3[a] || r0[a] != r2[a]) Console.WriteLine($"${a:X4}: none(3E) {r0[a]:X2} 72 {r2[a]:X2} 73 {r3[a]:X2}");
