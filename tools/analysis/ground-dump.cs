// ground-dump.cs: reads captures/ground3/wram-<frame>.txt (log-stage.lua AXELAY_DUMP_FRAME): prints the ground table's flagged tiles and a tilemap cell
var lines = File.ReadAllLines(args[0]);
byte[] H(string s) => Convert.FromHexString(s);
var map = H(lines[1]); var table = H(lines[3]);
Console.WriteLine("flagged: " + string.Join(" ", Enumerable.Range(0, 1024).Where(i => table[i] != 0).Select(i => i + ":" + table[i])));
for (int k = 1; k + 1 < args.Length; k += 2)
{
    int col = int.Parse(args[k]), row = int.Parse(args[k + 1]);
    int e = map[row * 128 + col * 2] | map[row * 128 + col * 2 + 1] << 8;
    Console.WriteLine($"cell ({col},{row}) = {e:X4} tile {e & 0x3FF} flag {table[e & 0x3FF]}");
}
if (args.Length == 1 || args[^1] == "find")
{
    var hits = new List<string>();
    for (int i = 0; i < map.Length; i += 2) { int e = map[i] | map[i + 1] << 8; if (e == 0x69C4 || e == 0x69C5) hits.Add($"{i:X4}:{e:X4}(row {i / 128} col {i % 128 / 2})"); }
    Console.WriteLine("0x69C4/5 at: " + string.Join(" ", hits));
    Console.WriteLine("nonzero words: " + Enumerable.Range(0, map.Length / 2).Count(i => (map[2 * i] | map[2 * i + 1]) != 0));
}
