// stage6-base.cs: M5 step 12ah research. Applies stage 6's script loads (sub-commands 06 decompress, 08 tile load, 07 video copy,
// in script order up to a position) to the loaded memory and compares the base part's tilemaps (stage 2's format: pages of 8 x 8
// metatiles read by $00:C3E5; BG1 map base $082C = 0, BG2 $0D80, both from column 960) and tiles with the dumps.
// Usage: dotnet build tools/analysis/stage6-base.cs -o <dir>; dotnet <dir>/stage6-base.dll <rom> <capture dir> <position> <frame>...
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;

var rom = SnesRom.Load(args[0]);
string dir = args[1];
int upTo = int.Parse(args[2]);
var memory = Stage6Setup.LoadMemory(rom);
var w = memory.Wram7E;
foreach (var r in StageScript.Read(rom, 5).Where(r => r.IsCommand && r.Command is 6 or 7 or 8 or 0x10 && r.Position <= upTo).OrderBy(r => r.Position))
{
    if (r.Command == 0x10) { Array.Clear(memory.Wram7F, 0x8000, 0x2000); continue; }   // $02:C14F fills $7F:8000-$9FFF with zeros
    var e = TileLoads.Read(rom, r.CommandArgument);
    if (e.Source != 0)
    {
        var block = Lz.Decompress(rom, e.Source >> 16, e.Source & 0xFFFF).Data;
        var buf = memory.Wram(e.Buffer >> 16);
        Array.Copy(block, 0, buf, e.Buffer & 0xFFFF, block.Length);
        Console.WriteLine($"pos {r.Position}: {r.Command:X2}/{r.CommandArgument:X2} ${e.Source:X6} -> ${e.Buffer:X6} .. ${(e.Buffer & 0xFFFF) + block.Length - 1:X4} (${block.Length:X})");
    }
    if (r.Command is 7 or 8 && e.VramWord != 0 || r.Command == 7)
    {
        var buf = memory.Wram(e.Buffer >> 16);
        Array.Copy(buf, e.Buffer & 0xFFFF, memory.Vram, 2 * e.VramWord, Math.Min(e.Bytes, 0x10000 - 2 * e.VramWord));
        for (int i = 0; i < e.Bytes && 2 * e.VramWord + i < 0x10000; i++) memory.VramWritten[2 * e.VramWord + i] = true;
    }
}
ushort Word(byte[] b, int a) => (ushort)(b[a & 0xFFFF] | b[(a + 1) & 0xFFFF] << 8);
ushort[] Column(int mapBase, int column)
{
    var e = new ushort[32 * 4];
    for (int row = 0; row < 8; row++)
    {
        int c = column;
        int x = (c >> 6) * 128 + (c & 7) * 16 + ((c >> 3) & 7) * 2;   // pages of 8 columns x 8 rows
        // stage 2's fetch: map word at base + (c >> 6) x 128 + (c & 7) x 16 + ((c >> 3) & 7) x 2 for row r: ((c>>3)&7) is the row
        x = (c >> 3) * 128 + row * 16 + (c & 7) * 2;
        ushort cell = Word(w, 0x8000 + mapBase + x);
        int mt = (cell & 0x7FF) * 32 + 0xB000;
        bool mirror = (cell & 0x8000) != 0, flip = (cell & 0x4000) != 0;
        ushort toggle = (ushort)((flip ? 0x8000 : 0) | (mirror ? 0x4000 : 0));
        for (int r = 0; r < 4; r++)
            for (int k = 0; k < 4; k++)
                e[(row * 4 + r) * 4 + k] = (ushort)(Word(w, mt + ((flip ? 3 - r : r) * 4 + (mirror ? 3 - k : k)) * 2) ^ toggle);
    }
    return e;
}
foreach (var fs in args[3..])
{
    int f = int.Parse(fs);
    var v = File.ReadAllBytes(Path.Combine(dir, $"vram-{f}.bin"));
    int same = 0, written = 0;
    for (int n = 0x1000; n < 0x5000; n += 16)
    {
        if (!memory.VramWritten[2 * n]) continue;
        written++;
        if (v.AsSpan(2 * n, 32).SequenceEqual(memory.Vram.AsSpan(2 * n, 32))) same++;
    }
    Console.WriteLine($"{f}: BG tiles at words $1000-$4FFF written by the loads {written}, equal {same}");
    foreach (var (name, word, mapBase) in new[] { ("BG1", 0x0000, 0x0000), ("BG2", 0x0800, 0x0D80) })
    {
        var cols = Enumerable.Range(0, 400).Select(c => Column(mapBase, c)).ToArray();
        var parts = new List<string>();
        for (int tc = 0; tc < 16; tc++)   // 64 tiles wide = 16 columns, 32 tall
        {
            var t = new ushort[128];
            for (int y = 0; y < 32; y++)
                for (int k = 0; k < 4; k++)
                {
                    int x = tc * 4 + k, a = (word + (x / 32) * 0x400 + y * 32 + x % 32) * 2;
                    t[y * 4 + k] = Word(v, a);
                }
            var hits = Enumerable.Range(960, 400 - 960 < 0 ? 0 : 0).ToList();
            int best = -1, bestCount = -1;
            for (int c = 100; c < 400; c++) { int n = 0; for (int i = 0; i < 128; i++) if (cols[c][i] == t[i]) n++; if (n > bestCount) { bestCount = n; best = c; } }
            parts.Add($"{best}:{bestCount}");
        }
        Console.WriteLine($"  {name}: {string.Join(" ", parts)}");
    }
}
