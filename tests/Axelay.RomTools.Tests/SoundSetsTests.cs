namespace Axelay.RomTools.Tests;

/// <summary>The sound-set lists and their tables (M7 step 1, RomTools SoundSets; docs/sound-findings.md sections 1-2), and the bytes the
/// captured loads write against the sound-chip images of captures/sound-20261011 (log-sound.lua).</summary>
public class SoundSetsTests
{
    [SkippableFact]
    public void ListsAreBootSetThreeEntrySetsAndSongBlocks()
    {
        var sets = SoundSets.ReadAll(TestFiles.Rom());
        Assert.Equal(SoundSets.ListCount, sets.Count);
        var boot = sets[0];
        Assert.Equal(0x018000, boot.Address);
        Assert.Equal([(0x5000, 0x1AF693, false, 0x100), (0x5100, 0x1BB53B, false, 0x3C5D), (0x0200, 0x1A8000, true, 0x2E00)],
            boot.Entries.Select(e => (e.Destination, e.Source, e.Packed, e.Data.Length)));
        var rest = sets.Skip(1).ToList();
        Assert.Equal(19, rest.Count(s => s.Entries.Count == 3));
        Assert.Equal(12, rest.Count(s => s.Entries.Count == 1));
        foreach (var set in rest)
        {
            var song = set.Entries[^1];
            Assert.True(song.Packed && song.Destination == 0x3700 && song.Data.Length == 0x1900, $"${set.Address:X6}: song block");
            if (set.Entries.Count == 1) continue;
            Assert.True(!set.Entries[0].Packed && set.Entries[0].Destination == 0x5000 && set.Entries[0].Data.Length == 0x100, $"${set.Address:X6}: directory");
            Assert.True(!set.Entries[1].Packed && set.Entries[1].Destination == 0x8D5D, $"${set.Address:X6}: samples");
        }
        Assert.Equal(6, rest.Where(s => s.Entries.Count == 3).Select(s => s.Entries[1].Source).Distinct().Count());
    }

    [SkippableFact]
    public void StageScriptAndSongTables()
    {
        var rom = TestFiles.Rom();
        Assert.Equal([(0x01801B, 0x69, 0x4E), (0x018036, 0x6C, 0x4F), (0x018051, 0x6A, 0x50), (0x01806C, 0x6B, 0x51), (0x018087, 0x69, 0x52),
            (0x0180A2, 0x6C, 0x53), (0x0180BD, 0x6C, 0x54)], SoundSets.Stages(rom).Select(s => (s.List, s.Music, s.Fourth)));
        Assert.Equal([0x018132, 0x01813B, 0x018144, 0x01814D, 0x018156, 0x0180BD, 0x01815F, 0x018168], SoundSets.ScriptLists(rom).Values);
        var songs = SoundSets.Songs(rom);
        Assert.Equal(21, songs.Count);
        Assert.Equal(new SoundSets.Song(0x4E, 0x69, 0x01801B), songs[0]);
        Assert.Equal(new SoundSets.Song(0x5D, 0x69, 0x01817A), songs[^1]);
        var lists = SoundSets.ReadAll(rom).Select(s => s.Address).ToHashSet();
        Assert.All(songs, s => Assert.Contains(s.List, lists));
        Assert.All(SoundSets.Stages(rom), s => Assert.Contains(s.List, lists));
    }

    /// <summary>The five captured loads (boot, title, then three later ones): every byte the list writes equals the image after it.</summary>
    [SkippableTheory]
    [InlineData(0x018000, 3)]
    [InlineData(0x018171, 4)]
    [InlineData(0x0180FC, 5)]
    [InlineData(0x0180E1, 6)]
    [InlineData(0x01801B, 7)]
    public void ListWritesEqualTheCapturedImage(int list, int image)
    {
        var rom = TestFiles.Rom();
        var captured = File.ReadAllBytes(TestFiles.Capture($"sound-20261011/sound-20261011-015431-{image}-spcram.bin"));
        var memory = new byte[0x10000];
        var written = new bool[0x10000];
        SoundSets.Read(rom, list).WriteInto(memory, written);
        int count = 0;
        for (int a = 0; a < 0x10000; a++)
            if (written[a])
            {
                count++;
                Assert.True(memory[a] == captured[a], $"${a:X4} differs");
            }
        Assert.True(count >= 0x1900);
    }
}
