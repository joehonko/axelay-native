namespace Axelay.RomTools;

/// <summary>
/// Work RAM (banks $7E and $7F) and video memory as filled by the game's loading code, for the parts the converter needs.
/// </summary>
public sealed class LoadedMemory
{
    public byte[] Wram7E { get; } = new byte[0x10000];
    public byte[] Wram7F { get; } = new byte[0x10000];
    public byte[] Vram { get; } = new byte[0x10000];

    /// <summary>Which VRAM bytes some load wrote (the rest is unknown, not zero).</summary>
    public bool[] VramWritten { get; } = new bool[0x10000];

    public byte[] Wram(int bank) => bank switch
    {
        0x7E => Wram7E,
        0x7F => Wram7F,
        _ => throw new ArgumentOutOfRangeException(nameof(bank), $"${bank:X2} is not a work RAM bank"),
    };
}

/// <summary>
/// Reads the two steps the loading routines are made of and replays them:
/// <list type="bullet">
/// <item>decompress: <c>LDX #src ; LDA #srcBank ; XBA ; LDY #dst ; LDA #dstBank ; JSL $00:8922</c> (8-bit A);</item>
/// <item>upload to video memory: <c>LDA #bank ; STA $92 ; REP #$20 ; LDX #src ; LDA #byteCount ; LDY #vramWord ; JSL $00:8805</c>
/// (helper $00:8805: X = source, $92 = its bank, A = byte count, Y = VRAM word address, DMA channel 0; read from the ROM).</item>
/// </list>
/// The routines are given as address ranges read in the disassembly (GameAddresses); other instructions in a range are
/// ignored, so a range must only be used where those two steps are all that matters.
/// </summary>
public static class LoadRoutines
{
    public abstract record Step(int Site);
    public sealed record Decompress(int Site, int SourceBank, int Source, int DestinationBank, int Destination) : Step(Site);
    public sealed record Upload(int Site, int SourceBank, int Source, int ByteCount, int VramWord) : Step(Site);

    public static IReadOnlyList<Step> Parse(SnesRom rom, int startLong, int endLong)
    {
        var b = rom.Bytes;
        int start = SnesRom.Offset(startLong), end = SnesRom.Offset(endLong);
        var steps = new List<Step>();
        for (int i = start; i < end; i++)
        {
            if (i + 18 < b.Length && b[i] == 0xA2 && b[i + 3] == 0xA9 && b[i + 5] == 0xEB && b[i + 6] == 0xA0 && b[i + 9] == 0xA9
                && b[i + 11] == 0x22 && b[i + 12] == 0x22 && b[i + 13] == 0x89 && b[i + 14] == 0x00)
            {
                steps.Add(new Decompress(SnesRom.CpuAddress(i + 11), b[i + 4], b[i + 1] | b[i + 2] << 8, b[i + 10], b[i + 7] | b[i + 8] << 8));
                i += 14;
            }
            else if (i + 18 < b.Length && b[i] == 0xA9 && b[i + 2] == 0x85 && b[i + 3] == 0x92 && b[i + 4] == 0xC2 && b[i + 5] == 0x20
                && b[i + 6] == 0xA2 && b[i + 9] == 0xA9 && b[i + 12] == 0xA0 && b[i + 15] == 0x22 && b[i + 16] == 0x05 && b[i + 17] == 0x88 && b[i + 18] == 0x00)
            {
                steps.Add(new Upload(SnesRom.CpuAddress(i + 15), b[i + 1], b[i + 7] | b[i + 8] << 8, b[i + 10] | b[i + 11] << 8, b[i + 13] | b[i + 14] << 8));
                i += 18;
            }
        }
        return steps;
    }

    public static void Run(SnesRom rom, IEnumerable<Step> steps, LoadedMemory memory)
    {
        foreach (var step in steps)
        {
            switch (step)
            {
                case Decompress d:
                    var data = Lz.Decompress(rom, d.SourceBank, d.Source).Data;
                    var ram = memory.Wram(d.DestinationBank);
                    int n = Math.Min(data.Length, ram.Length - d.Destination);
                    Array.Copy(data, 0, ram, d.Destination, n);
                    break;
                case Upload u:
                    var source = memory.Wram(u.SourceBank);
                    for (int k = 0; k < u.ByteCount; k++)
                    {
                        int v = (u.VramWord * 2 + k) & 0xFFFF;
                        memory.Vram[v] = source[(u.Source + k) & 0xFFFF];
                        memory.VramWritten[v] = true;
                    }
                    break;
            }
        }
    }
}
