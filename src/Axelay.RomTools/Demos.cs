namespace Axelay.RomTools;

/// <summary>
/// M6 step 5: the six demos (mode $0D, $00:A9CB; docs/flow-findings.md section 8). Each is a compressed block decompressed to $7F:7000:
/// a header the stage set-up loads ($00:A16A: word 0 the stage, which the demo set-up writes over; +2 $1E38, +4 $1E3A, +6 $56, +8 $D6,
/// +$0A-$2B $0330-$0351), then from $7F:7030 (the set-up's pointer $1E34) pairs of words: the pad and the steps it is held
/// ($00:A236). The list has no end marker: the demo ends when its ship loses a life ($00:C10B); the pairs are read up to the block's end.
/// </summary>
public static class Demos
{
    /// <summary>The blocks by the stage they play ($1E64 = 1 ... 5, 0 play stages 1-6).</summary>
    public static readonly int[] Blocks = [0x1CE131, 0x1CE3FA, 0x1CE8C0, 0x1CEBCC, 0x11A000, 0x11A26F];

    public const int HeaderWords = 5, SlotWords = 17, FirstPair = 0x30;

    public sealed record Demo(int Stage, int RapidFire, int Difficulty, int Random, int Clock, int[] Slots, List<(int Pad, int Steps)> Input,
        int BlockBytes);

    public static Demo Read(SnesRom rom, int stage)
    {
        var data = Lz.Decompress(rom, Blocks[stage] >> 16, Blocks[stage] & 0xFFFF).Data;
        int W(int at) => data[at] | data[at + 1] << 8;
        var input = new List<(int, int)>();
        for (int at = FirstPair; at + 3 < data.Length; at += 4) input.Add((W(at), W(at + 2)));
        return new Demo(stage, W(2), W(4), W(6), W(8), [.. Enumerable.Range(0, SlotWords).Select(i => W(10 + 2 * i))], input, data.Length);
    }
}
