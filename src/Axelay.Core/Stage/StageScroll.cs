namespace Axelay.Core.Stage;

/// <summary>A speed ramp: add <see cref="Step"/> (1/256 px, signed) to a layer's speed each logic step until it equals
/// <see cref="Target"/>.</summary>
public readonly record struct SpeedRamp(int Target, int Step);

/// <summary>What a stage's scrolling starts from (from the pack's scroll.json; values as the original keeps them).
/// <see cref="SideView"/> (M5, stage 2's $00:E9B2): the positions count up (not negated) and both layers fetch one metatile per
/// 4 pixels of their position.</summary>
public sealed record ScrollSetup(
    int StartSpeed,
    int Bg1SpeedAfterTrigger,
    int Bg2SpeedAfterTrigger,
    int TriggerDistance,
    IReadOnlyList<SpeedRamp> Ramps,
    int Brightness,
    int FadeStepsPerLevel,
    bool SideView = false,
    int? Bg2StartSpeed = null,
    bool TriggerOnBg1 = false,
    int HorizontalRange = 0,
    int HorizontalBase = 0,
    int FetchShift = 2,
    int Bg2StopDistance = 0,
    Stage6Phases? Stage6 = null);

/// <summary>Stage 6's two-part scroll routine ($00:EAE2; docs/stage6-findings.md section 9): see <c>Stage6PhaseData</c> in the pack model for each value's source.</summary>
public sealed record Stage6Phases(int BaseStart, int BaseBg1Speed, int BaseBg2Speed, int BaseTrigger, int BaseBg2SpeedAfter, int MainOffSpeed, int MainOnSpeed, int Bg2StopPosition, int Bg2Creep);

/// <summary>
/// One scrolling layer as the original keeps it (docs/scroll-findings.md section 2): a 32-bit accumulator in 1/256 pixel
/// ($0812-$0815 for BG1, $0818-$081B for BG2) advanced by <see cref="Speed"/>, the position word = -(accumulator >> 8)
/// ($080C/$080E: negative, the stage runs upwards), and a ramp toward a target speed.
/// </summary>
public sealed class ScrollLayer
{
    public uint Accumulator { get; internal set; }
    public ushort Speed { get; internal set; }
    public ushort RampTarget { get; internal set; }
    public ushort RampStep { get; internal set; }

    /// <summary>A side-view layer (stage 2's $00:F947): the position is the accumulator's pixels, not negated.</summary>
    internal bool SideView { get; init; }

    /// <summary>The stage position word ($080C/$080E): -(accumulator >> 8), 16 bits; on side-view stages accumulator >> 8.</summary>
    public ushort StagePosition => SideView ? (ushort)(Accumulator >> 8) : (ushort)-(int)(Accumulator >> 8);

    /// <summary>The layer's position ($1E22/$1E26) that the scroll tables and the objects read: the stage position, copied by
    /// each advance; while the layer stands still a boss can set it (<see cref="SetPosition"/>).</summary>
    public ushort Position { get; private set; }

    /// <summary>Pixels travelled (-position as an unsigned 16-bit value, as the stage script and the trigger read it).</summary>
    public int Travelled => (ushort)(Accumulator >> 8);

    /// <summary>The position the per-line scroll table was last built from (the tables lag the advance by one step).</summary>
    public ushort TablePosition { get; internal set; }

    /// <summary>$00:F8FC: advance by the speed (only when the speed is not 0); the position follows.</summary>
    internal void Advance()
    {
        if (Speed == 0) return;
        Accumulator += Speed;
        Position = StagePosition;
    }

    /// <summary>Enemy code writes the stage position word ($080E: stage 6's final boss ends BG2's creep); the fraction is kept.</summary>
    public void SetStagePosition(ushort position) => Accumulator = (uint)((SideView ? position : (ushort)-position) << 8) | (Accumulator & 0xFF);

    /// <summary>A boss moves the layer itself ($1E22/$1E26 written by enemy code, e.g. the mid-boss $03:E5D4).</summary>
    public void SetPosition(ushort position) => Position = position;

    /// <summary>$00:AE11 / $00:AE2C: the per-line table rebuilt from the position now (enemy code that moved the layer).</summary>
    public void RebuildTable() => TablePosition = Position;

    /// <summary>$00:C8DE: one ramp step; the ramp ends when the speed reaches the target.</summary>
    internal void StepRamp()
    {
        if (RampStep == 0) return;
        Speed = (ushort)(Speed + RampStep);
        if (Speed == RampTarget) RampStep = 0;
    }
}

/// <summary>
/// Stage scrolling of the original (docs/scroll-findings.md): two layers, the per-stage trigger, script speed commands,
/// the fly-in and the brightness fade. One <see cref="Step"/> = one logic step of the original.
/// </summary>
public sealed class StageScroll
{
    private readonly ScrollSetup _setup;
    private int _fadeCounter;

    public ScrollLayer Bg1 { get; }
    public ScrollLayer Bg2 { get; }

    /// <summary>A side-view stage ($5C = 0; stage 2's scroll routine $00:E9B2).</summary>
    public bool SideView => _setup.SideView;

    /// <summary>$081E bit 14 (stage 4's trigger $00:FA58): BG2's position reached <see cref="ScrollSetup.Bg2StopDistance"/>, its fetch ends.</summary>
    public bool Bg2Reached { get; private set; }

    /// <summary>$081E bit 15: the per-stage trigger has fired (speeds loaded from the per-stage table).</summary>
    public bool Triggered { get; private set; }

    /// <summary>True while the per-line tables have never been built (the fly-in): the picture is still dark then.</summary>
    public bool TablesBuilt { get; private set; }

    /// <summary>Screen brightness 0-15 (the fade-in, $1E00 = $035A >> 3; at the stage end the ship's countdown, <see cref="FadeOut"/>).</summary>
    public int Brightness => _fadeOut ?? _fadeCounter / _setup.FadeStepsPerLevel;

    private int? _fadeOut;

    /// <summary>$00:BB54: during the stage end the ship's countdown ($0328 >> 4) sets the brightness once it is below the stage's.</summary>
    public void FadeOut(int level)
    {
        if (level < _setup.Brightness) _fadeOut = level;
    }

    /// <summary>The fade-in has reached its brightness ($00:C921 clears bit 15 of $4E then; until then Start cannot pause).</summary>
    public bool FadeComplete => _fadeCounter >= _setup.Brightness * _setup.FadeStepsPerLevel;

    public StageScroll(ScrollSetup setup)
    {
        _setup = setup;
        Bg1 = new ScrollLayer { SideView = setup.SideView };
        Bg2 = new ScrollLayer { SideView = setup.SideView };
        Bg1.Speed = (ushort)setup.StartSpeed;
        Bg2.Speed = (ushort)(setup.Bg2StartSpeed ?? setup.StartSpeed);
    }

    /// <summary>Where the stage is: the fly-in, the one idle step after the trigger, then normal play.</summary>
    public ScrollPhase Phase { get; private set; } = ScrollPhase.FlyIn;

    /// <summary>True when the last <see cref="Step"/> was a normal-play step (the stage script runs only then).</summary>
    public bool LastStepWasPlay { get; private set; }

    /// <summary>
    /// One logic step. Fly-in ($00:A208 is the candidate routine, a Hypothesis): the scroll routine twice, no tables, no
    /// ramps. The step after the trigger does nothing to the scroll (observed in the capture; why is not read). Then normal
    /// play ($00:A2E8): tables from the current positions, the scroll routine once, ramps, fade.
    /// </summary>
    public void Step()
    {
        LastStepWasPlay = Phase == ScrollPhase.Play;
        switch (Phase)
        {
            case ScrollPhase.FlyIn:
                ScrollPass();
                ScrollPass();
                if (Triggered || Bg2Reached) Phase = ScrollPhase.AfterTrigger;   // stage 4: the fly-in ends when BG2 reaches its distance; the trigger comes in the first play step
                return;
            case ScrollPhase.AfterTrigger:
                Phase = ScrollPhase.Play;
                return;
        }
        // $00:ADD8: a layer's table is rebuilt only while it moves
        if (Bg1.Speed != 0) Bg1.TablePosition = Bg1.Position;
        if (Bg2.Speed != 0) Bg2.TablePosition = Bg2.Position;
        TablesBuilt = true;
        if (_setup.Stage6 != null) Stage6Pass(); else ScrollPass();
        Bg1.StepRamp();
        Bg2.StepRamp();
        int fadeEnd = _setup.Brightness * _setup.FadeStepsPerLevel;
        if (_fadeCounter < fadeEnd) _fadeCounter++;
    }

    /// <summary>$00:EA16 (stage 1): the trigger check ($00:F9BD -> $00:FA41), row fetching (not needed natively), advance.
    /// Stage 2 ($00:E9B2) is the same pass with its own trigger ($00:F9D9: BG2's position $080E at least $180, then the speeds
    /// of $01:8E7B) and side-view fetches ($00:F838 for both layers).</summary>
    private void ScrollPass()
    {
        // stage 3's trigger ($00:FA24) measures BG1 and puts BG2's start speed back before each check (the same as starting there)
        var measured = _setup.TriggerOnBg1 ? Bg1 : Bg2;
        if (!Triggered && CheckStop() && (short)(measured.Travelled - _setup.TriggerDistance) >= 0)
        {
            Triggered = true;
            Bg1.Speed = (ushort)_setup.Bg1SpeedAfterTrigger;
            Bg2.Speed = (ushort)_setup.Bg2SpeedAfterTrigger;
        }
        FetchBg1Rows();
        FetchBg2Rows();
        Bg1.Advance();
        Bg2.Advance();
    }


    /// <summary>$0836 on stage 6: 0 the space part, 1 after script command $10 (the base part's loads), 2 the base part (from stage position
    /// <see cref="Stage6Phases.BaseStart"/>, $00:EAF6).</summary>
    public int BasePhase { get; private set; }

    /// <summary>Enemy code writes BG1's speed and positions on stage 6 (the machine group stops the scroll: $0810 = 0 from $05:AB7C; a boss sets $1E20): the
    /// replay's stand-in until those types are ported (step 12ak).</summary>
    public void AdoptBg1(ushort speed, ushort stagePosition, ushort position)
    {
        Bg1.Speed = speed;
        Bg1.Accumulator = (uint)(stagePosition << 8) | (Bg1.Accumulator & 0xFF);
        Bg1.SetPosition(position);
    }

    /// <summary>Script command $10 ($02:C131): $0836 = 1.</summary>
    public void StartBasePrelude() => BasePhase = 1;

    /// <summary>Script commands $1E and $1F ($02:C82C, $02:C83F): BG1's speed $0810 (the main screen change is the picture's).</summary>
    public void SetBaseMainSpeed(bool off) => Bg1.Speed = (ushort)(off ? _setup.Stage6!.MainOffSpeed : _setup.Stage6!.MainOnSpeed);

    /// <summary>Stage 6's scroll routine $00:EAE2 once the fly-in and the trigger are over. Space part (phases 0 and 1): both layers always advance
    /// ($00:F984); in phase 1 the pass in which BG1's position reaches <see cref="Stage6Phases.BaseStart"/> also switches to the base part
    /// ($00:EB62): BG2 takes BG1's accumulator, BG2's speed becomes <see cref="Stage6Phases.BaseBg2Speed"/>, BG1's <see cref="Stage6Phases.BaseBg1Speed"/>,
    /// bit 15 of $081E is cleared. Base part ($00:E951): the trigger $00:F9F4 (BG1's position at least <see cref="Stage6Phases.BaseTrigger"/>: bit 15,
    /// BG2's speed <see cref="Stage6Phases.BaseBg2SpeedAfter"/>); while BG1's speed is 0 nothing advances, otherwise each layer with a speed advances
    /// ($00:F947).</summary>
    private void Stage6Pass()
    {
        var p = _setup.Stage6!;
        if (BasePhase == 2)
        {
            if (!Triggered && (short)(Bg1.StagePosition - p.BaseTrigger) >= 0) { Triggered = true; Bg2.Speed = (ushort)p.BaseBg2SpeedAfter; }
            if (Bg1.Speed == 0) return;
            FetchBg1Rows();
            FetchBg2Rows();
            Bg1.Advance();
            Bg2.Advance();
            return;
        }
        bool enter = BasePhase == 1 && (short)(Bg1.StagePosition - p.BaseStart) >= 0;
        if (enter) BasePhase = 2;
        FetchBg1Rows();
        FetchBg2Rows();
        Bg1.Advance();
        Bg2.Advance();
        if (!enter) return;
        Bg1FetchedAtBase = Bg1Fetched;   // $00:EB62: both fetch counters ($0808, $080A) start again at $03C0 (column 120, the base maps' first)
        Bg1Fetched = Bg2Fetched = 0x3C0;
        Bg2.Accumulator = Bg1.Accumulator;
        Bg2.Speed = (ushort)p.BaseBg2Speed;
        Bg1.Speed = (ushort)p.BaseBg1Speed;
        Triggered = false;
    }

    /// <summary>BG2's creeping position on stage 6 ($C4:$C2, 16.16: <see cref="Stage6Phases.Bg2Creep"/> added a step once BG2 has stopped).</summary>
    private int _creepWhole, _creepFraction;

    /// <summary>Stage 6's stage routine $00:CF9C for the gates 2, 3 and 4 ($00:D016/$D00A/$D01A: the part that moves BG2; the colour/sine work from $04:E78B
    /// after it is the picture's, step 12ah2 notes): when BG2's stage position ($080E) is at least <see cref="Stage6Phases.Bg2StopPosition"/>: at exactly that
    /// value it is incremented, BG2's speed set to 0 and $C4 = $080E, $C2 = 0; while it equals stop + 1, $C2 grows by <see cref="Stage6Phases.Bg2Creep"/>
    /// (carry into $C4) and $C4 becomes BG2's position $1E24. Called after the scroll step, with the gate as the step began (the capture's $0358).</summary>
    public void Stage6Routine(int gate)
    {
        if (_setup.Stage6 == null || gate < 2) return;
        var p = _setup.Stage6;
        int position = Bg2.StagePosition;
        if (position < p.Bg2StopPosition) return;
        if (position == p.Bg2StopPosition)
        {
            Bg2.Accumulator += 0x100;   // INC $080E
            Bg2.Speed = 0;
            position = Bg2.StagePosition;
            _creepWhole = position;
            _creepFraction = 0;
        }
        if (position != p.Bg2StopPosition + 1) return;
        int sum = _creepFraction + p.Bg2Creep;
        _creepFraction = sum & 0xFFFF;
        _creepWhole = (_creepWhole + (sum >> 16)) & 0xFFFF;
        Bg2.SetPosition((ushort)_creepWhole);
    }
    // stage 4's $00:FA58: BG2's position first: at the distance $081E = $4000 (BG2's fetch ends) and only then BG1's position is tested
    private bool CheckStop()
    {
        if (_setup.Bg2StopDistance == 0) return true;
        if ((short)(Bg2.Travelled - _setup.Bg2StopDistance) < 0) return false;
        Bg2Reached = true;
        Bg2FetchStopped = true;
        return true;
    }

    /// <summary>$0808: BG1 metatiles fetched into the tilemap so far (16 per 32-px map row; 14 bits). The ground under objects
    /// is read from what has been fetched (<see cref="StageGround"/>).</summary>
    public int Bg1Fetched { get; private set; }

    /// <summary>Stage 6: <see cref="Bg1Fetched"/> as the space part left it, before the base part reset it (-1 until then).</summary>
    public int Bg1FetchedAtBase { get; private set; } = -1;

    /// <summary>Side view: BG1's stage position ($B0 = $080C) at the last pass's fetch, from which $00:C455 picks the column it
    /// sends to video memory (<see cref="BandTilemap.CopyColumn"/>).</summary>
    public int Bg1FetchPosition { get; private set; }

    /// <summary>BG2 metatiles fetched into its tilemap so far ($00:F808 keeps the count in $AE for the BG2 pass; 8 per 32-px map row,
    /// one unit = 4 px; 14 bits; M4 step 12f). The renderer reads BG2 from the 16 newest fetched rows, like BG1: the mid-boss
    /// moves $1E26 without the stage position, so the tilemap keeps the clouds it holds.</summary>
    public int Bg2Fetched { get; private set; }

    /// <summary>$0834 != 0: stage 2's BG2 pass fetches nothing (script sub-command $21, $02:C852, at 6,304; BG2 already stands
    /// there, so the fetch count would be 0 anyway).</summary>
    public bool Bg2FetchStopped { get; set; }

    // $00:F838 (side view, both layers): (P >> 2) - fetched, low 4 bits, one metatile (4 px of a column) each; stage 2's BG2 pass
    // runs while $0834 is 0
    private int FetchSideView(ScrollLayer layer, int fetched)
    {
        int shift = _setup.Stage6 != null ? (BasePhase == 2 ? 2 : 1) : _setup.FetchShift;   // stage 6: $00:F893 (shift 1) in the space part, $00:F838 (shift 2) in the base part
        int count = ((layer.StagePosition >> shift) - fetched) & (shift == 1 ? 0x3FFF : 0xFFFF);
        return count == 0 ? fetched : (fetched + (count & 0x0F)) & 0x3FFF;
    }

    // $00:F808: the same for BG2 with ((-P) >> 2) (Hypothesis: $B0 is BG2's stage position $080E for that pass, as $080C for BG1's)
    private void FetchBg2Rows()
    {
        if (SideView) { if (!Bg2FetchStopped) Bg2Fetched = FetchSideView(Bg2, Bg2Fetched); return; }
        int target = (ushort)-Bg2.StagePosition >> 2;
        int count = (target - Bg2Fetched) & 0xFFFF;
        if (count == 0) return;
        Bg2Fetched = (Bg2Fetched + (count & 0x0F)) & 0x3FFF;
    }

    // $00:F864: fetch up to the position before this pass's advance: ((-P) >> 1) - fetched, low 4 bits, one metatile each
    private void FetchBg1Rows()
    {
        if (SideView) { Bg1Fetched = FetchSideView(Bg1, Bg1Fetched); Bg1FetchPosition = Bg1.StagePosition; return; }
        int target = (ushort)-Bg1.StagePosition >> 1;
        int count = (target - Bg1Fetched) & 0xFFFF;
        if (count == 0) return;
        Bg1Fetched = (Bg1Fetched + (count & 0x0F)) & 0x3FFF;
    }

    /// <summary>Script sub-command 0 ($02:BF06): both speeds from the argument byte (low nibble BG1, high nibble BG2, x 256).</summary>
    public void SetSpeeds(int argument)
    {
        Bg1.Speed = (ushort)((argument & 0x0F) << 8);
        Bg2.Speed = (ushort)((argument >> 4 & 0x0F) << 8);
    }

    /// <summary>Script sub-commands 24 (BG1) and 25 (BG2) ($02:C22B/$C244): start ramp number <paramref name="entry"/>.</summary>
    public void StartRamp(ScrollLayer layer, int entry)
    {
        var ramp = _setup.Ramps[entry];
        layer.RampTarget = (ushort)ramp.Target;
        layer.RampStep = (ushort)ramp.Step;
    }

    /// <summary>Vertical scroll of a layer on screen line <paramref name="line"/>, as the original's table holds it
    /// ($00:B0CF: curve + (table position &amp; $1FF)); sky lines use the fixed value.</summary>
    public static int VerticalScroll(IReadOnlyList<int> curve, int skyLines, int skyScroll, ushort tablePosition, int line) =>
        line < skyLines ? skyScroll : (curve[line] + (tablePosition & 0x1FF)) & 0xFFFF;
}

/// <summary>Phases of a stage's scrolling (see <see cref="StageScroll.Step"/>).</summary>
public enum ScrollPhase
{
    FlyIn,
    AfterTrigger,
    Play,
}
