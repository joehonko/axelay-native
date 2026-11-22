namespace Axelay.RomTools.Tests;

/// <summary>The weapon select's tables (M6 step 4, RomTools WeaponSelect) against the dump of a new game's weapon select at 1,500
/// (captures/flow-20261116/dumps/start: no slot confirmed yet: slot I on STRAIGHT LASER; $0E12 = $BF20, set on the first step).</summary>
public class WeaponSelectTests
{
    [SkippableFact]
    public void TablesDecode()
    {
        var rom = TestFiles.Rom();
        var options = WeaponSelect.Options(rom);
        Assert.Equal([[2], [3], [7]], options[0]);
        Assert.Equal([[2, 11, 5], [3, 10], [7, 6, 9]], options[5]);
        var names = WeaponSelect.Names(rom);
        Assert.Equal([0x1D, 0x1E, 0x1C, 0x0B, 0x13, 0x11, 0x12, 0x1E, 0x00, 0x16, 0x0B, 0x1D, 0x0F, 0x1C], names[2].Take(14));   // STRAIGHT LASER
        Assert.Equal([0x12, 0x11, 0x0E, 0x0D], WeaponSelect.Highs(rom));
        Assert.Equal([false, false, false, false, false, true, true, true, true, true, false, false],
            Enumerable.Range(0, 12).Select(WeaponSelect.Ground).ToList().Select(g => g));
    }

    /// <summary>The selection's writes worked out from the tables give the dump's BG1 rows 15-26 and BG3 map, and the preview block is
    /// the dump's $7F:8000.</summary>
    [SkippableFact]
    public void TheSelectionsWritesEqualTheDump()
    {
        var rom = TestFiles.Rom();
        var vram = File.ReadAllBytes(TestFiles.Capture("flow-20261116/dumps/start/dump-1500-vram.bin"));
        var wram = File.ReadAllBytes(TestFiles.Capture("flow-20261116/dumps/start/dump-1500-wram.bin"));
        var memory = MenuScreens.WeaponMemory(rom);
        var map = new int[0x8000];
        for (int w = 0; w < map.Length; w++) map[w] = memory.Vram[2 * w] | memory.Vram[2 * w + 1] << 8;
        for (int w = 0x5800; w < 0x6000; w++) map[w] = 0;   // BG3's map: cleared by $05:97A8

        var options = WeaponSelect.Options(rom)[0];
        var places = WeaponSelect.Places(rom);
        var pictures = WeaponSelect.Pictures(rom);
        var highs = WeaponSelect.Highs(rom);
        int slot = 0;
        for (int s = 0; s < 3; s++)
            for (int o = 0; o < options[s].Count; o++)
            {
                bool lit = s == slot && o == 0;   // the cursor's picture
                int high = highs[(lit ? 2 : 0) + (o == 0 ? 0 : 1)];
                for (int k = 0; k < 16; k++)
                    map[places[4 * s + o] + k / 4 * 32 + k % 4] = high << 8 | (pictures[options[s][o]] + k & 0xFF);
            }
        var preview = WeaponSelect.PreviewPictures(rom)[WeaponSelect.Previews(rom)[2]];
        for (int i = 0; i < 56; i++) map[0x0276 + i / 8 * 32 + i % 8] = preview[i];
        foreach (var pair in WeaponSelect.Labels(rom)[0]) map[0x0238 + pair[0]] = pair[1];   // STRAIGHT LASER: AIR

        var names = WeaponSelect.Names(rom);
        var small = WeaponSelect.SmallPictures(rom);
        void Name(int s, int id, bool confirmed)
        {
            int at = 0x58C6 + 96 * s;
            for (int i = 0; i < 6; i++) map[at + i / 3 * 32 + i % 3] = small[id][confirmed ? 1 : 0][i];
            for (int i = 0; i < 16; i++) map[at + 5 + i] = names[id][i] | 0x2000;
        }
        Name(0, 2, false);
        var stage = WeaponSelect.StageCharacters(rom);
        for (int i = 0; i < 5; i++) map[0x5A17 + i] = stage[i] | 0x2000;
        map[0x5A1D] = 2;   // the digit: stage + 2, no base ($05:97F1)

        foreach (var (from, count) in new[] { (15 * 32, 12 * 32), (0x5800, 0x800) })
            for (int w = from; w < from + count; w++)
                Assert.True(map[w] == (vram[2 * w] | vram[2 * w + 1] << 8), $"word ${w:X4}: ${map[w]:X4} against the dump's ${vram[2 * w] | vram[2 * w + 1] << 8:X4}");

        var block = Lz.Decompress(rom, 0x06, 0xF731).Data;
        Assert.True(block.AsSpan().SequenceEqual(wram.AsSpan(0x18000, block.Length)), "the preview block differs from the dump's $7F:8000");
    }
}
