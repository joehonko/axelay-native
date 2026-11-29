namespace Axelay.Core.Stage;

/// <summary>
/// The palette entries the stage logic has changed since the stage's palette was loaded (the console's palette buffer
/// $7E:2200-$23FF, entry i at $2200 + 2i; the renderer draws these over the pack's palette). So far the colour blend
/// $03:E233 writes here (the mid-boss) and the script's palette list 3 restores; the other palette changes come in M4 step 10.
/// </summary>
public sealed class PaletteBuffer
{
    public const int BufferAddress = 0x2200;

    private readonly Dictionary<int, ushort> _changed = new();

    /// <summary>Changed entries (0-255) and their BGR555 colours.</summary>
    public IReadOnlyDictionary<int, ushort> Changed => _changed;

    /// <summary>Counts the writes (a copy for the picture is needed only when it changed).</summary>
    public int Version { get; private set; }

    public IReadOnlyDictionary<int, ushort> Snapshot() => new Dictionary<int, ushort>(_changed);

    /// <summary>The entry of the ship's engine glow (sprite colour 142, <c>Ship.GlowColourIndex</c>).</summary>
    public const int GlowEntry = 142;

    /// <summary>Counts the writes of a colour into <see cref="GlowEntry"/> (M15 step 1b: a list loaded after the ship's glow write
    /// covers the glow for that step; <see cref="StageRun"/> compares the count before and after).</summary>
    public int GlowEntryWrites { get; private set; }

    private void Put(int entry, int colour)
    {
        entry &= 0xFF;
        _changed[entry] = (ushort)colour;
        if (entry == GlowEntry) GlowEntryWrites++;
    }

    /// <summary>Entries <paramref name="first"/> to <paramref name="first"/> + <paramref name="count"/> - 1 hold the stage's loaded
    /// colours again (the pack's palette).</summary>
    public void Restore(int first, int count)
    {
        for (int i = first; i < first + count; i++)
            if (_changed.Remove(i)) Version++;
    }

    /// <summary>$96 after the last <see cref="Blend"/>: the buffer address after the last entry it wrote (the final boss reads its
    /// high byte as a Y fraction).</summary>
    public int End { get; private set; }

    /// <summary>
    /// $03:E233: for each target colour of <paramref name="list"/> (its words: source address, buffer address, then targets, a
    /// word with bit 15 set first giving the next target's repeat count in its low byte, 0 at the end), mixes the target with
    /// weight w = <paramref name="weight"/> &amp; $7F and the next source colour (<paramref name="colours"/>) with weight 127 - w,
    /// per 5-bit channel (sum / 128, rounded down), into consecutive buffer entries. Returns what it leaves in $9A: twice the
    /// last colour's red sum. <see cref="End"/> is what it leaves in $96.
    /// </summary>
    /// <summary>What the last <see cref="Blend"/> left in $94: the source pointer past the last colour read (the list's first word + 2 per colour).</summary>
    public int SourceEnd { get; private set; }

    public ushort Blend(IReadOnlyList<int> list, IReadOnlyList<int> colours, int weight)
    {
        int w1 = weight & 0x7F, w2 = 0x7F - w1;
        int entry = (list[1] - BufferAddress) >> 1, source = 0, at = 2;
        ushort red = 0;
        while (true)
        {
            int count = 1;
            while (true)
            {
                int target = list[at];
                if (target == 0)
                {
                    End = BufferAddress + 2 * entry & 0xFFFF;
                    SourceEnd = (list[0] + 2 * source) & 0xFFFF;
                    return red;
                }
                if ((target & 0x8000) != 0)
                {
                    count = target & 0xFF;
                    target = list[++at];
                }
                (int r1, int g1, int b1) = Channels(target);
                (int r2, int g2, int b2) = Channels(colours[source++]);
                red = (ushort)((w1 * r1 + w2 * r2) << 1);
                int green = (w1 * g1 + w2 * g2) << 4 & 0xFFFF;          // the green channel times 8, doubled
                int blue = (w1 * b1 + w2 * b2) << 1 & 0xFFFF;
                int mixed = ((blue & 0xFF00) | green >> 8) << 2 & 0xFFFF;
                Put(entry++, (ushort)((mixed & 0xFF00) | (mixed & 0xE0) | red >> 8));
                Version++;
                count = (count - 1) & 0xFFFF;
                if (count == 0) break;
            }
            at++;
        }
    }

    /// <summary>A palette list item ($00:8AA1, MVN): <paramref name="colours"/> into consecutive entries from <paramref name="first"/>.</summary>
    public void Load(int first, IReadOnlyList<int> colours)
    {
        for (int i = 0; i < colours.Count; i++) Put(first + i, colours[i]);
        Version++;
    }

    /// <summary>Palette list items as the pack holds them (per item: byte offset from $7E:2200, byte count, the bytes), copied
    /// byte by byte as the MVN of $00:8AA1 does. An odd count's last byte is a low byte; the high byte stays (an entry not
    /// changed yet keeps the pack's colour then, so the byte is left out: never the case in stage 1).</summary>
    public void LoadItems(IReadOnlyList<int> items)
    {
        for (int at = 0; at < items.Count; at += 2 + items[at + 1])
        {
            int offset = items[at], count = items[at + 1];
            for (int k = 0; k + 1 < count; k += 2)
                Put((offset + k) / 2, (ushort)(items[at + 2 + k] | items[at + 3 + k] << 8));
            if (count % 2 == 1)
            {
                int entry = (offset + count - 1) / 2 & 0xFF;
                if (_changed.TryGetValue(entry, out var colour)) Put(entry, (ushort)(colour & 0xFF00 | items[at + 1 + count]));
            }
        }
        Version++;
    }

    /// <summary>
    /// $03:D714: for each palette entry of <paramref name="list"/> (bytes: a colour base word, then entries, 0 ends), the next
    /// colour of <paramref name="colours"/> scaled per 5-bit channel by (t + $40) / 256, rounded down ($00:D290 with the
    /// multiplier $4202), where t is a triangle of <paramref name="clock"/> ($D6): t = 2 x clock (8 bits), inverted when bit 7
    /// is set, doubled again (0-254). From t = $C0 on the sum carries and the colour is written unchanged.
    /// </summary>
    public void Glow(IReadOnlyList<int> list, IReadOnlyList<int> colours, int clock)
    {
        int t = clock << 1 & 0xFF;
        if (t >= 0x80) t ^= 0xFF;
        t <<= 1;
        int multiplier = t + 0x40;
        for (int at = 2, k = 0; list[at] != 0; at++, k++)
        {
            int colour = colours[k];
            if (multiplier < 0x100) colour = Scale(colour, multiplier);
            Put(list[at], colour);
        }
        Version++;
    }

    /// <summary>One entry written.</summary>
    public void Set(int entry, int colour)
    {
        Put(entry, colour);
        Version++;
    }

    /// <summary>$00:D376: each 5-bit channel of <paramref name="colour"/> moved toward <paramref name="target"/> by
    /// (distance x <paramref name="weight"/>) / 256, rounded down (the distance's high byte).</summary>
    public static ushort Mix(int colour, int target, int weight)
    {
        weight &= 0xFF;
        static int Channel(int from, int to, int w) => from >= to ? from - ((from - to) * w >> 8) : from + ((to - from) * w >> 8);
        return (ushort)(Channel(colour & 0x1F, target & 0x1F, weight) | Channel(colour >> 5 & 0x1F, target >> 5 & 0x1F, weight) << 5 |
                        Channel(colour >> 10 & 0x1F, target >> 10 & 0x1F, weight) << 10);
    }

    /// <summary>$05:F6B4: each 5-bit channel's distance from white scaled by <paramref name="weight"/> / 256, rounded down.</summary>
    public static ushort Whiten(int colour, int weight)
    {
        weight &= 0xFF;
        static int Channel(int c, int w) => 0x1F - ((0x1F - c) * w >> 8);
        return (ushort)(Channel(colour & 0x1F, weight) | Channel(colour >> 5 & 0x1F, weight) << 5 | Channel(colour >> 10 & 0x1F, weight) << 10);
    }

    /// <summary>$00:D2A8: each 5-bit channel of <paramref name="colour"/> times <paramref name="multiplier"/> (its low byte, the
    /// multiplier $4202) / 256, rounded down.</summary>
    public static ushort Scale(int colour, int multiplier)
    {
        multiplier &= 0xFF;
        (int r, int g, int b) = (colour & 0x1F, colour >> 5 & 0x1F, colour >> 10 & 0x1F);
        return (ushort)((r * multiplier >> 8) | (g * multiplier >> 8) << 5 | (b * multiplier >> 8) << 10);
    }

    // $03:E2BB: red (5 bits), green (5 bits), and the colour >> 10 as blue (bit 15 would make it 6 bits)
    private static (int R, int G, int B) Channels(int colour) => (colour & 0x1F, colour >> 5 & 0x1F, (colour & 0xFFFF) >> 10);
}
