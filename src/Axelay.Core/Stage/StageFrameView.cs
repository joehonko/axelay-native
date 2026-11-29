using Axelay.Core.Objects;

namespace Axelay.Core.Stage;

/// <summary>
/// What the renderer needs from the stage logic for one picture (decision 0003: the logic produces a frame view, the native
/// renderer draws it from the pack). Per-line values are derived from these with the pack's curves
/// (<see cref="StageScroll.VerticalScroll"/>; the map row formula is in docs/scroll-findings.md section 0).
/// Horizontal scrolls come from the ship (<see cref="StageRun.ShownHorizontalScrolls"/>); sprites are the hardware sprites
/// the picture shows (<see cref="StageRun.ShownSprites"/>, in buffer order: earlier ones are in front), and
/// <see cref="ShipFrame"/> the ship frame whose tiles fill sprite tiles 0-7 and 16-23 (0 = none yet), <see cref="GlowColour"/> the
/// ship's engine glow (sprite colour 142; null = the pack's palette colour), <see cref="EnemyTileFrame"/> the frame of the enemies'
/// animated tiles (0-12, <see cref="StageRun.EnemyTileFrame"/>).
/// M4: <see cref="Bg1Fetched"/> (<see cref="StageScroll.Bg1Fetched"/>) says which map rows BG1's 512-pixel tilemap holds, so a
/// table position far from the stage's (the mid-boss moves BG1 over rows fetched earlier) shows what the console's tilemap
/// holds (<see cref="Bg2Fetched"/> the same for BG2: the mid-boss moves BG2 far from the rows fetched); <see cref="TileLoads"/> the script's tile loads so far (<see cref="ScriptReader.TileLoads"/>, resolved through the
/// pack's stage.json `tileLoads`); <see cref="Bg1Cleared"/> the BG1 tiles cleared in video memory
/// (<see cref="StageRun.Bg1Cleared"/>); <see cref="Colours"/> the palette entries the logic changed, over the pack's palette
/// (<see cref="StageRun.ShownColours"/>: the bosses' blends and glow); <see cref="Bg1Written"/> the BG1 tiles enemy code wrote in video
/// memory (<see cref="StageRun.Bg1Written"/>, the final boss's picture; drawn over the clears, <see cref="Bg1WrittenVersion"/> changes
/// with every write); <see cref="Bg1Shown"/> whether the main screen shows BG1 (under request $0E $1E1A bit 0, <see cref="Enemies.EnemySystem.MainScreen"/>;
/// the other requests' interrupts write fixed layer values with BG1, $00:8E9F-$8F2E), <see cref="Bg1Flat"/> whether
/// BG1 has one vertical scroll for all lines (<see cref="Enemies.EnemySystem.Bg1Flat"/>: its table position minus 1), <see cref="Bg1Maths"/>
/// whether colour maths (the haze) covers BG1 (not while the request $D2 is $0E, the final boss: $00:94CC writes $2131 = $22),
/// <see cref="Bg1Sub"/> whether BG1 is on the sub screen, added onto BG2 (request $14: the mid-boss fading in or out),
/// <see cref="SpritesAbove"/> whether the sprites show above line 32 too, behind the HUD's digits (request $0E: $00:94CC writes
/// $212C = $1E1A & $1D at the top; stage 3's requests 9 and $19, $00:94E3 and $00:94F7, write $14, sprites and BG3; its boss's
/// $0D, $00:950E, writes $05 while $0700 = 1, else $14 or $15; the requests stage 1 uses otherwise, $00:94A5, write $04, BG3 only).
/// <see cref="Hud"/> what the BG3 HUD shows (<see cref="StageHud"/>; null: no HUD).
/// <see cref="Bg2HLines"/> BG2's horizontal scroll on each picture row (stage 5's lava wave, <see cref="Stage5Lava.ScrollAt"/>; null: <see cref="Bg2HScroll"/> on every row).
/// <see cref="Side"/> a side-view stage's layers (M5: <see cref="StageRun.SideViewFrame"/>; null in the top view, where the table
/// positions and scrolls above describe the picture).
/// </summary>
public readonly record struct StageFrameView(
    ushort Bg1TablePosition,
    ushort Bg2TablePosition,
    bool TablesBuilt,
    int Brightness,
    int Bg1HScrollTop,
    int Bg1HScrollGround,
    int Bg2HScroll,
    IReadOnlyList<OamEntry>? Sprites = null,
    int ShipFrame = 0,
    int? GlowColour = null,
    int EnemyTileFrame = 0,
    int Bg1Fetched = -1,
    IReadOnlyList<int>? TileLoads = null,
    IReadOnlyDictionary<(int Column, int TileRow), ushort>? Bg1Cleared = null,
    IReadOnlyDictionary<int, ushort>? Colours = null,
    IReadOnlyDictionary<(int Column, int TileRow), ushort>? Bg1Written = null,
    int Bg1WrittenVersion = 0,
    bool Bg1Shown = true,
    bool Bg1Flat = false,
    bool Bg1Maths = true,
    bool Bg1Sub = false,
    bool SpritesAbove = false,
    StageHud? Hud = null,
    int Bg2Fetched = -1,
    SideViewFrame? Side = null,
    Axelay.Core.Enemies.Stage3BossView? Boss3 = null,
    bool MapBlankPastTop = false,
    int Bg1HiddenLines = 0,
    IReadOnlyList<ushort>? Bg2HLines = null,
    int Bg1BottomRow = -1,
    (int Shift, int Start, int Length)? Bg2Strip = null,
    IReadOnlyList<ushort>? Bg1VLines = null)
{
    /// <summary>The object each of <see cref="Sprites"/> belongs to, one per entry (<see cref="StageRun.ShownSpriteOwners"/>; null: not
    /// known). Not drawn: the host matches sprites between steps by it to blend their motion (M16 step 4, decision 0008).</summary>
    public IReadOnlyList<SpriteOwner>? SpriteOwners { get; init; }

    public static StageFrameView From(StageScroll scroll, int bg1HScrollTop, int bg1HScrollGround, int bg2HScroll,
        IReadOnlyList<OamEntry>? sprites = null, int shipFrame = 0, int? glowColour = null, int enemyTileFrame = 0,
        IReadOnlyList<int>? tileLoads = null, IReadOnlyDictionary<(int Column, int TileRow), ushort>? bg1Cleared = null,
        IReadOnlyDictionary<int, ushort>? colours = null) =>
        new(scroll.Bg1.TablePosition, scroll.Bg2.TablePosition, scroll.TablesBuilt, scroll.Brightness,
            bg1HScrollTop, bg1HScrollGround, bg2HScroll, sprites, shipFrame, glowColour, enemyTileFrame,
            scroll.Bg1Fetched, tileLoads, bg1Cleared, colours) { Bg2Fetched = scroll.Bg2Fetched };

    /// <summary>The views of one run: the run's tile loads and clears with its scroll and pictures.</summary>
    public static StageFrameView From(StageRun run, int bg1HScrollTop, int bg1HScrollGround, int bg2HScroll,
        IReadOnlyList<OamEntry>? sprites, int shipFrame, int? glowColour, int enemyTileFrame) =>
        From(run.Scroll, bg1HScrollTop, bg1HScrollGround, bg2HScroll, sprites, shipFrame, glowColour, enemyTileFrame,
            run.Script.TileLoads, run.Bg1Cleared, run.ShownColours) with
        {
            Bg1TablePosition = run.Enemies.Bg1Flat ? run.ShownBg1Position : run.Scroll.Bg1.TablePosition,
            Bg1Written = run.Bg1Written, Bg1WrittenVersion = run.Bg1WrittenVersion, Bg1Shown = run.Script.PaletteRequest != 0x0E || (run.Enemies.MainScreen & 1) != 0,
            Bg1Flat = run.Enemies.Bg1Flat, Bg1Maths = run.Script.PaletteRequest != 0x0E,
            Bg1Sub = run.Script.PaletteRequest == 0x14,
            SpritesAbove = run.Script.PaletteRequest switch
            {
                0x0E => (run.Enemies.MainScreen & 0x10) != 0,
                0x09 or 0x19 or 0x0A or 0x07 => true,   // stage 5: $0A ($00:95A4) writes $212C = $14; the boss's request 7 ($00:960D) $14 or $15: sprites on at the top (ROM read; the table starts at request 7 = $960D)
                0x0D => run.Types3?.Boss.PictureMode != 1,
                _ => false,
            },
            Hud = StageHud.From(run),
            Boss3 = run.Types3?.Boss.View(), MapBlankPastTop = run.StageIndex == 2,
            Bg1HiddenLines = run.Types3 != null && run.Script.PaletteRequest == StageRun.Stage3SplitRequest ? run.HScroll.Quarter : 0,
            Bg2HLines = run.Lava == null ? null : [.. Enumerable.Range(0, 224).Select(row => run.Lava.ScrollAt(row))],
            Bg1BottomRow = run.Types5 != null && run.Enemies.SectionMode == Axelay.Core.Enemies.Stage5Boss.Type ? run.ShownQuarter : -1,
            Bg2Strip = run.Types5 != null && run.Enemies.SectionMode == Axelay.Core.Enemies.Stage5Boss.Type ? run.Types5.Boss.Bg2Strip : null,
            Bg1VLines = run.Types5 != null && run.Enemies.SectionMode == Axelay.Core.Enemies.Stage5Boss.Type ? run.Types5.Boss.Bg1VLines : null,
            SpriteOwners = ReferenceEquals(sprites, run.ShownSprites) ? run.ShownSpriteOwners : null,
        };
}
