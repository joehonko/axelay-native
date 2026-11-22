// boss5-vramdiff.cs: M5 step 12ac2 research. Compares the BG1 tilemap (words $0000-$07FF, 32 x 64) of two video-memory dumps: per tilemap row
// the columns that differ. Usage: dotnet build tools/analysis/boss5-vramdiff.cs -o <dir>; dotnet <dir>/boss5-vramdiff.dll <a.bin> <b.bin>
var a = File.ReadAllBytes(args[0]);
var b = File.ReadAllBytes(args[1]);
int Word(byte[] v, int w) => v[2 * w] | v[2 * w + 1] << 8;
int total = 0;
for (int row = 0; row < 64; row++)
{
    int baseWord = (row < 32 ? 0 : 0x400) + (row & 31) * 32;
    var cols = Enumerable.Range(0, 32).Where(c => Word(a, baseWord + c) != Word(b, baseWord + c)).ToList();
    total += cols.Count;
    if (cols.Count > 0) Console.WriteLine($"row {row,2}: {cols.Count,2} differ, cols {cols.First()}-{cols.Last()}");
}
Console.WriteLine($"{total} words differ");
