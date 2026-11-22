namespace Axelay.RomTools;

/// <summary>
/// M6 step 4: what the continue screen's countdown (mode 7 sub-state 8, $00:A73E) reads: the ring's colour cycle, the six sparks
/// ($05:8868 places them, the countdown's random draw starts one, $05:8F4C runs and draws them) and their frames.
/// </summary>
public static class ContinueScreen
{
    /// <summary>$04:D6AF: ten rows of 16 colours; each countdown step copies row ($0E02 &amp; $F8) / 8 to entries 16-31 ($00:A75E).</summary>
    public const int RingColours = 0x04D6AF;
    /// <summary>$05:8882: per spark (6) X, Y (the object's words +06, +08) and a word: bit 15 the second frame set (+10 = $3C), the rest
    /// the draw routine (+12: 0 $05:91E7 as defined, 1 $02:B661 mirrored left-right, 2 $02:B6CE upside down, 3 $02:B738 both).</summary>
    public const int Sparks = 0x058882;
    /// <summary>$04:EB37: 30 definition headers (pointer, piece count, a byte not read), frame k of set s at 4 x (15 s + k).</summary>
    public const int SparkFrames = 0x04EB37;

    public static List<List<int>> RingRows(SnesRom rom) =>
        [.. Enumerable.Range(0, 10).Select(r => Enumerable.Range(0, 16).Select(i => rom.Word(0x04, (RingColours & 0xFFFF) + 32 * r + 2 * i)).ToList())];

    /// <summary>Per spark [x, y, set (0/1), variant (0-3)].</summary>
    public static List<int[]> SparkPlaces(SnesRom rom) =>
        [.. Enumerable.Range(0, 6).Select(k =>
        {
            int at = (Sparks & 0xFFFF) + 6 * k, flags = rom.Word(0x05, at + 4);
            return new[] { rom.Word(0x05, at), rom.Word(0x05, at + 2), flags >> 15, flags & 0x7FFF };
        })];

    /// <summary>The 30 frames as [dy, dx, word] pieces (bank $04).</summary>
    public static List<List<int[]>> Frames(SnesRom rom) =>
        [.. Enumerable.Range(0, 30).Select(k => WeaponSelect.Definition(rom, SparkFrames + 4 * k))];
}
