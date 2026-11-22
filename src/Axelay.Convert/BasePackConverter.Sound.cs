using Axelay.Assets.Pack;
using Axelay.RomTools;

namespace Axelay.Convert;

public static partial class BasePackConverter
{
    /// <summary>
    /// M7 step 1: the sound sets (RomTools SoundSets) as sound/&lt;piece&gt;.bin (each distinct piece once, unpacked) and sound.json. Checked
    /// against the captured sound-chip images (Axelay.Convert.Tests BasePackTests, Axelay.RomTools.Tests SoundSetsTests).
    /// </summary>
    private static void WriteSound(SnesRom rom, PackWriter w, byte[] bootRom)
    {
        static string Address(int a) => $"${a >> 16:X2}:{a & 0xFFFF:X4}";
        var pieces = new SortedDictionary<int, SoundPieceInfo>();
        var sets = new SortedDictionary<string, List<SoundSetEntryInfo>>(StringComparer.Ordinal);
        foreach (var set in SoundSets.ReadAll(rom))
        {
            var entries = new List<SoundSetEntryInfo>();
            foreach (var entry in set.Entries)
            {
                if (!pieces.TryGetValue(entry.Source, out var piece))
                {
                    string name = $"{entry.Source:X6}";
                    piece = new SoundPieceInfo(name, $"sound/{name}.bin", Address(entry.Source), entry.Packed, entry.Data.Length);
                    pieces[entry.Source] = piece;
                    w.WriteBytes(piece.File, entry.Data);
                }
                else if (piece.Packed != entry.Packed || piece.Length != entry.Data.Length)
                    throw new InvalidDataException($"Sound piece {piece.Source} is read two ways.");
                entries.Add(new SoundSetEntryInfo(entry.Destination, piece.Name));
            }
            sets[Address(set.Address)] = entries;
        }
        w.WriteBytes("sound/boot.bin", BootRomFile.Check(bootRom));
        w.WriteJson("sound.json", new SoundFile(
            "Sound sets (docs/sound-findings.md; RomTools SoundSets): lists $01:8000-$8287, raw entries ($00:8549) and ring-decompressor " +
            "entries ($00:859A); bootSet goes through the boot ROM ($00:8137), the others through the driver's receiver ($00:80A8). " +
            "stages $01:8354 ($00:A0F0), script $01:E94D (script sub-command 1, $02:BF1E), songs $01:859A.",
            Address(SoundSets.FirstList), [.. pieces.Values], sets,
            [.. SoundSets.Stages(rom).Select(s => new SoundStageInfo(s.Index, Address(s.List), s.Music, s.Fourth))],
            [.. SoundSets.ScriptLists(rom).Select(p => new SoundScriptInfo(p.Key, Address(p.Value)))],
            [.. SoundSets.Songs(rom).Select(s => new SoundSongInfo(s.Id, s.Music, Address(s.List)))], "sound/boot.bin"));
    }
}
