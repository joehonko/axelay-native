// ground-cmp.cs: the port's tilemap (port-<n>.txt: entry/maprow per cell) against the original's RAM tilemap (wram-<n>.txt): differing cells per tilemap row
var lines = File.ReadAllLines(args[0]); var map = Convert.FromHexString(lines[1]);
var port = File.ReadAllText(args[1]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
for (int r = 0; r < 64; r++)
{
    int bad = 0, empty = 0; string pm = "";
    for (int c = 0; c < 64; c++)
    {
        var p = port[r * 64 + c].Split('/'); int pe = Convert.ToInt32(p[0], 16); if (c == 0) pm = p[1];
        int oe = map[(r * 64 + c) * 2] | map[(r * 64 + c) * 2 + 1] << 8;
        if (pe != oe) { bad++; if (oe == 0) empty++; }
    }
    if (bad > 0) Console.WriteLine("  columns: " + string.Join(",", Enumerable.Range(0, 64).Where(c => Convert.ToInt32(port[r * 64 + c].Split((char)47)[0], 16) != (map[(r * 64 + c) * 2] | map[(r * 64 + c) * 2 + 1] << 8))));
    Console.WriteLine($"row {r}: {bad} differ ({empty} empty in the original), port map row at col 0: {pm}");
}
