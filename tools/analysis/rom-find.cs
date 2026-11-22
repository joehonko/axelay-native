// rom-find.cs: finds byte patterns in the ROM and prints their LoROM CPU addresses, e.g. operand references to a work-RAM table.
// Usage: dotnet build tools/analysis/rom-find.cs -o <dir>; dotnet <dir>/rom-find.dll <rom> <hex pattern> [more patterns...]
//   pattern: hex bytes, "??" matches any byte, e.g. "80 AF" (operand $AF80) or "BF 80 AF 7E" (LDA $7E:AF80,X).
// Research aid; prints addresses only.
var rom = File.ReadAllBytes(args[0]);
foreach (var pat in args[1..])
{
    var p = pat.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(s => s == "??" ? -1 : Convert.ToInt32(s, 16)).ToArray();
    var hits = new List<string>();
    for (int i = 0; i + p.Length <= rom.Length; i++)
    {
        bool ok = true;
        for (int j = 0; j < p.Length && ok; j++) ok = p[j] < 0 || rom[i + j] == p[j];
        if (ok) hits.Add($"${i / 0x8000:X2}:{0x8000 + i % 0x8000:X4}");
    }
    Console.WriteLine($"{pat}: {hits.Count} hits {string.Join(" ", hits.Take(60))}");
}
