namespace Axelay.RomTools;

/// <summary>
/// One record of a stage script (docs/stage-data-findings.md section 7): 5 bytes in bank $1C.
/// <list type="bullet">
/// <item>word: bits 0-13 = stage position at which it fires, bits 14-15 = level flags (the reader skips the record when the
/// whole word is &gt;= $7E:0378);</item>
/// <item>byte type: $FF = command (sub-command = low byte of <see cref="Argument"/>, its argument = high byte), otherwise an
/// object type created through the handler table $04:ADD7;</item>
/// <item>word argument.</item>
/// </list>
/// </summary>
public readonly record struct ScriptRecord(int Address, ushort TriggerWord, byte Type, ushort Argument)
{
    public int Position => TriggerWord & 0x3FFF;
    public int LevelFlags => TriggerWord >> 14;
    public bool IsCommand => Type == 0xFF;
    public int Command => Argument & 0xFF;
    public int CommandArgument => Argument >> 8;

    public byte[] Bytes => [(byte)TriggerWord, (byte)(TriggerWord >> 8), Type, (byte)Argument, (byte)(Argument >> 8)];
}

public static class StageScript
{
    /// <summary>Word table of script starts per stage index (bank $1C), read at $00:DC3F with the stage number $1E62.</summary>
    public const int StartTable = 0x018704;
    public const int Bank = 0x1C;
    public const int RecordSize = 5;

    public static int Start(SnesRom rom, int stageIndex) => rom.Word(StartTable >> 16, (StartTable & 0xFFFF) + stageIndex * 2);

    /// <summary>
    /// The records from the stage's start up to the next stage's start (the lists lie one after another in bank $1C; stage 1's
    /// ends with two guard records at positions 16,368 and 16,383 that the stage never reaches). The reader ($02:BE8F) does not
    /// need the positions in order: a record whose position is already passed fires at once. For the last list in the bank
    /// (no later start), the records up to and including the guard record at position 16,383 (stage 6: positions are not strictly increasing).
    /// </summary>
    public static IReadOnlyList<ScriptRecord> Read(SnesRom rom, int stageIndex)
    {
        int start = Start(rom, stageIndex);
        int end = Enumerable.Range(0, 6).Select(s => Start(rom, s)).Where(a => a > start).DefaultIfEmpty(0x10000).Min();
        var records = new List<ScriptRecord>();
        int previous = -1;
        for (int a = start; a + RecordSize <= end; a += RecordSize)
        {
            var r = new ScriptRecord(a, (ushort)rom.Word(Bank, a), rom.Byte(Bank, a + 2), (ushort)rom.Word(Bank, a + 3));
            if (end == 0x10000 && previous == 0x3FFF) break; // the last list ends after its guard record at position 16,383
            previous = r.Position;
            records.Add(r);
        }
        return records;
    }
}
