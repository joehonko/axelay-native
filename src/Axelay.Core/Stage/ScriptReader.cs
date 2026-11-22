namespace Axelay.Core.Stage;

/// <summary>A stage script record (the pack's script.json): fires at <see cref="Position"/> pixels travelled.</summary>
public readonly record struct ScriptRecord(int Position, int LevelFlags, bool IsCommand, int Type, int Argument)
{
    /// <summary>The record's trigger word as stored: position (bits 0-13) and level flags (bits 14-15).</summary>
    public int TriggerWord => Position | LevelFlags << 14;
}

/// <summary>
/// The stage script reader ($02:BE8F, docs/stage-data-findings.md section 7): each logic step it dispatches every record
/// whose position the stage has reached (BG1 pixels travelled, the negated $080C on stage 1), in order; records whose
/// trigger word is at or above <see cref="SkipFrom"/> ($7E:0378, $7FFF in our runs) are skipped. M2 applies the scroll
/// commands (sub-commands 0, 24, 25); every other record is only counted until M4.
/// </summary>
public sealed class ScriptReader
{
    /// <summary>Stage 4's sub-command $0B: the ripple's first table and $3E = $8005 (HDMA channel 7 to BG2's horizontal scroll).</summary>
    public const int WaterRippleCommand = 0x0B;

    /// <summary>Stage 4's water and camera (<see cref="Stage4Water"/>).</summary>
    public Stage4Water? Water { get; set; }

    public const int SetSpeeds = 0, PaletteListCommand = 5, TileLoadCommand = 8, StageRoutineCommand = 9, GroundLoadCommand = 10, RampBg1 = 24, RampBg2 = 25, PaletteRequestCommand = 26, PaletteRequest0E = 27, ColourCopyCommand = 0x26;

    /// <summary>Side-view picture commands (M5 step 3, stage 2): $0C the gradient ($02:C0A5), $11 the mode-2 band ($02:C175),
    /// $12 its end ($02:C19B), $16 stars off ($02:C188).</summary>
    public const int GradientCommand = 0x0C, BandCommand = 0x11, BandEndCommand = 0x12, StarsOffCommand = 0x16, StopBg2Command = 0x14;

    /// <summary>Sound and loading commands (M5 step 5, stage 2; docs/stage2-findings.md section 11): $01 a sound set ($02:BF1E),
    /// $02 and $03 a sound ($02:BF30), $04 a data list ($02:BF3C), $07 a video-memory copy ($02:BFA1), $0E the wait for loads
    /// ($02:C0B5). Picture commands of the boss arena: $0F ($02:C116), $13 ($02:C1B8), $15 ($02:C1D5); $21 ($02:C852) stops BG2's
    /// fetch.</summary>
    public const int SoundSetCommand = 0x01, SoundCommand = 0x02, SoundCommandB = 0x03, DataListCommand = 0x04, VideoCopyCommand = 0x07,
        WaitCommand = 0x0E, ArenaSetupCommand = 0x0F, HudMoveCommand = 0x13, ArenaClearCommand = 0x15, StopBg2FetchCommand = 0x21;

    /// <summary>Stage 3 (M5 step 12d): $06 queues a decompression of entry $04:A863 + 10 x argument ($02:BF61, $00:8910; the boss's picture), $22 sets $0602 = 8 ($02:C2DF).</summary>
    public const int DecompressCommand = 0x06, Set0602Command = 0x22;

    /// <summary>Stage 6 (M5 step 12ah2): $10 starts the base part's preparation, $1E and $1F set BG1's speed.</summary>
    public const int BaseSwitchCommand = 0x10, BaseMainOffCommand = 0x1E, BaseMainOnCommand = 0x1F;

    /// <summary>Stage 6 (M5 step 12ai, docs/stage6-findings.md section 12): $17 ($02:C1EF) starts the stage routine's gate 5 (an even argument: section mode $74 and $0602 = 0; odd: section mode 0),
    /// $1C ($02:C27A) an odd argument sets the palette request $17 and section mode $95, an even one both 0 and frees the pool-A records of type $37, $20 ($02:C2D0) clears palette entries 126 and 127,
    /// $27 ($02:C892) clears $7F:8000-$81FF and queues BG3's tile reload (picture only).</summary>
    public const int FadeGateCommand = 0x17, SectionRequestCommand = 0x1C, ClearColoursCommand = 0x20, Bg3ReloadCommand = 0x27;

    /// <summary>The $1C record of this step freed the pool-A records of type $37 ($02:C29C).</summary>
    public bool FreesType37 { get; private set; }

    /// <summary>$27 records read so far (BG3's tile reload; for the picture).</summary>
    public int Bg3Reloads { get; private set; }

    /// <summary>The stage routine's gate $0358 as the routine itself sets it (gate 5 ends in gate 2).</summary>
    public void SetStageRoutine(int gate) => StageRoutine = gate;

    /// <summary>Stage 5 (M5 step 12y, docs/stage5-findings.md section 10): $1D ($02:C2C0) sets the palette request $D2 = 7 and $0602 = $0604 = 0 (before the boss); $23, $24 and $25 ($02:C85C, $C86E, $C880) copy $20 bytes from bank $04 into the palette buffer at entries 176, 208 and 224.</summary>
    public const int BossPrepareCommand = 0x1D, ColourCopy23 = 0x23, ColourCopy24 = 0x24, ColourCopy25 = 0x25;

    private readonly List<int> _colourCopyTables = [];

    /// <summary>The sub-command $23-$25 copies this step (the command numbers; the pack tables paletteCopy23-25 hold their colours).</summary>
    public IReadOnlyList<int> ColourCopyTables => _colourCopyTables;

    /// <summary>The side-view picture the commands $0C, $11, $12 and $16 switch (null on stage 1).</summary>
    public SideViewPicture? Picture { get; set; }

    private readonly List<int> _soundSets = [];

    /// <summary>Sound sets sub-command 1 asked for this step ($02:BF1E: the block list $01:E94D + 2 x argument into $02AC, $40 = $FF;
    /// the idle loop uploads it to the sound chip, $00:8120 -> $00:80A8). For the audio (M7).</summary>
    public IReadOnlyList<int> SoundSets => _soundSets;

    private readonly List<int> _sounds = [];

    /// <summary>Sounds sub-commands 2 and 3 queued this step ($02:BF30 -> $00:9C0E: the argument into the sound queue $0100 unless
    /// it equals the last one queued, $4C). For the audio (M7).</summary>
    public IReadOnlyList<int> Sounds => _sounds;

    private readonly List<int> _dataLists = [];

    /// <summary>Data lists sub-command 4 ran this step ($02:BF3C -> $00:8137 with the list $01:E9AF + 2 x argument, run at once).
    /// Stage 2's one (argument 2, list $01:E9C4, position 7,176) is the boss arena's (step 8).</summary>
    public IReadOnlyList<int> DataLists => _dataLists;

    private readonly List<int> _videoCopies = [];

    /// <summary>Video-memory copies sub-command 7 queued this step ($02:BFA1: entry $04:A863 + 10 x argument, its source +3, VRAM
    /// address +6 and byte count +8 into $D8/$DD/$DB; the interrupt copies 1 KB a frame, $00:8898). For the picture.</summary>
    public IReadOnlyList<int> VideoCopies => _videoCopies;

    /// <summary>The n-th video copy's argument in <see cref="TileLoads"/>.</summary>
    public const int VideoCopyLoad = 0x100;
    private int _videoCopyCount;

    /// <summary>A load made by enemy code (the stage 3 boss's second form; the argument as in the pack's tile loads).</summary>
    public void AddTileLoad(int argument) => _tileLoads.Add(argument);

    /// <summary>Palette buffer entries the script wrote this step (sub-command $0F: entry 0 = $10C6).</summary>
    public IReadOnlyList<(int Entry, ushort Colour)> ColourWrites => _colourWrites;

    private readonly List<(int Entry, ushort Colour)> _colourWrites = [];

    /// <summary>$0600 as the script set it this step (sub-command $16: $A5, sub-command $12 with argument 0: 0), or null.</summary>
    public int? SectionMode { get; private set; }

    /// <summary>Steps on which sub-command $0E stopped the reading (<see cref="Step"/>).</summary>
    public int Waits { get; private set; }

    // what the loading commands queued in this step's reading: a sound set ($40 = $FF), a decompression ($00:8910 sets $ED; sub-commands
    // 6, 8, $0A), a video-memory copy ($DB). The port finishes them before the next step (Hypothesis: the original's take frames, and
    // its logic waits for them only where a $0E asks; stage 2's capture never waits)
    private bool _soundSetPending, _decompressPending, _copyPending;

    /// <summary>$7E:0358, set by sub-command 9 ($02:C03B): while 0 the per-stage routine (stage 1: the centring and
    /// horizontal scroll, $00:C93E) does not run. Stage 1 sets 2 at its first position.</summary>
    public int StageRoutine { get; private set; }

    /// <summary>$0602 as sub-command $22 set it this step (8), or null; <see cref="StageRun"/> hands it to <see cref="HorizontalScroll.Quarter"/>.</summary>
    public int? Register0602 { get; private set; }

    /// <summary>The arguments of the sub-command 6 records read so far (decompressions queued for the boss; stage 3).</summary>
    public IReadOnlyList<int> Decompressions => _decompressions;

    private readonly List<int> _decompressions = [];

    private readonly List<int> _tileLoads = [];

    /// <summary>The arguments of the sub-command 8 records read so far, in order ($02:BFD7: a tile block decompressed and copied
    /// to video memory; the pack's stage.json `tileLoads` says which). For the picture; the logic does not read tiles.</summary>
    public IReadOnlyList<int> TileLoads => _tileLoads;

    private readonly List<int> _paletteLists = [];

    /// <summary>The palette lists sub-command 5 copied into the palette buffer this step ($02:BF4D: list $01:E9CE + 2 x argument,
    /// queued by $00:8A2A and copied in the same step; the pack's paletteList tables, by the argument in hex).</summary>
    public IReadOnlyList<int> PaletteLists => _paletteLists;

    /// <summary>Sub-command $26 records read this step ($02:C219: MVN of $21 bytes $04:EAF7 -> $7E:2360, type $87's colours
    /// in entries 176-191; stage 1 has one, at frame 6,119).</summary>
    public int ColourCopies { get; private set; }

    private readonly List<int> _groundLoads = [];

    /// <summary>The blocks sub-command $0A queued for decompression this step ($02:C048, table $04:AD59; on stage 1 into the ground
    /// table, written by the idle loop $00:8CF2 after the step).</summary>
    public IReadOnlyList<int> GroundLoads => _groundLoads;

    private readonly IReadOnlyList<ScriptRecord> _records;

    public int SkipFrom { get; }

    /// <summary>Index of the next record to read.</summary>
    /// <summary>Replay seam (M6 step 9): the wait at record <see cref="HoldWaitAt"/> stops the reading this step as if its load were still
    /// pending. The original's loads take frames in the main loop's spare time, so whether one is done when a $0E comes up depends on how
    /// busy the frames were (beyond hard's stage 1: the wait at $1C:AC82 stopped the reading and the logic for 7 frames); the port
    /// finishes loads before the next step (Hypothesis above) and cannot know this, so replays take it from the capture. -1: none.</summary>
    public int HoldWaitAt { get; set; } = -1;

    public int Next { get; private set; }

    /// <summary>The stage's records in order (index = (record address - the list's start) / 5).</summary>
    public IReadOnlyList<ScriptRecord> Records => _records;

    /// <summary>Records dispatched but not handled yet (objects and other commands: M4).</summary>
    public int Unhandled { get; private set; }

    /// <summary>Where object records go ($02:BECF: the type's init through $04:ADD7): the stage's enemy system.</summary>
    public Action<ScriptRecord>? CreateObject { get; set; }

    /// <summary>The palette request ($7E:00D2): which stage section's colours are asked for. Set by the stage setup and by
    /// sub-commands 26 (the argument, $02:C25D) and 27 ($0E, $02:C26A; it also sets $1E1A: <see cref="MainScreen"/>), and by the mid-boss
    /// ($13, $14, 8). Stage 1 uses it
    /// for the horizontal scroll (docs/ship-findings.md section 5); the palette change itself is M4.</summary>
    public int PaletteRequest { get; set; }

    /// <summary>The main-screen layer value ($1E1A) sub-command 27 wrote in the last step ($1E: BG1 off; stage 1 before the
    /// mid-boss), or null; <see cref="StageRun"/> hands it to <see cref="Enemies.EnemySystem.MainScreen"/>.</summary>
    public int? MainScreen { get; private set; }

    public ScriptReader(IReadOnlyList<ScriptRecord> records, int skipFrom = 0x7FFF, int paletteRequest = 0)
    {
        _records = records;
        SkipFrom = skipFrom;
        PaletteRequest = paletteRequest;
    }

    /// <summary>One logic step, after the scroll's. Not during the fly-in: the capture shows the first records (position 64)
    /// taking effect only after it (the ramp of record 3 starts one step into normal play).</summary>
    public void Step(StageScroll scroll)
    {
        _paletteLists.Clear();
        ColourCopies = 0;
        MainScreen = null;
        _groundLoads.Clear();
        _soundSets.Clear();
        _sounds.Clear();
        _dataLists.Clear();
        _videoCopies.Clear();
        _colourWrites.Clear();
        _colourCopyTables.Clear();
        SectionMode = null;
        Register0602 = null;
        FreesType37 = false;
        _soundSetPending = _decompressPending = _copyPending = false;
        if (!scroll.LastStepWasPlay) return;
        int position = scroll.Bg1.Travelled;
        while (Next < _records.Count)
        {
            var record = _records[Next];
            if (record.TriggerWord >= SkipFrom) { Next++; continue; }
            if (position < record.Position) break;
            Next++;
            if (Next - 1 == HoldWaitAt && record.IsCommand && record.Type == WaitCommand) { Waits++; break; }
            if (!Dispatch(record, scroll)) { Waits++; break; }
        }
    }

    /// <summary>The trigger word of the record after the one being dispatched (its bytes +0/+1, which a 5-byte record's word read
    /// at +4 reaches: type $86's init); 0 past the end.</summary>
    public int FollowingTriggerWord => Next < _records.Count ? _records[Next].TriggerWord : 0;

    // $02:C0B5: sub-command $0E with argument 1 waits for a sound set, 2 for a decompression or a video-memory copy, 3 for a
    // decompression. Waiting sets the matching bits of $D4 and ends the reading for this step (the record is passed); while $D4 is
    // not 0 the interrupt runs no logic step ($00:8DCA), and it clears each bit once its load is done ($00:8D69)
    private bool WaitFor(int argument) => argument switch
    {
        1 => !_soundSetPending,
        2 => !_decompressPending && !_copyPending,
        3 => !_decompressPending,
        _ => true,
    };

    // false: the reading stops for this step (sub-command $0E)
    private bool Dispatch(ScriptRecord record, StageScroll scroll)
    {
        if (record.IsCommand && record.Type == WaitCommand) return WaitFor(record.Argument & 0xFF);
        DispatchOther(record, scroll);
        return true;
    }

    private void DispatchOther(ScriptRecord record, StageScroll scroll)
    {
        if (!record.IsCommand) { if (CreateObject != null) CreateObject(record); else Unhandled++; return; }
        switch (record.Type)
        {
            case SetSpeeds: scroll.SetSpeeds(record.Argument); break;
            case RampBg1: scroll.StartRamp(scroll.Bg1, record.Argument); break;
            case RampBg2: scroll.StartRamp(scroll.Bg2, record.Argument); break;
            // $02:BFD7: the block of entry $04:A863 + 10 x argument queued for decompression ($00:8910, $ED = 2: the copy waits for
            // it), then copied to video memory like sub-command 7
            case TileLoadCommand:
                _tileLoads.Add(record.Argument & 0xFF);
                _decompressPending = _copyPending = true;
                break;
            case DecompressCommand:
                _decompressions.Add(record.Argument & 0xFF);
                _decompressPending = true;
                break;
            case Set0602Command: Register0602 = 8; break;
            case BossPrepareCommand: PaletteRequest = 7; Register0602 = 0; break;
            case ColourCopy23 or ColourCopy24 or ColourCopy25: _colourCopyTables.Add(record.Type); break;
            case PaletteListCommand: _paletteLists.Add(record.Argument & 0xFF); break;
            case ColourCopyCommand: ColourCopies++; break;
            case GroundLoadCommand:
                _groundLoads.Add(record.Argument & 0xFF);
                _decompressPending = true;
                break;
            case SoundSetCommand:
                _soundSets.Add(record.Argument & 0xFF);
                _soundSetPending = true;
                break;
            case SoundCommand or SoundCommandB: _sounds.Add(record.Argument & 0xFF); break;
            case DataListCommand: _dataLists.Add(record.Argument & 0xFF); break;
            case VideoCopyCommand:
                _videoCopies.Add(record.Argument & 0xFF);
                _tileLoads.Add(VideoCopyLoad + _videoCopyCount++);   // the pack's tile loads hold what this copy sends (stage 3)
                _copyPending = true;
                break;
            // $0834 = 1: the scroll's BG2 fetch stops (stage 2: at 6,304, after sub-command $14 stopped BG2)
            case StopBg2FetchCommand: scroll.Bg2FetchStopped = true; break;
            // $0700 = $0710 = 0, $3E = $8002 (the NMI's setup for the arena), the two matrix entries $03:B51F, palette entry 0 = $10C6
            case ArenaSetupCommand when Picture != null:
                Picture.Arena |= ArenaSetup.Prepared;
                _colourWrites.Add((0, 0x10C6));
                break;
            // $1E10 = $38, $210C = $44, then $00:DAD3: the HUD drawn into the tilemap at $3800 ($0372)
            case HudMoveCommand when Picture != null: Picture.Arena |= ArenaSetup.HudMoved; break;
            // $7F:8000-$8FFF cleared (MVN)
            case ArenaClearCommand when Picture != null: Picture.Arena |= ArenaSetup.BufferCleared; break;
            case StageRoutineCommand: StageRoutine = record.Argument & 0xFF; break;
            // $02:C087 (stage 4, position 384): the first ripple table and the picture request $3E = $8005
            case WaterRippleCommand when Water != null: Water.TurnRippleOn(scroll.Bg2.Position); break;
            case PaletteRequestCommand: PaletteRequest = record.Argument & 0xFF; break;
            case PaletteRequest0E: PaletteRequest = 0x0E; MainScreen = 0x1E; break;
            // $3E = $8003: the NMI's HDMA setup with the gradient (channel 7) and $2131 = 2 (Hypothesis for $3E's meaning;
            // the y rows show both from the next frame)
            case GradientCommand when Picture != null: Picture.Gradient = true; break;
            // $0602 = argument, $D2 = $12 (the IRQ splits of $00:941B/$00:9229)
            case BandCommand when Picture != null:
                Picture.SplitWord = record.Argument & 0xFF;
                PaletteRequest = SideViewPicture.Mode2Request;
                break;
            // BG1's tilemap back to $4800, $D2 = 0; with argument 0 also $420C = $C0 (stars on) and $0600 = 0
            case BandEndCommand when Picture != null:
                if ((record.Argument & 0xFF) == 0) { Picture.StarsShown = true; SectionMode = 0; }
                PaletteRequest = 0;
                break;
            // $420C = $80 (channel 7 only) and $0600 = $A5 (an enemy type's code runs from it: step 7)
            case StarsOffCommand when Picture != null:
                Picture.StarsShown = false;
                SectionMode = 0xA5;
                break;
            // $02:C1CE: BG2's speed $0816 = 0 (stage 2: BG2 stands from position 6,295, before the boss arena)
            case StopBg2Command: scroll.Bg2.Speed = 0; break;
            // stage 6: $02:C131 ($0836 = 1, the base part's picture), $02:C82C and $02:C83F (BG1's speed)
            case BaseSwitchCommand: scroll.StartBasePrelude(); break;
            case BaseMainOffCommand or BaseMainOnCommand: scroll.SetBaseMainSpeed(record.Type == BaseMainOffCommand); break;
            case FadeGateCommand:
                StageRoutine = 5;
                if ((record.Argument & 1) == 0) { SectionMode = 0x74; Register0602 = 0; } else SectionMode = 0;
                break;
            case SectionRequestCommand:
                if ((record.Argument & 1) != 0) { PaletteRequest = 0x17; SectionMode = 0x95; }
                else { PaletteRequest = 0; SectionMode = 0; FreesType37 = true; }
                break;
            case ClearColoursCommand: _colourWrites.Add((126, 0)); _colourWrites.Add((127, 0)); break;
            case Bg3ReloadCommand: Bg3Reloads++; break;
            default: Unhandled++; break;
        }
    }
}
