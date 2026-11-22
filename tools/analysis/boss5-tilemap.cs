// boss5-tilemap.cs: M5 step 12ac2 research. Prints stage 5's BG1 tilemap (32 x 64 words from VRAM word 0) of a video-memory dump
// (captures/stage5-20261108/vram-<frame>.bin) as rows: which columns hold non-zero entries, and optionally the entries of one row.
// Usage: dotnet build tools/analysis/boss5-tilemap.cs -o <dir>; dotnet <dir>/boss5-tilemap.dll <vram.bin> [row]
var v = File.ReadAllBytes(args[0]);
int Word(int w) => v[2 * w] | v[2 * w + 1] << 8;
if (args.Length > 1)
{
    int row = int.Parse(args[1]);
    int baseWord = (row < 32 ? 0 : 0x400) + (row & 31) * 32;
    for (int c = 0; c < 32; c++) Console.Write($"{Word(baseWord + c):X4} ");
    Console.WriteLine();
    return;
}
for (int row = 0; row < 64; row++)
{
    int baseWord = (row < 32 ? 0 : 0x400) + (row & 31) * 32;
    var cols = Enumerable.Range(0, 32).Where(c => Word(baseWord + c) != 0).ToList();
    Console.WriteLine($"row {row,2}: {cols.Count,2} non-zero" + (cols.Count > 0 ? $" cols {cols.First()}-{cols.Last()}" : ""));
}
