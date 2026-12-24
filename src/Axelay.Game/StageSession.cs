using Axelay.Assets.Pack;
using Axelay.Core.Objects;
using Axelay.Core.Player;
using Axelay.Core.Flow;
using Axelay.Core.Stage;
using Axelay.Core.Sound;

namespace Axelay.Game;

/// <summary>
/// The game being played: the game flow (Core <see cref="GameFlow"/>: the screens between the stages, M6 step 3) and the pack's data
/// for the current stage. The bridge between Axelay.Assets (files) and Axelay.Core (plain data): Core never sees the pack; the flow
/// asks this class for each stage's run (<see cref="MakeRun"/>).
/// </summary>
public sealed class StageSession
{
    /// <summary>The stages in play order (those the pack has).</summary>
    public static readonly string[] StageNames = ["stage1", "stage2", "stage3", "stage4", "stage5", "stage6"];

    public Pack Pack { get; }
    public string Name => _current.Name;
    public StageFile Stage => _current.Stage;

    /// <summary>A top-view stage's scroll.json (null for a side-view stage: <see cref="SideScroll"/>).</summary>
    public ScrollFile? ScrollData => _current.Scroll;

    /// <summary>A side-view stage's scroll.json (null for a top-view stage).</summary>
    public SideScrollFile? SideScroll => _current.Side;

    public bool SideView => _current.Side != null;
    public StageGrid[] Layers => _current.Layers;
    /// <summary>The current (or last) stage run; check <see cref="HasRun"/> before the first stage's set-up.</summary>
    public StageRun Run => _flow.Run!;
    public bool HasRun => _flow.Run != null;
    public StageScroll Scroll => Run.Scroll;
    public ScriptReader Script => Run.Script;

    /// <summary>The flow's step count ($36).</summary>
    public long Steps => _flow.StepCount;

    /// <summary>The game flow (modes, screens, the runs).</summary>
    public GameFlow Flow => _flow;

    /// <summary>Whether the picture is the stage's: in play, the game over's fade (mode 7 sub-states 0-3) and the stage-clear step. The
    /// other screens are drawn as stand-ins (black) until M6 step 4.</summary>
    public bool ShowsStage => HasRun && (_flow.InPlay || _flow.Mode == FlowMode.Continue && _flow.Sub <= 3 || _flow.Mode == FlowMode.StageClear
        || _flow.Mode == FlowMode.DemoEnd);

    /// <summary>The data a new StageRun is built from (also used by the picture checks).</summary>
    public ScrollSetup Setup => _current.Setup;
    public IReadOnlyList<ScriptRecord> ScriptRecords => _current.Records;
    public MotionTables Tables => _tables;
    public SpriteDefinitions SpriteDefinitions => _sprites;

    /// <summary>The HUD's layout from the pack (hud.json), or null for a pack without one.</summary>
    public HudLayout? HudLayout { get; }

    /// <summary>Changes whenever another stage's run starts (the host then switches the renderer).</summary>
    public int StageVersion { get; private set; }

    private readonly MotionTables _tables;
    private readonly SpriteDefinitions _sprites;
    private readonly Axelay.Core.Enemies.EnemyData? _enemies;
    private readonly Dictionary<string, StageData> _stages = [];
    private readonly string _firstStage;
    private StageData _current;

    /// <summary>One stage's data from the pack.</summary>
    private sealed class StageData
    {
        public required string Name { get; init; }
        public required StageFile Stage { get; init; }
        public ScrollFile? Scroll { get; init; }
        public SideScrollFile? Side { get; init; }
        public required StageGrid[] Layers { get; init; }
        public required ScrollSetup Setup { get; init; }
        public required List<ScriptRecord> Records { get; init; }
        public byte[]? Ground { get; init; }
        public Dictionary<int, (int FirstTile, byte[] Tiles)>? GroundLoads { get; init; }
    }

    /// <param name="name">The stage a new game starts at (F5 and a new game come back to it).</param>
    /// <param name="skipToBoss">A new game runs ahead to the stage's boss (<see cref="SkipToBoss"/>).</param>
    /// <param name="lives">Practice aid (host option --lives): the lives a new game and a continue start with, or null for the
    /// original's 3.</param>
    /// <param name="holdLives">Practice aid (--lives inf): the lives never run out (<see cref="HoldLives"/>).</param>
    /// <param name="powerOn">Start as the console does, at the Konami logo (else a new game at once: the weapon select).</param>
    public StageSession(Pack pack, string name, bool skipToBoss = false, int? lives = null, bool holdLives = false, bool powerOn = false, int skipSteps = 0)
    {
        Pack = pack;
        SkipToBoss = skipToBoss;
        SkipSteps = skipSteps;
        StartLives = lives;
        HoldLives = holdLives;
        if (pack.Hud() is { } hud)
            HudLayout = new HudLayout(hud.Blank, [.. hud.Fixed.Select(e => (e.Row, e.Column, e.Entry))],
                new Axelay.Core.Stage.HudNumber(hud.Score.Row, hud.Score.Column, hud.Score.Digits, hud.Score.DigitBase),
                new Axelay.Core.Stage.HudNumber(hud.HiScore.Row, hud.HiScore.Column, hud.HiScore.Digits, hud.HiScore.DigitBase),
                (hud.Lives.Row, hud.Lives.Column, hud.Lives.Entry, hud.Lives.Max), (hud.Icons.Row, hud.Icons.Column, hud.Icons.Width),
                [.. hud.Icons.ById.Select(states => (IReadOnlyList<IReadOnlyList<int>>)[.. states.Select(e => (IReadOnlyList<int>)e)])])
            {
                PushStartText = pack.Texts()?.Tables.FirstOrDefault(t => t.Name == "demoPushStart")?.Entries?[0] ?? [],
            };
        var t = pack.Tables() ?? throw new InvalidDataException("The pack has no tables.json (regenerate it with the M3 converter).");
        _tables = new MotionTables(t.SineE129, t.SineE329, t.SineE529, t.Perspective) { WindLaser = t.WindLaser is { } windLaser ? System.Convert.FromHexString(windLaser) : null };
        _sprites = Sprites(pack);
        _enemies = Enemies();
        _firstStage = name;
        _current = Data(name);
        _flow = new GameFlow(MakeRun, WeaponSelectData.Tables(pack.WeaponSelection()), ContinueData.Tables(pack.ContinueCountdown()), new FlowSettings(StartStage: Math.Max(0, Array.IndexOf(StageNames, name))),
            title: FlowData.Title(pack), demos: FlowData.Demos(pack), logoPalette: FlowData.LogoPalette(pack), logoLoads: FlowData.LogoLoads(pack),
            intro: IntroData.Tables(pack), ending: EndingData.Tables(pack, _tables), sound: SoundTablesOf(pack));
        if (!powerOn) Restart();   // power-on: the flow starts at the Konami logo
    }

    private StageData Data(string name)
    {
        if (_stages.TryGetValue(name, out var known)) return known;
        var stage = Pack.Stage(name);
        var side = Pack.SideScroll(name, stage);
        var scroll = side == null ? Pack.Scroll(name, stage) ?? throw new InvalidDataException($"Stage {name} has no scroll data (scroll.json).") : null;
        ScrollSetup setup = side != null
            ? new(side.Layers[0].StartSpeed, side.Layers[0].SpeedAfterTrigger, side.Layers[1].SpeedAfterTrigger, side.TriggerDistance,
                side.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), side.Brightness, side.FadeStepsPerLevel, SideView: true,
                TriggerOnBg1: side.CameraStart != null, FetchShift: side.FetchShift, Bg2StopDistance: side.Bg2StopDistance,
                Stage6: side.Phases is { } ph ? new Stage6Phases(ph.BaseStart, ph.BaseBg1Speed, ph.BaseBg2Speed, ph.BaseTrigger, ph.BaseBg2SpeedAfter, ph.MainOffSpeed, ph.MainOnSpeed, ph.Bg2StopPosition, ph.Bg2Creep) : null)
            : new(scroll!.Layers[0].StartSpeed, scroll.Layers[0].SpeedAfterTrigger, scroll.Layers[1].SpeedAfterTrigger, scroll.TriggerDistance,
                scroll.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), scroll.Brightness, scroll.FadeStepsPerLevel,
                Bg2StartSpeed: scroll.Layers[1].StartSpeed, TriggerOnBg1: scroll.TriggerLayer == "bg1",
                HorizontalRange: scroll.HorizontalRange, HorizontalBase: scroll.HorizontalBase);
        var ground = Pack.Ground(name, stage);
        return _stages[name] = new StageData
        {
            Name = name,
            Stage = stage,
            Scroll = scroll,
            Side = side,
            Layers = stage.Layers.Select(l => Pack.Layer(name, l)).ToArray(),
            Setup = setup,
            Records = Pack.ReadJson<ScriptFile>($"stages/{name}/{stage.Script}").Records
                .Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList(),
            Ground = ground?.Tiles.Select(b => (byte)b).ToArray(),
            GroundLoads = ground?.Loads?.ToDictionary(l => l.Argument, l => (l.FirstTile, l.Tiles.Select(b => (byte)b).ToArray())),
        };
    }

    /// <summary>The pack's sprite definitions as the Core draws them (piece offsets and attribute word).</summary>
    public static SpriteDefinitions Sprites(Pack pack) => new(pack.ReadJson<FramesFile>("frames.json").Definitions.ToDictionary(
        d => SpriteDefinitions.Key(d.Address),
        d => (IReadOnlyList<SpritePiece>)d.Pieces.Select(p => new SpritePiece((sbyte)p.Dy, (sbyte)p.Dx, (ushort)(p.Tile & 0xFF |
            ((p.FlipY ? 0x80 : 0) | (p.FlipX ? 0x40 : 0) | p.Priority << 4 | p.Palette << 1 | p.Tile >> 8) << 8))).ToList()));

    /// <summary>The pack's enemy tables (enemies.json) as the Core takes them, or null without them (then the stage runs
    /// without enemies).</summary>
    public Axelay.Core.Enemies.EnemyData? Enemies()
    {
        var e = Pack.Enemies();
        if (e == null) return null;
        return new(e.Kinds.Select(k => new Axelay.Core.Enemies.EnemyKind(k.HalfWidth, k.HalfHeight, k.HitPoints, k.Placement)).ToList(),
            e.FirstType, e.Deaths.Select(d => new Axelay.Core.Enemies.EnemyDeath(d.Score, d.Sound, d.Explosion)).ToList(), e.DeathSounds,
            e.Angles, e.Tables?.ToDictionary(t => t.Key, t => (IReadOnlyList<int>)t.Value.Values));
    }

    /// <summary>The game across runs (continues, score and lives a run starts with; Core <see cref="GameProgress"/>).</summary>
    public GameProgress Progress => _flow.Progress;

    private readonly GameFlow _flow;

    /// <summary>A new game (F5 too): Start on the title's START, then the weapon select (mode 3) into the first stage; with
    /// <see cref="SkipToBoss"/> the first stage's run at once, run ahead to its boss. The hi score stays.</summary>
    public void Restart()
    {
        if (SkipToBoss || SkipSteps > 0)
        {
            _flow.StartAtPlay(Array.IndexOf(StageNames, _firstStage));
            if (SkipToBoss) RunToBoss();
            else RunAhead(SkipSteps);
        }
        else _flow.NewGame();
    }

    /// <summary>Practice aid (host option --lives n): the lives a new game and a continue start with (null: the original's 3,
    /// <see cref="GameProgress"/>). A stage clear carries the lives on as in the original. Not the original's.</summary>
    public int? StartLives { get; }

    /// <summary>Practice aid (host option --lives inf): after each step the lives are put back to <see cref="HeldLives"/> when a
    /// death took one, and the HUD redrawn, so the game never ends. The logic is untouched otherwise (the replays hold the
    /// lives the same way, at 3). Not the original's.</summary>
    public bool HoldLives { get; }

    /// <summary>The lives <see cref="HoldLives"/> keeps: 3, as a new game and the captures (log-stage.lua), because the rank
    /// counts 8 per life (<see cref="Axelay.Core.Stage.Rank"/>): more lives make the enemies tougher than in normal play.</summary>
    public const ushort HeldLives = 3;

    private ushort FirstLives => HoldLives ? HeldLives : (ushort)(StartLives ?? 3);

    /// <summary>For rechecking a boss (host option --boss): a new game runs ahead without buttons, lives held at 3, until the
    /// stage's boss is in the enemy pools (stage 2: type $71, stage 3: type $41, stage 4: type $7E), then starts from there with 3 lives. A practice aid, not the original's.</summary>
    public bool SkipToBoss { get; }

    /// <summary>Steps the run-ahead gives up after (stage 2's boss comes after about 14,700).</summary>
    public const int BossSearchSteps = 30000;

    /// <summary>Practice aid (host option --skip n): a new game runs ahead n steps without buttons, lives held at 3, then plays from there.</summary>
    public int SkipSteps { get; }

    private void RunAhead(int steps)
    {
        for (int i = 0; i < steps && _flow.InPlay; i++)
        {
            Run.Ship.Lives = 3;
            Step();
        }
        Run.Ship.Lives = FirstLives;
        Run.Ship.DrawLives();
    }

    private void RunToBoss()
    {
        int boss = Name switch { "stage2" => Axelay.Core.Enemies.Stage2Boss.Type, "stage3" => Axelay.Core.Enemies.Stage3Boss.Type, "stage4" => Axelay.Core.Enemies.Stage4Boss.Type, "stage5" => Axelay.Core.Enemies.Stage5Boss.Type, "stage6" => Axelay.Core.Enemies.Stage6Types.Boss, _ => -1 };
        bool Found() => Run.Enemies.PoolA.Slots.Concat(Run.Enemies.PoolB.Slots).Any(r => !r.IsFree && r.Kind == boss);
        for (int i = 0; i < BossSearchSteps && boss >= 0 && !Found() && _flow.InPlay; i++)
        {
            Run.Ship.Lives = 3;
            Step();
        }
        Run.Ship.Lives = FirstLives;
        Run.Ship.DrawLives();
    }

    /// <summary>
    /// The stage's run at its set-up step (mode 5 sub-state 0), as the flow asks for it: from the stage's setup as the replays start
    /// stage 2 from its capture (ShipReplay.NewSideViewRun), with the flow's clock and random state and the game's progress
    /// (<see cref="GameProgress"/>: score, hi score, extend threshold, lives). After a stage clear also what the stage before leaves
    /// (<see cref="StageCarry"/>): the loadout (lost slots restored: `&amp; $7F`; the weapon select's choice is M6 step 4's), the pad word and
    /// auto-fire counter, the enemies' tile cycle and the ship's record fields a spawn keeps. Objects, effects and the object offsets
    /// start empty: Hypothesis (the stage 2 capture holds leftovers of stage 1 at its setup step; whether the weapon select clears
    /// them is step 4's). After a new game or a continue: the default loadout.
    /// </summary>
    private StageRun MakeRun(StageStart start)
    {
        var name = start.StageIndex < StageNames.Length && Pack.StageExists(StageNames[start.StageIndex]) ? StageNames[start.StageIndex] : _firstStage;
        _current = Data(name);
        var carry = start.Carry;
        var run = new StageRun(Setup, ScriptRecords, _tables, _sprites, start.Map, start.RapidFire, loadout: start.Loadout, clock: start.Clock, random: start.Random,
            enemies: _enemies, difficulty: start.Difficulty, paletteRequest: SetupRequest, water: NewWater(), lava: NewLava(), stage6: NewStage6(),
            beforeSpawn: carry == null ? null : s => s.LoadLeftovers(carry.ShipAnim, carry.ExplosionStep, carry.ExplosionRound, carry.RecoilTimer));
        SetUpSideways(run);
        SetGround(run);
        if (carry != null)
        {
            run.Input.Carry(carry.PadWord, carry.PadHeld, carry.AutoFireCounter);
            run.EnemyTileFrame = carry.EnemyTileFrame;
        }
        start.Progress.Start(run);
        if (carry == null && !start.Demo && (HoldLives || StartLives != null))   // not in a demo: its recording needs the original's lives (the rank counts them)
            { run.Ship.Lives = FirstLives; run.Ship.DrawLives(); }
        _sideHistory.Clear();
        StageVersion++;
        return run;
    }

    /// <summary>The picture checks (--shot-stage2..6): the stage's run from its set-up step with what the capture's stage before
    /// left (<see cref="MakeRun"/>), in play.</summary>
    public void StartStage(string name, StageCarry carry) => _flow.StartAtPlay(Array.IndexOf(StageNames, name), carry);

    // the palette request the setup leaves ($D2): stage 3 asks for 9 (stage3-findings.md section 9), stage 4 for 6 ($00:E812); the other stages StageRun's default
    private int? SetupRequest => Name == "stage3" ? 9 : Name == "stage4" ? 6 : Name == "stage5" ? 10 : null;

    // stage 4's camera and water (its scroll.json has the camera's start)
    private Stage4Water? NewWater() => SideScroll is { CameraStart: { } camera } side ? new Stage4Water(camera, Pack.Tables()!.SineE129, side.WaterColours!) : null;

    // stage 5's lava wave and colour rings (its scroll.json has the start values; docs/stage5-findings.md section 9)
    private Stage5Lava? NewLava() => ScrollData?.Lava is { } l
        ? new Stage5Lava(Pack.Tables()!.SineE129, l.Pulse, l.Forward, l.Reverse, l.FlatLines, l.StartPhase, l.StartPulseClock, l.StartLavaClock) : null;

    // stage 6's camera, star rows and colours (docs/stage6-findings.md sections 11-12): the setup leaves the camera, $0600, $0602, $D2 and the
    // scenery offsets at 0 (the capture's setup step 98,105), the StageRun defaults
    private Stage6Picture? NewStage6() => Name == "stage6" && _enemies != null
        ? new Stage6Picture(new Stage6Colours(_enemies.Table("colours6lo"), _enemies.Table("colours6hi"))) : null;

    // stage 3's setup leaves the sideways accumulator at $008000 (128 px; stage3-findings.md section 9)
    private void SetUpSideways(StageRun run)
    {
        if (run.HScroll.Range != 0) run.HScroll.Load(0x8000);
    }

    /// <summary>Gives a run the stage's ground (BG1 map and ground table), when the pack has one: the top view's map rows and
    /// tile loads, or the side view's map columns (BG1's RAM tilemap).</summary>
    public void SetGround(StageRun run)
    {
        if (run.Water != null) run.Offsets.Alternate = 8;   // $BA's phase is not in the captures: the one that fits (stage4-findings.md section 10)
        if (run.Six != null) run.Offsets.Alternate = 8;   // the phase the turret $1B fits (stage6-findings.md section 14)
        var ground = _current.Ground;
        if (ground == null) return;
        var bg1 = Layers[0];
        if (SideView && run.Six != null)   // stage 6: 16 metatile rows, and BG2's map for the hulls' ground
        {
            var bg2 = Layers[1];
            run.SetSideViewGround((x, y) => (ushort)bg1.EntryAt(x, y), bg1.WidthInTiles, ground, 16, _current.GroundLoads,
                bg2MapEntry: HullGround.Bg2Map(bg2.EntryAt, (x, y) => bg2.MetatileEntry(0, x, y)), bg2WidthInTiles: bg2.WidthInTiles + HullGround.Bg2LayerOffsetInTiles);
            run.SetBaseGround((x, y) => x >= 480 ? (ushort)Layers[2].EntryAt(x - 480, y) : (ushort)0, 480 + Layers[2].WidthInTiles,   // the base part's BG1 (column 0 = stage column 120)
                (x, y) => x >= 480 ? (ushort)Layers[3].EntryAt(BaseBg2Column(x - 480, Layers[3].WidthInTiles), y) : (ushort)0, 1 << 14);   // and BG2 (the picture only)
        }
        else if (SideView) run.SetSideViewGround((x, y) => (ushort)bg1.EntryAt(x, y), bg1.WidthInTiles, ground, run.Water != null ? 16 : 8, run.Water != null ? _current.GroundLoads : null);
        else run.SetGround((c, r) => (ushort)bg1.EntryAt(c, r), Stage.Layers[0].FirstRowRead, bg1.HeightInTiles, ground, _current.GroundLoads);
    }

    /// <summary>Stage 6's base BG2 past its 24 stored metatile columns: the fetch reads on into the data after them ($7E:9500 + 3 pages), which the video memory
    /// dumps 113,400 and 136,200 show as the wall pattern going on (metatiles 24-26 as 14-16). Hypothesis: metatiles 14-19 repeat.</summary>
    public static int BaseBg2Column(int tileColumn, int widthInTiles) =>
        tileColumn < widthInTiles ? tileColumn : 56 + (tileColumn - widthInTiles) % 24;

    private readonly List<SoundEvent> _soundEvents = [];
    private int _soundSteps;
    private SoundEvent? _lastSoundLoad;

    /// <summary>The sound requests of the steps run since the last call (M7 step 4), for the host's sound: one step's as they came;
    /// after several (the run-ahead of --boss, steps made before the window opened) only the last set load, so the stage's set is
    /// there without thousands of stale commands (a practice aid's simplification).</summary>
    public IReadOnlyList<SoundEvent> TakeSoundEvents()
    {
        IReadOnlyList<SoundEvent> taken = _soundSteps <= 1 ? [.. _soundEvents] : _lastSoundLoad is { } load ? [load] : [];
        _soundEvents.Clear();
        _soundSteps = 0;
        _lastSoundLoad = null;
        return taken;
    }

    /// <summary>The pack's sound tables as the Core reads them (sound.json; none without it: then no stage or script loads are made).</summary>
    public static SoundTables SoundTablesOf(Pack pack)
    {
        if (pack.Sound() is not { } bank) return SoundTables.None;
        var s = bank.File;
        static int List(string set) => System.Convert.ToInt32(set[^4..], 16);   // "$01:801B"
        return new SoundTables([.. s.Stages.OrderBy(t => t.Index).Select(t => (List(t.Set), t.Music, t.Fourth))],
            s.Script.ToDictionary(t => t.Argument, t => List(t.Set)), [.. s.Songs.Select(t => (t.Id, t.Music, List(t.Set)))]);
    }

    /// <summary>One logic step of the original (60.0988 per second) with the pad as read for it: the game flow's
    /// (<see cref="GameFlow"/>: the screens between the stages, the stage's run in play). Practice aid: <see cref="HoldLives"/>.</summary>
    public void Step(Pad pad = Pad.None)
    {
        bool played = _flow.InPlay;
        _flow.Step(pad);
        _soundSteps++;
        foreach (var e in _flow.Sound.Events)
        {
            _soundEvents.Add(e);
            if (e.Kind is SoundEventKind.Load or SoundEventKind.LoadDeferred) _lastSoundLoad = e;
        }
        if (!played) return;
        if (HoldLives && Run.Ship.Lives < HeldLives && Run.Mode != StageMode.GameOver) { Run.Ship.Lives = HeldLives; Run.Ship.DrawLives(); }
        if (SideView) KeepSideFrame();
    }

    // the side view's frame views of the last steps, newest last (View: the picture shows older steps than the stars)
    private readonly List<(StageFrameView View, SideViewFrame Side)> _sideHistory = [];

    private void KeepSideFrame()
    {
        if (Run.SideViewFrame() is not { } frame) return;
        var (bg1, bg2) = Run.ShownHorizontalScrolls;
        _sideHistory.Add((StageFrameView.From(Run, bg1, bg1, bg2, Run.ShownSprites, Run.StreamedShipFrame, Run.ShownGlowColour, Run.EnemyTileFrame), frame));
        if (_sideHistory.Count > Math.Max(Math.Max(LayerLag, ViewLag), MaxPictureLag) + 1) _sideHistory.RemoveAt(0);
    }

    /// <summary>Steps between the side view's step and the picture (M5 steps 3, 8d and 9d; docs/stage2-findings.md sections 9, 15
    /// and 17): the stars are the newest step's (the table is read live), the mode-7 registers one step older, the layer scrolls two;
    /// the sprites, colours and HUD come with the view two steps older (its <see cref="StageRun.ShownSprites"/> are the step before
    /// that: three steps; better than two on 9 of 13 screenshots, the rest decided by the shots' flicker phase; Hypothesis).</summary>
    public const int SideLayerLag = 2, SideMode7Lag = 1, SideViewLag = 2;

    /// <summary>Stage 4: the layers and the view three steps older (docs/stage4-findings.md section 14: the best fit over the screenshots; Hypothesis, Mesen's screenshot moment varies by a step).</summary>
    public const int FloodedLag = 3;

    private int LayerLag => Run.Water != null ? FloodedLag : SideLayerLag;
    private int ViewLag => Run.Water != null ? FloodedLag : SideViewLag;

    /// <summary>What the next picture shows. BG1 uses one horizontal scroll for all lines: above the split line (36) the
    /// original keeps the previous frame's value (M2 probe frames), a difference of at most a pixel there, where the plain sky is.
    /// In the side view <see cref="StageFrameView.Side"/> holds the layers (<see cref="SideLayerLag"/>).</summary>
    /// <summary>The side view's picture <paramref name="lag"/> steps back for both the layers and the view (the stage 6 picture check: the original shows a
    /// step about 4 frames after it ran, and in the last boss phase it runs one step a frame instead of every other frame).</summary>
    public StageFrameView ViewSteps(int lag)
    {
        if (_sideHistory.Count == 0) KeepSideFrame();
        var (view, side) = _sideHistory[Math.Max(0, _sideHistory.Count - 1 - Math.Min(lag, MaxPictureLag))];
        return view with { Side = WithNewestStars(side) };
    }

    // the stars are the newest step's (HDMA reads their table live), stage 2's and stage 6's
    private SideViewFrame WithNewestStars(SideViewFrame side)
    {
        var newest = _sideHistory[^1].Side;
        return side with { Stars = newest.Stars, Six = side.Six is { } s6 && newest.Six is { } n6 ? s6 with { Stars = n6.Stars } : side.Six };
    }

    /// <summary>The most steps <see cref="ViewSteps"/> looks back.</summary>
    public const int MaxPictureLag = 4;

    /// <summary>What the next picture shows, under New mode's boss-rush fades (<see cref="BossRush.Brightness"/>).</summary>
    public StageFrameView View()
    {
        var view = RawView();
        return _flow.InBossRush && _flow.InPlay && _flow.Rush.Brightness is { } cap ? view with { Brightness = Math.Min(view.Brightness, cap) } : view;
    }

    private StageFrameView RawView()
    {
        if (SideView)
        {
            if (_sideHistory.Count == 0) KeepSideFrame();
            (StageFrameView View, SideViewFrame Side) Back(int lag) => _sideHistory[Math.Max(0, _sideHistory.Count - 1 - lag)];
            return Back(ViewLag).View with
            {
                Side = WithNewestStars(Back(LayerLag).Side) with { Mode7 = Back(SideMode7Lag).Side.Mode7 },
            };
        }
        var (bg1, bg2) = Run.ShownHorizontalScrolls;
        return StageFrameView.From(Run, bg1, bg1, bg2, Run.ShownSprites, Run.StreamedShipFrame, Run.ShownGlowColour, Run.EnemyTileFrame);
    }
}

