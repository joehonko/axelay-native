// copy-check.cs: stage 3's script copies (sub-commands 6, 7, 8) against a video-memory dump (M5 step 12i)
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;
var rom = SnesRom.Load(args[0]);
var v = File.ReadAllBytes(args[1]);
int word = Convert.ToInt32(args[2], 16);
Console.WriteLine("vram   " + Convert.ToHexString(v, word * 2, 32));
foreach (int a in args.Skip(3).Select(s => Convert.ToInt32(s, 16)))
{
    var e = TileLoads.Read(rom, a);
    var d = e.Source != 0 ? Lz.Decompress(rom, e.Source >> 16, e.Source & 0xFFFF).Data : [];
    Console.WriteLine($"entry {a:X2}: source {e.Source:X6} buffer {e.Buffer:X6} word {e.VramWord:X4} bytes {e.Bytes:X} block {d.Length:X} " + (d.Length >= 32 ? Convert.ToHexString(d, 0, 32) : ""));
    int at = -1;
    var key = v.AsSpan(word * 2, 32).ToArray();
    for (int i = 0; d.Length >= 32 && i + 32 <= d.Length && at < 0; i++) if (d.AsSpan(i, 32).SequenceEqual(key)) at = i;
    Console.WriteLine($"   the dump's 32 bytes in the block at {at:X}");
}
