namespace Axelay.RomTools;

/// <summary>
/// The Konami logo's screen (mode 0, M6 step 5c; docs/flow-findings.md section 8): what its set-up ($02:FDA5) loads and what its
/// animation copies later.
/// <list type="bullet">
/// <item>tiles: block <see cref="TileBlock"/> (Lz, via $7F:8000) to VRAM word $2000, $2000 bytes (BG1 and BG2 share them);</item>
/// <item>BG2's map: block <see cref="Bg2MapBlock"/> to word $1000, $800 bytes (the first 32 x 32 screen of its 64 x 64 map);</item>
/// <item>BG1's map (16 x 16 tiles, $2105 = $19): the screen list <see cref="ScreenList"/> read by $00:8137 (kind 0: a mode byte, then
/// per entry a VRAM word and a long address of a <see cref="RingLz"/> stream, $FFFF ends; $00:81E5/$8202 upload each);</item>
/// <item>colours: the palette program <see cref="SetUpProgram"/> started by $00:8A2A (bank $01: kind 1, a delay byte, a repeat byte, then
/// (bank $04 item, work-RAM destination) pairs, 0 ends; <see cref="Palettes.ReadList"/>), and three programs of one row each started later
/// (<see cref="RowPrograms"/>);</item>
/// <item>the beam's head: four text records by the table <see cref="FrameTable"/> (bank $01) drawn with the base $2C00 ($02:FE57).</item>
/// </list>
/// </summary>
public static class LogoScreen
{
    public const int TileBlock = 0x1CCC21, TileWord = 0x2000, TileBytes = 0x2000;
    public const int Bg2MapBlock = 0x1CD6C8, Bg2MapWord = 0x1000, Bg2MapBytes = 0x800;
    public const int ScreenList = 0x01ECD7, Bg1MapWord = 0x0000;
    public const int SetUpProgram = 0x01ECE5;
    public const int FrameTable = 0x01ECA7, FrameCount = 4, FrameBase = 0x2C00;

    /// <summary>The palette programs the animation starts later, by the view's HDMA number (LogoView.Hdma): 1 $ED03 (state 5),
    /// 2 $ED0C (state 6, first step), 3 $ECFA (state 6 after the pause).</summary>
    public static readonly (int Number, int Program)[] RowPrograms = [(1, 0x01ED03), (2, 0x01ED0C), (3, 0x01ECFA)];

    /// <summary>One upload of the screen list: a RingLz stream to a VRAM word.</summary>
    public sealed record ListEntry(int VramWord, int Source);

    /// <summary>Reads a screen list of kind 0 with mode 0 (the only kind the logo uses).</summary>
    public static IReadOnlyList<ListEntry> ReadScreenList(SnesRom rom, int list)
    {
        int bank = list >> 16, p = list & 0xFFFF;
        int kind = rom.Byte(bank, p), mode = rom.Byte(bank, p + 1);
        if (kind != 0 || mode != 0) throw new InvalidDataException($"screen list ${list:X6}: kind {kind}, mode {mode} (only 0, 0 is read)");
        var entries = new List<ListEntry>();
        for (p += 2; rom.Word(bank, p) != 0xFFFF; p += 5)
            entries.Add(new ListEntry(rom.Word(bank, p), rom.Word(bank, p + 2) | rom.Byte(bank, p + 4) << 16));
        return entries;
    }

    /// <summary>Video memory as the set-up leaves it (before the first frame of the beam's head is drawn).</summary>
    public static LoadedMemory Memory(SnesRom rom)
    {
        var memory = new LoadedMemory();
        void Put(byte[] data, int bytes, int word)
        {
            Array.Copy(data, 0, memory.Vram, 2 * word, Math.Min(bytes, data.Length));
            Array.Fill(memory.VramWritten, true, 2 * word, bytes);
        }
        Put(Lz.Decompress(rom, TileBlock >> 16, TileBlock & 0xFFFF).Data, TileBytes, TileWord);
        Put(Lz.Decompress(rom, Bg2MapBlock >> 16, Bg2MapBlock & 0xFFFF).Data, Bg2MapBytes, Bg2MapWord);
        foreach (var e in ReadScreenList(rom, ScreenList))
        {
            var data = RingLz.Decompress(rom, e.Source >> 16, e.Source & 0xFFFF).Data;
            Put(data, data.Length, e.VramWord);
        }
        return memory;
    }

    /// <summary>The 256 colours (512 bytes) after the set-up's palette program.</summary>
    public static byte[] Palette(SnesRom rom)
    {
        var palette = new byte[512];
        Palettes.Apply(palette, Palettes.ReadList(rom, SetUpProgram & 0xFFFF));
        return palette;
    }

    /// <summary>The colours a later program writes: its first colour index and the colours.</summary>
    public static (int FirstColour, int[] Colours) RowLoad(SnesRom rom, int program)
    {
        var items = Palettes.ReadList(rom, program & 0xFFFF);
        if (items.Count != 1) throw new InvalidDataException($"palette program ${program:X6}: {items.Count} items, one expected");
        var item = items[0];
        return ((item.Destination - Palettes.Base) / 2, [.. Enumerable.Range(0, item.Bytes.Length / 2).Select(i => item.Bytes[2 * i] | item.Bytes[2 * i + 1] << 8)]);
    }
}
