namespace Axelay.Assets.Pack;

// JSON shapes of a pack (docs/pack-format.md). All JSON is camelCase and indented; lists are written in a fixed order.

/// <summary>manifest.json</summary>
public sealed record Manifest(
    string Format,
    int Version,
    string Generator,
    string SourceRomSha1,
    bool Layer,
    SortedDictionary<string, string> Files,
    List<SkippedItem> Skipped)
{
    public const string FormatName = "axelay-pack";
    public const int CurrentVersion = 1;
}

public sealed record SkippedItem(string Item, string Reason);

/// <summary>palettes/*.json: the 256 colours of the 15-bit SNES palette, as #RRGGBB and raw.</summary>
public sealed record PaletteFile(string Name, List<string> Colours, List<int> Raw, List<int> RunTimeColours, string Note);

/// <summary>A tile sheet PNG described in stages/*/stage.json: indexed, 16 tiles per row, pixel = colour within the row.</summary>
public sealed record ChrSheetInfo(string File, int BitsPerPixel, int TileCount, string Source);

/// <summary>stages/&lt;name&gt;/stage.json</summary>
public sealed record StageFile(
    string Name,
    string Palette,
    string Script,
    SortedDictionary<string, ChrSheetInfo> Chr,
    List<StageLayerInfo> Layers,
    string? Scroll = null,
    string? Ground = null,
    List<TileLoadInfo>? TileLoads = null,
    int? Index = null,
    string? View = null,
    string? Sprites = null,
    string? Bg3 = null)
{
    /// <summary>`view` (M5): "top" (stage 1: the ship flies up, maps read from their last row back) or "side" (the ship flies
    /// right, maps read from column 0 to the right; the original's $5C = 0).</summary>
    public const string Top = "top", Side = "side";
}

/// <summary>
/// stage.json `tileLoads` (M4, optional): what script sub-command 8 loads, by its argument. `target` "bg" (BG1/BG2 tiles from
/// VRAM word $2000) or "obj" (sprite tiles from word $6000); tiles `firstTile` .. `firstTile + tileCount - 1` of that target
/// are replaced by tiles 0.. of the sheet `chr` (a key of `chr`); the others keep what they held.
/// Target "bg2map" (M5 step 9d): `entries` (`tileCount` tilemap words, no `chr`) replace BG2's 64x32 tilemap from word `firstTile` on
/// (stage 2's load 60 copies the HUD font there; BG2 then shows those bytes as map entries).
/// </summary>
public sealed record TileLoadInfo(int Argument, string Target, int FirstTile, int TileCount, string Chr, string Source, List<int>? Entries = null)
{
    public const string Bg = "bg", Obj = "obj", Bg2Map = "bg2map";
}

/// <summary>
/// stages/&lt;name&gt;/scroll.json (added in M2): how the stage scrolls and the per-line colours. Lines are screen lines
/// 0-223 of the original picture. Speeds are in 1/256 pixel per logic step.
/// </summary>
public sealed record ScrollFile(
    string Note,
    int SkyLines,
    int SkyScroll,
    List<ScrollLayer> Layers,
    int TriggerDistance,
    List<SpeedRampEntry> Ramps,
    List<int> Backdrop,
    List<int> Haze,
    int Brightness,
    int FadeStepsPerLevel,
    int Bg2HiddenFirstLine,
    int Bg2HiddenLastLine,
    int Bg1GroundHScrollLine,
    string TriggerLayer = "bg2",
    int HorizontalRange = 0,
    int HorizontalBase = 0,
    bool BackdropMaths = true,
    bool HazeSubtracts = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] LavaFile? Lava = null);

/// <summary>Stage 5's lava (docs/stage5-findings.md section 9): the colour rings the stage routine cycles through (5 words each,
/// $04:BFB7, $04:BF73, $04:E077) and the wave table's start phase (the low byte is what the sine reads).</summary>
public sealed record LavaFile(List<int> Pulse, List<int> Forward, List<int> Reverse, int FlatLines, int StartPhase, int StartPulseClock, int StartLavaClock);

/// <summary>One scrolling layer: <see cref="Curve"/> = per-line base of the vertical scroll (0 on the sky lines);
/// the speed at the stage start and after the per-stage trigger.</summary>
public sealed record ScrollLayer(string Name, List<int> Curve, int StartSpeed, int SpeedAfterTrigger);

/// <summary>A speed ramp of the stage script's sub-commands 24/25: target speed and signed step per logic step.</summary>
public sealed record SpeedRampEntry(int Target, int Step);

/// <summary>
/// One map layer. <see cref="Map"/> is a Tiled map (.tmj) of metatile cells; <see cref="Metatiles"/> the metatile file.
/// Rows are in memory order (row 0 = the far end of the stage); the game reads the map from <see cref="FirstRowRead"/>
/// towards row 0.
/// </summary>
public sealed record StageLayerInfo(
    string Name,
    string Map,
    string Metatiles,
    string Chr,
    int WidthInMetatiles,
    int RowCount,
    int FirstRowRead,
    string Note,
    string? Direction = null)
{
    /// <summary>`direction` (M5): "up" (rows in memory order, read from <see cref="FirstRowRead"/> towards row 0; the default)
    /// or "right" (side view: rows are screen rows top to bottom, columns run from the stage start at column 0).</summary>
    public const string Up = "up", Right = "right";
}

/// <summary>metatiles-*.json: per metatile number used by the map, its 16 tilemap entries (row by row, SNES format:
/// tile bits 0-9, palette row bits 10-12, priority bit 13, X flip bit 14, Y flip bit 15).</summary>
public sealed record MetatileFile(int TableStart, List<MetatileEntry> Metatiles);

public sealed record MetatileEntry(int Number, int[] Entries);

/// <summary>script.json</summary>
public sealed record ScriptFile(string Note, List<ScriptEntry> Records);

public sealed record ScriptEntry(string Address, int Position, int LevelFlags, string Kind, int Type, int Argument, string Bytes);

/// <summary>frames.json: sprite definitions with their pieces and, where it could be drawn, the frame image.</summary>
public sealed record FramesFile(string Note, List<SpriteDefinitionEntry> Definitions);

/// <summary>A sprite definition (bank $01): pieces, and the frame image for viewing. <see cref="PieceSize"/> (M3): 16, or 8 for the
/// definitions the small-sprite routines draw ($02:B5AE, $02:B5C7); <see cref="Use"/> (M3): what draws it.</summary>
public sealed record SpriteDefinitionEntry(string Address, int Flag, List<PieceEntry> Pieces, FrameImage? Frame, int PieceSize = 16,
    string? Use = null);

/// <summary>A 16x16 piece: top left at (object X + Dx, object Y + Dy); tile 0-511, palette 0-7 (sprite rows, CGRAM 128+).</summary>
public sealed record PieceEntry(int Dx, int Dy, int Tile, int Palette, int Priority, bool FlipX, bool FlipY);

/// <summary>Frame image: indexed PNG whose pixel value is the CGRAM index (0 = transparent); the object's point is at
/// (OriginX, OriginY) of the image.</summary>
public sealed record FrameImage(string File, int Width, int Height, int OriginX, int OriginY);

/// <summary>Minimal Tiled JSON map (orthogonal, one tile layer, one tileset), as written and read by packs.</summary>
public sealed record TiledMap(
    string Type,
    string Version,
    string Orientation,
    string Renderorder,
    int Width,
    int Height,
    int Tilewidth,
    int Tileheight,
    bool Infinite,
    int Nextlayerid,
    int Nextobjectid,
    List<TiledLayer> Layers,
    List<TiledTileset> Tilesets);

public sealed record TiledLayer(int Id, string Name, string Type, int Width, int Height, int X, int Y, double Opacity, bool Visible, List<long> Data);

public sealed record TiledTileset(int Firstgid, string Name, string Image, int Imagewidth, int Imageheight, int Tilewidth, int Tileheight, int Tilecount, int Columns, int Margin, int Spacing);

/// <summary>
/// tables.json (added in M3): the motion tables objects use, read by angle (0-255 = a full turn): three signed word tables
/// ($01:E129, $01:E329, $01:E529) and the perspective table ($01:E729, one byte per Y high byte).
/// </summary>
public sealed record ObjectTablesFile(string Note, List<int> SineE129, List<int> SineE329, List<int> SineE529, List<int> Perspective,
    string? WindLaser = null);

/// <summary>stages/&lt;name&gt;/ground.json (added in M3): one byte per BG1 tile number (0-1023): 0 nothing, 1 stops shots,
/// 2 stops shots and the tile is erased (and ground crawlers walk on it). `loads` (optional, M4): the bytes script sub-command
/// $0A writes into the table during the stage, by argument.</summary>
public sealed record GroundFile(string Note, List<int> Tiles, List<GroundLoadInfo>? Loads = null);

/// <summary>A block script sub-command $0A (<see cref="Argument"/>) writes into the ground table from <see cref="FirstTile"/> on.</summary>
public sealed record GroundLoadInfo(int Argument, int FirstTile, List<int> Tiles, string Source);

/// <summary>
/// sprites.json (added in M3): how sprite tiles 0-255 ("page 0", streamed and loaded per stage) are filled for the ship and its
/// weapons. Tile sheets are named as in stage.json `chr`.
/// </summary>
public sealed record SpritesFile(
    string Note,
    List<ShipFrameEntry> ShipFrames,
    List<SpriteUpload> StageUploads,
    List<WeaponGraphics> Weapons,
    EnemyCycle? EnemyCycle = null);

/// <summary>The enemies' animated tiles (M4): frame n (0 to Frames - 1, the cycle $62) is <see cref="TilesPerFrame"/> tiles from sheet
/// tile n x TilesPerFrame; its first <see cref="FirstCount"/> go to page tile <see cref="FirstTile"/>, the rest to
/// <see cref="SecondTile"/>.</summary>
public sealed record EnemyCycle(string Sheet, int Frames, int TilesPerFrame, int FirstTile, int FirstCount, int SecondTile);

/// <summary>Ship frame number $60: tiles 0-7 come from <see cref="Sheet"/> tiles FirstTile..+7 and tiles 16-23 from
/// FirstTile+16..+7; frame 1 (set at each spawn) fills tiles 8-15 and 24-31 the same way, which then stay; frame 0 streams
/// nothing.</summary>
public sealed record ShipFrameEntry(int Frame, string Sheet, int FirstTile);

/// <summary>Static page-0 tiles of the stage: Count tiles from <see cref="Sheet"/> tile SheetTile to page tile Tile.</summary>
public sealed record SpriteUpload(int Tile, int Count, string Sheet, int SheetTile);

/// <summary>A weapon's 32 graphics tiles, placed at page tile 32 x (slot + 1) for the slot it was chosen in.</summary>
public sealed record WeaponGraphics(int Id, string Sheet);

/// <summary>enemies.json (added in M4): enemy data tables (docs/enemy-findings.md section 2). `kinds`: per kind the hitbox
/// half sizes, hit points before the difficulty scaling and the placement mode ($01:EE8B); `deaths`: per object type from
/// `firstType` the score (BCD), the death sound entry and the explosion byte ($04:B3AE); `deathSounds` ($04:B398);
/// `angles` (the octant table $01:E121 of the angle routine $02:BB12).</summary>
public sealed record EnemiesFile(string Note, List<EnemyKindEntry> Kinds, int FirstType, List<EnemyDeathEntry> Deaths,
    List<int> DeathSounds, List<int> Angles, Dictionary<string, EnemyTableEntry>? Tables = null);

/// <summary>A small table enemy code reads: where it is in the ROM, what uses it, the values.</summary>
public sealed record EnemyTableEntry(string Address, string Use, List<int> Values);

public sealed record EnemyKindEntry(int HalfWidth, int HalfHeight, int HitPoints, int Placement);

public sealed record EnemyDeathEntry(int Score, int Sound, int Explosion);

/// <summary>hud.json (added in M4 step 10e, docs/enemy-findings.md section 13): the BG3 HUD at the top of the screen, as
/// tilemap entries (SNES BG word: tile in bits 0-9, palette bits 10-12, priority bit 13) of a 32-wide map drawn with the
/// font sheet `chr` (2bpp, palette p = colours 4p-4p+3). `fixed`: the entries written once at the stage start ("1P", "HI",
/// the trailing zeros); `score`, `hiScore`: six BCD digits from `column`, digit d shown as entry `digitBase` + d, leading
/// zeros as `blank`; `lives`: lives - 1 entries `entry` (at most `max`) from `column`, then `blank`; `icons`: per weapon slot
/// (0-2) a `width` x 2 block from `column` + slot x `width`, the entries by weapon id and state (0 plain, 1 selected, 2 lost,
/// 3 lost and selected; an empty list: no icon).</summary>
public sealed record HudFile(string Note, string Chr, int Blank, List<HudEntry> Fixed, HudNumber Score, HudNumber HiScore,
    HudLives Lives, HudIcons Icons);

public sealed record HudEntry(int Row, int Column, int Entry);

public sealed record HudNumber(int Row, int Column, int Digits, int DigitBase);

public sealed record HudLives(int Row, int Column, int Entry, int Max);

public sealed record HudIcons(int Row, int Column, int Width, List<List<List<int>>> ById);

/// <summary>
/// stages/&lt;name&gt;/bg3.json (M5, optional): a fixed BG3 picture below the HUD (stage 2's starfield, stage 4's water). `entries`: `rows` x
/// `columns` SNES BG words (2 bpp tiles: tile bits 0-9, palette p = colours 4p..4p+3, priority 13, flips 14/15) for screen
/// tile rows `firstRow` on; tile numbers from `firstTile` come from the sheet `chr` (sheet tile = number - firstTile), lower
/// ones from the HUD font (hud.json `chr`). `mapRows` (M5 step 12m, optional, default 32): the height of the BG3 tilemap in tiles
/// (stage 4: 64), where the vertical scroll wraps. `animation` (optional): rows rewritten by the game while playing.
/// </summary>
public sealed record Bg3File(string Note, string Chr, int FirstTile, int FirstRow, int Columns, int Rows, List<int> Entries,
    int? MapRows = null, Bg3Animation? Animation = null);

/// <summary>
/// bg3.json `animation` (M5 step 12m): `frames` (each `rows` x columns entries) replace the map rows `firstRow` .. + `rows` - 1;
/// frame = ((step counter + `counterOffset`) / `stepsPerFrame`) mod frame count, the step counter being the original's $C2
/// (stage 4's water surface: $00:CC29 copies $1E:FBA6 + 32 x (($C2 + 1) &amp; $0C), i.e. offset 1, 4 steps per frame).
/// </summary>
public sealed record Bg3Animation(int FirstRow, int Rows, int StepsPerFrame, int CounterOffset, List<List<int>> Frames, string Note);

/// <summary>
/// stages/&lt;name&gt;/scroll.json of a side-view stage (stage.json `view` "side"; M5 step 3): the layers' speeds (1/256 px per
/// logic step) at the start and after the trigger (BG2's position at least <see cref="TriggerDistance"/>), the ramps of
/// sub-commands 24/25, the fade, where a layer's map x is ((scroll + <see cref="MapXOffset"/>) mod 512 in the tilemap,
/// the starfield (<see cref="StarLines"/> per-line scrolls repeated from line <see cref="StarsFirstLine"/>), the gradient
/// (fixed colour BGR555 per screen line, added to <see cref="GradientLayer"/> while on) and the first line of the mode-2 band.
/// </summary>
public sealed record SideScrollFile(
    string Note,
    List<SideScrollLayer> Layers,
    int TriggerDistance,
    List<SpeedRampEntry> Ramps,
    int Brightness,
    int FadeStepsPerLevel,
    int MapXOffset,
    int StarLines,
    int StarsFirstLine,
    List<int> Gradient,
    string GradientLayer,
    int BandFirstLine,
    int FetchShift = 2,
    int Bg2StopDistance = 0,
    int? CameraStart = null,
    List<int>? WaterColours = null,
    Stage6PhaseData? Phases = null);

/// <summary>The scroll values of stage 6's two parts (docs/stage6-findings.md section 9, each read from the ROM operand named): the base part begins at
/// stage position <see cref="BaseStart"/> (`$00:EAF9`) with BG1 at <see cref="BaseBg1Speed"/> (`$EB77`) and BG2 at <see cref="BaseBg2Speed"/> (`$EB71`) from
/// BG1's position; at <see cref="BaseTrigger"/> (`$F9F7`) BG2 slows to <see cref="BaseBg2SpeedAfter"/> (`$FA03`); BG1's speed is <see cref="MainOffSpeed"/>
/// after script command `$1E` (`$02:C835`) and <see cref="MainOnSpeed"/> after `$1F` (`$02:C848`); BG2 stops at <see cref="Bg2StopPosition"/> (`$D01D`) and then creeps by
/// <see cref="Bg2Creep"/> (1/65536 px, `$D039`) a step.</summary>
public sealed record Stage6PhaseData(int BaseStart, int BaseBg1Speed, int BaseBg2Speed, int BaseTrigger, int BaseBg2SpeedAfter, int MainOffSpeed, int MainOnSpeed, int Bg2StopPosition, int Bg2Creep);

/// <summary>One layer of a side-view scroll.json.</summary>
public sealed record SideScrollLayer(string Name, int StartSpeed, int SpeedAfterTrigger);

/// <summary>
/// screens/&lt;name&gt;/screen.json (M6 step 2): a menu screen's picture as its set-up leaves it (title, set-up, weapon select,
/// continue). `palette` (pack path), `chr` (key -> sheet: `bg`, `font`, `obj-page0` = sprite tiles 0-255, `obj-page1` = 256-511),
/// `layers` (bg1..bg3 in the original's order), `mainLayers` (the original's main-screen bits: 1 BG1, 2 BG2, 4 BG3, 16 sprites),
/// `texts` (records of texts.json drawn over the maps at set-up, with the base entry their caller gives) and `entries` (single
/// map entries the set-up writes: a cursor, a picture). Texts and entries address the maps by VRAM word: a word belongs to the
/// layer whose `mapWord` .. `mapWord` + columns x rows - 1 holds it.
/// </summary>
public sealed record ScreenFile(string Name, string Note, string Palette, SortedDictionary<string, ChrSheetInfo> Chr,
    List<ScreenLayerInfo> Layers, int MainLayers, List<ScreenTextUse> Texts, List<ScreenEntryInfo> Entries);

/// <summary>
/// A screen layer: `entries` = `columns` x `rows` SNES BG words (tile bits 0-9, palette 10-12, priority 13, flips 14/15) row by
/// row; a 32 x 64 map is the original's two 32 x 32 screens one below the other. Tile n is sheet tile n + `tileOffset` of `chr`.
/// `mapWord`: where the original keeps the map in video memory (texts.json runs are given by that address).
/// </summary>
/// `tileSize` (optional, M6 step 5c): 16 for a layer of 16 x 16 tiles (tile n draws sheet tiles n, n + 1, n + 16, n + 17); missing = 8.
public sealed record ScreenLayerInfo(string Name, string Chr, int TileOffset, int MapWord, int Columns, int Rows, List<int> Entries, string Note,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? TileSize = null);

/// <summary>
/// screens/logo/logo.json (M6 step 5c): what the Konami logo's animation writes over its screen. `frames`: the beam's head, per frame
/// (the view's Frame 0-3) the map entries written from `frameWord` (text records $01:ECA7 with base $2C00); `rowLoads`: per palette
/// program number (the view's Hdma 1-3) the colours it copies from `firstColour` on.
/// </summary>
public sealed record LogoFile(string Note, int FrameWord, List<List<int>> Frames, List<LogoRowLoad> RowLoads);

/// <summary>One later palette program of the logo: its number (LogoView.Hdma), its ROM address, the first colour and the colours.</summary>
public sealed record LogoRowLoad(int Number, string Program, int FirstColour, List<int> Colours);

/// <summary>A text record (texts.json key) drawn with the base entry `base` (entry = character | base, below 256).</summary>
public sealed record ScreenTextUse(string Text, int Base, string Use);

/// <summary>A single map entry at a VRAM word.</summary>
public sealed record ScreenEntryInfo(int Word, int Value, string Use);

/// <summary>
/// texts.json (M6 step 2): the menu text records by ROM address (`records`) and the tables that choose among them (`tables`).
/// A record is runs: `word` (the VRAM word of the first character) and `entries`: below 256 a character (tile number, written as
/// character | the caller's base), 65536 and up a whole entry in its low 16 bits (the record set the high byte itself).
/// </summary>
public sealed record TextsFile(string Note, SortedDictionary<string, List<TextRunInfo>> Records, List<TextTableInfo> Tables);

public sealed record TextRunInfo(int Word, List<int> Entries);

/// <summary>A table of text records (`records`: texts.json keys, by index), or of map entries (`entries`, e.g. the button pictures).</summary>
public sealed record TextTableInfo(string Name, string Address, List<string> Records, string Note, List<List<int>>? Entries = null);

/// <summary>
/// screens/weapon/selection.json (M6 step 4): what the weapon select's logic reads and draws (RomTools WeaponSelect, bank $05).
/// `options[stage][slot]`: the weapon ids offered; `names[id]`: 16 font characters; `places[slot x 4 + option]`: BG1 map word of the
/// option's 4 x 4 picture; `pictures[id]`: its first map entry (16 consecutive tiles, 4 a row); `highs`: the high byte the picture's
/// entries get [not lit: first option, others; lit: first option, others]; `smallPictures[id][confirmed]`: 6 BG3 entries (3 a row) or
/// none; `previewTypes[id]` and `previews[type]` (8 x 7 BG1 entries at `previewWord`); `labels[ground]` ([offset, entry] pairs from
/// `labelWord`) and `ground[id]`; `stageCharacters` (STAGE at `stageWord`, the digit = stage + 2 at `stageWord` + 6); `glow[slot]`
/// (the blend list: source, buffer address, targets, 0) with `slotColours` (entries `firstSlotColour`..+5); `frame` and `ring`: sprite
/// definitions as [dy, dx, word] pieces; `window`: colour window 1 per picture line [left, right] (the HDMA table $01:82F3).
/// </summary>
public sealed record WeaponSelectionFile(string Note, List<List<List<int>>> Options, List<List<int>> Names, List<int> Places, List<int> Pictures,
    List<int> Highs, List<List<List<int>>> SmallPictures, List<int> PreviewTypes, int PreviewWord, List<List<int>> Previews, int LabelWord,
    List<List<int[]>> Labels, List<bool> Ground, int StageWord, List<int> StageCharacters, List<List<int>> Glow, int FirstSlotColour,
    List<int> SlotColours, List<int[]> Frame, List<int[]> Ring, List<int[]> Window);

/// <summary>
/// screens/continue/countdown.json (M6 step 4): what the continue screen's countdown draws (RomTools ContinueScreen). `ringRows`: ten rows of
/// 16 colours, row (step &amp; $F8) / 8 into entries 16-31 each step ($04:D6AF); `sparks`: per spark [x, y, set, variant] ($05:8882);
/// `sparkFrames`: 30 sprite definitions ([dy, dx, word] pieces; frame k of set s at 15 s + k; $04:EB37).
/// </summary>
public sealed record ContinueCountdownFile(string Note, List<List<int>> RingRows, List<int[]> Sparks, List<List<int[]>> SparkFrames);

/// <summary>screens/title/flyin.json (M6 step 5): the title fly-in's data: sparkles ($01:8409, 32 bytes: the entry of colour row 2 a sparkle
/// lights, by random &amp; 31) and the gold texture's sprite definition ($04:F577, [dy, dx, word] pieces, drawn by $05:91E7 at X $4000, Y $1F00).</summary>
public sealed record TitleFlyInFile(string Note, List<int> Sparkles, List<int[]> Gold);

/// <summary>screens/demo/demos.json (M6 step 5): the six demo recordings by stage.</summary>
public sealed record DemosFile(string Note, List<DemoInfo> Demos);

/// <summary>One demo: its header ($1E38, $1E3A, $56, $D6, $0330-$0351) and its (pad, steps) pairs, ending with one (0, 0) pair (the original
/// then holds no buttons for 65,536 steps).</summary>
public sealed record DemoInfo(int Stage, string Block, int RapidFire, int Difficulty, int Random, int Clock, List<int> Slots, List<int[]> Input);

/// <summary>
/// screens/intro/intro.json (M6 step 7): the intro story's data (mode 2, bank 5; RomTools IntroScreens, Core IntroScreen). `scenes`: per scene
/// (in the order the intro shows them) its screen (screens/intro-&lt;name&gt;/screen.json, video memory as its set-up leaves it), the
/// palette loads of its set-up (`target` = the fades' target $7E:2000, `live` = the shown palette $7E:2200; from `firstColour`), the BG
/// mode and the PPU words its set-up writes ($212C main, $212D sub, $2130, $2131). The rest are the tables the logic reads: `startTarget`
/// (the target as the boot leaves it), `cityLights` (city2's colour rows by step, $01:F75E into $04:D0C7), `planetBlue`, `planetRed`,
/// `planetDark` (16 colours each: $04:D2AB, $04:D5AD, $04:D68D), `cloudFade` ($04:DCFD), `cloudColours` (sets of 16, $04:DCBD + 32 n),
/// `cloudScript` ([step, value] pairs, $13:8B74; the last never reached), `frames` (sprite definitions by their bank-$04 address, as
/// [dy, dx, word] pieces).
/// </summary>
public sealed record IntroFile(string Note, List<IntroSceneInfo> Scenes, List<int> StartTarget, List<List<int>> CityLights, List<int> PlanetBlue,
    List<int> PlanetRed, List<int> PlanetDark, List<int> CloudFade, List<List<int>> CloudColours, List<int[]> CloudScript,
    SortedDictionary<string, List<int[]>> Frames);

/// <summary>One intro scene: its screen (screens/&lt;screen&gt;/screen.json), its set-up's palette loads, BG mode and PPU words.</summary>
public sealed record IntroSceneInfo(string Name, string Screen, List<IntroPaletteLoad> PaletteLoads, int Mode, int Main, int Sub, int MathControl,
    int Math, string Note);

/// <summary>Colours a palette program writes: into `target` ($7E:2000) or `live` ($7E:2200), from `firstColour` on.</summary>
public sealed record IntroPaletteLoad(string Into, int FirstColour, List<int> Colours);

/// <summary>
/// screens/ending/ending.json (M6 step 8): the ending's data (mode $0C, bank 4; RomTools EndingScreens, Core EndingScreen). `scenes`: as in
/// intro.json (ship: mode 7, pilot, staff: mode 7 with the ship's picture and the sprite font, earth). The tables the logic reads:
/// `shipColours` (80 colours into the shown palette from 128, $04:E227), `pilotText` ([map word, tile] the text writes, $13:8C00; tile bit 15:
/// one column), `staffPages` (16 pages of two 16-character lines, ASCII, $1A:F993), `hardText` (tile codes $01:F319-$F367: the hard ending's
/// lines and "CHALLENGE HARD MODE"), `easyText` (ASCII $01:F368, 22 characters), `staffColours` ($04:E953, 32), `staffColours2` ($04:E973, 16),
/// `starColours` ($04:CAD3, 33 colours: two rows of 16 swapped by the clock, and from $CAD5 the earth's 16), `earthColours` ($04:C9D5, 32),
/// `matrixAngles` and `matrixIndices` ($13:88E4, $13:88EC: 4 words each) and `matrixTable` ($13:88F4, 256 words) for the mode 7 matrix,
/// `frames` (large-piece definitions, as intro.json), `smallFrames` (8 x 8 piece definitions drawn by $05:9260, the same format), `shipPatches`
/// (the mode 7 map rows the ship's animation rewrites: four variants of [map index, tile]).
/// </summary>
public sealed record EndingFile(string Note, List<IntroSceneInfo> Scenes, List<int> ShipColours, List<int[]> PilotText, List<List<int>> StaffPages,
    List<int> HardText, List<int> EasyText, List<int> StaffColours, List<int> StaffColours2, List<int> StarColours, List<int> EarthColours,
    List<int> MatrixAngles, List<int> MatrixIndices, List<int> MatrixTable, SortedDictionary<string, List<int[]>> Frames,
    SortedDictionary<string, List<int[]>> SmallFrames, List<List<int[]>> ShipPatches);

/// <summary>
/// sound.json (M7 step 1): the sound sets the game uploads into the sound chip (docs/sound-findings.md sections 1-2; RomTools SoundSets).
/// `pieces`: each distinct piece of data once (`file` sound/&lt;name&gt;.bin, unpacked; `source` its ROM address, `packed` whether the ROM keeps
/// it as a ring-decompressor stream). `sets`: by list address (`$01:xxxx`), the pieces written in order at their sound-chip `destination`.
/// `bootSet` is the one uploaded through the boot ROM at power-on; the others go through the driver's receiver. `stages` (by stage index:
/// set and music command), `script` (script sub-command 1: argument -> set), `songs` (id, music command, set).
/// `bootRom` (M10 step 3b): the pack file holding the sound chip's 64-byte boot ROM (not part of the game ROM; a pack without it is outdated).
/// </summary>
public sealed record SoundFile(string Note, string BootSet, List<SoundPieceInfo> Pieces, SortedDictionary<string, List<SoundSetEntryInfo>> Sets,
    List<SoundStageInfo> Stages, List<SoundScriptInfo> Script, List<SoundSongInfo> Songs, string? BootRom = null);

public sealed record SoundPieceInfo(string Name, string File, string Source, bool Packed, int Length);

public sealed record SoundSetEntryInfo(int Destination, string Piece);

/// <summary>$01:8354 + 4 x stage index: the set, the music command queued after it, and the fourth byte (not read by $00:A0F0).</summary>
public sealed record SoundStageInfo(int Index, string Set, int Music, int Fourth);

public sealed record SoundScriptInfo(int Argument, string Set);

/// <summary>$01:859A: id, music command, set (Hypothesis: the set-up screen's sound test).</summary>
public sealed record SoundSongInfo(int Id, int Music, string Set);
