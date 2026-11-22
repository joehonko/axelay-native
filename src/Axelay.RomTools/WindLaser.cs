namespace Axelay.RomTools;

/// <summary>
/// The wind laser's data in bank $13 (M6 step 6, docs/ship-findings.md section 10): bare 4-byte sprite pieces at $13:8000-$807F,
/// the path table at $13:8080 (one word per path, 12 used: the fire routine $02:956A picks path h, h + 3, h + 6, h + 9 with h from
/// Right/Left), and the paths from $13:8098: 6-byte entries (dx, dy, piece word; a negative piece word is drawn as a 16x16 piece by
/// $02:B08B, a positive one ORed with $8000 as an 8x8 piece by $02:B232). The beam handler $02:A692 reads on until the beam leaves
/// the screen, which can be past a path's end (into the next one) when the ship is far left: the pack keeps $13:8000-$9FFF.
/// </summary>
public static class WindLaser
{
    public const int Bank = 0x13, First = 0x8000, End = 0xA000, PathTable = 0x8080, Paths = 12, FirstPath = 0x8098;

    /// <summary>The bytes $13:8000-$9FFF.</summary>
    public static byte[] Data(SnesRom rom) => Enumerable.Range(First, End - First).Select(a => (byte)rom.Byte(Bank, a)).ToArray();

    /// <summary>The path entries from $13:8098 up to the first path pointer's end region (the last path ends where the entries stop
    /// looking like a path: at the first entry whose piece word is outside $0000-$007F and $8000-$807F).</summary>
    public static IReadOnlyList<(int Address, int Dx, int Dy, int Piece)> PathEntries(SnesRom rom)
    {
        var list = new List<(int, int, int, int)>();
        for (int a = FirstPath; a + 6 <= End; a += 6)
        {
            int piece = rom.Word(Bank, a + 4);
            if ((piece & 0x7FFF) >= 0x80) break;
            list.Add((a, rom.Word(Bank, a), rom.Word(Bank, a + 2), piece));
        }
        return list;
    }

    /// <summary>The pieces the paths draw: address in bank $13 and piece size (16 when some entry draws it with $02:B08B, else 8).</summary>
    public static IReadOnlyList<(int Address, int Size)> Pieces(SnesRom rom) =>
        PathEntries(rom).GroupBy(e => 0x8000 | e.Piece).OrderBy(g => g.Key)
            .Select(g => (g.Key, g.Any(e => (e.Piece & 0x8000) != 0) ? 16 : 8)).ToList();
}
