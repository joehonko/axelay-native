namespace Axelay.RomTools.Tests;

/// <summary>
/// Stage 1's script decoded from the ROM against the headless capture captures/script-20261011 (tools/mesen/log-script.lua):
/// the records the game dispatched ("d") or skipped ("k"), in order, with the bytes it copied and the frame it did so.
/// </summary>
public class StageScriptTests
{
    [SkippableFact]
    public void StartTableAndListing()
    {
        var rom = TestFiles.Rom();
        Assert.Equal(new[] { 0xA8B8, 0xAF16, 0xB466, 0xB998, 0xBF60, 0xC50A }, Enumerable.Range(0, 6).Select(s => StageScript.Start(rom, s)));
        var records = StageScript.Read(rom, 0);
        Assert.Equal(326, records.Count);   // up to stage 2's list at $1C:AF16
        Assert.Equal(16383, records[^1].Position);   // the second guard record
        Assert.Equal(new ScriptRecord(0xA8CC, 0x0240, 0x88, 0x0010), records[4]);   // the first enemy of stage 1
    }

    [SkippableFact]
    public void TheGameRunsTheDecodedRecords()
    {
        var records = StageScript.Read(TestFiles.Rom(), 0).ToDictionary(r => r.Address);
        var dir = TestFiles.Capture("script-20261011");
        var lines = File.ReadAllLines(Directory.GetFiles(dir, "script-*.csv").Single()).Skip(1).Select(l => l.Split(',')).ToList();
        // position the reader compares: $080C negated on stage 1; the "p" row labelled f+1 is the end of frame f
        var position = lines.Where(p => p[0] == "p").ToDictionary(p => int.Parse(p[1]), p => (0x10000 - Convert.ToInt32(p[2], 16)) & 0xFFFF);
        var events = lines.Where(p => p[0] is "d" or "k").ToList();
        int limit = Convert.ToInt32(events.First(e => e[0] == "d")[4], 16);
        Assert.Equal(0x7FFF, limit);

        int expected = records.Keys.Min();
        var late = new List<int>();
        foreach (var e in events)
        {
            int frame = int.Parse(e[1]), address = Convert.ToInt32(e[2], 16);
            Assert.Equal(expected, address);                                   // in order, none missed
            var r = records[address];
            bool skipped = r.TriggerWord >= limit;
            Assert.Equal(e[0] == "k", skipped);                                 // skip rule
            if (e[0] == "d")
            {
                var copied = Convert.FromHexString(e[3]);                      // the reader copies the word with bits 14-15 cleared
                Assert.Equal(new ScriptRecord(address, (ushort)r.Position, r.Type, r.Argument).Bytes, copied);
                Assert.True(position[frame + 1] >= r.Position, $"$1C:{address:X4} dispatched before its position");
                bool sameFrameAsPrevious = events.Any(x => x[1] == e[1] && Convert.ToInt32(x[2], 16) < address);
                if (!sameFrameAsPrevious && position.TryGetValue(frame, out int before) && before >= r.Position) late.Add(address);
            }
            expected = address + StageScript.RecordSize;
        }
        Assert.Equal(105, events.Count);
        // Only the first record fires "late": it runs on the first frame after the save state loads, when the position of
        // the frame before is still the state's leftover.
        Assert.Equal(new[] { 0xA8B8 }, late);
    }
}
