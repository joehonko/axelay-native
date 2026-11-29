using Axelay.Core.Player;
using Axelay.Core.Sound;
using Axelay.Core.Stage;

namespace Axelay.Core.Flow;

/// <summary>The original's modes ($32, the logic step's table $00:9E1B; docs/flow-findings.md section 1).</summary>
public enum FlowMode
{
    Logo = 0,
    Title = 1,
    Intro = 2,
    NewGame = 3,
    WeaponSelect = 4,
    StageSetup = 5,
    Play = 6,
    Continue = 7,
    Options = 0x0A,
    StageClear = 0x0B,
    Ending = 0x0C,
    DemoSetup = 0x0D,
    DemoEnd = 0x0E,
}

/// <summary>The settings the title's set-up screen changes (M6 step 5 reads each line; the captures' values are the defaults).</summary>
/// <param name="Level">LEVEL ($1E5A; 1 = normal on the captures): the continues a game starts with (<see cref="GameProgress.StartingContinues"/>).</param>
/// <param name="Brightness">BRIGHTNESS ($1E5E; 2 on the captures): how far the weapon select fades in.</param>
/// <param name="StartStage">The stage a new game starts at ($0E08, copied to $1E62 by Start on the title; 0 = stage 1).</param>
/// <param name="Map">The button assignment ($0E74-$0E7A): the weapon select confirms with the two fire buttons.</param>
public sealed record FlowSettings(int Level = 1, int Brightness = 2, int StartStage = 0, ButtonMap? Map = null)
{
    public ButtonMap Buttons => Map ?? new ButtonMap();
}

/// <summary>What the host makes a stage run from at the stage set-up step (mode 5 sub-state 0, $00:A159): the stage, the clock and
/// random state after that step's count ($D6, $56), and what the stage before leaves (null after a new game or a continue: the
/// default loadout). The host's run also takes <see cref="GameProgress.Start"/>.</summary>
public sealed record StageStart(int StageIndex, GameProgress Progress, ushort Clock, ushort Random, StageCarry? Carry)
{
    /// <summary>The auto-fire setting ($1E38: TRIGGER SPEED at a new game, the recording's in a demo).</summary>
    public int RapidFire { get; init; } = 2;

    /// <summary>The difficulty ($1E3A: LEVEL at a new game, the recording's in a demo).</summary>
    public int Difficulty { get; init; } = 1;

    /// <summary>The buttons ($0E74-$0E7A: the set-up screen's at a new game; B, A, R, L in a demo, $00:A1B4).</summary>
    public ButtonMap Map { get; init; } = new();

    /// <summary>The demo plays this stage ($1E36; the host draws PUSH START).</summary>
    public bool Demo { get; init; }

    /// <summary>The weapon slots $0330-$0339 the stage starts with: what the weapon select chose (the default loadout before any choice).</summary>
    public IReadOnlyList<ushort> Loadout { get; init; } = Carry?.Loadout ?? WeaponSlots.Stage1Loadout;
}

/// <summary>The flow's state as the captures name it (for replays and for starting the flow somewhere other than power-on).</summary>
/// <param name="StepCount">$36: counts every logic step ($00:9E06), cleared with the work RAM when the game starts over.</param>
/// <param name="Clock">$D6: counted with $36 except while the play is paused.</param>
/// <param name="Random">$56: the random state (<see cref="Rng"/>).</param>
/// <param name="Timer">$0E00: the screens' timer (waits, fades, the continue countdown).</param>
/// <param name="Slot">$0E02: the weapon select's slot (0-2, 3 when all are chosen); on the continue screen the ring's colour step.</param>
/// <param name="Fade">$0E10: the weapon select's brightness counter (the brightness is <c>Fade / 4</c>).</param>
public sealed record FlowState(FlowMode Mode, int Sub, ushort StepCount, ushort Clock, ushort Random, ushort Timer = 0, ushort Slot = 0, ushort Fade = 0);

/// <summary>
/// The game from screen to screen (M6 step 3; docs/flow-findings.md sections 1-2): the original's mode $32 and sub-state $34 per
/// logic step, the screens' input and timers, and the stage runs between them. One <see cref="Step"/> is one run of the logic step
/// $00:9E06 with the pad as read for it; the play (mode 5 sub-state 1, the fly-in, and mode 6) is <see cref="StageRun"/>'s.
/// Deterministic and framework-free: the host makes each stage's run from the pack (<see cref="StageStart"/>) and draws the screens.
/// Ported and replayed (Verified, <c>FlowReplayTests</c>): the stage clear ($0B) into the weapon select (mode 4) and the stage set-up,
/// the continue screen (mode 7) with its countdown, Start and the game over back to the Konami logo, the new game's and the
/// continue's way into the weapon select (mode 3). Stand-ins until the later M6 steps (named per mode): the logo, intro and title
/// (step 5, 6), the set-up screen and the demo (step 5), the ending (step 7); the weapon select's choice of weapons (step 4).
/// </summary>
public sealed class GameFlow
{
    private readonly Func<StageStart, StageRun> _newRun;
    private readonly WeaponSelectScreen _select;
    private readonly ContinueScreen _continue;
    private readonly TitleScreen? _title;
    private readonly IntroScreen? _intro;
    private readonly EndingScreen? _ending;
    private readonly LogoScreen _logo;
    private readonly SetupScreen _setup;
    private readonly IReadOnlyList<DemoRecording>? _demos;
    private DemoPlayer? _demo;
    private int _demoIndex;
    private ushort _credits;
    private int _rapidFire = 2, _difficulty = 1;
    private ButtonMap _map = new();
    private ushort[] _loadout = [.. WeaponSlots.Stage1Loadout];
    private readonly Rng _rng = new();
    private Pad _lastPad;
    private StageCarry? _carry;
    private int _wait;

    public FlowSettings Settings { get; }

    /// <summary>The set-up screen's settings ($1E50-$1E5E; start as <see cref="Settings"/> gives them).</summary>
    public GameOptions Options { get; }

    /// <summary>The title as it shows now (null without the title's tables: the stand-in).</summary>
    public TitleView? Title => _title?.View(_credits, Brightness);

    /// <summary>The intro story as it shows now (null: a pack without its tables; the flow then goes from the logo to the title).</summary>
    public IntroView? Intro => _intro?.View(Brightness);

    /// <summary>The intro's logic (for the replays).</summary>
    public IntroScreen? IntroLogic => _intro;

    /// <summary>The ending as it shows now (null: a pack without its tables; the flow then holds a stand-in).</summary>
    public EndingView? Ending => _ending?.View(Brightness);

    /// <summary>The ending's logic (for the replays).</summary>
    public EndingScreen? EndingLogic => _ending;

    /// <summary>The level the game plays ($1E3A: LEVEL at a new game, one more after each ending, up to 3).</summary>
    public int Difficulty { get => _difficulty; set => _difficulty = value; }

    /// <summary>The game mode the player picked (host option; decision 0006). Takes effect at the next new game; default Classic.</summary>
    public GameMode SelectedMode { get; set; } = GameMode.Classic;

    /// <summary>The mode the game in progress plays: <see cref="SelectedMode"/> as it was when the game started. Classic = the original, exact.</summary>
    public GameMode PlayMode { get; private set; } = GameMode.Classic;

    /// <summary>New mode's boss rush (M9 step 5): on in a New-mode game (not in the demos). Classic never reaches it.</summary>
    public bool InBossRush => PlayMode == GameMode.New && _demo == null;

    /// <summary>The boss rush's state (for tests and the host).</summary>
    public BossRush Rush { get; } = new();

    private int? _practiceLevel;

    /// <summary>Practice aid (host option --level n, M6 step 9; not the original's): the game plays at level n (0 easy, 1 normal, 2 hard,
    /// 3 beyond hard). LEVEL and the continues are set as the set-up screen's exit sets them (LEVEL HARD for 3, $00:D878); at 3 each new
    /// game then plays at beyond hard, as the ending's hand-over after a hard loop ($04:9A4A) leaves $1E3A, so it can be played without
    /// clearing hard first.</summary>
    public void SetPracticeLevel(int level)
    {
        if (level is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(level));
        Options.Level = Math.Min(level, 2);
        _credits = (ushort)GameProgress.StartingContinues(Options.Level);
        _practiceLevel = level == 3 ? 3 : null;
        _difficulty = level;
    }

    /// <summary>The set-up screen as it shows now.</summary>
    public SetupView Setup => _setup.View(Brightness);

    /// <summary>The Konami logo as it shows now.</summary>
    public LogoView Logo => _logo.View();

    /// <summary>The demo plays (mode 4 from 6 to the demo's end): the host draws PUSH START and no pause.</summary>
    public bool InDemo => _demo != null;

    /// <summary>Which of the six demos ran last ($1E64).</summary>
    public int DemoIndex { get => _demoIndex; set => _demoIndex = value % 6; }
    /// <summary>The sound requests of the step just run (M7; docs/sound-findings.md): the screens' and the stage run's, in order.</summary>
    public SoundQueue Sound { get; } = new();

    /// <summary>The pack's sound tables (the stages' sets and music, the script's sets, the songs).</summary>
    public SoundTables SoundTables { get; }

    public FlowMode Mode { get; private set; }
    public int Sub { get; private set; }
    public ushort StepCount { get; private set; }
    public ushort Timer { get; private set; }
    public ushort Slot { get; private set; }
    public ushort Fade { get; private set; }

    /// <summary>$1E00 as the screens set it (0-15): the weapon select's fades (the stage's own picture keeps its own).</summary>
    public int Brightness { get; private set; }

    /// <summary>The weapon select as it shows now (also during its wait and fade out, which leave the picture as it was).</summary>
    public WeaponSelectView WeaponSelect => _select.View(Brightness);

    /// <summary>The continue (or game over) screen as it shows now; its brightness is play's (the weapon select's top: $1E00 is not
    /// written by mode 7).</summary>
    public ContinueView ContinueScreen => _continue.View(FadeTop);

    /// <summary>The weapon slots the next stage starts with ($0330-$0339).</summary>
    public IReadOnlyList<ushort> Loadout => _loadout;

    public GameProgress Progress { get; private set; }

    /// <summary>The current stage's run (from the stage set-up on; after the run ends it stays, as the picture does, until the next).</summary>
    public StageRun? Run { get; private set; }

    /// <summary>Counts the runs made (the host switches the renderer when it changes).</summary>
    public int RunVersion { get; private set; }

    /// <summary>True while <see cref="Run"/> runs the steps: the fly-in (mode 5 sub-state 1) and play (mode 6).</summary>
    public bool InPlay => Run != null && (Mode == FlowMode.Play || Mode == FlowMode.StageSetup && Sub == 1);

    private ushort _clock;

    /// <summary>$D6 (in play the run's clock).</summary>
    public ushort Clock => InPlay ? Run!.Clock : _clock;

    /// <summary>$56 (in play the run's random state).</summary>
    public ushort Random => InPlay ? Run!.Rng.State : _rng.State;

    /// <param name="newRun">Makes a stage's run at the stage set-up step (the host reads the pack).</param>
    /// <param name="weaponTables">The weapon select's tables (the pack's screens/weapon/selection.json).</param>
    /// <param name="continueTables">The continue screen's countdown data (the pack's screens/continue/countdown.json).</param>
    /// <param name="settings">The set-up screen's values (null: the captures').</param>
    /// <param name="at">Where the flow starts (null: power-on, the Konami logo).</param>
    /// <param name="progress">The game so far (null: a new one).</param>
    /// <param name="carry">What the last stage left (after a stage clear).</param>
    /// <param name="lastPad">The pad the step before read (for a flow started mid-game: which buttons count as new).</param>
    /// <param name="title">The title's tables (null: the stand-in, Start begins a game).</param>
    /// <param name="demos">The six demos (null: no demo; the title waits).</param>
    /// <param name="logoPalette">The logo's 256 colours as its set-up leaves them (null: the logo's timing only).</param>
    /// <param name="logoLoads">The programs the logo starts later (their rows of colours; null: none).</param>
    public GameFlow(Func<StageStart, StageRun> newRun, WeaponSelectTables weaponTables, ContinueTables continueTables, FlowSettings? settings = null, FlowState? at = null,
        GameProgress? progress = null, StageCarry? carry = null, Pad lastPad = Pad.None, TitleTables? title = null,
        IReadOnlyList<DemoRecording>? demos = null, IReadOnlyList<ushort>? logoPalette = null, IReadOnlyList<LogoLoad>? logoLoads = null,
        IntroTables? intro = null, EndingTables? ending = null, SoundTables? sound = null)
    {
        _newRun = newRun;
        SoundTables = sound ?? SoundTables.None;
        _select = new WeaponSelectScreen(weaponTables);
        _continue = new ContinueScreen(continueTables);
        _title = title != null ? new TitleScreen(title) : null;
        _intro = intro != null ? new IntroScreen(intro) { Sound = Sound } : null;
        _ending = ending != null ? new EndingScreen(ending) { Sound = Sound } : null;
        _demos = demos;
        _logo = new LogoScreen(logoPalette, logoLoads) { Sound = Sound };
        if (carry != null) _loadout = [.. carry.Loadout];
        _lastPad = lastPad;
        Settings = settings ?? new FlowSettings();
        Options = GameOptions.From(Settings);
        _setup = new SetupScreen(Options);
        _map = Options.Map;
        _rapidFire = Options.TriggerSpeed;
        _difficulty = Options.Level;
        _credits = (ushort)(progress?.Continues ?? GameProgress.StartingContinues(Options.Level));
        Brightness = Options.ScreenBrightness;                               // as the boot leaves it (11 with BRIGHTNESS 2)
        Progress = progress ?? NewProgress();
        _carry = carry;
        if (at != null) Load(at);
    }

    /// <summary>The state as the captures log it (outside play the flow's own; in play the run's clock and random state).</summary>
    public FlowState State => new(Mode, Sub, StepCount, Clock, Random, Timer, Slot, Fade);

    private void Load(FlowState s)
    {
        (Mode, Sub, StepCount, _clock, Timer, Slot, Fade) = (s.Mode, s.Sub, s.StepCount, s.Clock, s.Timer, s.Slot, s.Fade);
        _rng.State = s.Random;
    }

    // $1E60 is the game's continues (CREDIT): kept between games, set by the set-up screen's exit and the countdown's end
    private GameProgress NewProgress(uint hiScore = 0) => new(_credits, Settings.StartStage) { HiScore = hiScore };

    /// <summary>A new game as Start on the title's START begins it (mode 3 from sub-state 0; the hi score stays). Mode 3's sub-state 1
    /// takes the set-up screen's buttons ($00:D66B) and copies TRIGGER SPEED and LEVEL ($00:DB36).</summary>
    public void NewGame()
    {
        Progress = NewProgress(Progress.HiScore);
        PlayMode = SelectedMode;
        Rush.Reset();
        _carry = null;
        _demo = null;
        (_map, _rapidFire, _difficulty) = (Options.Map, Options.TriggerSpeed, Options.Level);
        if (_practiceLevel is { } practice) _difficulty = practice;
        _loadout = [.. WeaponSlots.Stage1Loadout];
        Timer = 0x20;
        SetMode(FlowMode.NewGame);
    }

    /// <summary>For the host's practice aids and picture checks: the stage's run from its set-up step (as mode 5 sub-state 0 leaves
    /// it), with the game so far and what the stage before left (null: a new game's).</summary>
    public void StartAtPlay(int stageIndex, StageCarry? carry = null, GameProgress? progress = null)
    {
        PlayMode = SelectedMode;
        Rush.Reset();
        Progress = progress ??new GameProgress(_credits, stageIndex) { HiScore = Progress.HiScore };
        _carry = carry;
        _loadout = [.. carry?.Loadout ?? WeaponSlots.Stage1Loadout];
        if (carry != null) { _clock = carry.Clock; _rng.State = carry.Random; }
        SetMode(FlowMode.StageSetup);
        SetUpStage();
    }

    /// <summary>For the host's practice aid (--ending): a new game's state at stage 6's clear (mode $0B), so the next step starts the
    /// ending at the level LEVEL gives. Not the original's.</summary>
    public void StartAtEnding()
    {
        Progress = new GameProgress(_credits, StageCount - 1) { HiScore = Progress.HiScore };
        _carry = null;
        _demo = null;
        (_map, _rapidFire, _difficulty) = (Options.Map, Options.TriggerSpeed, Options.Level);
        Brightness = FadeTop;
        SetMode(FlowMode.StageClear);
    }

    /// <summary>One logic step ($00:9E06) with the pad as read for it.</summary>
    public void Step(Pad pad)
    {
        var pressed = pad & ~_lastPad;   // $F4: the buttons newly pressed since the last read ($00:9DDD)
        _lastPad = pad;
        Sound.BeginStep();
        StepCount++;
        StepFrames = 1;
        if (InPlay) { StepPlay(pad); return; }
        var (mode, sub) = (Mode, Sub);
        int logoState = _logo.State;
        StepScreens(pressed);
        StepFrames = (mode, sub) switch
        {
            (FlowMode.WeaponSelect, 0) or (FlowMode.NewGame, 3) => 3,          // $00:A002: the screen's set-up
            (FlowMode.WeaponSelect, 1) or (FlowMode.NewGame, 4) => 55,         // $00:A081: the graphics
            (FlowMode.WeaponSelect, 2) => 73,                                 // $00:A094: the music (waits for the sound driver)
            (FlowMode.NewGame, 2) => 72,
            (FlowMode.WeaponSelect, 6) => 60,                                 // $00:A0F0: the stage's music (59 and 61 seen)
            (FlowMode.StageSetup, 0) => StageSetupFrames[Progress.StageIndex % StageCount],
            (FlowMode.Continue, 3) => Sub == 3 ? 2 : 1,                       // the white fade: 256 colours take two frames
            (FlowMode.Continue, 7) => Sub == 7 ? 2 : 1,
            (FlowMode.Continue, 4) => 26,                                     // $00:A4B3: four blocks decompressed
            (FlowMode.Continue, 8) => Mode == FlowMode.Logo ? 9 : 1,          // $00:A824: the work RAM cleared
            (FlowMode.Logo, 1) when logoState == 0 => 39,                     // $02:FDA5: the logo's set-up (two blocks)
            (FlowMode.Title, 0) => 79,                                        // $00:B655: the title's graphics
            (FlowMode.Options, 0) => 52,                                      // $00:D698: the set-up screen's graphics
            (FlowMode.DemoSetup, 0) => 32,                                    // $00:A9CB: the recording decompressed
            (FlowMode.DemoEnd, 1) => Mode == FlowMode.Logo ? 11 : 1,          // $00:AB78: the screen and work RAM cleared
            (FlowMode.NewGame, 1) => Sub == 2 ? 22 : 1,                       // $00:9FB4: the game's set-up
            (FlowMode.Intro, _) => IntroStepFrames(sub),
            (FlowMode.Ending, _) => EndingStepFrames(sub),
            _ => 1,
        };
    }

    /// <summary>The frames the original takes for the step just run (the host holds the picture that long): most steps take one;
    /// the screens' set-ups, decompressions, music waits and whole-palette fades take longer. Measured in the flow captures (clear1,
    /// gameover, the death capture) and, for the stage set-up, the stage captures; the music waits depend on the sound driver (Hypothesis
    /// that they are always about this long).</summary>
    public int StepFrames { get; private set; } = 1;

    /// <summary>The step just run blanks the screen while it lasts (the original's forced blank while a screen's graphics load: the logo's,
    /// the title's and the set-up screen's set-up and the demo's).</summary>
    public bool StepBlanks => StepFrames > 1 && (Mode is FlowMode.Logo or FlowMode.Title or FlowMode.Options || Mode == FlowMode.WeaponSelect && InDemo ||
        Mode == FlowMode.Intro && _intro?.SetUpScene >= 0 || Mode == FlowMode.Ending && _ending?.SetUpScene >= 0);

    /// <summary>Frames of the stage set-up step (mode 5 sub-state 0) per stage: 114, 101, 91, 108, 102, 76 (the captures).</summary>
    public static readonly IReadOnlyList<int> StageSetupFrames = [114, 101, 91, 108, 102, 76];

    private void StepScreens(Pad pressed)
    {
        _clock++;
        switch (Mode)
        {
            case FlowMode.Logo: StepLogo(pressed); break;
            case FlowMode.Intro: StepIntro(pressed); break;
            case FlowMode.Title: StepTitle(pressed); break;
            case FlowMode.NewGame: StepNewGame(); break;
            case FlowMode.WeaponSelect: StepWeaponSelect(pressed); break;
            case FlowMode.StageSetup: SetUpStage(); break;
            case FlowMode.Play: break;                                        // no run: nothing to play (not reached)
            case FlowMode.Continue: StepContinue(pressed); break;
            case FlowMode.StageClear: StepStageClear(); break;
            case FlowMode.Ending: StepEnding(); break;
            case FlowMode.Options: StepOptions(pressed); break;
            case FlowMode.DemoSetup: StepDemoSetup(); break;
            case FlowMode.DemoEnd: StepDemoEnd(); break;
            default: SetMode(FlowMode.Logo); break;                          // 8, 9: RTL in the original (not reached)
        }
    }

    private void SetMode(FlowMode mode, int sub = 0) => (Mode, Sub) = (mode, sub);

    // mode 5 sub-state 1 and mode 6: the run's step; $00:A33E then switches the mode inside the step when the run ends
    private void StepPlay(Pad pad)
    {
        var run = Run!;
        if (_demo != null && Mode == FlowMode.Play)
        {
            // $00:A211: in the demo a button on the pad ends it ($00:A257: back to the title's set-up), else the recording's pad
            if (pad != Pad.None) { LeaveDemo(); SetMode(FlowMode.Title); return; }
            pad = _demo.Next();
            if (_demo.Finished) { LeavePlay(run); SetMode(FlowMode.DemoEnd); return; }   // the port's liberty (DemoPlayer.Finished)
        }
        if (InBossRush) Rush.BeforeStep(run, Progress.StageIndex, Sound);
        var before = run.Mode;
        if (!InBossRush || run.Mode is StageMode.FlyIn or StageMode.Play) run.Step(pad);   // (the boss rush may have carried the run to its clear)
        switch (run.Mode)
        {
            case StageMode.Play:
                if (_demo != null && before == StageMode.FlyIn) run.SetClock(_demo.Recording.Clock);   // $00:A1FE
                SetMode(FlowMode.Play);
                break;
            case StageMode.DemoEnd:   // $00:A35D
                LeavePlay(run);
                SetMode(FlowMode.DemoEnd);
                break;
            case StageMode.GameOver:
                Progress.EndRun(run);
                LeavePlay(run);
                SetMode(FlowMode.Continue);
                break;
            case StageMode.StageClear:
                Progress.EndRun(run);
                LeavePlay(run);
                _carry = StageCarry.From(run);
                if (InBossRush) _carry = _carry with { Loadout = [.. Enumerable.Range(0, WeaponSlots.Count).Select(k => run.Weapons.Slots[k])] };   // the rush: lost weapons stay lost (decision 0006)
                _loadout = [.. _carry.Loadout];
                SetMode(FlowMode.StageClear);
                break;
        }
    }

    private void LeavePlay(StageRun run)
    {
        _clock = run.Clock;
        _rng.State = run.Rng.State;
    }

    // mode 5 sub-state 0 ($00:A159): the stage's graphics and map (one long step), the ship's spawn; the fly-in follows
    private void SetUpStage()
    {
        if (_demo is { Recording: var rec })
        {
            // $00:A16A: the recording's header: the stage, $1E38, $1E3A, $56, $D6, $0330-$0351; the buttons B, A, R, L ($00:A1B4)
            _rng.State = rec.Random;
            _clock = rec.Clock;
            Run = _newRun(new StageStart(rec.Stage, Progress, rec.Clock, rec.Random, null)
            {
                Loadout = rec.Loadout, RapidFire = rec.RapidFire, Difficulty = rec.Difficulty, Map = new ButtonMap(), Demo = true,
            });
            Run.Ship.Demo = true;
        }
        else
            Run = _newRun(new StageStart(Progress.StageIndex, Progress, _clock, _rng.State, _carry)
            {
                Loadout = [.. _loadout.Select(w => (ushort)(w & ~WeaponSlots.LostBit))], RapidFire = _rapidFire, Difficulty = _difficulty, Map = _map,   // chosen weapons: the setup gives each its tiles (the rush re-loses its lost ones below; M15 step 2)
            });
        if (InBossRush && _carry != null)   // the rush: the stage's spawn restored the weapons; those lost before stay lost (decision 0006)
            for (int k = 0; k < WeaponSlots.Count; k++) if ((_carry.Loadout[k] & WeaponSlots.LostBit) != 0) Run.Weapons.Slots.Lose(k);
        Run.Sound = Sound;
        Run.OwnsSoundStep = false;
        Run.SoundTables = SoundTables;
        RunVersion++;
        if (InBossRush) Rush.NewRun();
        Sub = 1;
    }

    /// <summary>Steps the title waits without a press before the demo ($00:9EFE).</summary>
    public const int TitleIdleSteps = 0x400;

    /// <summary>Mode 1 ($00:9E91): sub-state 0 the set-up ($00:9EA5: $0E02-$0E08 and $1E36 cleared, the brightness and scrolls, the fly-in's
    /// set-up), sub-state 1 ($00:9ED3) the fly-in and menu; at the menu (fly-in state 5) Start takes the cursor's line: SET UP opens the
    /// set-up screen (mode $0A), START a game (the stage $0E08, $0E00 = $20, mode 3); $400 steps without a press start the demo (mode $0D).
    /// Without the title's tables (a pack without them) Start begins a game at once.</summary>
    private void StepTitle(Pad pressed)
    {
        if (_title == null)
        {
            if ((pressed & Pad.Start) != 0) NewGame();
            return;
        }
        if (Sub == 0)
        {
            _title.Reset();
            Brightness = FadeTop;                                             // $00:9D93
            _title.Step(pressed, StepCount, _rng);
            Take(_title.Sounds);
            Sound.Push(0x76);                                                 // $00:9EC9: the title's music
            Sub++;
            SyncTitle();
            return;
        }
        if (_title.FlyIn == 5 && (pressed & Pad.Start) != 0)
        {
            _title.Chosen();                                                  // $00:B9AB
            if (_title.Cursor == 1) { SetMode(FlowMode.Options); return; }
            Sound.Push(0x78);                                                 // $00:9F3D: START
            Sound.Push(0x3F);
            NewGame();
            return;
        }
        _title.Step(pressed, StepCount, _rng);
        Take(_title.Sounds);
        _title.Idle++;
        SyncTitle();
        if (_title.Idle == TitleIdleSteps && _demos != null) { Sound.Reset(); SetMode(FlowMode.DemoSetup); }   // $00:9F04
    }

    // $0E00 is the title's cursor, $0E02 its idle count
    private void SyncTitle()
    {
        if (_title!.FlyIn == 5) Timer = (ushort)_title.Cursor;   // state 4 set it; before, $0E00 is what the screen before left
        Slot = (ushort)_title.Idle;
    }

    /// <summary>Mode $0A ($00:A949): sub-state 0 the screen's set-up ($00:D698, $00:9D93), 1 draws the lines ($00:D788), 2 the input
    /// ($00:D7CE); leaving sets the continues to 7 - 2 x LEVEL ($00:D878) and goes back to the title's set-up.</summary>
    private void StepOptions(Pad pressed)
    {
        switch (Sub)
        {
            case 0: _setup.SetUp(); Brightness = FadeTop; Timer = 0; Slot = 0; Sub++; break;
            case 1: Sub++; break;
            default:
                bool done = _setup.Step(pressed);
                Take(_setup.Sounds);
                (Timer, Slot) = ((ushort)_setup.Cursor, (ushort)_setup.SoundTest);
                Brightness = FadeTop;                                         // the value's drawing sets it ($00:DA09; BRIGHTNESS shows at once)
                if (!done) break;
                Sound.Reset();                                                // $00:A97D
                _credits = (ushort)GameProgress.StartingContinues(Options.Level);
                Progress = NewProgress(Progress.HiScore);
                SetMode(FlowMode.Title);
                break;
        }
    }

    /// <summary>Mode 0 ($00:9E3D): sub-state 0 one step ($0E60, $0E62 cleared); sub-state 1 the logo ($02:FD7B) until it is done or Start
    /// or Select is pressed; then the brightness 0 and mode 2 (the intro story). The sound driver's wait ($0296, sub-state 2) took no step in
    /// the captures (Hypothesis that it never does).</summary>
    private void StepLogo(Pad pressed)
    {
        if (Sub == 0) { _logo.Reset(); Sub++; return; }
        if ((pressed & (Pad.Start | Pad.Select)) == 0)
        {
            _logo.Step(StepCount, pressed);
            Brightness = _logo.Brightness;
            if (!_logo.Done) return;
        }
        Brightness = 0;
        _intro?.Reset();
        SetMode(FlowMode.Intro);
    }

    /// <summary>Mode 2 ($05:8000; docs/flow-findings.md section 9): a new press skips to the title, else one step of the intro story;
    /// sub-state $21 ends it. $0E00, $0E02 and $0E10 are the intro's. Without its tables the flow goes on to the title at once.</summary>
    private void StepIntro(Pad pressed)
    {
        if (_intro == null) { SetMode(FlowMode.Title); return; }
        if (pressed != Pad.None) _intro.Skip();
        else _intro.Step(_clock, _rng);
        if (_intro.SetUpScene == 0) Brightness = FadeTop;                   // $05:83F6: $1E00 = 2 x BRIGHTNESS + 7
        (Sub, Timer, Slot, Fade) = (_intro.Sub, (ushort)_intro.Timer, (ushort)_intro.Fade, (ushort)_intro.Counters.E10);
        if (!_intro.Done) return;
        Brightness = 0;
        SetMode(FlowMode.Title);
    }

    /// <summary>Frames of an intro step (the set-ups decompress, the pilot's the most; $05:904C builds the clouds' map in the last step of
    /// sub-state $19), measured in captures/intro-20261117.</summary>
    private int IntroStepFrames(int sub) => sub switch
    {
        0x00 => 21, 0x05 => 22, 0x09 => 33, 0x0B => 26, 0x13 => 15, 0x17 => 83, 0x1C => 2,
        0x19 => Sub == 0x1A ? 6 : 1,
        _ => 1,
    };

    /// <summary>Mode $0D ($00:A9CB): the next demo ($1E64 + 1, of six; the first after power-on plays stage 1), its recording, the
    /// brightness 0, $0E10 = 4 x the top brightness, then the weapon select's last sub-states (mode 4 from 6, no choice) into its stage.
    /// The demo's progress: a new game's ($00:DB36).</summary>
    private void StepDemoSetup()
    {
        _demoIndex = (_demoIndex + 1) % 6;
        var rec = _demos![(_demoIndex + 5) % 6];
        _demo = new DemoPlayer(rec);
        Progress = new GameProgress(_credits, rec.Stage) { HiScore = Progress.HiScore };
        _carry = null;
        Brightness = 0;
        Fade = (ushort)(FadeTop << 2);
        SetMode(FlowMode.WeaponSelect, 6);
    }

    /// <summary>Mode $0E ($00:AB46): $0E00 = 4 x the top brightness, then one less a step, the brightness $0E00 / 4; when that is 0 the screen and the
    /// work RAM's counters cleared, mode 0 (the logo).</summary>
    private void StepDemoEnd()
    {
        if (Sub == 0) { Timer = (ushort)(FadeTop << 2); Brightness = FadeTop; Sub++; return; }   // $1E00 as play left it
        Timer--;
        Brightness = Timer >> 2;
        if (Brightness != 0) return;                                          // $00:AB75: done when the brightness is 0
        Sound.Reset();                                                        // $00:ABBA
        LeaveDemo();
        StepCount = 0;
        _clock = 0;
        _rng.State = 0;
        Timer = Slot = Fade = 0;
        SetMode(FlowMode.Logo);
    }

    private void LeaveDemo()
    {
        _demo = null;
        Brightness = 0;
        Progress = NewProgress(Progress.HiScore);
    }

    /// <summary>Mode 3 ($00:9F76): a new game's way into the weapon select; a continue enters at sub-state 2.</summary>
    private void StepNewGame()
    {
        switch (Sub)
        {
            case 0: Timer = 0x20; Sub++; break;                               // $00:9F91
            case 1:                                                           // $00:9FA8: $20 steps, then the game's set-up
                Timer = (ushort)((Timer - 1) & 0x7F);
                if (Timer == 0) { Sound.Reset(); Sub++; }                     // $00:9FC2
                break;
            case 2: WeaponSelectMusic(); Sub++; break;                        // $00:A094: music and sounds
            case 3: SetUpWeaponSelect(); Sub++; break;                       // $00:A002: the weapon select's screen
            case 4: Fade = 0; Sub++; break;                                   // $00:A081
            default: SetMode(FlowMode.WeaponSelect, 3); break;               // $00:9FCA
        }
    }

    /// <summary>Mode 4 ($00:9FE1): the weapon select (after a stage clear from sub-state 0, after mode 3 from 3).</summary>
    private void StepWeaponSelect(Pad pressed)
    {
        switch (Sub)
        {
            case 0: SetUpWeaponSelect(); Sub++; break;                       // $00:A002: the screen's set-up
            case 1: Fade = 0; Sub++; break;                                   // $00:A081
            case 2: WeaponSelectMusic(); Sub++; break;                        // $00:A094: music and sounds
            case 3: Sub++; break;                                             // $00:A0B3
            case 4:                                                           // $00:A0B7: fade in ($05:9856), choose ($05:9865)
                if ((Fade >> 2) <= FadeTop) { Brightness = Fade >> 2; Fade++; }
                bool chosen = Choose(pressed);
                Take(_select.Sounds);
                if (chosen) { _loadout = _select.Loadout(_loadout); Timer = 0x90; Sound.Push(0x74); Sub++; }   // $00:A0D4
                break;
            case 5:                                                           // $00:A0DE: $90 steps
                if (--Timer == 0) { Sound.Reset(); Sub++; }                   // $00:A0E7
                break;
            case 6:                                                           // $00:A0F0: the stage's sound set, at once (waits while a load is
                if (StageSound() is { } stage) Sound.Load(stage.List);        // pending, $40 = $FF: one step in the captures)
                Sub++;
                break;
            case 7:                                                           // $00:A109: the stage's two commands ($01:8356, $01:8357)
                if (StageSound() is { } music) { Sound.Push(music.Music); Sound.Push(music.Fourth); }
                Timer = 0x20;
                Sub++;
                break;
            default:                                                          // $00:A12C: $20 steps of fading out ($05:9A57), then mode 5
                if (Timer - 1 == 0) { SetMode(FlowMode.StageSetup); break; }
                Timer--;
                if (_demo == null && (--Fade >> 2) <= FadeTop) Brightness = Fade >> 2;   // $05:9A57, not in the demo ($00:A135)
                break;
        }
    }

    // (M7) a screen's sound commands into the queue, in order
    private void Take(List<int> sounds)
    {
        foreach (int c in sounds) Sound.Push(c);
        sounds.Clear();
    }

    // $00:A094 (mode 3 and 4 sub-state 2): the weapon select's sound set at once, then its music $6D and $55
    private void WeaponSelectMusic()
    {
        Sound.Load(0x80E1);
        Sound.Push(0x6D);
        Sound.Push(0x55);
    }

    // $01:8354 + 4 x $1E62: the stage's sound set and its two commands (null without the pack's sound tables)
    private (int List, int Music, int Fourth)? StageSound() =>
        Progress.StageIndex < SoundTables.Stages.Count ? SoundTables.Stages[Progress.StageIndex] : null;

    // the brightness the weapon select fades in to: $1E5E x 2 + 7 ($05:9A66)
    private int FadeTop => Options.ScreenBrightness;

    // $00:A002 ($05:97A8: $0E00, $0E02 and the cursors to 0, the brightness to 0) and $00:A081 ($05:97CE: STAGE n, the panel)
    private void SetUpWeaponSelect()
    {
        Slot = Timer = 0;
        Brightness = 0;
        _select.SetUp(Progress.StageIndex, InBossRush ? BossRush.OptionsStage : null);
    }

    /// <summary>$05:9865 (<see cref="WeaponSelectScreen"/>): $0E02 the slot, $0E00 its cursor; at the third confirm the brightness goes
    /// straight to the top ($05:9AF3).</summary>
    private bool Choose(Pad pressed)
    {
        bool done = _select.Step(pressed, _clock, _map);
        if (Slot < 3 && _select.Slot == 3) Fade = (ushort)(FadeTop << 2);
        Slot = (ushort)_select.Slot;
        Timer = (ushort)_select.Cursor;
        return done;
    }

    /// <summary>Steps the continue screen waits for the sound driver ($40) in sub-state 1 (the game-over music): 26 in both captures.
    /// The original waits on the driver, the port counts (Hypothesis that it never takes longer).</summary>
    public const int ContinueMusicSteps = 26;

    /// <summary>Steps sub-states 5 and 6 wait for the interrupt's video-memory queue ($DB) to empty: 15 and 4 in both captures (the
    /// queue's size per step is fixed, so the count is; Hypothesis).</summary>
    public const int ContinueUploadSteps = 15, ContinueTextSteps = 4;

    /// <summary>Mode 7 ($00:A375; docs/enemy-findings.md section 14): the game over's fade, the continue screen and its countdown.</summary>
    private void StepContinue(Pad pressed)
    {
        switch (Sub)
        {
            case 0: _wait = 0; Sound.LoadDeferred(0x817A); Sub++; break;      // $00:A39E: the game over's sound set, by the idle loop
            case 1:                                                           // $00:A6D3: waits for the upload ($40), then $5D unless
                if (++_wait != ContinueMusicSteps) break;                     // this is the last continue ($1E60 = 1)
                if (Progress.Continues != 1) Sound.Push(0x5D);
                Sub++;
                break;
            case 2:                                                           // $00:A3B4
                Timer = 0x100;
                _continue.FadeFactor = 0x100;                                 // the colours as they are until the fade's first step
                _continue.Hide();                                             // an earlier countdown's ring and sparks gone
                Progress.TakeContinue();                                      // $00:A470
                Sub++;
                break;
            case 3:                                                           // $00:A476: fade out, 4 a step
                Timer -= 4;
                if (Timer == 0) Sub++;
                else _continue.FadeFactor = Timer & 0xFF;                   // the stage's colours towards white ($00:D2FF)
                break;
            case 4:                                                           // the scores and CREDIT n
                _continue.SetUp(Progress.Continues, Progress.Score, Progress.HiScore);
                _wait = 0; Sub++; break;                                  // $00:A4B3: the screen's set-up
            case 5: if (++_wait == ContinueUploadSteps) { _wait = 0; Sub++; } break;   // $00:A6B1
            case 6: if (++_wait == ContinueTextSteps) Sub++; break;          // $00:A5FB
            case 7:                                                           // $00:A6EF: fade in, then the countdown
                Timer += 4;
                if (Timer != 0x100) { _continue.FadeFactor = Timer & 0xFF; break; }   // from white to the screen's colours
                if (Progress.Continues != 0) Timer = 0x0A08;                  // 9 to 0 ($0A08 / 4 = 642 steps)
                else Timer = Slot = 0x300;                                    // GAME OVER (192 steps)
                Sub++;
                break;
            default: StepCountdown(pressed); break;
        }
    }

    // $00:A73E: the ring's colour step, a random draw (the ring's sparks), the countdown; at 0 the game starts over ($00:A824),
    // Start continues while continues are left ($00:A7D5 -> $00:DB44, mode 3 sub-state 2)
    private void StepCountdown(Pad pressed)
    {
        Slot = (ushort)(Slot + 1 >= 0x4D ? 0 : Slot + 1);
        _continue.StepSparks(Progress.Continues != 0, Slot);
        _continue.Spark(_rng.Next());
        Timer -= 4;
        if (Timer == 0) { StartOver(); return; }
        if (Progress.Continues == 0) return;
        if ((Timer & 0xFF) == 0) { Sound.Push(0x16); _continue.Digit((Timer >> 8) - 1); }   // $00:A7AB: every 64 steps, 9 down to 0
        if ((pressed & Pad.Start) == 0) return;
        Sound.Push(0x3F);                                                     // $00:A7E2
        _continue.TakeCredit();
        Progress.Continue();
        _carry = null;
        SetMode(FlowMode.NewGame, 2);
    }

    /// <summary>$00:A824: the continues back to the level's, the work RAM cleared ($36, $D6, $56 to 0), mode 0: the Konami logo.
    /// The hi score stays (Hypothesis: the RAM clear's range is not read).</summary>
    private void StartOver()
    {
        Progress = NewProgress(Progress.HiScore);
        _carry = null;
        StepCount = 0;
        _clock = 0;
        _rng.State = 0;
        Timer = Slot = Fade = 0;
        SetMode(FlowMode.Logo);
    }

    // mode $0B ($00:A987): the next stage, then the weapon select (mode 4 from sub-state 0), or the ending after stage 6
    private void StepStageClear()
    {
        Progress.NextStage();
        _wait = 0;
        bool ending = Progress.StageIndex == StageCount;
        if (ending) _ending?.Start(_difficulty, FadeTop);
        if (!ending && InBossRush)
        {
            // New mode's boss rush: no weapon select between the bosses; the select's last sub-states (the stage's sound set and
            // music, the fade-out's $20 steps) on a dark screen, as the demos enter a stage, with the weapons carried on
            Brightness = 0;
            Fade = 0;
            SetMode(FlowMode.WeaponSelect, 6);
            return;
        }
        SetMode(ending ? FlowMode.Ending : FlowMode.WeaponSelect);
    }

    /// <summary>The stages of a loop.</summary>
    public const int StageCount = 6;

    /// <summary>Steps the ending's stand-in holds when the pack has no ending.</summary>
    public const int EndingStandInSteps = 120;

    /// <summary>Mode $0C ($04:9589; docs/flow-findings.md section 10): one step of the ending; when it hands over, the next loop.</summary>
    private void StepEnding()
    {
        if (_ending == null)
        {
            if (++_wait < EndingStandInSteps) return;
            _wait = 0;
            NextLoop();
            return;
        }
        _ending.Step(_clock, _rng);
        if (_ending.SetUpScene == 0) Brightness = 0;                       // $04:9CD6
        if (_ending.Brightness is { } b) Brightness = b;                   // $04:9D02: 2 x BRIGHTNESS + 7
        (Sub, Timer, Slot, Fade) = (_ending.Sub, (ushort)_ending.Timer, (ushort)_ending.Fade, (ushort)_ending.View(0).CentreX);   // $0E00, $0E02, $0E10
        if (_ending.Done) NextLoop();
    }

    /// <summary>$04:9A4A: $0320-$0371 cleared (the weapons: the next loop's are chosen anew), LEVEL ($1E5A) one up unless that makes 3, the
    /// level the game plays ($1E3A) LEVEL + 1 (so 3, "beyond hard", after a hard loop), stage 1, mode 4 from sub-state 0. The score, hi
    /// score, lives and continues stay.</summary>
    private void NextLoop()
    {
        int raised = Options.Level + 1;
        if (raised != 3) Options.Level = raised;
        _difficulty = raised;
        _carry = null;
        _loadout = new ushort[WeaponSlots.Stage1Loadout.Count];
        Progress.NextLoop();
        Sound.Reset();                                                        // $04:9A71
        SetMode(FlowMode.WeaponSelect);
    }

    /// <summary>Frames of an ending step (the set-ups decompress; $00:809A uploads to the sound driver at the end of sub-state 7; the hand-over
    /// reloads play's graphics), measured in captures/ending-20261117.</summary>
    private int EndingStepFrames(int sub) => sub switch
    {
        0x00 => 112, 0x05 => 17, 0x08 => 11, 0x0C => 51,
        0x07 => Sub == 0x08 ? 28 : 1,
        0x11 or 0x13 or 0x15 => Mode == FlowMode.WeaponSelect ? 22 : 1,
        _ => 1,
    };
}
