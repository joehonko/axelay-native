using Axelay.Core.Enemies;
using Axelay.Core.Objects;
using Axelay.Core.Player;

namespace Axelay.Core.Stage;

/// <summary>The original's game mode during a stage ($7E:0032: 5 = stage start and fly-in $00:A146, 6 = play $00:A2A6) and the
/// two modes a stage ends in, chosen after the play step from $0326 ($00:A33E): 7 = game over and the continue screen
/// ($00:A375, bit 0), $0B = stage clear ($00:A987, bit 1; one step, then the weapon select). The run stops in those: what
/// follows is the game's flow and its screens (M6).</summary>
public enum StageMode
{
    FlyIn = 5,
    Play = 6,
    GameOver = 7,
    StageClear = 0x0B,
    /// <summary>The demo's ship lost a life ($0326 bit 2): the demo's end, mode $0E (M6 step 5).</summary>
    DemoEnd = 0x0E,
}

/// <summary>
/// One stage being played: everything one logic step touches, run in the original's order (docs/ship-findings.md
/// sections 1-2 and 6b). One call of <see cref="Step"/> is one run of the game logic $00:9E06; lag frames (the original's logic
/// taking two video frames) are the host's business, not the Core's.
/// Play step ($00:A2A6): pause check, then the per-step list from $00:A2E4: input word ($02:B8DC), scroll tables, positions,
/// ramps, fade and the centring (<see cref="StageScroll"/>, <see cref="HorizontalScroll"/>), the object offsets ($02:ACFF),
/// [the enemies, $02:C4C8: M4], the ship ($00:BB1A), the weapons ($02:8E6C), the player objects ($02:98E9), the stage script
/// ($02:BE8F), the automatic weapon switch ($02:8F95).
/// </summary>
public sealed class StageRun
{
    /// <summary>Stage 1's setup ($00:DDCC) asks for palette 8 before the script's first request.</summary>
    public const int Stage1PaletteRequest = 8;

    public StageScroll Scroll { get; }
    public ScriptReader Script { get; }
    public PadInput Input { get; }
    public Ship Ship { get; }
    public Weapons Weapons { get; }
    public HorizontalScroll HScroll { get; }
    public Rng Rng { get; }
    public SceneryOffsets Offsets { get; } = new();
    public PlayerObjects Objects { get; }

    /// <summary>The enemies, their bullets and explosions (pools A and B) and the code they share.</summary>
    public EnemySystem Enemies { get; }

    /// <summary>Stage 1's ported enemy types (null without the pack's enemy tables).</summary>
    public Stage1Types? Types { get; }

    /// <summary>Stage 2's ported enemy types (side view; null without the pack's enemy tables).</summary>
    public Stage2Types? Types2 { get; }

    /// <summary>The particle list ($0D00).</summary>
    public EffectList Effects { get; }

    /// <summary>The collision checks after the script ($00:E426, $E2D5, $E3A9, $E62F).</summary>
    public Collisions Collisions { get; }

    public Score Score { get; } = new();
    public Rank Rank { get; } = new();

    /// <summary>The settings the rank reads: stage index ($1E62), rapid fire ($1E38), difficulty ($1E3A).</summary>
    public int StageIndex
    {
        get => _stageIndex;
        set
        {
            _stageIndex = value;
            if (Ground != null) Ground.BlankPastTop = value == 2;
            if (value == 2 && !SideView && Types3 == null && Enemies.Data.Tables != null) Types3 = new Stage3Types(Enemies);   // stage 3 (M5 step 12)
            if (value == 4 && !SideView && Types5 == null && Enemies.Data.Tables != null) Types5 = new Stage5Types(Enemies);   // stage 5 (M5 step 12z)
        }
    }
    private int _stageIndex;

    /// <summary>Stage 3's enemy types, ported type by type (M5 step 12e).</summary>
    public Stage3Types? Types3 { get; private set; }

    /// <summary>Stage 5's enemy types, ported type by type (M5 step 12z).</summary>
    public Stage5Types? Types5 { get; private set; }
    public int RapidFire { get; }
    public int Difficulty { get; }

    /// <summary>The sprites the ship and its objects drew in the last step, in the original's order (enemies come first in M4).</summary>
    public SpriteList Sprites { get; }

    /// <summary>The sprites the picture after this step shows: the previous step's, like the sideways scroll registers (both are
    /// written to the hardware in the interrupt before the next step), while the vertical scroll tables are this step's (rebuilt
    /// live). Measured against Mesen screenshots, docs/ship-findings.md section 7. At most the hardware's 128: the final boss's
    /// steps draw up to about 156, and the buffer shows the first 128 (<c>SpriteListReplayTests</c>; Hypothesis: the rest land past
    /// the 512 bytes the interrupt copies).</summary>
    public IReadOnlyList<OamEntry> ShownSprites { get; private set; } = [];

    /// <summary>The object each of <see cref="ShownSprites"/> belongs to, one per entry in the same order (<see cref="SpriteOwner"/>; M16:
    /// the drawing matches sprites between steps by owner). Not part of the original's state.</summary>
    public IReadOnlyList<SpriteOwner> ShownSpriteOwners { get; private set; } = [];

    /// <summary>The ship frame number whose tiles are in sprite tiles 0-7 and 16-23 with <see cref="ShownSprites"/> ($02:8001:
    /// streamed in the interrupt before a step, with the sprite copy, from the previous step's frame number when the clock is
    /// even and the game is not paused; frame 1 only refreshes tiles 8-15 and 24-31). 0 = none yet.</summary>
    public int StreamedShipFrame { get; private set; }

    /// <summary>The enemies' animated sprite tiles ($62, 0-12): which of the 13 frames is in sprite tiles 192-225 and 240-241 with
    /// <see cref="ShownSprites"/> ($02:8085 in the interrupt before a step: on odd clocks, not paused, ship frame above 1).</summary>
    public int EnemyTileFrame { get; set; }

    public const int EnemyTileFrames = 13;

    /// <summary>The ship's glow colour shown with <see cref="ShownSprites"/> (the palette is copied in the same interrupt); null
    /// before the first write (the pack's colour).</summary>
    public ushort? ShownGlowColour { get; private set; }

    // the palette's glow-entry write count right after the ship's last step ($00:BB19 writes the glow every step)
    private int _glowMark;

    /// <summary>True when a colour list wrote entry 142 after the ship's glow in the last step (stage 4's list 07, stage 6's lists at
    /// a section change): the original's buffer holds the list's colour then, until the ship's next write (M15 step 1b).</summary>
    public bool GlowCovered => Enemies.Palette.GlowEntryWrites != _glowMark && Enemies.Palette.Changed.ContainsKey(PaletteBuffer.GlowEntry);

    /// <summary>The palette entries the stage logic changed (<see cref="PaletteBuffer"/>) as the picture shown with
    /// <see cref="ShownSprites"/> has them.</summary>
    public IReadOnlyDictionary<int, ushort> ShownColours { get; private set; } = new Dictionary<int, ushort>();
    private int _shownPaletteVersion;
    private bool _hudMoved;
    private int _bandLoads;

    private IReadOnlyList<OamEntry> _drawn = [];
    private IReadOnlyList<SpriteOwner> _drawnOwners = [];
    private const int HardwareSprites = 128;
    private int _spawns;

    /// <summary>Sprites the ship and the player objects drew this step (the enemies' follow; their frames come in M4 step 5).</summary>
    public int PlayerSpriteCount { get; private set; }

    /// <summary>Where the ship's sprites start this step (the bullets' come first).</summary>
    public int ShipSpriteStart { get; private set; }


    /// <summary>The stage section mode ($0600): set by enemy code (M4); stage 1 starts at 0. Only the object offsets read it so far.</summary>
    public int SectionMode { get; set; }

    /// <summary>Where the enemy loop ($02:C4C8, M4) runs: before the ship. Replays use it as a stand-in for the enemies' effects.</summary>
    public Action? AfterEnemies { get; set; }

    /// <summary>After the pool-B enemy loop, before the script. Replays take over what enemy code not ported yet wrote into the stage's own words (stage 6's scroll).</summary>
    public Action? AfterEnemyLoop { get; set; }

    /// <summary>Just before the player-object loop. Replays use it as a stand-in for effects of code not ported yet.</summary>
    public Action? BeforePlayerObjects { get; set; }

    /// <summary>Just before the collision checks (after the enemies and the script). Replays take over records made by code not
    /// ported yet here.</summary>
    public Action? BeforeCollisions { get; set; }

    /// <summary>The game mode after the last step ($32).</summary>
    public StageMode Mode => _ended ?? (Scroll.Phase == ScrollPhase.Play ? StageMode.Play : StageMode.FlyIn);

    private StageMode? _ended;

    /// <summary>Paused by Start ($4E bit 0).</summary>
    public bool Paused { get; private set; }

    /// <summary>The sound commands the pause pushes ($00:A2C4 on pause, $00:A2D2 on unpause; M9 step 7).</summary>
    public const int PauseSound = 0x70, UnpauseSound = 0x71;

    /// <summary>The sound requests (M7): the run pushes its step's commands here in the original's order. The game flow hands
    /// the run its own queue and starts each step itself (<see cref="OwnsSoundStep"/> false).</summary>
    public Axelay.Core.Sound.SoundQueue Sound { get; set; } = new();

    /// <summary>Whether <see cref="Step"/> starts the queue's step (a run without a flow: the stage replays).</summary>
    public bool OwnsSoundStep { get; set; } = true;

    /// <summary>Logic steps run ($36 counts them, from wherever the game had it).</summary>
    public long Steps { get; private set; }

    /// <summary>The game clock ($D6): +1 per step, held while paused. Things that act every n steps read it.</summary>
    public ushort Clock { get; private set; }

    /// <summary>The demo's fly-in end ($00:A1FE): the clock set again from the recording.</summary>
    public void SetClock(ushort clock) => Clock = clock;

    private Pad _lastPad;

    public StageRun(ScrollSetup scroll, IReadOnlyList<ScriptRecord> script, MotionTables tables, SpriteDefinitions sprites,
        ButtonMap? map = null, int rapidFire = 2, IReadOnlyList<ushort>? loadout = null, ushort lives = 3, ushort clock = 0,
        ushort random = 0, EnemyData? enemies = null, int difficulty = 1, Action<Ship>? beforeSpawn = null, int? paletteRequest = null,
        Stage4Water? water = null, Stage5Lava? lava = null, Stage6Picture? stage6 = null)
    {
        Six = stage6;
        Water = water;
        Lava = lava;
        Scroll = new StageScroll(scroll);
        HScroll = new HorizontalScroll { Range = scroll.HorizontalRange, Base = scroll.HorizontalBase };
        SideView = scroll.SideView;
        // stage 1's setup asks for palette 8; stage 2's ($00:DDD7) leaves the request at 0; stage 3 asks for 9 (paletteRequest)
        // $00:DC1C: records whose level flags reach $0378 = (difficulty + 1) x $4000 - 1 are skipped (normal: $7FFF)
        Script = new ScriptReader(script, ((difficulty + 1) << 14) - 1, paletteRequest ?? (SideView ? 0 : Stage1PaletteRequest));
        Input = new PadInput(map, rapidFire);
        Clock = clock;   // $D6 runs on from before the stage: an arbitrary phase (replays start it at the original's value)
        Rng = new Rng(random);
        if (SideView)
        {
            Picture = new SideViewPicture();
            if (water == null) Picture.SetUp(Rng);   // $00:B02A in stage 2's setup draws the stars' speeds
            if (stage6 != null) stage6.Stars.Seed(new ushort[Stage6Stars.Rows], new ushort[Stage6Stars.Rows], Picture.StarSpeeds);   // the same 19 draws ends stage 6's setup ($00:B02A)
            Script.Picture = Picture;
            Script.Water = water;
        }
        Objects = new PlayerObjects(tables, Rng, Offsets) { SideView = SideView };
        Effects = new EffectList(tables, Rng);
        Objects.Effects = Effects;
        Sprites = new SpriteList(tables, sprites);
        Objects.Sprites = Sprites;
        Weapons = new Weapons(Objects, Rng, tables, loadout) { SideView = SideView };
        for (int slot = 0; slot < 3; slot++)   // the weapon screen gives each chosen weapon the tiles of its slot
            if (Weapons.Slots[slot] is > 0 and < 12) Objects.WeaponTileOffsets[Weapons.Slots[slot]] = (ushort)(32 * (slot + 1));
        Ship = new Ship(lives) { SpeedSetting = difficulty, SideView = SideView };   // $1E3A also sets how much $0362 slows the ship
        beforeSpawn?.Invoke(Ship);
        Ship.Spawn(Weapons.Slots);   // the stage setup ($00:A159) spawns the ship; it waits during the fly-in
        RapidFire = rapidFire;
        Difficulty = difficulty;
        Enemies = new EnemySystem(enemies ?? new EnemyData([], 0x10, [], [], []), tables, Rng, Offsets, Score, Ship)
            { Sprites = Sprites, Difficulty = difficulty };
        Ship.DebrisPool = Enemies.PoolA;
        Objects.Ship = Ship;
        Objects.Enemies = Enemies;
        Script.CreateObject = Enemies.Create;
        Enemies.Scroll = Scroll;
        Enemies.HScroll = HScroll;
        Enemies.Script = Script;
        Enemies.Effects = Effects;
        Enemies.Players = Objects;
        Enemies.Picture = Picture;
        if (!SideView && scroll.HorizontalRange == 0 && enemies?.Tables?.ContainsKey("paletteStageStart") == true)   // stage 1 only
            Enemies.Palette.LoadItems(enemies.Table("paletteStageStart"));   // entries 176-255 before the script's list $15
        if (SideView) Enemies.UseSideView();
        if (scroll.HorizontalRange != 0 && enemies?.Tables?.ContainsKey("colours3b") == true) _colours3 = new Stage3Colours(Enemies.Palette, enemies.Table("colours3b"));
        if (!SideView && enemies?.Tables != null) Types = new Stage1Types(Enemies);
        if (SideView && enemies?.Tables != null) Types2 = new Stage2Types(Enemies, sharedOnly: stage6 != null);   // ported type by type (M5 steps 6-8)
        if (stage6 != null && enemies?.Tables != null) { Types6 = new Stage6Types(Enemies) { StagePosition = () => Scroll.Bg1.StagePosition }; Enemies.Camera6 = stage6.Camera; }   // M5 step 12aj on
        if (water != null && enemies?.Tables != null)   // M5 step 12o on
        {
            Types4 = new Stage4Types(Enemies, Water);
            Types4.Boss.HoldRank = () => Rank.Timer = -1;
            Objects.WallTiles = enemies.Table("wallTiles4");
        }
        Collisions = new Collisions(Objects, Enemies, Ship, tables, Effects) { SideView = SideView };
        _spawns = Ship.Spawns;
        Rank.Timer = Rank.GracePeriod;
    }

    /// <summary>The ground objects collide with (stages 1 and 3): the BG1 map's tilemap entries by (tile column, tile row) of the
    /// whole map, the map's first row read and height, and the stage's ground table (one byte per tile number).</summary>
    /// <param name="groundLoads">The blocks script sub-command $0A writes into the ground table, by argument (first tile, bytes).</param>
    public void SetGround(Func<int, int, ushort> bg1MapEntry, int bg1FirstRowRead, int bg1HeightInTiles, IReadOnlyList<byte> groundTable,
        IReadOnlyDictionary<int, (int FirstTile, byte[] Tiles)>? groundLoads = null)
    {
        Ground = new StageGround(Scroll, bg1MapEntry, bg1FirstRowRead, bg1HeightInTiles) { BlankPastTop = _stageIndex == 2 };
        _groundTable = [.. groundTable];
        _groundLoads = groundLoads;
        Objects.Ground = Ground;
        Objects.GroundTable = _groundTable;
        Enemies.Ground = Ground;
        Enemies.GroundTable = _groundTable;
    }

    private byte[]? _groundTable;
    private readonly Stage3Colours? _colours3;
    private IReadOnlyDictionary<int, (int FirstTile, byte[] Tiles)>? _groundLoads;

    // script sub-command $0A: the block is decompressed by the idle loop ($00:8CF2) after the step's logic, so the ground
    // table changes for the next step (stage 1: one 256-byte block, written within the frame the script queues it)
    private void LoadGround()
    {
        if (_groundTable == null || _groundLoads == null) return;
        foreach (int argument in Script.GroundLoads)
            if (_groundLoads.TryGetValue(argument, out var load)) load.Tiles.CopyTo(_groundTable, load.FirstTile);
    }

    public StageGround? Ground { get; private set; }

    /// <summary>Side view ($5C = 0, stage 2): the side-view ship ($00:BEEA), weapons ($02:8F44), player objects ($02:9944) and
    /// collisions ($00:E278, $E360, $E563), BG1's RAM tilemap as the ground, the per-stage routine <see cref="SideViewPicture.StageRoutine"/>
    /// instead of the centring. Set by the scroll setup (<see cref="ScrollSetup.SideView"/>).</summary>
    public bool SideView { get; }

    /// <summary>The side view's picture state (stars, BG2's drift, the bands); null in the top view.</summary>
    public SideViewPicture? Picture { get; }

    /// <summary>The side view's frame view after this step, with the boss's mode-7 picture (null in the top view).</summary>
    public SideViewFrame? SideViewFrame() =>
        Water != null ? FloodedFrame()
        : Six != null ? Stage6Frame()
        : Picture == null ? null : Picture.Frame(Scroll, Script.PaletteRequest) with { Mode7 = Types2?.Boss.Picture.View(), BandTilemap = BandShown() };

    // stage 4: BG1 from its video memory; under the boss's request its vertical scroll, the lines it shows on and the death wave
    private SideViewFrame FloodedFrame()
    {
        var frame = Water!.Frame(Scroll);
        var picture = frame.Water! with { Bg1Tilemap = Bg1Video?.Snapshot() };
        if (Types4 != null && Script.PaletteRequest == Stage4Boss.PictureRequest)
        {
            var boss = Types4.Boss;
            frame = frame with { Bg1VScroll = boss.Bg1Vertical };
            picture = picture with
            {
                Bg1FirstLine = boss.IsDying ? WaterPicture.FirstLine : 0,
                Bg1EndLine = boss.Bg1Cut ? WaterPicture.BossCutLine : Stage4Water.ScreenLines,
                Bg1Wave = boss.DeathWaveOn ? boss.DeathWave : null,
            };
        }
        return frame with { Water = picture };
    }

    /// <summary>Stage 4's BG1 tilemap as the picture shows it (null without <see cref="SetSideViewGround"/> on stage 4).</summary>
    public Bg1VideoMemory? Bg1Video { get; private set; }

    /// <summary>Stage 4's camera and water (null on the other stages).</summary>
    public Stage4Water? Water { get; }

    /// <summary>Stage 5's lava (the wave and the colour rings); null on the other stages.</summary>
    public Stage5Lava? Lava { get; }

    /// <summary>Stage 6's camera, star rows and colours (M5 step 12ai); null on the other stages.</summary>
    public Stage6Picture? Six { get; }

    /// <summary>Stage 6's enemy types, ported type by type (M5 step 12aj).</summary>
    public Stage6Types? Types6 { get; }
    private BossRings? _bossRings;

    /// <summary>Stage 4's own enemy types (null without the water or the pack's enemy tables).</summary>
    public Stage4Types? Types4 { get; }

    private const int DeepWaterChance = 0x0F, DeepWaterAngle = 0xBC;   // $00:CCC0, $00:CCC6

    private bool _baseSwitched;
    private ushort[]? _bandShown;
    private int _bandShownVersion = -1;

    private ushort[] BandShown()
    {
        if (Band.Version != _bandShownVersion) (_bandShown, _bandShownVersion) = (Band.Snapshot(), Band.Version);
        return _bandShown!;
    }

    /// <summary>The side view's ground: BG1's RAM tilemap ($7E:4800) as the scroll fetches it (<see cref="SetSideViewGround"/>).</summary>
    public SideViewGround? SideGround { get; private set; }

    /// <summary>Stage 6: the hull checks of the opening ($0600 = $95): BG1's RAM tilemap at the height $0602 and BG2's (<see cref="Bg2Ground"/>) at $0604.</summary>
    public HullGround? Hull { get; private set; }

    /// <summary>Stage 6's space part: BG2's RAM tilemap ($7E:6000) as BG2's fetch writes it ($00:EB34: $00:F893 with the counter $080A from BG2's
    /// position $080E and $082C = $0D80, the map read 13.5 pages further on than BG1's; docs/stage6-findings.md section 13). Null elsewhere.</summary>
    public SideViewGround? Bg2Ground { get; private set; }

    /// <summary>The side view's band tilemap ($3800: what the mode-2 band and the boss's mode-7 map rows 112-127 show).</summary>
    public BandTilemap Band { get; } = new();

    private (Func<int, int, ushort> Entry, int Width)? _baseGround;
    private bool _onBaseGround;

    /// <summary>Stage 6's base part: BG1's map as its fetch reads it (stage 2's 8-row format, <c>$00:F838</c>; tile column 0 = stage column 0, so the
    /// base layer starts at tile column 480). From the pass that enters the base part the ground checks read the RAM tilemap it writes.</summary>
    /// <param name="bg2MapEntry">The base part's BG2 map, laid out the same way (picture only: <see cref="BaseBg2"/>).</param>
    public void SetBaseGround(Func<int, int, ushort> bg1MapEntry, int bg1WidthInTiles, Func<int, int, ushort>? bg2MapEntry = null, int bg2WidthInTiles = 0)
    {
        _baseGround = (bg1MapEntry, bg1WidthInTiles);
        _baseBg2 = bg2MapEntry == null ? null : (bg2MapEntry, bg2WidthInTiles);
    }

    private (Func<int, int, ushort> Entry, int Width)? _baseBg2;

    /// <summary>Stage 6's base part: BG2's RAM tilemap as its fetch writes it from the counter $00:EB62 sets ($03C0), for the picture (nothing reads it as
    /// ground). Hypothesis: written by the same column rule as BG1's (M5 step 12am, checked against the screenshots).</summary>
    public SideViewGround? BaseBg2 { get; private set; }

    private void CatchUpBaseBg2()
    {
        if (Scroll.BasePhase != 2 || _baseBg2 is not { } b) return;
        if (BaseBg2 == null)
        {
            BaseBg2 = new SideViewGround(b.Entry, b.Width, 8);
            if (Bg2Ground != null) BaseBg2.Continue(Bg2Ground, 0x3C0);
        }
        BaseBg2.CatchUp(Scroll.Bg2Fetched, 0);
    }

    // stage 6's picture (M5 step 12am, docs/stage6-findings.md section 19): request $17 ($00:963A) puts BG1's vertical scroll at $0602 and BG2's at $0604
    // (the hulls' heights); otherwise the NMI writes $1E22 - 1 and $1E26. The star rows show while HDMA channel 6 runs (the gates 1, 2 and 5).
    private ushort[]? _six1, _six2;
    private int _six1Version = -1, _six2Version = -1, _six1Patches;
    private SideViewGround? _six1Source, _six2Source;

    private SideViewFrame Stage6Frame()
    {
        var six = Six!;
        bool hull = Script.PaletteRequest == Stage6HullRequest;
        int bg1V = hull ? HScroll.Quarter : six.Camera.Bg1V - 1;
        int bg2V = hull ? Types6?.Height0604 ?? 0 : six.Camera.Bg2V;
        var bg2Source = Scroll.BasePhase == 2 && BaseBg2 != null ? BaseBg2 : Bg2Ground;
        if (SideGround != null && (!ReferenceEquals(SideGround, _six1Source) || SideGround.Version != _six1Version))
            (_six1, _six1Source, _six1Version, _six1Patches) = (SideGround.Snapshot(), SideGround, SideGround.Version, 0);
        if (_six1 != null && Types6 is { Bg1PatchVersion: var pv } && pv != _six1Patches)
        {
            // the final boss's video-memory writes stand over the RAM tilemap (BG1's 64 x 32 map at word 0: screen bit 10, row bits 5-9, column bits 0-4)
            _six1 = (ushort[])_six1.Clone();   // (a new array: the renderer copies a map it has not seen)
            foreach (var (w, entry) in Types6.Bg1Patches) _six1[((w >> 5) & 31) * 64 + ((w >> 10) & 1) * 32 + (w & 31)] = entry;
            _six1Patches = pv;
        }
        if (bg2Source != null && (!ReferenceEquals(bg2Source, _six2Source) || bg2Source.Version != _six2Version))
            (_six2, _six2Source, _six2Version) = (bg2Source.Snapshot(), bg2Source, bg2Source.Version);
        if (Six1Video != null && Six2Video != null) (_six1, _six2) = (Six1Video.Snapshot(), Six2Video.Snapshot());   // the space part: video memory, with the hull pieces
        int gate = Script.StageRoutine;
        int[]? stars = gate is 1 or 2 or 5 ? [.. six.Stars.Whole.Select(w => (int)w)] : null;
        bool layersOff = gate == 2 && Scroll.BasePhase == 0;   // main screen $14 (BG3 and sprites) from the gate 2 switch until command $10's base set-up: Hypothesis (y rows 104,308-104,983)
        var view = new Stage6View(_six1 ?? new ushort[64 * 64], SideGround?.Rows ?? 64, _six2, bg2Source?.Rows ?? 64,
            Scroll.BasePhase >= 1 ? 256 : 512, !layersOff, !layersOff, stars)
        {
            Subtract = gate == 5 && six.FixedColourWrites is { } q ? (q >> 4) >> 1 | (q >> 4) << 5 | (q >> 4) << 10 : 0,   // $00:CFE1: green and blue q / 16, red half that
            Window = gate == 5 && Types6 != null ? Stage6WindowTable() : null,
            Main = Types6 is { BossScreen.Main: not 0 } t6 ? t6.BossScreen.Main : layersOff ? 0x14 : 0x17,
            Sub = Types6?.BossScreen.Sub ?? 0,
            Maths = Types6?.BossScreen.Maths ?? 0,
            Bg1Wave = Types6?.Bg1Wave,
            Laser = LaserBeam(gate),
            Flash = Types6?.FlashWindow is { } flash ? ([.. flash], Types6.FlashColour) : null,   // the flash $C7's band ($3E = $800D from its init on)
        };
        // the machine's requests 1 and 2 ($00:9420 sets the first interrupt at line $00:9372 + request: 64 or 32; $00:9040 / $90A4 there put BG1 at $0602,
        // $0604 (request 1 also mode 2 with BG3's offset row $5C00, not drawn: Hypothesis that it is flat) until the second at line 153 / 184, which puts back
        // $1E20 and a vertical scroll of $FFFF / $00FF)
        Bg1Band? band = Script.PaletteRequest is 1 or 2 && Types6 != null
            ? new Bg1Band(Script.PaletteRequest == 1 ? 64 : 32, Script.PaletteRequest == 1 ? 153 : 184, HScroll.Quarter & 0x3FF, Types6.Height0604 & 0x3FF, OffsetPerTile: false)
            : null;
        return new SideViewFrame(Scroll.Bg1.Position & 0x3FF, bg1V & 0x3FF, Scroll.Bg2.Position & 0x3FF, bg2V & 0x3FF, null, false, band, null) { Six = view };
    }

    // the hull laser's beam: $3E = $8004 ($00:99F6) from its first shot on, until the base entry's set-up (gate 5, $800A); the HDMA table at $0930 is
    // ($0930 lines of $E0, $0932 lines of $E0, $0934 lines of $CF, 1 line of $E0, end): a count of 0 ends it early; window 1 = $2126 low byte to high byte
    private (int, int, int, int, int)? LaserBeam(int gate)
    {
        if (Types6 is not { Laser: { Fired: true } l } || gate == 5 || Scroll.BasePhase != 0) return null;
        int left = l.Window & 0xFF, right = l.Window >> 8;
        if (l.Top == 0 || l.Bottom == 0 || l.Height == 0 || left > right) return null;
        return (l.Top + l.Bottom, l.Height, left, right, 15 << 5 | 15 << 10);   // $CF: green and blue 15
    }

    /// <summary>Stage 6's space part: BG1's and BG2's tilemaps as video memory holds them (the fetch's columns copied from the RAM tilemaps, and the
    /// hull pieces the parts draw when they burst, which last until the fetch passes their column again); null in the base part.</summary>
    public Bg1VideoMemory? Six1Video { get; private set; }
    public Bg1VideoMemory? Six2Video { get; private set; }

    private void CopySixVideo(bool pieces)
    {
        if (Scroll.BasePhase == 2 && SideGround?.Changes is { Count: > 0 } baseChanges)   // the base part: the fetch's columns replace the boss's patches
        {
            Types6?.DropBg1Patches(baseChanges);
            baseChanges.Clear();
        }
        if (Six1Video == null || Six2Video == null || SideGround == null || Bg2Ground == null) return;
        if (Scroll.BasePhase != 0 || !ReferenceEquals(SideGround.Changes, _six1Changes ??= SideGround.Changes))
        {
            (Six1Video, Six2Video, Bg2Ground.Changes) = (null, null, null);
            if (ReferenceEquals(SideGround.Changes, _six1Changes)) SideGround.Changes = null;
            return;
        }
        Six1Video.Copy(SideGround);
        Six2Video.Copy(Bg2Ground);
        if (!pieces) return;
        foreach (var (word, entry) in Enemies.HullPictureWrites[0]) Six1Video.Write(word, entry);
        foreach (var (word, entry) in Enemies.HullPictureWrites[1]) Six2Video.Write(word, entry);
    }

    private List<(int Column, int Row)>? _six1Changes;

    private byte[]? _six6Window;
    private int _six6WindowVersion = -1;

    private byte[] Stage6WindowTable()
    {
        var w = Types6!.Window;
        if (_six6Window == null || w.Version != _six6WindowVersion) (_six6Window, _six6WindowVersion) = (w.Table(), w.Version);
        return _six6Window;
    }

    /// <summary>Stage 6's palette request while the opening's hull flies (command $1C: the NMI's $00:963A).</summary>
    public const int Stage6HullRequest = 0x17;

    // the BG1 fetch into the RAM tilemap; on stage 6 the pass that enters the base part finishes the space part's fetch, then the base
    // map's goes on from the counter $00:EB62 set (the space part's rows 0-31 stay until it overwrites them)
    private void CatchUpGround(int request)
    {
        if (_baseGround is { } b && SideGround != null && Scroll.BasePhase == 2 && !_onBaseGround)
        {
            _onBaseGround = true;
            SideGround.CatchUp(Scroll.Bg1FetchedAtBase, request);
            var ground = new SideViewGround(b.Entry, b.Width, 8);
            ground.Changes = [];   // the cells the fetch rewrites drop the final boss's video-memory patches there (M5 step 12an)
            ground.Continue(SideGround, Scroll.Bg1Fetched);
            SideGround = Enemies.SideGround = ground;
            Objects.Ground = Enemies.Ground = ground;
            return;
        }
        SideGround?.CatchUp(Scroll.Bg1Fetched, request);
    }

    /// <summary>The side view's ground (stage 2): BG1's map entries by (tile column, tile row), the map's width and the ground table.</summary>
    /// <param name="metatileRows">Metatile rows of the map (8; stage 4: 16).</param>
    /// <param name="groundLoads">The blocks script sub-command $0A writes into the ground table (stage 4).</param>
    public void SetSideViewGround(Func<int, int, ushort> bg1MapEntry, int bg1WidthInTiles, IReadOnlyList<byte> groundTable, int metatileRows = 8,
        IReadOnlyDictionary<int, (int FirstTile, byte[] Tiles)>? groundLoads = null, Func<int, int, ushort>? bg2MapEntry = null, int bg2WidthInTiles = 0)
    {
        SideGround = new SideViewGround(bg1MapEntry, bg1WidthInTiles, metatileRows);
        if (Water != null) (Bg1Video, SideGround.Changes) = (new Bg1VideoMemory(), []);
        Enemies.SideGround = SideGround;
        _groundTable = [.. groundTable];
        _groundLoads = groundLoads;
        Objects.Ground = SideGround;
        Objects.GroundTable = _groundTable;
        Enemies.Ground = SideGround;
        Enemies.GroundTable = _groundTable;
        if (Six != null)   // stage 6: the hull checks of the opening ($0600 = $95) read BG1's and BG2's RAM tilemaps
        {
            Bg2Ground = new SideViewGround(bg2MapEntry ?? ((_, _) => 0), bg2WidthInTiles, metatileRows);
            (SideGround.Changes, Bg2Ground.Changes, Six1Video, Six2Video) = ([], [], new Bg1VideoMemory(), new Bg1VideoMemory());   // the hull pieces (M5 step 12an)
            Hull = new HullGround(SideGround, Bg2Ground, _groundTable, () => Scroll.Bg1.Position, () => HScroll.Quarter,
                () => Scroll.Bg2.Position, () => Types6?.Height0604 ?? 0);
        }
    }

    private readonly Dictionary<(int Column, int TileRow), ushort> _bg1Cleared = [];
    private int _groundVersionShown;

    /// <summary>BG1 tiles the picture shows cleared, in map coordinates (tile column, tile row of the whole map), with the entry
    /// bits that remain (0: none; $FF00: the last entry of an odd fill keeps its high byte): the tiles shots erased
    /// (<see cref="StageGround.Erased"/>) and those enemy code cleared in video memory only (<see cref="EnemySystem.TileWrites"/>:
    /// the mid-boss's rows, the ground fortresses; the ground checks still see those). Needs <see cref="SetGround"/>; a map row
    /// is fetched once per stage, so clears stay.</summary>
    public IReadOnlyDictionary<(int Column, int TileRow), ushort> Bg1Cleared => _bg1Cleared;

    private readonly Dictionary<(int Column, int TileRow), ushort> _bg1Written = [];

    /// <summary>BG1 tiles enemy code wrote, in map coordinates like <see cref="Bg1Cleared"/>: the final boss's picture (video memory
    /// only, <see cref="EnemySystem.PictureWrites"/>) and the pictures written to the RAM tilemap too (<see cref="StageGround.Written"/>:
    /// type $8C's turret wrecks, $02:F83F). <see cref="Bg1WrittenVersion"/> counts the steps that wrote.</summary>
    public IReadOnlyDictionary<(int Column, int TileRow), ushort> Bg1Written => _bg1Written;

    public int Bg1WrittenVersion { get; private set; }

    // the VRAM queue's fixed-source fill ($03:EBCB: DMA mode 1, a byte count): low and high bytes alternate, the address
    // steps after each high byte; the BG1 tilemap is 64x64 entries, four 32x32 screens (left, right, then the lower two)
    private void ClearTiles()
    {
        if (Ground == null) return;
        if (Ground.Version != _groundVersionShown)   // tiles shots erased (ground byte 2) are cleared, enemy pictures written
        {
            foreach (var tile in Ground.Erased) { _bg1Cleared[tile] = 0; _bg1Written.Remove(tile); }
            foreach (var (tile, entry) in Ground.Written) _bg1Written[tile] = entry;
            _groundVersionShown = Ground.Version;
            Bg1WrittenVersion++;
        }
        foreach (var (word, entry) in Enemies.PictureWrites)
        {
            var (x, y) = TilemapCell(word);
            if (Ground.MapTileRow(x, y) is { } row) _bg1Written[(x, row)] = entry;
        }
        if (Enemies.PictureWrites.Count > 0) Bg1WrittenVersion++;
        bool writtenCleared = false;
        foreach (var (address, bytes, entry) in Enemies.TileWrites)
        {
            if (entry != 0) continue;   // stage 1 only clears
            for (int i = 0; 2 * i < bytes; i++)
            {
                int word = address + i & 0xFFF;
                var (x, y) = TilemapCell(word);
                if (Ground.MapTileRow(x, y) is not { } row) continue;
                ushort keep = (ushort)(2 * i + 1 < bytes ? 0 : 0xFF00);
                _bg1Cleared[(x, row)] = _bg1Cleared.TryGetValue((x, row), out var old) ? (ushort)(old & keep) : keep;
                // a clear after a picture enemy code wrote there (stage 3 mid-boss: its machine, then the death rows, $05:FB44):
                // the cell shows the written entry's remaining bits, not the picture
                if (_bg1Written.TryGetValue((x, row), out var picture))
                {
                    if (keep == 0) _bg1Written.Remove((x, row)); else _bg1Written[(x, row)] = (ushort)(picture & keep);
                    writtenCleared = true;
                }
            }
        }
        if (writtenCleared) Bg1WrittenVersion++;
    }

    // stage 5's BG1 tilemap is 32 x 64 (two screens one above the other, the lower at +$400; BG2's starts at word $800: not written here)
    private (int Column, int Row) TilemapCell(int word) => StageIndex == 4 ? (word & 0x1F, (word >> 5 & 0x1F) + ((word & 0x400) != 0 ? 32 : 0)) :
        ((word & 0x1F) + ((word & 0x400) != 0 ? 32 : 0), (word >> 5 & 0x1F) + ((word & 0x800) != 0 ? 32 : 0));

    /// <summary>BG1's horizontal scroll (below the split line) and BG2's, as the original sets them for this step.</summary>
    public (int Bg1, int Bg2) HorizontalScrolls =>
        SideView ? (Scroll.Bg1.Position, Scroll.Bg2.Position)   // side view: $1E20, $1E24
        : (Types3 != null && SectionMode == Stage3MidBoss.Type ? Types3.MidBoss.Horizontal   // the mid-boss: $0606 below the split
            : Types3 != null && Script.PaletteRequest == Stage3SplitRequest ? (HScroll.Half >> 1) + 0x100   // request $19: $0604 ($00:CB20)
            : HScroll.Bg1(Script.PaletteRequest), HScroll.Bg2);

    /// <summary>Stage 3's request $19 ($00:8F6E): from the interrupt at line $0320 (32) BG1 is off for $0602 lines, then on with the scroll $0604.</summary>
    public const int Stage3SplitRequest = 0x19;

    /// <summary>The horizontal scrolls the picture after this step shows: the original writes the registers from the previous
    /// step's values before running the next one (two video frames after the step that computed them; ship-findings.md section 5),
    /// the same delay the vertical scroll tables have.</summary>
    public (int Bg1, int Bg2) ShownHorizontalScrolls { get; private set; }

    /// <summary>BG1's position ($1E22) as the previous step left it: with BG1 flat (<see cref="EnemySystem.Bg1Flat"/>, the final boss
    /// moves BG1 while the stage scroll stands still, so the table is not rebuilt) the picture shows this position, like the
    /// horizontal scrolls (M4 step 12e).</summary>
    public ushort ShownBg1Position { get; private set; }

    /// <summary>The split line ($0602) as the previous step left it: the NMI sets the interrupt's line from it before the next step
    /// runs, as it writes the scroll registers (stage 5's boss: the first rise step moves the line and the position together, so
    /// the whole body showed for one frame when the line was the new one with the old position; M5 step 12ad).</summary>
    public ushort ShownQuarter { get; private set; }

    // Stage 6's stage routine $00:CF9C (M5 step 12ai): the gate $0358 as the step began chooses the part; the colours go into the palette buffer
    private void StepStage6()
    {
        int gate = Script.StageRoutine;
        if (gate == 0) return;
        var six = Six!;
        var palette = Enemies.Data.Tables != null ? Enemies.Palette : null;
        if (gate == 1)   // $00:D0EE
        {
            six.Stars.Step();   // $00:B0AB
            if (SectionMode == Stage6Types.Hull) Types6?.StepHulls();   // $00:D0FA: the two hulls
            if (SectionMode == 0x95 && palette != null)   // $00:D0F2: the opening's hull (type $95)
                Enemies.Blend(0x8538, ((Clock & 0xFF) << 1 & 0xFF) is var w && (w & 0x80) != 0 ? w ^ 0xFF : w);
            if (SectionMode == 0x95 && (Clock & 0x0F) == 0) Enemies.Sounds.Add(0x3B);   // $00:D10F: the hull's sound every 16 steps
            Ship.MoveWithCamera(six.Camera.Step(Ship.Y));
            if (palette != null) six.Colours.Gate1(palette);
            return;
        }
        if (gate == 5)
        {
            ushort quarter = HScroll.Quarter;
            int next = six.Fade(SectionMode, ref quarter);
            HScroll.Quarter = quarter;
            if (next != 5) Script.SetStageRoutine(next);
        }
        else if (gate == 3) Script.SetStageRoutine(4);   // $00:D00A
        if (gate != 4) six.Stars.Step();   // $00:B0AB (gates 2, 3, 5)
        Scroll.Stage6Routine(gate);   // BG2's stop and creep ($00:D01A)
        if (palette != null) six.Colours.Later(palette);
    }

    /// <summary>One logic step with the pad as read for it.</summary>
    public void Step(Pad pad)
    {
        if (OwnsSoundStep) Sound.BeginStep();
        if (_ended != null) return;   // the stage is over: mode 7 or $0B runs, not this
        ShownHorizontalScrolls = HorizontalScrolls;
        ShownBg1Position = Scroll.Bg1.Position;
        ShownQuarter = Types5 != null && Enemies.SectionMode == Stage5Boss.Type && Types5.Boss.Sunk ? (ushort)0 : HScroll.Quarter;   // $00:960D: $0604 = 0 while the body's state is 4: BG1 off
        ShownSprites = _drawn;
        ShownSpriteOwners = _drawnOwners;
        ShownGlowColour = !Ship.GlowWritten ? null : GlowCovered ? Enemies.Palette.Changed[PaletteBuffer.GlowEntry] : Ship.GlowColour;
        if (Enemies.Palette.Version != _shownPaletteVersion)
        {
            ShownColours = Enemies.Palette.Snapshot();
            _shownPaletteVersion = Enemies.Palette.Version;
        }
        if (!Paused && Ship.Frame > 1 && (Clock & 1) == 0) StreamedShipFrame = Ship.Frame;
        if (!Paused && Ship.Frame > 1 && (Clock & 1) == 1) EnemyTileFrame = (EnemyTileFrame + 1) % EnemyTileFrames;   // $02:8085
        Steps++;
        Clock++;
        var pressed = pad & ~_lastPad;   // $F4: new presses since the last step's read ($00:9DDD)
        _lastPad = pad;

        if (Mode == StageMode.Play)
        {
            // $00:A2AF: Start toggles the pause, but not while the picture is still fading in or after the stage is won ($4E bit 15)
            // and pushes sound command $70 on pause, $71 on unpause ($00:A2C4, $00:A2D2: the driver's pause cue; the music holds)
            if (!Ship.Demo && (pressed & Pad.Start) != 0 && (Paused || Scroll.FadeComplete && !Ship.Leaving))
            {
                Paused = !Paused;
                Sound.Push(Paused ? PauseSound : UnpauseSound);
            }
            if (Paused) { Clock--; return; }
            Input.Step(pad);
            int request = Script.PaletteRequest;
            Scroll.Step();                                                        // $00:ADD8, $00:E8C9, $00:C8DE ramps and fade
            CatchUpGround(request);                                               // the BG1 fetch ($00:F838) writes the RAM tilemap
            if (Scroll.BasePhase != 2) Bg2Ground?.CatchUp(Scroll.Bg2Fetched, 0);    // stage 6's space part: the BG2 fetch ($00:EB34) writes $7E:6000
            CatchUpBaseBg2();
            if (SideGround != null && SectionMode == BandTilemap.CopyingSection)
                Band.CopyColumn(Scroll.Bg1FetchPosition, SideGround);             // $00:C455 -> $00:C485: and its column to $3800
            Ship.HudIcons.Step(Ship.Slot);                                        // $00:C931 -> $02:9082 (the icon blink)
            Enemies.PaletteBlends.Clear();
            if (Script.StageRoutine != 0 && Water != null)                        // $00:CC29 (stage 4): the camera moves the ship
            {
                ushort shipY = Ship.Y;
                Water.StageRoutine(Script.StageRoutine, ref shipY, Scroll.Bg2.Position, Enemies.Data.Tables != null ? Enemies.Palette : null);
                if (Water.SplashWanted) Types4?.MakeSplash(Ship.X, Water.SplashLine);     // $00:CC83
                if (Water.DeepWater && (Rng.Next() & 0xFF) is var bubble and < DeepWaterChance)   // $00:CCB9
                    Effects.Drift(Ship.X, Ship.Y, DeepWaterAngle + bubble);
                Ship.MoveWithCamera(shipY);
            }
            else if (Six != null) StepStage6();
            else if (Script.StageRoutine != 0 && Picture != null)
                Picture.StageRoutine(Script.StageRoutine, Rng, Script.PaletteRequest, Enemies.BandTable, 0,   // $00:C9EC (stage 2; $1E22 = 0)
                    Enemies.Data.Tables != null ? Enemies.Palette : null, Enemies.Data.Tables != null ? Enemies.Data.Table("colours2") : null, Clock);
            else if (Lava != null)   // stage 5 ($00:CDB8, M5 step 12y): the wave and the colour rings every play step, whatever $0358 says (the scroll replay)
                Lava.StageRoutine(Script.StageRoutine, Scroll.Bg1.Position, Scroll.Bg2.Position, HScroll.Half, Enemies.Data.Tables != null ? Enemies.Palette : null,
                    Enemies.Data.Tables != null ? _bossRings ??= new BossRings(Enemies.Data.Table("ringD079"), Enemies.Data.Table("ringD0BB"), Enemies.Data.Table("ringCDD1"), Enemies.Data.Table("ringCDD7")) : null);   // the boss's rings: gate 3
            else if (Script.StageRoutine != 0 && HScroll.Range != 0)   // stage 3 ($00:CAA2): routine 2 (the boss) has no centring
            {
                if (Script.StageRoutine != 2) HScroll.Centre(Ship, Script.PaletteRequest);
                _colours3?.Step(Script.StageRoutine);
            }
            else if (Script.StageRoutine != 0)
            {
                // $00:C95C: the colour blends $03:E233 of type $87's shade $C0 (entries 224-239, list $852E, as left by the
                // last step) and, in the fortress's mode, of entries 77-79 and 61-63 with a weight from the word at $D5 (its
                // high byte is the clock $D6; $D5 is never written on stage 1 and its top two bits, all that reach the weight, are
                // 0: fitted against the c rows, enemy-findings.md section 12): x 4, inverted when negative, its high byte. Both
                // leave $9A.
                if (Enemies.Shade != 0) Enemies.Blend(0x852E, Enemies.Shade);
                if (SectionMode == 0x2C)
                {
                    int word = (Clock & 0xFF) << 10 & 0xFFFF;
                    if ((word & 0x8000) != 0) word ^= 0xFFFF;
                    Enemies.Blend(0x8542, word >> 8);
                    Enemies.Blend(0x854E, word >> 8);
                }
                HScroll.Centre(Ship, Script.PaletteRequest);                      // $00:C93E -> $00:C989
            }
            if (Water != null && SectionMode == Stage4Boss.Type) Scroll.Bg1.SetPosition(Scroll.Bg1.StagePosition);   // the scroll routine always rewrites $1E20; the boss sets its sway after the scenery offsets are taken
            if (Water != null) Offsets.Step(Scroll.Bg1.Position, Water.Bg1V, Water.Bg2V, SectionMode, topView: false);   // $02:ACFF
            else if (Six != null) Offsets.Step(Scroll.Bg1.Position, Six.Camera.Bg1V, Six.Camera.Bg2V, SectionMode, topView: false);
            else if (SideView) Offsets.Step(Scroll.Bg1.Position, 0, Picture!.Bg2VScroll, SectionMode, topView: false);   // $02:ACFF
            else Offsets.Step(HScroll.Pixels, Scroll.Bg1.Position, Scroll.Bg2.Position, SectionMode, topView: true);
            Sprites.Clear();                                                      // $02:ACFF resets the sprite buffer
            Enemies.ResetPointers();                                              // and the allocators' pointers
            // $1E20 and $1E22: the side view scrolls BG1 sideways only ($1E22 stays 0 on stage 2)
            Enemies.ScrollPixels = SideView ? Scroll.Bg1.Position : HScroll.Pixels;
            Enemies.ScrollPosition = Water?.Bg1V ?? Six?.Camera.Bg1V ?? (SideView ? (ushort)0 : Scroll.Bg1.Position);   // stage 4's camera
            Enemies.ScrollHalf = HScroll.Half;
            Enemies.Clock = Clock;
            Enemies.PadDirections = (int)Input.Word & 0x0F00;
            Enemies.PadWord = (int)Input.Word;
            Enemies.FireButton = (int)Input.Map.Fire;
            Enemies.SecondFireButton = (int)Input.Map.SecondFire;
            Enemies.StageIndex = StageIndex;
            TakeSounds(); Enemies.Sounds.Clear(); _soundsTaken = 0;          // (M7) what came before goes to the queue first
            Enemies.PaletteCopies.Clear();
            Enemies.TileWrites.Clear();
            Enemies.TilemapPieces.Clear();
            Enemies.PictureWrites.Clear();
            Enemies.HullPictureWrites[0].Clear();
            Enemies.HullPictureWrites[1].Clear();
            Enemies.BandTileWrites.Clear();
            Enemies.PaletteGlows.Clear();
            Types2?.Boss.Picture.BeginStep();
            Enemies.SectionMode = SectionMode;
            Enemies.StepBullets();                                                // $02:C4C8
            AfterEnemies?.Invoke();
            ShipSpriteStart = Sprites.Count;
            TakeSounds();                                                         // (M7) the bullets' sounds come first
            Ship.StageIndex = StageIndex;
            Ship.Step(Input.Word, Weapons.Slots, Objects, Rng);                   // $00:BB1A
            _glowMark = Enemies.Palette.GlowEntryWrites;
            TakeList(Ship.Sounds);
            if (Ship.Spawns != _spawns) { _spawns = Ship.Spawns; Rank.Timer = Rank.GracePeriod; }   // $00:BA1B
            Sprites.SetOwner(SpritePool.Ship, 0, 0);
            if (Ship.Visible && SideView)
            {
                Sprites.DrawFlatAll(Ship.Definition, Ship.X, Ship.Y >> 8);       // $02:B143
                if (Ship.Flame) Sprites.DrawSmallFlat(Ship.FlameDefinition, Ship.X, Ship.Y, firstPieceOnly: false);   // $02:B2B2
            }
            else if (Ship.Visible) Sprites.DrawShip(Ship.Definition, Ship.X, Ship.Y);   // $02:AFC8, at the end of the ship's handler
            if (Ship.StageEnd != 0 && !Ship.StageCleared) Scroll.FadeOut(Ship.StageEnd >> 4);   // $00:BB54
            Weapons.Step(Ship, Input, pad, Clock);                                       // $02:8E6C
            TakeList(Weapons.Sounds);
            BeforePlayerObjects?.Invoke();
            Objects.WaterCamera = Water?.Bg1V;
            Objects.Hull = Enemies.Hull = SectionMode == Stage6Types.Hull ? Hull : null;   // stage 6's opening: the hulls are the ground
            Objects.FireHeld = (pad & Input.Map.Fire) != 0;                       // the orbs read the pad ($02:A8A5)
            Objects.Step(Clock);                                                  // $02:98E9
            TakeList(Objects.Sounds);
            PlayerSpriteCount = Sprites.Count;
            Enemies.StepEnemies();                                                // $02:BE58
            AfterEnemyLoop?.Invoke();
            foreach (var (word, entry) in Enemies.BandTileWrites) Band.Write(word, entry);   // type $A3's shaft
            TakeSounds();
            Script.Step(Scroll);                                                  // $02:BE8F
            TakeScriptSounds();
            if (_bandLoads > Script.TileLoads.Count) _bandLoads = 0;   // a restart cleared the list
            for (; _bandLoads < Script.TileLoads.Count; _bandLoads++) Band.TileLoad(Script.TileLoads[_bandLoads]);
            if (Script.Register0602 is { } r0602) HScroll.Quarter = (ushort)r0602;   // sub-command $22
            if (Six != null && Scroll.BasePhase == 1 && !_baseSwitched) { _baseSwitched = true; Six.Camera.Seed(Six.Camera.Word58, Six.Camera.Word5A, 0, 0); Offsets.LastPosition = 0; }   // command $10 ($02:C131): the base part's vertical scrolls start at 0 (the capture; Hypothesis for the cause)
            if (Script.FreesType37) foreach (var record in Enemies.PoolA.Slots) if (record.Kind == 0x37) record.Free();   // $02:C29C
            if (Script.MainScreen is { } layers) Enemies.MainScreen = layers;
            if (Script.SectionMode is { } section) Enemies.SectionMode = section;
            SectionMode = Enemies.SectionMode;
            if (Picture != null && Picture.Arena.HasFlag(ArenaSetup.HudMoved) && !_hudMoved)
            {
                // sub-command $13 -> $00:DAD3: the HUD drawn again into the tilemap at $3800 (text, scores, $00:BA78: the icons and lives)
                _hudMoved = true;
                Band.ClearForHud();
                Ship.HudIcons.Redraw(Ship.Slot);
                Ship.DrawLives();
            }
            // the script's palette lists (sub-command 5, $01:E9CE) and sub-command $26's copy, in the same step
            if (Enemies.Data.Tables != null)   // a run without the pack's enemy tables (the game window so far) keeps the pack's palette
            {
                foreach (int list in Script.PaletteLists) Enemies.Palette.LoadItems(Enemies.Data.Table($"paletteList{list:X2}"));
                if (Script.ColourCopies > 0) Enemies.Palette.LoadItems(Enemies.Data.Table("paletteCopy87"));
                foreach (var (entry, colour) in Script.ColourWrites) Enemies.Palette.Load(entry, [colour]);
                foreach (int copy in Script.ColourCopyTables) Enemies.Palette.LoadItems(Enemies.Data.Table($"paletteCopy{copy:X2}"));
            }
            ClearTiles();
            if (Bg1Video != null)                                                 // stage 4: the fetch, walls and enemy pictures reach BG1's video memory
            {
                Bg1Video.Copy(SideGround!);
                foreach (var (word, entry) in Enemies.PictureWrites) Bg1Video.Write(word, entry);
            }
            CopySixVideo(true);
            BeforeCollisions?.Invoke();
            Collisions.ShipGroundOff = Six != null && SectionMode == 0x95;
            Collisions.Hull = Collisions.ShipGroundOff ? Hull : null;               // $00:E57D: the hulls
            Collisions.Step(Clock, Offsets);                                     // $00:E426, $00:E2D5, $00:E3A9, $00:E62F
            TakeSounds();
            Weapons.StepAutoSwitch(Ship, Clock);                                  // $02:8F95
            TakeList(Weapons.Sounds);
            Effects.Step(Sprites);                                                // $02:ADF8 -> $00:C876
            Rank.Step(Weapons.Slots, (ushort)Scroll.Bg1.Travelled, Ship.Lives, StageIndex, RapidFire, Difficulty, Clock);   // $02:B7F0
            Enemies.Rank = Rank.Value;
            _drawn = Sprites.Resolve();
            if (_drawn.Count > HardwareSprites) _drawn = _drawn.Take(HardwareSprites).ToArray();
            _drawnOwners = Sprites.Owners.Take(HardwareSprites).ToArray();
            LoadGround();
            Picture?.EndOfStep(Enemies.BandTable);                               // the NMI copies the band table queued by $03:C758
            TakeSounds();
            // $00:A33E: $0326 bit 0 (lives gone) -> mode 7, bit 1 (the stage-end countdown ran out) -> mode $0B
            if (Ship.GameOver) _ended = StageMode.GameOver;
            else if (Ship.StageCleared) _ended = StageMode.StageClear;
            else if (Ship.DemoOver) _ended = StageMode.DemoEnd;
            if (_ended != null) Ship.LeavePlay();
            return;
        }
        int flyInRequest = Script.PaletteRequest;
        Scroll.Step();
        SideGround?.CatchUp(Scroll.Bg1Fetched, flyInRequest);
        if (Scroll.BasePhase != 2) Bg2Ground?.CatchUp(Scroll.Bg2Fetched, 0);
        if (Bg1Video != null) Bg1Video.Copy(SideGround!);
        CopySixVideo(false);
        Script.Step(Scroll);
        TakeScriptSounds();
        LoadGround();
    }

    /// <summary>The pack's sound tables (the script's sub-command 1 sets); <see cref="Axelay.Core.Sound.SoundTables.None"/>: none emitted.</summary>
    public Axelay.Core.Sound.SoundTables SoundTables { get; set; } = Axelay.Core.Sound.SoundTables.None;

    private int _soundsTaken;

    // (M7) the enemy system's sounds collected since the last call, into the queue in the order they were made
    private void TakeSounds()
    {
        for (; _soundsTaken < Enemies.Sounds.Count; _soundsTaken++)
        {
            int c = Enemies.Sounds[_soundsTaken];
            if (c == EnemySystem.SoundQueueReset) Sound.Reset();
            else if (c < 0) Sound.LoadDeferred(-0x10000 - c);
            else Sound.Push(c);
        }
    }

    // (M7) a list a ported routine filled this step, into the queue, then emptied
    private void TakeList(List<int> sounds)
    {
        foreach (int c in sounds) Sound.Push(c);
        sounds.Clear();
    }

    // (M7) $02:BE8F's sound commands: sub-commands 2 and 3 push ($02:BF30), 1 asks the idle loop for a set ($02:BF1E -> $00:8115)
    private void TakeScriptSounds()
    {
        foreach (int set in Script.SoundSets)
            if (SoundTables.ScriptSets.TryGetValue(set, out int list)) Sound.LoadDeferred(list);
        foreach (int command in Script.Sounds) Sound.Push(command);
        if (Script.FreesType37) Sound.Push(0x3C);   // $02:C29C: before it frees the type-$37 records
    }
}
