// stage-script.cs: M1 step 4. Decodes a stage script from the ROM and checks it against a headless capture
// (tools/mesen/log-script.lua). Format (docs/stage-data-findings.md section 7): per-stage pointer table at $01:8704 (word
// per stage, bank $1C); records of 5 bytes: word trigger (bits 0-13 = stage position, bits 14-15 = level flags compared
// with $0378), byte type ($FF = command with sub-command byte +3 and argument byte +4; otherwise an object type, handler
// table $04:ADD7), word argument.
// Usage: dotnet build tools/analysis/stage-script.cs -o <dir>
//        dotnet <dir>/stage-script.dll <rom> [<stage index 0-5> [<capture csv>]]
// Without a capture it lists the records until the first one whose position goes backwards (end of the listing, not a
// proven end marker). Research aid; the output is derived from the ROM and is not committed.
var rom = File.ReadAllBytes(args[0]);
int stage = args.Length > 1 ? int.Parse(args[1]) : 0;
int Off(int bank, int addr) => (bank & 0x7F) * 0x8000 + (addr - 0x8000);
int W(int off) => rom[off] | rom[off + 1] << 8;

Console.Write("script table $01:8704:");
for (int s = 0; s < 6; s++) Console.Write($" {s}:$1C:{W(Off(0x01, 0x8704) + s * 2):X4}");
Console.WriteLine();
int first = W(Off(0x01, 0x8704) + stage * 2);

// decode records
var records = new List<(int addr, int word, int type, int arg)>();
int prevPos = -1;
for (int a = first; a < 0x10000 - 5; a += 5)
{
    int o = Off(0x1C, a), word = W(o), type = rom[o + 2], arg = W(o + 3);
    if ((word & 0x3FFF) + 64 < prevPos) break;
    prevPos = Math.Max(prevPos, word & 0x3FFF);
    records.Add((a, word, type, arg));
}
Console.WriteLine($"stage {stage + 1}: {records.Count} records from $1C:{first:X4} until the position goes backwards (at $1C:{first + records.Count * 5:X4})");
foreach (var r in records)
    Console.WriteLine($"  $1C:{r.addr:X4}  pos {r.word & 0x3FFF,5}  flags {r.word >> 14}  " +
        (r.type == 0xFF ? $"command {r.arg & 0xFF:X2} arg {r.arg >> 8:X2}" : $"object type {r.type:X2} arg {r.arg:X4}"));

if (args.Length < 3) return;

// ---- check against the capture ----
var lines = File.ReadAllLines(args[2]).Skip(1).Select(l => l.Split(',')).ToList();
var pos = lines.Where(p => p[0] == "p").ToDictionary(p => int.Parse(p[1]), p => (0x10000 - Convert.ToInt32(p[2], 16)) & 0xFFFF);
var events = lines.Where(p => p[0] == "d" || p[0] == "k").Select(p => (kind: p[0], frame: int.Parse(p[1]), addr: Convert.ToInt32(p[2], 16), bytes: p[0] == "d" ? p[3] : "", limit: p[0] == "d" ? Convert.ToInt32(p[4], 16) : -1)).ToList();
int ok = 0, bad = 0, limit = events.Where(e => e.limit >= 0).Select(e => e.limit).FirstOrDefault();
int expectAddr = first;
foreach (var e in events)
{
    var problems = new List<string>();
    if (e.addr != expectAddr) problems.Add($"expected record $1C:{expectAddr:X4} next");
    var r = records.FirstOrDefault(x => x.addr == e.addr);
    if (r.addr == 0) problems.Add("address not in the decoded list");
    else
    {
        bool skip = r.word >= limit;
        if (e.kind == "k" && !skip) problems.Add($"skipped but word {r.word:X4} < $0378 {limit:X4}");
        if (e.kind == "d")
        {
            if (skip) problems.Add($"dispatched but word {r.word:X4} >= $0378 {limit:X4}");
            // the reader copies word & $3FFF, type, arg (6 bytes from +0, +2, +4; only 5 are the record)
            string expect = $"{(r.word & 0x3FFF) & 0xFF:X2}{(r.word & 0x3FFF) >> 8:X2}{r.type:X2}{r.arg & 0xFF:X2}{r.arg >> 8:X2}";
            if (e.bytes != expect) problems.Add($"copied {e.bytes}, ROM gives {expect}");
            // due on this frame: position (end of this frame's p row is labelled frame+1) reaches the trigger
            if (pos.TryGetValue(e.frame + 1, out int p) && p < (r.word & 0x3FFF)) problems.Add($"dispatched at position {p} < trigger {r.word & 0x3FFF}");
            if (pos.TryGetValue(e.frame, out int p0) && p0 >= (r.word & 0x3FFF) && events.Any(x => x.frame < e.frame && x.addr == e.addr - 5 && x.frame == e.frame - 0) == false
                && !events.Any(x => x.addr < e.addr && x.frame == e.frame)) problems.Add($"due earlier (position {p0} on the frame before)");
        }
    }
    if (problems.Count == 0) ok++; else { bad++; Console.WriteLine($"  {e.kind} frame {e.frame} $1C:{e.addr:X4}: {string.Join("; ", problems)}"); }
    expectAddr = e.addr + 5;
}
Console.WriteLine($"capture: {ok} of {ok + bad} dispatched/skipped records agree with the ROM decode ($0378 = {limit:X4}); last position {pos.Values.Max()}");
