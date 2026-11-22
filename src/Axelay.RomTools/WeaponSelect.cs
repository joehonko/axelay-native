namespace Axelay.RomTools;

/// <summary>
/// M6 step 4: the tables the weapon select's logic reads and draws from (bank $05, $05:97CE-$9C88; docs/flow-findings.md section 7):
/// the weapons each stage offers per slot, their names and pictures, the panel's places, the previews, the AIR / GROUND labels, the
/// slot labels' glow and the two sprite definitions. Read from the ROM as the routines read them; the game keeps them in the pack
/// (screens/weapon/selection.json).
/// </summary>
public static class WeaponSelect
{
    /// <summary>$05:9CD5: per stage (12 bytes) and slot (4 bytes) the weapon ids the slot offers, 0 ending the list ($05:9C66).</summary>
    public const int OptionsTable = 0x059CD5;
    /// <summary>$05:9D36: per weapon id 16 font characters, the name ($05:9BCB).</summary>
    public const int NamesTable = 0x059D36;
    /// <summary>$05:9DF6: per place (slot x 4 + option) the BG1 map word of its 4 x 4 picture ($05:9C79).</summary>
    public const int PlacesTable = 0x059DF6;
    /// <summary>$05:9E0E: per weapon id the first map entry of its 4 x 4 picture (16 consecutive tiles, 4 a row; $05:9C2A).</summary>
    public const int PicturesTable = 0x059E0E;
    /// <summary>$05:9E26: per weapon id the preview (0-7) the window shows ($05:98E9).</summary>
    public const int PreviewTypes = 0x059E26;
    /// <summary>$05:9E32/$9E36 (not chosen) and $9E3A/$9E3E (the cursor's): the high byte the picture's 16 entries get, for the slot's
    /// first option and for the others ($05:99F1, $05:9A35).</summary>
    public const int NormalHigh = 0x059E32, LitHigh = 0x059E3A;
    /// <summary>$01:DD31: per weapon id four words, the first two the 3 x 2 BG3 pictures beside the name before and after the slot is
    /// confirmed (0: none; $05:9BA0).</summary>
    public const int SmallPicturesTable = 0x01DD31;
    /// <summary>$05:9CD0: STAGE, drawn at BG3 word $5A17 with base $2000; the digit (stage + 2) at $5A1D ($05:97DA).</summary>
    public const int StageText = 0x059CD0;
    /// <summary>$1B:F726: the AIR (0) and GROUND (1) labels, BG1 map pieces in the list format $03:EB3F draws (here at word $0238).</summary>
    public const int LabelsTable = 0x1BF726;
    /// <summary>$05:99CD: per slot the address (bank $05) of its glow list ($03:E228: source colours, palette buffer address, target
    /// colours): $99DD, $99D3, $99E7, so slot I pulses entries 119-120, slot II 117-118, slot III 121-122 ($05:9887).</summary>
    public const int GlowPointers = 0x0599CD;

    public static List<int> GlowLists(SnesRom rom) => [.. Enumerable.Range(0, Slots).Select(s => 0x050000 | Word(rom, GlowPointers + 2 * s))];
    /// <summary>$04:C30F: the six colours $05:9865 copies to entries 117-122 each step (the slot labels).</summary>
    public const int SlotColours = 0x04C30F;
    /// <summary>$05:9E42: the cursor's and the chosen weapons' frame; $05:9E4A: the rings beside the names (both $02:B143).</summary>
    public const int FrameDefinition = 0x059E42, RingDefinition = 0x059E4A;
    /// <summary>$06:F731, decompressed by $05:9831 to $7F:8000: the previews (8 x 7 entries each, four a row of the 32-entry block).</summary>
    public const int PreviewBlock = 0x06F731;
    /// <summary>The bit mask $05:99A3 shifts by the weapon id: the carry out picks the label (1 = GROUND).</summary>
    public const int GroundMask = 0x0F80;

    public const int Stages = 6, Slots = 3, Weapons = 12;

    public static List<List<List<int>>> Options(SnesRom rom) =>
        [.. Enumerable.Range(0, Stages).Select(stage => Enumerable.Range(0, Slots).Select(slot =>
        {
            var list = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                int id = Byte(rom, OptionsTable + 12 * stage + 4 * slot + i);
                if (id == 0) return list;
                list.Add(id);
            }
            throw new InvalidDataException($"stage {stage + 1} slot {slot}: no 0 ends the options (the count loop $05:98B5 would run on)");
        }).ToList())];

    public static List<List<int>> Names(SnesRom rom) =>
        [.. Enumerable.Range(0, Weapons).Select(id => Enumerable.Range(0, 16).Select(i => Byte(rom, NamesTable + 16 * id + i)).ToList())];

    public static List<int> Places(SnesRom rom) => [.. Enumerable.Range(0, 12).Select(i => Word(rom, PlacesTable + 2 * i))];

    public static List<int> Pictures(SnesRom rom) => [.. Enumerable.Range(0, Weapons).Select(id => Word(rom, PicturesTable + 2 * id))];

    public static List<int> Previews(SnesRom rom) => [.. Enumerable.Range(0, Weapons).Select(id => Byte(rom, PreviewTypes + id))];

    /// <summary>The high bytes [not chosen: first option, others; cursor: first option, others] (each table repeats one byte four times).</summary>
    public static List<int> Highs(SnesRom rom)
    {
        var highs = new List<int>();
        foreach (var table in new[] { NormalHigh, NormalHigh + 4, LitHigh, LitHigh + 4 })
        {
            int b = Byte(rom, table);
            if (Enumerable.Range(1, 3).Any(i => Byte(rom, table + i) != b)) throw new InvalidDataException($"${table:X6}: not one byte four times");
            highs.Add(b);
        }
        return highs;
    }

    /// <summary>Per weapon id [before, after confirming]: 6 map entries (3 a row, two rows) or empty.</summary>
    public static List<List<List<int>>> SmallPictures(SnesRom rom) =>
        [.. Enumerable.Range(0, Weapons).Select(id => Enumerable.Range(0, 2).Select(confirmed =>
        {
            int pointer = Word(rom, SmallPicturesTable + 8 * id + 2 * confirmed);
            return pointer == 0 ? new List<int>() : Enumerable.Range(0, 6).Select(i => rom.Word(0x01, pointer + 2 * i)).ToList();
        }).ToList())];

    public static List<int> StageCharacters(SnesRom rom) => [.. Enumerable.Range(0, 5).Select(i => Byte(rom, StageText + i))];

    /// <summary>The two labels as (offset from the destination word, entry) pairs, decoded as $03:EB3F reads its lists (a byte count, 0
    /// ends, $FF a row down; after the count a word below $100 skips that many entries; rows of $20 words).</summary>
    public static List<List<int[]>> Labels(SnesRom rom) =>
        [.. Enumerable.Range(0, 2).Select(k =>
        {
            int x = Word(rom, LabelsTable + 2 * k), y = 0;
            var pairs = new List<int[]>();
            while (true)
            {
                int count = rom.Byte(0x1B, x++);
                if (count == 0) return pairs;
                if (count == 0xFF) { y += 0x20; continue; }
                int to = y, skip = rom.Word(0x1B, x);
                if (skip < 0x100) { to += skip; count -= 2; x += 2; }
                for (int i = 0; i < count / 2; i++) pairs.Add([to + i, rom.Word(0x1B, x + 2 * i)]);
                x += count;
                y += 0x20;
            }
        })];

    /// <summary>A glow list: [source address (bank $04), buffer address, targets..., 0] as words.</summary>
    public static List<int> Glow(SnesRom rom, int list)
    {
        var words = new List<int> { Word(rom, list), Word(rom, list + 2) };
        for (int at = list + 4; ; at += 2)
        {
            int w = Word(rom, at);
            words.Add(w);
            if (w == 0) return words;
        }
    }

    public static List<int> Colours(SnesRom rom) => [.. Enumerable.Range(0, 6).Select(i => Word(rom, SlotColours + 2 * i))];

    /// <summary>A $02:B143 definition: [dy, dx, word] per piece (signed offsets).</summary>
    public static List<int[]> Definition(SnesRom rom, int address)
    {
        int pieces = Word(rom, address), count = Byte(rom, address + 2);
        return [.. Enumerable.Range(0, count).Select(i => new[]
        {
            (sbyte)rom.Byte(address >> 16, pieces + 4 * i), (sbyte)rom.Byte(address >> 16, pieces + 4 * i + 1),
            rom.Word(address >> 16, pieces + 4 * i + 2),
        })];
    }

    /// <summary>The eight previews, 8 x 7 map entries each (row by row), from the block as $05:98E9 addresses it: preview t starts at
    /// byte (t &amp; 4 ? $200 : 0) + (t &amp; 3) x $10, rows $40 bytes apart.</summary>
    public static List<List<int>> PreviewPictures(SnesRom rom)
    {
        var data = Lz.Decompress(rom, PreviewBlock >> 16, PreviewBlock & 0xFFFF).Data;
        return [.. Enumerable.Range(0, 8).Select(t =>
        {
            int start = ((t & 4) != 0 ? 0x200 : 0) + (t & 3) * 0x10;
            return Enumerable.Range(0, 7).SelectMany(row => Enumerable.Range(0, 8)
                .Select(i => data[start + row * 0x40 + 2 * i] | data[start + row * 0x40 + 2 * i + 1] << 8)).ToList();
        })];
    }

    /// <summary>$01:82F3: the HDMA table (mode 1 to $2126/$2127, colour window 1) of the weapon select: lines 0-119 the whole width, then
    /// each slot's row a rounded window (slot II's narrower). The channel's list is $01:82EA; which routine loads it is not traced.</summary>
    public const int WindowTable = 0x0182F3;

    /// <summary>The window per picture line (224): [left, right], decoded as the HDMA unit reads a mode 1 table (a count byte: below $80
    /// one pair held that many lines, from $81 that many pairs one a line; 0 ends; after the end the last pair stays).</summary>
    public static List<int[]> Window(SnesRom rom)
    {
        var lines = new List<int[]>();
        int at = WindowTable & 0xFFFF;
        int[] last = [0, 0];
        while (lines.Count < 224)
        {
            int count = rom.Byte(0x01, at++);
            if (count == 0) break;
            bool repeat = count > 0x80;
            int n = repeat ? count - 0x80 : count;
            for (int i = 0; i < n && lines.Count < 224; i++)
            {
                if (repeat || i == 0) { last = [rom.Byte(0x01, at), rom.Byte(0x01, at + 1)]; at += 2; }
                lines.Add(last);
            }
            if (!repeat && n == 0) at += 2;
        }
        while (lines.Count < 224) lines.Add(last);
        return lines;
    }

    public static bool Ground(int id) => (GroundMask << id & 0x10000) != 0;

    private static int Byte(SnesRom rom, int address) => rom.Byte(address >> 16, address & 0xFFFF);
    private static int Word(SnesRom rom, int address) => rom.Word(address >> 16, address & 0xFFFF);
}
