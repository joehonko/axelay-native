namespace Axelay.RomTools;

/// <summary>
/// The calls to the decompressor in the ROM that use the common argument pattern (docs/spike-b-findings.md):
/// <c>LDX #source ; LDA #sourceBank ; XBA ; LDY #destination ; LDA #destinationBank ; JSL $00:8922</c> (8-bit accumulator).
/// </summary>
public static class DecompressorCalls
{
    public const int Entry = 0x008922;

    public sealed record Call(int Site, int SourceBank, int Source, int DestinationBank, int Destination);

    /// <summary>Every JSL $00:8922 in the ROM (file offsets), whatever its arguments.</summary>
    public static IReadOnlyList<int> FindAllSites(SnesRom rom)
    {
        var sites = new List<int>();
        var b = rom.Bytes;
        for (int i = 0; i + 4 <= b.Length; i++)
            if (b[i] == 0x22 && b[i + 1] == (Entry & 0xFF) && b[i + 2] == (Entry >> 8 & 0xFF) && b[i + 3] == Entry >> 16) sites.Add(i);
        return sites;
    }

    /// <summary>The calls preceded by the common argument pattern, with their arguments.</summary>
    public static IReadOnlyList<Call> FindPatternCalls(SnesRom rom)
    {
        var calls = new List<Call>();
        var b = rom.Bytes;
        foreach (int i in FindAllSites(rom))
        {
            if (i < 11) continue;
            if (b[i - 11] != 0xA2 || b[i - 8] != 0xA9 || b[i - 6] != 0xEB || b[i - 5] != 0xA0 || b[i - 2] != 0xA9) continue;
            calls.Add(new Call(i, b[i - 7], b[i - 10] | b[i - 9] << 8, b[i - 1], b[i - 4] | b[i - 3] << 8));
        }
        return calls;
    }
}
