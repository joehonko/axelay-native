using Axelay.Core.Objects;
using Axelay.Core.Player;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>What a handler leaves of its record: kept, or freed by the loop (type and mode word cleared).</summary>
public enum After { Keep, Free }

/// <summary>A type's code for one step: slot index and record; returns whether the loop keeps or frees the record.</summary>
public delegate After ObjectHandler(int slot, ObjectRecord record);

/// <summary>A type's set-up when the stage script creates it: the script record (type and argument).</summary>
public delegate void ObjectInit(ScriptRecord record);

/// <summary>
/// The enemies' two pools and the code they share (docs/enemy-findings.md sections 1-2):
/// <list type="bullet">
/// <item>pool A ($12B8, 32 records: enemy bullets and debris), loop $02:C4C8 before the ship, handlers by type ($04:B2C9);</item>
/// <item>pool B ($15B8, 28 records: enemies, bosses, explosions), loop $02:BE58 after the player objects (types below $10
/// are passed over), handlers by type ($04:B050); the stage script creates its objects here through the inits ($04:ADD7);</item>
/// <item>the common init $03:B613 with its placement modes, the hit-point scaling $02:B7AE, damage $02:BC3F, death $02:BC56
/// (score, sound, explosion), the explosions (types $12, $14, $16 on top-view stages) and the move helpers.</item>
/// </list>
/// Types without a ported handler go to <see cref="StandIn"/> (replays set them from the capture); the game leaves them be.
/// </summary>
public sealed class EnemySystem
{
    public const int PoolAFirst = 0x12B8, PoolACount = 32, PoolBFirst = 0x15B8, PoolBCount = 28;

    // explosion types on top-view stages ($11/$13/$15 + $5C)
    public const ushort SmallExplosion = 0x12, BurstExplosion = 0x14, LargeExplosion = 0x16;

    private readonly EnemyData _data;
    private readonly MotionTables _tables;
    private readonly Rng _rng;
    private readonly SceneryOffsets _offsets;
    private readonly Dictionary<int, ObjectHandler> _bulletHandlers = new(), _enemyHandlers = new();
    private readonly Dictionary<int, ObjectInit> _inits = new();
    private readonly Dictionary<int, Func<int, bool>> _portedStates = new();

    public ObjectPool PoolA { get; } = new(PoolAFirst, PoolACount);
    public ObjectPool PoolB { get; } = new(PoolBFirst, PoolBCount);

    public Score Score { get; }

    /// <summary>The ship (enemies aim at it and their deaths can give it a life).</summary>
    public Ship Ship { get; }

    /// <summary>Where enemies draw (the step's sprite list).</summary>
    public SpriteList? Sprites { get; set; }

    /// <summary>Stage 6: the camera, whose BG1 height $1E22 the final boss shakes (M5 step 12al2).</summary>
    public Stage.Stage6Camera? Camera6 { get; set; }

    /// <summary>The horizontal scroll in pixels ($1E20) and BG1's position ($1E22) this step (placement modes read them).</summary>
    public ushort ScrollPixels { get; set; }
    public ushort ScrollPosition { get; set; }

    /// <summary>$1E24: half the horizontal scroll (+ the range base), the second layer's sideways position (type $DD places by it).</summary>
    public ushort ScrollHalf { get; set; }

    /// <summary>The difficulty setting $1E3A (0-3): scales hit points ($02:B7AE).</summary>
    public int Difficulty { get; set; } = 1;

    /// <summary>Palette copies enemy code made this step (ROM source address, palette-buffer byte offset from $7E:2200, bytes);
    /// the palette itself comes in M4 step 10.</summary>
    public List<(int Source, int Offset, int Bytes)> PaletteCopies { get; } = [];

    /// <summary>BG1 tilemap writes enemy code queued this step ($03:EBCB, through the VRAM queue $00:AC7B): VRAM word address
    /// (relative to the BG1 tilemap), the DMA byte count (a fixed-source fill: an odd count leaves the last entry's high byte),
    /// the tile entry written (ground fortresses and the mid-boss erase themselves). Video memory only: the RAM tilemap the
    /// ground checks read keeps the tiles. For the picture (<see cref="Stage.StageRun.Bg1Cleared"/>).</summary>
    public List<(int Address, int Bytes, ushort Entry)> TileWrites { get; } = [];

    /// <summary>Palette blends $03:E233 asked for this step (colour list address in bank $01, weight 0-127), as applied to
    /// <see cref="Palette"/> by <see cref="Blend"/>.</summary>
    public List<(int List, int Weight)> PaletteBlends { get; } = [];

    /// <summary>The palette entries changed so far (the blends write here).</summary>
    public PaletteBuffer Palette { get; } = new();

    /// <summary>$03:E233 with the colour list at $01:<paramref name="list"/> (pack tables "blend" + address and its "Colours");
    /// leaves the last colour's doubled red sum in $9A.</summary>
    public void Blend(int list, int weight)
    {
        PaletteBlends.Add((list, weight & 0x7F));
        Scratch9A = Palette.Blend(_data.Table($"blend{list:X4}"), _data.Table($"blend{list:X4}Colours"), weight);
        Scratch94 = (ushort)Palette.SourceEnd;   // $03:E27B: the source pointer (type $CF reads it)
    }

    /// <summary>BG1 tilemap pieces from bank $1B enemy code asked for this step ($03:EB3F, the final boss's picture): the piece's
    /// address in bank $1B and the destination word the code passes in Y; decoded into <see cref="PictureWrites"/>.</summary>
    public List<(int Source, int Destination)> TilemapPieces { get; } = [];

    /// <summary>The BG1 tilemap entries <see cref="TilemapPieces"/> wrote this step (VRAM word relative to the BG1 tilemap, entry).
    /// Video memory only: the DMA goes from bank $1B straight to VRAM, the RAM tilemap the ground checks read keeps its tiles.</summary>
    public List<(int Word, ushort Entry)> PictureWrites { get; } = [];

    /// <summary>Tilemap entries enemy code queued this step for the side view's band tilemap at $3800 (VRAM word address, entry):
    /// type $A3's crusher paints its shaft a row at a time ($03:C906 through the VRAM queue $00:AC7B). Video memory only.</summary>
    public List<(int Word, ushort Entry)> BandTileWrites { get; } = [];

    /// <summary>
    /// $03:EB3F (rows of $20 words): the list at $1B:<paramref name="source"/> (pack table "finalBossPicture", from $1B:F318) is a
    /// byte count per row, 0 ends, $FF moves a row down; after the count a word below $100 skips that many entries ($03:EB73, the
    /// count includes it), then count / 2 entries go to consecutive words from <paramref name="destination"/>; each row moves
    /// the destination $20 words on. One DMA per row ($00:AC7B, mode 1: an odd count would leave a last low byte; none is odd).
    /// </summary>
    public void DrawPicture(int source, int destination)
    {
        TilemapPieces.Add((source, destination));
        var bytes = _data.Table("finalBossPicture");
        int Byte(int address) => bytes[address - PictureBase];
        int x = source, y = destination;
        while (true)
        {
            int count = Byte(x++);
            if (count == 0) return;
            if (count == 0xFF) { y += 0x20; continue; }
            int to = y, skip = Byte(x) | Byte(x + 1) << 8;
            Scratch94 = (ushort)y;   // $03:EB73: each drawn row leaves its start word in $94 (type $CF reads it)
            if (skip < 0x100) { to += skip; count -= 2; x += 2; }
            for (int i = 0; i < count / 2; i++)
                PictureWrites.Add((to + i & 0xFFFF, (ushort)(Byte(x + 2 * i) | Byte(x + 2 * i + 1) << 8)));
            x += count;
            y += 0x20;
        }
    }

    private const int PictureBase = 0xF318;

    /// <summary>The hull pieces stage 6's parts drew this step ($03:FB3A -> $03:EB3F): per layer (0 BG1, 1 BG2) the VRAM word relative to
    /// the layer's 64 x 64 tilemap and the entry. Video memory only (the RAM tilemaps the hull checks read keep their tiles).</summary>
    public List<(int Word, ushort Entry)>[] HullPictureWrites { get; } = [[], []];

    /// <summary>$03:EB3F with rows of $20 words from bank $1B <paramref name="source"/> (pack table hullPieces, $1B:F199-$F317; the list
    /// format of <see cref="DrawPicture"/>) to word <paramref name="destination"/> of layer <paramref name="layer"/>'s tilemap.</summary>
    public void DrawHullPiece(int layer, int source, int destination)
    {
        var bytes = _data.Table("hullPieces");
        int Byte(int address) => bytes[address - HullPiecesBase];
        int x = source, y = destination;
        while (true)
        {
            int count = Byte(x++);
            if (count == 0) return;
            if (count == 0xFF) { y += 0x20; continue; }
            int to = y, skip = Byte(x) | Byte(x + 1) << 8;
            Scratch94 = (ushort)(y + (layer << 12));   // $03:EB73: the row's start word ($04:B898 adds $1000 on BG2) stays in $94
            if (skip < 0x100) { to += skip; count -= 2; x += 2; }
            for (int i = 0; i < count / 2; i++)
                HullPictureWrites[layer].Add((to + i & 0xFFF, (ushort)(Byte(x + 2 * i) | Byte(x + 2 * i + 1) << 8)));
            x += count;
            y += 0x20;
        }
    }

    /// <summary>The word at bank $1B <paramref name="address"/> ($F199-$F1A1: the hatch $CE's piece pointers).</summary>
    public int HullPieceWord(int address)
    {
        var bytes = _data.Table("hullPieces");
        return bytes[address - HullPiecesBase] | bytes[address - HullPiecesBase + 1] << 8;
    }

    /// <summary>The piece pointer for +0E's bits 2-5 ($03:FB44: the word at $1B:F1F9 + (bits >> 1)).</summary>
    public int HullPiece(int bits)
    {
        var bytes = _data.Table("hullPieces");
        int i = (bits >> 1) + 0xF1F9 - HullPiecesBase;
        return bytes[i] | bytes[i + 1] << 8;
    }

    private const int HullPiecesBase = 0xF199;   // (the table starts with the hatches' pointers; the parts' at $F1F9)

    private const int TileStreamBase = 0xF9F5;

    /// <summary>The word at bank $1D address <paramref name="address"/> (the pack table "tiles1D": the pointer tables of the stage 5 tile
    /// pictures at $FDC4, $FDE4 and $FF38).</summary>
    public int TileStreamWord(int address)
    {
        var bytes = _data.Table("tiles1D");
        return bytes[address - TileStreamBase] | bytes[address - TileStreamBase + 1] << 8;
    }

    /// <summary>
    /// $02:F7EB (stage 5's cracks and vents): a tile picture from the stream at bank $1D address <paramref name="pointer"/> into video
    /// memory at the BG1 tilemap word <paramref name="address"/> (the DMA queue, $00:AC7B/$ACB6/$ACC1; the RAM tilemap the ground
    /// checks read is not touched). Entries (words) go to consecutive words; $00FE ends the run and a byte follows: the next run starts
    /// that many words after this one's start (a start with bit 11 set keeps only its low byte); $00FF ends the picture.
    /// </summary>
    public void DrawTileStream(int pointer, int address)
    {
        var bytes = _data.Table("tiles1D");
        int Byte(int a) => bytes[a - TileStreamBase];
        int x = pointer, start = address, y = address;
        while (true)
        {
            int word = Byte(x) | Byte(x + 1) << 8;
            x += 2;
            if (word == 0xFF) return;
            if (word == 0xFE)
            {
                int next = Byte(x++) + start & 0xFFFF;
                if ((next & 0x800) != 0) next &= 0xFF;
                start = y = next;
                continue;
            }
            PictureWrites.Add((y & 0xFFFF, (ushort)word));
            y++;
        }
    }

    /// <summary>$03:EB46 (stage 2's boss): a list of tilemap pieces from bank $1B (pack table stage2BossPicture) written to the
    /// mode-7 map's bytes (128 x 128) from <paramref name="destination"/>, rows of $80; no skip words in this width
    /// (docs/stage2-findings.md section 15).</summary>
    public void DrawMode7Piece(byte[] map, int source, int destination)
    {
        var bytes = _data.Table("stage2BossPicture");
        int Byte(int address) => bytes[address - Mode7PictureBase];
        int x = source, y = destination;
        while (true)
        {
            int count = Byte(x++);
            if (count == 0) return;
            if (count != 0xFF)
            {
                Scratch94 = (ushort)y;   // $03:EB73
                for (int i = 0; i < count; i++) map[y + i & 0x3FFF] = (byte)Byte(x + i);
                x += count;
            }
            y += 0x80;
        }
    }

    private const int Mode7PictureBase = 0xF750;

    /// <summary>Palette glows enemy code asked for this step ($03:D710: the colour list at $01:<c>List</c> brightened by a triangle
    /// of the clock), as applied to <see cref="Palette"/> by <see cref="Glow"/>.</summary>
    public List<(int List, int Clock)> PaletteGlows { get; } = [];

    /// <summary>$03:D710 with the glow list at $01:<paramref name="list"/> (pack tables "glow" + address and its "Colours") and the
    /// clock's low byte as $D6.</summary>
    public void Glow(int list, int clock)
    {
        PaletteGlows.Add((list, clock));
        Palette.Glow(_data.Table($"glow{list:X4}"), _data.Table($"glow{list:X4}Colours"), clock & 0xFF);
    }

    /// <summary>$1E1A: the main-screen layers the interrupt writes to $212C ($00:94CC, masked with $1D; bit 0 BG1). The stage's
    /// set-up writes $17 ($00:9D0C); the final boss $16 (BG1 off) at its start and its end, $17 while its picture shows.</summary>
    public int MainScreen { get; set; } = 0x17;

    /// <summary>HDMA channel 7 (BG1's per-line vertical scroll table, $7E:F000) switched off: the final boss writes $420C = $78
    /// ($03:D7AE, every step of its state 0), and nothing turns it back on during the stage, so BG1's vertical scroll is the
    /// register the NMI writes every frame, $1E22 - 1 ($00:931C), on every line.</summary>
    public bool Bg1Flat { get; set; }

    /// <summary>The stage's scrolling, sideways scroll, script (palette request $D2) and particle list: bosses take over the layers'
    /// positions, $0602 and the palette request, and throw sparks.</summary>
    public StageScroll? Scroll { get; set; }
    public HorizontalScroll? HScroll { get; set; }
    public ScriptReader? Script { get; set; }
    public EffectList? Effects { get; set; }

    /// <summary>The player objects (shots), which some enemies watch (type $7B jumps when one comes near).</summary>
    public PlayerObjects? Players { get; set; }

    /// <summary>Side view: the picture (band scrolls) and BG1's RAM tilemap (its fetch's protected rows), which type $79 sets.</summary>
    public SideViewPicture? Picture { get; set; }
    public SideViewGround? SideGround { get; set; }

    /// <summary>Stage 6's opening ($0600 = $95): the two hulls' ground ($04:B7B6); null otherwise.</summary>
    public HullGround? Hull { get; set; }

    /// <summary>The mode-2 band's table $063E-$067F (33 words; type $A5 writes it, $03:C758 copies and resets it each step).</summary>
    public ushort[] BandTable { get; } = new ushort[33];

    /// <summary>The direct-page scratch word $9A as the code that runs before an enemy left it (some enemy code reads its high
    /// byte $9B uninitialised): the ship-vs-enemy collision ($00:E3B1) writes the ship's X there.</summary>
    public ushort Scratch9A { get; set; }

    /// <summary>The direct-page scratch word $94 as the code that ran before left it (type $CF steers into it, $03:D2F5, and reads it two steps later).</summary>
    public ushort Scratch94 { get; set; }

    /// <summary>The stage section mode ($0600) as enemy code sets it (ground fortresses $2C, bosses).</summary>
    public int SectionMode { get; set; }

    /// <summary>$C0: a shade value type $87 sets while it rises (0-$7F; read by the picture code, M4 step 10).</summary>
    public int Shade { get; set; }

    /// <summary>$211B/$211C -> $2135 (the PPU multiplier, $03:B1ED): (signed 16 bits x unsigned 7 bits) / 256, 16 bits.</summary>
    public static ushort Multiply(ushort a, int b) => (ushort)((short)a * (b & 0x7F) >> 8);

    /// <summary>Sound commands pushed this step ($00:9C0E), in order; <see cref="SoundQueueReset"/> stands for the queue reset $00:9BD2.
    /// The run hands them to its sound queue.</summary>
    public List<int> Sounds { get; } = [];

    /// <summary>In <see cref="Sounds"/>: the queue reset ($00:9BD2, the ring holds $78 alone).</summary>
    public const int SoundQueueReset = -1;

    /// <summary>In <see cref="Sounds"/>: a set for the idle loop to load ($00:8115) with this bank-$01 list address.</summary>
    public static int SoundLoadDeferred(int list) => -0x10000 - list;

    /// <summary>Records whose type has no ported handler: (pool, slot). Replays set them from the capture.</summary>
    public Action<ObjectPool, int>? StandIn { get; set; }

    /// <summary>Script objects whose type has no ported init. Replays adopt what the original created at the end of the step.</summary>
    public Action<ScriptRecord>? StandInInit { get; set; }

    public EnemySystem(EnemyData data, MotionTables tables, Rng rng, SceneryOffsets offsets, Score score, Ship ship)
    {
        _data = data;
        _tables = tables;
        _rng = rng;
        _offsets = offsets;
        Score = score;
        Ship = ship;
        _enemyHandlers[SmallExplosion] = StepSmallExplosion;
        _enemyHandlers[BurstExplosion] = StepBurstExplosion;
        _enemyHandlers[LargeExplosion] = StepLargeExplosion;
        _enemyHandlers[0xA6] = StepShockwave;
        _enemyHandlers[0x66] = StepFire;
    }

    /// <summary>$5C = 0: a side-view stage (stage 2). The explosions are the types one below the top view's ($11 + $5C, $13 + $5C,
    /// $15 + $5C, $BB + $5C) with their own steps (flat, off screen past X + $800 >= $A000).</summary>
    public bool SideView { get; private set; }

    public void UseSideView()
    {
        SideView = true;
        _enemyHandlers.Remove(SmallExplosion);
        _enemyHandlers.Remove(BurstExplosion);
        _enemyHandlers.Remove(LargeExplosion);
        _enemyHandlers[SmallExplosion - 1] = StepSmallExplosionSide;
        _enemyHandlers[BurstExplosion - 1] = StepBurstExplosionSide;
        _enemyHandlers[LargeExplosion - 1] = StepLargeExplosionSide;
    }

    /// <summary>The explosion type for this view: the top view's type, or the one below it on a side-view stage ($5C = 0).</summary>
    public ushort Explosion(ushort topViewType) => (ushort)(SideView ? topViewType - 1 : topViewType);

    /// <summary>Whether this type's per-step code is ported (pool A types and pool B types are separate tables).</summary>
    public bool IsPorted(ObjectPool pool, int type) => (pool == PoolA ? _bulletHandlers : _enemyHandlers).ContainsKey(type);

    /// <summary>Whether a record's per-step code is ported, by type and its state byte +0F: one pool-B type can be several parts
    /// told apart by the state (the final boss), ported part by part (<see cref="RegisterParts"/>).</summary>
    public bool IsPorted(ObjectPool pool, int type, int state) =>
        IsPorted(pool, type) && (pool == PoolA || !_portedStates.TryGetValue(type, out var ported) || ported(state));

    public bool IsInitPorted(int type) => _inits.ContainsKey(type);

    /// <summary>$02:ACFF: both allocators start from the first record again.</summary>
    public void ResetPointers()
    {
        PoolA.ResetPointer();
        PoolB.ResetPointer();
    }

    /// <summary>$02:C4C8: every pool-A record with a type runs its handler.</summary>
    public void StepBullets() => StepPool(PoolA, _bulletHandlers, firstType: 0);

    /// <summary>$02:BE58: every pool-B record with a type of $10 or more runs its handler.</summary>
    public void StepEnemies() => StepPool(PoolB, _enemyHandlers, firstType: 0x10);

    private void StepPool(ObjectPool pool, Dictionary<int, ObjectHandler> handlers, int firstType)
    {
        for (int s = 0; s < pool.Count; s++)
        {
            var r = pool.Slots[s];
            if (r.IsFree || r.Kind < firstType) continue;
            Sprites?.SetOwner(pool == PoolA ? SpritePool.Bullets : SpritePool.Enemies, s, r.Kind);
            if (handlers.TryGetValue(r.Kind, out var handler) && IsPorted(pool, r.Kind, r.A >> 8))
            {
                if (handler(s, r) == After.Free) r.Free();
            }
            else StandIn?.Invoke(pool, s);
        }
    }

    /// <summary>The stage script created an object ($02:BECF -> $04:ADD7).</summary>
    public void Create(ScriptRecord record)
    {
        if (_inits.TryGetValue(record.Type, out var init)) init(record);
        else StandInInit?.Invoke(record);
    }

    // ---- shared code ----

    /// <summary>$02:B7AE: hit points by the difficulty setting (easy -1/4, normal, hard +1/4, harder +1/2), at least 1 unless
    /// the table says 0, at most 255.</summary>
    public int ScaleHitPoints(int hitPoints)
    {
        if (hitPoints == 0) return 0;
        int v = Difficulty switch
        {
            0 => hitPoints - (hitPoints >> 2),
            1 => hitPoints,
            2 => hitPoints + (hitPoints >> 2),
            _ => hitPoints + (hitPoints >> 1),
        };
        return v == 0 ? 1 : v >= 0x100 ? 0xFF : v;
    }

    /// <summary>$03:B613: allocates a pool-B record for a script object of <paramref name="kind"/> and sets it up: hitbox, scaled
    /// hit points, then the kind's placement mode (which also sets the type, except mode 7). Returns the slot, or -1 when the
    /// pool had no room from its pointer on.</summary>
    public int CreateOfKind(int kind, ScriptRecord record)
    {
        int s = PoolB.Allocate();
        if (s < 0) return -1;
        var r = PoolB.Slots[s];
        var k = _data.Kinds[kind];
        r.Mode = (ushort)(k.HalfWidth | k.HalfHeight << 8);
        r.Size = (byte)ScaleHitPoints(k.HitPoints);
        r.Hit = 0;   // stored as a word: the damage byte +05 is cleared too (a freed slot can still hold one)
        Place(r, k.Placement, record);
        return s;
    }

    // $01:EE75: the placement modes (positions in the original's units; the script argument is the record's word at +3)
    private void Place(ObjectRecord r, int mode, ScriptRecord record)
    {
        ushort typeAndArgLow = (ushort)(record.Type | (record.Argument & 0xFF) << 8);   // the record's word at +2
        int argLow = record.Argument & 0xFF;
        switch (mode)
        {
            case 0: break;                                                    // $03:B640: type only
            case 1: r.X = typeAndArgLow; r.Y = 0; Velocity(r, 0, 0x80); break; // $03:B679
            case 2: Velocity(r, 0, 0x100); break;                              // $03:B689 (no position)
            case 3: case 6: r.X = 0x8000; r.Y = typeAndArgLow; break;          // $03:B6AF
            case 4:                                                            // $03:B68E: aimed at the ship
                r.X = 0x8000; r.Y = typeAndArgLow;
                Velocity(r, Tables.VelocityBBAE(Angle(r.X >> 8, r.Y >> 8, Ship.X >> 8, Ship.Y >> 8)));   // $03:B56F, $02:BBAE
                break;
            case 5: r.Vx = 0xFF40; r.Vy = 0; r.X = 0x8000; r.Y = typeAndArgLow; break;   // $03:B6BB
            case 7: return;                                                   // $03:B648: nothing, not even the type
            case 8: case 9:                                                   // $03:B64A / $03:B660: X from the argument
            {
                int v = ((2 * argLow - ScrollPixels) & 0xFFFF) >> 1;
                ushort x = (ushort)((v & 0xFF) << 8 | v >> 8);
                r.X = mode == 9 ? (ushort)(x & 0x7F00) : x;
                r.Y = 0;
                Velocity(r, 0, 0x80);
                break;
            }
            case 10:                                                          // $03:B6C4: Y from the argument
            {
                int v = ((2 * record.Argument - ScrollPosition) & 0xFFFF) >> 1;
                r.X = 0x8000;
                r.Y = (ushort)((v & 0xFF) << 8 | v >> 8);
                r.E = (ushort)(r.Y & 1);
                break;
            }
            default: throw new NotSupportedException($"placement mode {mode}");
        }
        r.Kind = (ushort)record.Type;   // $03:B640
    }

    private static void Velocity(ObjectRecord r, ushort vx, ushort vy) { r.Vx = vx; r.Vy = vy; }
    private static void Velocity(ObjectRecord r, (ushort Vx, ushort Vy) v) { r.Vx = v.Vx; r.Vy = v.Vy; }

    /// <summary>$02:BC3F: takes the damage of this step (+05) off the hit points (+04, 8 bits); true when that leaves 0 or borrows
    /// (the record keeps the wrapped value, e.g. $FF).</summary>
    public static bool TakeDamage(ObjectRecord r)
    {
        if (r.Hit == 0) return false;
        bool dead = r.Hit >= r.Size;
        r.Size = (byte)(r.Size - r.Hit);
        r.Hit = 0;
        return dead;
    }

    /// <summary>$02:B91F: adds BCD points to the score, with a life and its sound at the extend.</summary>
    public void AddScore(int bcd)
    {
        if (Score.Add(bcd) > 0)
        {
            Ship.Lives++;
            Ship.DrawLives();   // $02:B97E
            Sounds.Add(0x4B);
        }
    }

    /// <summary>$02:BC56: the death of a pool-B record: score (and a life at the extend), sound, the parting bullet (explosion byte
    /// bit 7 while the rank has bit 7), then its explosion. Returns what
    /// the loop does with the record (explosions replace it in place and keep it).</summary>
    public After Die(int slot, ObjectRecord r)
    {
        var death = _data.DeathOf(r.Kind);
        AddScore(death.Score);
        if (death.Sound != 0) Sounds.Add(_data.DeathSounds[death.Sound]);
        if ((death.Explosion & 0x80) != 0 && (Rank & 0x80) != 0)
            Fire(r);   // $02:BC93: the parting bullet ($02:C327)
        return Explode(r, death.Explosion & 0x7F);
    }

    /// <summary>$02:BCA9's explosion kinds (also jumped to directly: the stage 2 boss's parts): the record becomes its explosion
    /// in place (kinds 1-3, 9) or makes one beside it (4); kind 0 keeps it as it is.</summary>
    public After Explode(ObjectRecord r, int kind)
    {
        switch (kind)
        {
            case 0: return After.Keep;                                         // $02:BE81
            case 1: Become(r, Explosion(SmallExplosion), 0x1C); return After.Keep;        // $02:BCC4
            case 2:                                                            // $02:BD5B
                Become(r, Explosion(BurstExplosion), 0x14);
                r.B = BurstOffset();
                r.C = BurstOffset();
                r.D = BurstOffset();
                return After.Keep;
            case 3: Become(r, Explosion(LargeExplosion), 0x18); return After.Keep;        // $02:BD0B
            case 4:                                                            // $02:BCDE: a small blast beside it, the record kept
            {
                int s = PoolB.Allocate();   // $02:AEAD
                if (s >= 0)
                {
                    var b = PoolB.Slots[s];
                    b.Kind = Explosion(SmallExplosion);
                    b.Mode = 0;
                    b.X = r.X;
                    b.Y = r.Y;
                    b.Vx = 0x1C;
                }
                return After.Keep;
            }
            case 5:                                                            // $02:BDC8: a burst blast beside it, the record kept
            {
                int s = PoolB.Allocate();
                if (s >= 0)
                {
                    var b = PoolB.Slots[s];
                    b.Kind = Explosion(BurstExplosion);
                    b.Mode = 0;
                    b.X = r.X;
                    b.Y = r.Y;
                    b.Vx = 0x14;
                    b.B = BurstOffset();
                    b.C = BurstOffset();
                    b.D = BurstOffset();
                }
                return After.Keep;
            }
            case 8:                                                            // $02:BD92: a wide burst in place, then a burst beside it ($02:BDC8)
                Become(r, Explosion(BurstExplosion), 0x14);
                r.B = WideBurstOffset();
                r.C = WideBurstOffset();
                r.D = WideBurstOffset();
                return Explode(r, 5);
            case 7:                                                            // $02:BE10: becomes a $93 (+1 on the top view) in place, timer 5, three burst offsets
                Become(r, (ushort)(0x93 + (SideView ? 0 : 1)), 5);
                r.B = BurstOffset();
                r.C = BurstOffset();
                r.D = BurstOffset();
                return After.Keep;
            case 9: Become(r, (ushort)(SideView ? 0xBB : 0xBC), 0x18); return After.Keep;   // $02:BE45
            case 6:                                                            // $02:BD25: a large blast beside it, the record kept
            {
                int s = PoolB.Allocate();
                if (s >= 0)
                {
                    var b = PoolB.Slots[s];
                    b.Kind = Explosion(LargeExplosion);
                    b.Mode = 0;
                    b.X = r.X;
                    b.Y = r.Y;
                    b.Vx = 0x18;
                }
                return After.Keep;
            }
            default: throw new NotSupportedException($"explosion kind {kind} ($02:BCA9)");
        }
    }

    /// <summary>The rank ($0374) as the last step left it (enemies read it).</summary>
    public int Rank { get; set; }

    // two signed byte offsets, -8..-1 (low byte, X) and -16..-1 (high byte, Y), from one random number
    public ushort BurstOffset() => (ushort)(_rng.Next() & 0x0F07 | 0xF0F8);

    // $02:BD92: twice as wide: (random & $1F0F) + $E8F8, one 16-bit add (the low byte's carry goes into the high byte)
    private ushort WideBurstOffset() => (ushort)((_rng.Next() & 0x1F0F) + 0xE8F8);

    private static void Become(ObjectRecord r, ushort type, ushort timer)
    {
        r.Kind = type;
        r.Mode = 0;
        r.Vx = timer;   // +0A: the explosion's timer
    }

    // ---- registration (the ported types add themselves) ----

    public void RegisterEnemy(int type, ObjectHandler handler) => _enemyHandlers[type] = handler;
    public void RegisterBullet(int type, ObjectHandler handler) => _bulletHandlers[type] = handler;
    public void RegisterInit(int type, ObjectInit init) => _inits[type] = init;

    /// <summary>Only records of <paramref name="type"/> whose state byte +0F passes <paramref name="ported"/> run the handler; the
    /// others go to <see cref="StandIn"/>.</summary>
    public void RegisterParts(int type, Func<int, bool> ported) => _portedStates[type] = ported;

    public EnemyData Data => _data;
    public MotionTables Tables => _tables;
    public Rng Rng => _rng;
    public SceneryOffsets Offsets => _offsets;

    /// <summary>The game clock ($D6) this step.</summary>
    public ushort Clock { get; set; }

    /// <summary>The ground objects collide with (stages 1 and 3), as the player objects see it.</summary>
    public IGroundTiles? Ground { get; set; }
    public IReadOnlyList<byte>? GroundTable { get; set; }

    /// <summary>The stage index ($1E62).</summary>
    public int StageIndex { get; set; }

    /// <summary>$02:BB12: the angle (0-255, a full turn) from (x1, y1) to (x2, y2), all bytes: by octant from the table
    /// $01:E121 and 32 steps of the smaller difference over the larger (the hardware divider).</summary>
    public int Angle(int x1, int y1, int x2, int y2)
    {
        int octant = 0;
        int dy = (y2 - y1) & 0xFF;
        if (dy == 0) return x1 >= x2 ? 0xC0 : 0x40;
        if ((dy & 0x80) != 0) { dy = (-dy) & 0xFF; octant++; }
        int dx = (x2 - x1) & 0xFF;
        if (dx == 0) return y2 >= y1 ? 0x80 : 0x00;
        if ((dx & 0x80) != 0) { dx = (-dx) & 0xFF; octant += 2; }
        int ratio;
        if (dx == dy) { octant *= 2; ratio = 0x1F; }
        else if (dx > dy) { octant *= 2; ratio = ((dy << 8) / dx & 0xFF) >> 3; }
        else { octant = octant * 2 + 1; ratio = ((dx << 8) / dy & 0xFF) >> 3; }
        int t = _data.Angles[octant];
        int doubled = (t << 1) & 0xFF;
        return (t & 0x80) != 0 ? (doubled - ratio + 0x1F) & 0xFF : (doubled + ratio) & 0xFF;
    }

    /// <summary>$02:BADB (top view): the angle from the object to 8 units above the ship.</summary>
    public int AngleToShip(ObjectRecord r) => Angle(r.X >> 8, r.Y >> 8, Ship.X >> 8, (Ship.Y >> 8) - 8 & 0xFF);

    /// <summary>$02:C2E9: an enemy fires an aimed bullet by chance (more often at a higher rank). Returns the carry the
    /// original leaves (callers that move next add it).</summary>
    public int MaybeFire(ObjectRecord e)
    {
        int threshold = Rank >> 4;
        int mask = (3 - (Rank & 3)) * 4 << 8 | 0x3FF;
        ushort r = _rng.Next();
        r = (ushort)(r << 8 | r >> 8);
        if ((r & mask) >= threshold) return 1;
        return Fire(e);
    }

    /// <summary>$02:C327: an aimed bullet (pool A type $5C + 1) unless the ship is too close; how close, the aim's precision and
    /// the speed table depend on the difficulty setting. Returns the carry left.</summary>
    /// <param name="borrowCarry">The carry the caller left for the distance tests.</param>
    /// <param name="aim">$02:C32A, the entry with the angle already chosen; null aims at the ship.</param>
    public int Fire(ObjectRecord e, int borrowCarry = 0, int? aim = null)
    {
        // the distance tests subtract with the borrow the caller left (carry 0: one more; $6E on stage 4 calls it after a CMP)
        bool Near(int a, int b, int half) => (ushort)(a - b - 1 + borrowCarry + half) < 2 * half;
        int dx = e.X, dy = e.Y;
        switch (Difficulty)
        {
            case 0 when SideView:   // $02:C349: only at a ship to the right; the CMP leaves no borrow for the distance tests
                if (e.X < Ship.X) return 0;
                if ((ushort)(dx - Ship.X + 0x1800) < 0x3000 && (ushort)(dy - Ship.Y - 1 + 0x3000) < 0x6000) return 0;
                break;
            case 0:   // $02:C345: only at a ship below
                if (e.Y >= Ship.Y) return 1;
                if (Near(dx, Ship.X, 0x1800) && Near(dy, Ship.Y, 0x3000)) return 0;
                break;
            case 1: if (Near(dx, Ship.X, 0x1000) && Near(dy, Ship.Y, 0x2000)) return 0; break;   // $02:C3B3
            case 2: if (Near(dx, Ship.X, 0x0C00) && Near(dy, Ship.Y, 0x1800)) return 0; break;   // $02:C40E
            default: if (Near(dx, Ship.X, 0x0800) && Near(dy, Ship.Y, 0x1000)) return 0; break;  // $02:C46B
        }
        int angle = aim is { } given && (given & 0x8000) == 0 ? given : SideView ? AngleToShipSide(e) : AngleToShip(e);   // $02:C314: a negative angle (bit 15: a turret's barrel word with a leftover high byte too) means "at the ship"
        // hard ($02:C434) and beyond hard ($02:C491) leave the angle in $94 (& $FC, & $FF) before the allocation; easy and normal do not
        // (type $B4 builds its next shot from it, M6 step 9)
        if (Difficulty == 2) Scratch94 = (ushort)(angle & 0xFC); else if (Difficulty >= 3) Scratch94 = (ushort)(angle & 0xFF);
        int s = PoolA.Allocate();
        if (s < 0) return 1;
        var b = PoolA.Slots[s];
        b.Kind = SideView ? AimedBulletSide : AimedBullet;
        b.Mode = 1;
        b.X = e.X;
        b.Y = e.Y;
        int carry;
        switch (Difficulty)
        {
            case 0:
            {
                var (vx, vy) = VelocityE529(angle & 0xF0);
                b.Vx = (ushort)((short)vx >> 1);
                b.Vy = (ushort)((short)vy >> 1);
                carry = vy & 1;
                break;
            }
            case 1:
            {
                var (vx, vy) = _tables.VelocityBBAE(angle & 0xF8);
                b.Vx = vx;
                b.Vy = vy;
                carry = _tables.SineE129[angle & 0xF8] & 1;   // left by the halving of vx in $02:BBAE
                break;
            }
            case 2:
            {
                var (vx, vy) = VelocityE529(angle & 0xFC);
                b.Vx = vx;
                b.Vy = vy;
                carry = 0;
                break;
            }
            default:
            {
                var (vx, vy) = _tables.VelocityE129(angle);
                b.Vx = vx;
                b.Vy = vy;
                carry = 0;
                break;
            }
        }
        return carry;
    }

    // $02:BBEF: velocity from the $01:E529 table (vx = table[a], vy = 2 x table[(a ^ $80) + $40])
    private (ushort Vx, ushort Vy) VelocityE529(int angle) =>
        ((ushort)_tables.SineE529[angle & 0xFF], (ushort)(_tables.SineE529[((angle ^ 0x80) + 0x40) & 0xFF] << 1));

    /// <summary>The aimed bullet's type on top-view stages ($5C + 1).</summary>
    public const ushort AimedBullet = 0x02;

    /// <summary>The aimed bullet's type on side-view stages ($5C + 1).</summary>
    public const ushort AimedBulletSide = 0x01;

    /// <summary>$02:BAF4 (side view): the angle from the object to the ship led by the scroll (X high + $0810 / 16), Y high bytes
    /// halved.</summary>
    public int AngleToShipSide(ObjectRecord r) =>
        Angle(r.X >> 8, r.Y >> 9, ((Scroll?.Bg1.Speed ?? 0) & 0xFF) / 16 + (Ship.X >> 8) & 0xFF, Ship.Y >> 9);

    /// <summary>$04:B732: the ground table's byte for the BG1 tile under the object (0 without a ground).</summary>
    public int GroundAt(ObjectRecord r)
    {
        if (Ground == null || GroundTable == null) return 0;
        int row = ((r.Y >> 8) + _offsets.GroundY & 0xFF) >> 2;
        int column = ((r.X >> 8) + _offsets.GroundX & 0xFC) >> 2;
        return GroundTable[Ground.EntryAt(column, row) & 0x3FF];
    }

    /// <summary>$03:B203: a pool-A record of <paramref name="type"/> at the object's position (its mode word counts up from what
    /// the slot held: 1 for a fresh one); -1 when the pool has no room from its pointer on.</summary>
    public int SpawnBullet(int type, ObjectRecord at)
    {
        int s = PoolA.Allocate();
        if (s < 0) return -1;
        var b = PoolA.Slots[s];
        b.Kind = (ushort)type;
        b.X = at.X;
        b.Y = at.Y;
        b.Mode++;
        return s;
    }

    /// <summary>$03:B27F: an aimed spread (pool A type 1 + $5C) by the difficulty ($01:EE67, pack table "midBossSpread": count,
    /// angle step), from 32 left of the ship's angle; none while the object's X has bit 15 set (stage 1's mid-boss, stage 2's
    /// boss).</summary>
    public void Spread(ObjectRecord r)
    {
        if ((r.X & 0x8000) != 0) return;
        int angle = Angle(r.X >> 8, r.Y >> 8, Ship.X >> 8, Ship.Y >> 8) - 0x20 & 0xFF;   // $03:B56F
        int entry = _data.Table("midBossSpread")[Difficulty & 3];
        for (int i = entry & 0xFF; i > 0; i--)
        {
            int s = SpawnBullet(SideView ? AimedBulletSide : AimedBullet, r);
            if (s < 0) return;
            var b = PoolA.Slots[s];
            (b.Vx, b.Vy) = _tables.VelocityBBAE(angle);   // $03:BDA7
            angle = angle + (entry >> 8) & 0xFF;
        }
        Sounds.Add(0x19);
    }

    /// <summary>$03:B243: places <paramref name="r"/> at <paramref name="from"/> moved by an offset word (low byte added to X's high
    /// byte, high byte to Y's); X's low byte is copied, Y's low byte stays what <paramref name="r"/> held.</summary>
    public static void PlaceAt(ObjectRecord r, ObjectRecord from, int offset)
    {
        r.X = (ushort)(((from.X >> 8) + (offset & 0xFF) & 0xFF) << 8 | from.X & 0xFF);
        r.Y = (ushort)(((from.Y >> 8) + (offset >> 8) & 0xFF) << 8 | r.Y & 0xFF);
    }

    /// <summary>$04:B821: the BG1 tilemap word address (relative to the tilemap: 64 x 64 entries in four 32 x 32 screens) of the
    /// tile at an object position, from the scroll positions ($1E20, $1E22).</summary>
    public int TilemapAddress(ushort x, ushort y)
    {
        int v = ((y >> 8) << 1) + ScrollPosition & 0x1F8;
        int rows = (v >> 8) << 11 | (v & 0xFF) << 2;
        int swapped = (x << 8 | x >> 8) & 0xFFFF;
        int w = (swapped << 1 & 0xFFFF) + ScrollPixels + (swapped >> 15);
        int column = (w & 0xFF) >> 3, right = w >> 8 & 1;
        return rows + (right << 10 | column) & 0xFFFF;
    }

    /// <summary>$03:D612: a small explosion (type $11 + $5C, 20 steps) in pool B at the object's position, if there is room.</summary>
    public void SmallBlastAt(ObjectRecord r)
    {
        int s = PoolB.Allocate();
        if (s < 0) return;
        var b = PoolB.Slots[s];
        b.Kind = Explosion(SmallExplosion);
        b.Mode = 0;
        b.Vx = 0x14;
        b.X = r.X;
        b.Y = r.Y;
    }

    /// <summary>$03:D69F: a fire (type $66) or, 1 in 8, a large blast in pool B near the object (random offsets, kept as its
    /// velocity), if there is room. Used by type $2C's wreck and the final boss's destruction.</summary>
    public void FireOrBlast(ObjectRecord at)
    {
        int s = PoolB.Allocate();
        if (s < 0) return;
        var f = PoolB.Slots[s];
        f.Vx = (ushort)((_rng.Next() & 0x1FFF) - 0x0F00);
        f.X = (ushort)(f.Vx + at.X);
        f.Vy = (ushort)((_rng.Next() & 0x3FFF) - 0x1F00);
        f.Y = (ushort)(f.Vy + at.Y);
        if ((_rng.Next() & 7) == 0)
        {
            f.Kind = Explosion(LargeExplosion);
            f.Vx = 0x14;
            Sounds.Add(0x45);
        }
        else
        {
            f.Kind = 0x66;
            f.A &= 0x00FF;   // +0F
            f.B &= 0xFF00;   // +10 (the word at +0F is cleared)
            Sounds.Add(5);
        }
    }

    /// <summary>$02:BD0B: the record becomes a large explosion (24 steps) in place, without score or sound.</summary>
    public static void Explode(ObjectRecord r) => Become(r, LargeExplosion, 0x18);

    /// <summary>$02:8C9E (bullets, not on stage index 4): is the BG1 tile under the object a ground tile?</summary>
    public bool OverGround(ObjectRecord r)
    {
        if (Ground == null || GroundTable == null) return false;
        int row = ((r.Y >> 8) + _offsets.GroundY & 0xFF) >> 2;
        int column = ((r.X >> 8) + _offsets.GroundX & 0xFC) >> 2;
        return GroundTable[Ground.EntryAt(column, row) & 0x3FF] != 0;
    }

    /// <summary>$00:E249: is the tile <paramref name="beside"/> units right of the object (8 bits, wrapping) a ground tile (any
    /// non-zero byte)? The row as <see cref="GroundAhead"/> with no offset.</summary>
    public bool GroundBeside(ObjectRecord r, int beside)
    {
        if (Ground == null || GroundTable == null) return false;
        int row = (((r.Y >> 9) + _offsets.GroundY) & 0xFF) >> 2;
        int column = ((beside + (r.X >> 8) & 0xFF) + _offsets.GroundX & 0xFC) >> 2;
        return GroundTable[Ground.EntryAt(column, row) & 0x3FF] != 0;
    }

    /// <summary>$02:8C63 (type $2B): as <see cref="OverGround"/>, but only on records whose address differs from $BA in bit 3
    /// (flipped every step, <see cref="SceneryOffsets.Alternate"/>): each record is checked every other step.</summary>
    public bool OverGroundAlternately(int slot, ObjectRecord r) =>
        ((PoolA.AddressOf(slot) ^ _offsets.Alternate) & 8) != 0 && GroundAt(r) != 0;

    /// <summary>$0850: a counter enemies take a phase from (type $8C: 1-8, back to 1 after 8).</summary>
    public int PhaseCounter { get; set; }

    /// <summary>$02:F83F: a tile picture at the BG1 tilemap word address <paramref name="address"/>: entry words from
    /// <paramref name="at"/> in <paramref name="picture"/> (bytes); $FE then a byte starts the next row that many entries after the
    /// row's start (a row 0 reached that way moves on to the screen below), $FF ends it. Each entry goes into the RAM tilemap
    /// ($04:FC7E, read by the ground checks) and to video memory (drawn through StageGround.Written).</summary>
    public void DrawTilePicture(int address, IReadOnlyList<int> picture, int at)
    {
        int row = address;
        while (true)
        {
            int word = picture[at] | picture[at + 1] << 8;
            at += 2;
            if (word == 0xFF) return;
            if (word == 0xFE)
            {
                int next = picture[at++] + row;
                row = ((next & 0x3E0) == 0 ? next + 0x400 : next) & 0xFFF;
                address = row;
                continue;
            }
            int column = (address & 0x1F) + ((address & 0x400) != 0 ? 32 : 0);
            int tileRow = (address >> 5 & 0x1F) + ((address & 0x800) != 0 ? 32 : 0);
            Ground?.Write(column, tileRow, (ushort)word);
            address++;
        }
    }

    /// <summary>$02:F8AE: rows of empty tile entries at the BG1 tilemap word address <paramref name="address"/>: a count byte (that many
    /// zero entries), then a byte: $FF ends, else the next row starts that many entries after this row's start (as <see cref="DrawTilePicture"/>).</summary>
    public void ClearTileRows(int address, IReadOnlyList<int> data, int at)
    {
        int row = address;
        while (true)
        {
            int count = data[at++];
            for (int i = 0; i < count; i++, address++)
            {
                int column = (address & 0x1F) + ((address & 0x400) != 0 ? 32 : 0);
                int tileRow = (address >> 5 & 0x1F) + ((address & 0x800) != 0 ? 32 : 0);
                Ground?.Write(column, tileRow, 0);
            }
            int step = data[at++];
            if (step == 0xFF) return;
            int next = step + row;
            row = ((next & 0x3E0) == 0 ? next + 0x400 : next) & 0xFFF;
            address = row;
        }
    }

    /// <summary>$02:F91F: a list of tile entries (a count byte, then that many words) at the BG1 tilemap word address <paramref name="address"/>
    /// (consecutive entries; same writes as <see cref="DrawTilePicture"/>).</summary>
    public void DrawTileList(int address, IReadOnlyList<int> list, int at)
    {
        int count = list[at++];
        for (int i = 0; i < count; i++, at += 2, address++)
        {
            int column = (address & 0x1F) + ((address & 0x400) != 0 ? 32 : 0);
            int tileRow = (address >> 5 & 0x1F) + ((address & 0x800) != 0 ? 32 : 0);
            Ground?.Write(column, tileRow, (ushort)(list[at] | list[at + 1] << 8));
        }
    }

    /// <summary>$00:E21C: is the tile <paramref name="ahead"/> units below the object a ground tile (any non-zero byte)? Unlike
    /// <see cref="OverGround"/> it halves the Y high byte before adding the ground offset ($B9).</summary>
    public bool GroundAhead(ObjectRecord r, int ahead)
    {
        if (Ground == null || GroundTable == null) return false;
        int row = ((((ahead + (r.Y >> 8)) & 0xFF) >> 1) + _offsets.GroundY & 0xFF) >> 2;
        int column = ((r.X >> 8) + _offsets.GroundX & 0xFC) >> 2;
        return GroundTable[Ground.EntryAt(column, row) & 0x3FF] != 0;
    }

    /// <summary>$02:AF18: moves with the scenery and the velocity, as one carry chain from <paramref name="carry"/> (Y: + $7C + vy,
    /// then X: + $7A + vx).</summary>
    public void MoveWithVelocity(ObjectRecord r, int carry)
    {
        int y = r.Y + _offsets.ShiftY + carry;
        carry = y >> 16;
        y = (y & 0xFFFF) + r.Vy + carry;
        carry = y >> 16;
        r.Y = (ushort)y;
        int x = r.X + _offsets.ShiftX + carry;
        carry = x >> 16;
        x = (x & 0xFFFF) + r.Vx + carry;
        r.X = (ushort)x;
    }

    /// <summary>$02:AF64: X + $7A + vx, then Y + vy + $7C, with +16 as Y's ninth bit (the velocity's sign and $7E's added in; two
    /// carry chains, as the original's saved flags).</summary>
    public void MoveWithVelocityWide(ObjectRecord r, int carryIn = 0)
    {
        int x = r.X + _offsets.ShiftX + carryIn;
        int carry = x >> 16;
        x = (x & 0xFFFF) + r.Vx + carry;
        carry = x >> 16;
        r.X = (ushort)x;
        int y = r.Y + r.Vy + carry;
        int carryVelocity = y >> 16;
        y = (y & 0xFFFF) + _offsets.ShiftY + carryVelocity;
        int carryShift = y >> 16;
        r.Y = (ushort)y;
        int top = r.E + ((r.Vy & 0x8000) != 0 ? 0xFFFF : 0) + carryShift;
        r.E = (ushort)((top & 0xFFFF) + _offsets.ShiftYSign + carryVelocity & 1);
    }

    /// <summary>$02:AF00: with the scenery only, +16 as Y's ninth bit (stage 4's camera).</summary>
    public void MoveWithSceneryWide(ObjectRecord r)
    {
        r.X = (ushort)(r.X + _offsets.ShiftX);
        int y = r.Y + _offsets.ShiftY;
        r.Y = (ushort)y;
        r.E = (ushort)(r.E + _offsets.ShiftYSign + (y >> 16) & 1);
    }

    /// <summary>$02:ACC9: an object above the visible area (ninth Y bit, or Y from $F000) has no hitbox and is not drawn; otherwise its hitbox is <paramref name="mode"/>.</summary>
    public static bool Show(ObjectRecord r, ushort mode)
    {
        if (r.E != 0 || r.Y >= 0xF000) { r.Mode = 0; return false; }
        r.Mode = mode;
        return true;
    }

    /// <summary>$02:BAAD: the angle from the object to the ship in screen terms on stage 4: X high bytes, heights with the camera $1E22, halved.</summary>
    public int AngleToShipWide(ObjectRecord r) =>
        Angle(r.X >> 8, ((r.E << 8 | r.Y >> 8) + ScrollPosition) >> 1 & 0xFF, Ship.X >> 8, ((Ship.Y >> 8) + ScrollPosition) >> 1 & 0xFF);

    /// <summary>$02:BBEF: velocity for an angle from the $01:E529 table.</summary>
    public (ushort Vx, ushort Vy) VelocityBullet(int angle) => VelocityE529(angle);

    /// <summary>The d-pad bits ($0F00) of the pad word through the pointer $F8.</summary>
    public int PadDirections { get; set; }

    /// <summary>The whole pad word $0E70 this step and the two fire buttons $0E74, $0E76 (stage 6's final boss copies them: M5 step 12al2).</summary>
    public int PadWord { get; set; }
    public int FireButton { get; set; }
    public int SecondFireButton { get; set; }

    // ---- moves ----

    /// <summary>$02:AEE9: with the scenery only (this step's shifts $7A/$7C).</summary>
    public void MoveWithScenery(ObjectRecord r)
    {
        r.Y = (ushort)(r.Y + _offsets.ShiftY);
        r.X = (ushort)(r.X + _offsets.ShiftX);
    }

    // ---- explosions ----

    // type $12, $02:C52F: a small blast, 7 frames by its timer ($8C3D - (timer & $FC))
    private After StepSmallExplosion(int slot, ObjectRecord r)
    {
        MoveWithScenery(r);
        if (r.Y >= 0xF000 || --r.Vx == 0) return After.Free;
        Sprites?.DrawLarge(0x8C3D - (r.Vx & 0xFC), r.X, r.Y);
        return After.Keep;
    }

    // type $16, $02:C586: a large blast drawn flat at the perspective height of its Y ($8C41)
    private After StepLargeExplosion(int slot, ObjectRecord r)
    {
        MoveWithScenery(r);
        if (r.Y >= 0xE000 || --r.Vx == 0) return After.Free;
        Sprites?.DrawFlatAll(0x8C41, r.X, _tables.Perspective[r.Y >> 8]);
        return After.Keep;
    }

    // type $14, $02:C63D: three blasts at the offsets the death drew (+10/+11, +12/+13, +14/+15), frames by the timer
    private After StepBurstExplosion(int slot, ObjectRecord r)
    {
        MoveWithScenery(r);
        if (r.Y >= 0xF000 || --r.Vx == 0) return After.Free;
        // the definition address: $8C35 - (timer & $1C), with the carry that addition leaves for the first offset
        int negated = (ushort)(~(r.Vx & 0x1C) + 1);
        int sum = negated + 0x8C35;
        int definition = sum & 0xFFFF, carry = sum >> 16;
        ushort[] offsets = [r.B, r.C, r.D];
        for (int i = 0; i < 3; i++)
        {
            int dx = (offsets[i] & 0xFF) << 8, dy = offsets[i] & 0xFF00;
            int x = dx + r.X + carry;
            carry = x >> 16;
            int y = dy + r.Y + carry;
            Sprites?.DrawAt(definition, (ushort)x, (ushort)y);
            definition += 4;   // CLC; ADC #4: no carry out
            carry = 0;
        }
        return After.Keep;
    }

    // ---- side view ($5C = 0) ----

    // type $11, $02:C4FD: the side view's small blast, drawn flat ($02:B19B)
    private After StepSmallExplosionSide(int slot, ObjectRecord r)
    {
        MoveWithScenery(r);
        if (OffSideScreen(r) || --r.Vx == 0) return After.Free;
        Sprites?.DrawFirstFlat(0x8C3D - (r.Vx & 0xFC), r.X, r.Y);
        return After.Keep;
    }

    // type $15, $02:C55D: the side view's large blast ($8C41, all pieces flat)
    private After StepLargeExplosionSide(int slot, ObjectRecord r)
    {
        MoveWithScenery(r);
        if (OffSideScreen(r) || --r.Vx == 0) return After.Free;
        Sprites?.DrawFlatAll(0x8C41, r.X, r.Y >> 8);
        return After.Keep;
    }

    // type $13, $02:C5BF: the three blasts of $14 drawn flat ($02:B1DB); the frame mask is $FC (the top view's $1C)
    private After StepBurstExplosionSide(int slot, ObjectRecord r)
    {
        MoveWithScenery(r);
        if (OffSideScreen(r) || --r.Vx == 0) return After.Free;
        int sum = (ushort)(~(r.Vx & 0xFC) + 1) + 0x8C35;
        int definition = sum & 0xFFFF, carry = sum >> 16;
        ushort[] offsets = [r.B, r.C, r.D];
        for (int i = 0; i < 3; i++)
        {
            int x = ((offsets[i] & 0xFF) << 8) + r.X + carry;
            carry = x >> 16;
            int y = (offsets[i] & 0xFF00) + r.Y + carry;
            Sprites?.DrawAtFlat(definition, (ushort)x, (ushort)y);
            definition += 4;
            carry = 0;
        }
        return After.Keep;
    }

    // the side-view explosions' bounds: X + $800 (16 bits) below $A000, no Y bound
    public static bool OffSideScreen(ObjectRecord r) => (ushort)(r.X + 0x800) >= 0xA000;

    /// <summary>$04:B786: bit 0 of the ground table's byte for the BG1 tile under the object on a side-view stage (BG1's RAM
    /// tilemap: row ($1E22 + Y high) / 8, column ($1E20 / 2 + X high) / 4; an empty tile is no ground).</summary>
    public bool SideGroundAt(ObjectRecord r)
    {
        if (Ground == null || GroundTable == null) return false;
        int row = ((ScrollPosition & 0xFF) + (r.Y >> 8) & 0xFF) >> 3;
        int column = ((ScrollPixels >> 1) + (r.X >> 8) & 0xFC) >> 2;
        int tile = Ground.EntryAt(column, row) & 0x3FF;
        return tile != 0 && (GroundTable[tile] & 1) != 0;
    }

    /// <summary>$02:8C2C (side view, the aimed bullet): the ground table's byte (any value) for the BG1 tile under the object, the Y
    /// high byte halved before the ground offset ($B8/$B9).</summary>
    public bool SideGroundUnderShot(ObjectRecord r)
    {
        if (Ground == null || GroundTable == null) return false;
        int row = ((r.Y >> 9) + _offsets.GroundY & 0xFF) >> 2;
        int column = ((r.X >> 8) + _offsets.GroundX & 0xFC) >> 2;
        return GroundTable[Ground.EntryAt(column, row) & 0x3FF] != 0;
    }

    // ---- the shockwave (type $A6) ----

    /// <summary>$03:BCBA (reached with the radius limit in A by types $A2, $8D (limit $40) and $36 ($20)): type $8D scores 80
    /// points and sounds $25, others sound 5; not hittable, 64 steps (+0E), radius +10 from 0; then the shockwave's step at once.</summary>
    public After BecomeShockwave(int slot, ObjectRecord r, int limit)
    {
        r.C = (ushort)limit;
        if (r.Kind == 0x8D)
        {
            AddScore(0x0008);
            Sounds.Add(0x25);
        }
        else Sounds.Add(5);
        r.Mode = 0;
        r.A = 0x40;
        r.B = 0;
        r.Kind = 0xA6;
        return StepShockwave(slot, r);
    }

    // type $66, $03:D628: an invisible fire: first update scales its velocity (high byte, sign extended, x 8); for 24 updates it
    // drifts with random jitter and leaves a small blast every 8th
    private After StepFire(int slot, ObjectRecord r)
    {
        if ((r.A >> 8) == 0)   // +0F
        {
            r.Vx = (ushort)((((r.Vx & 0x8000) != 0 ? 0xFF00 : 0) | (r.Vx << 1 & 0xFFFF) >> 8) << 3);
            r.Vy = (ushort)((((r.Vy & 0x8000) != 0 ? 0xFF00 : 0) | (r.Vy << 1 & 0xFFFF) >> 8) << 3);
            r.C = (ushort)(r.C & 0x00FF | 0x18 << 8);   // +13 = $18
            r.D &= 0xFF00;                               // +14 = 0
            int w = (r.A >> 8 | (r.B & 0xFF) << 8) + 1;  // INC of the word at +0F
            r.A = (ushort)(r.A & 0x00FF | (w & 0xFF) << 8);
            r.B = (ushort)(r.B & 0xFF00 | w >> 8 & 0xFF);
        }
        int left = (r.C >> 8) - 1 & 0xFF;
        r.C = (ushort)(r.C & 0x00FF | left << 8);
        if (left == 0) return After.Free;
        if ((left & 7) == 0) SmallBlastAt(r);
        ushort raw = _rng.Next();
        raw = (ushort)(raw << 8 | raw >> 8);
        r.X = (ushort)(r.X + (raw & 0x180) - 0x100);
        int y = r.Y + ((raw >> 2 & 0x300) - 0x200 & 0xFFFF);
        r.Y = (ushort)y;
        MoveWithVelocity(r, y >> 16);
        return After.Keep;
    }

    // type $A6, $03:BCE6: on odd counts the radius (+10) grows by 1 up to +12 and every hittable pool-B record within it
    // (|dx| < radius, |dy| / 2 < radius, high bytes) takes 2 damage; drawn as four pieces at random offsets
    private After StepShockwave(int slot, ObjectRecord r)
    {
        MoveWithScenery(r);   // $02:AEE9
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if ((r.A & 1) != 0)
        {
            int carry = r.B >= r.C ? 1 : 0;   // the CMP's carry reaches the first record's subtraction; the CPX leaves 0 for the rest
            if (carry == 0) r.B++;
            int radius = r.B & 0xFF, x = r.X >> 8, y = r.Y >> 8;
            foreach (var other in PoolB.Slots)
            {
                if (other.Mode != 0)
                {
                    int dx = (other.X >> 8) - x - (1 - carry) & 0xFF;
                    if ((dx & 0x80) != 0) dx = -dx & 0xFF;
                    if (dx < radius)
                    {
                        int dy = (other.Y >> 8) - y - 1 & 0xFF;   // the CMP that let it through leaves no carry
                        if ((dy & 0x80) != 0) dy = -dy & 0xFF;
                        if (dy >> 1 < radius) other.Hit = 2;
                    }
                }
                carry = 0;
            }
        }
        if (--r.A == 0) return After.Free;
        for (int piece = 4; piece >= 1; piece--)
        {
            // $03:D295: offsets from two random numbers (the unswapped state), masks $070F and $0F00 (the Y mask's low byte is the
            // scratch $8F, 0 through the stage in the capture: Hypothesis)
            _rng.Next();
            ushort px = (ushort)(((_rng.State & 0x070F) << 1) - 0x070F + r.X);
            _rng.Next();
            ushort py = (ushort)(((_rng.State & 0x0F00) << 1) - 0x0F00 + r.Y);
            if (SideView) Sprites?.DrawFlatAll(0x8C25 + 4 * piece, px, py >> 8);   // $5C = 0: $02:B143
            else Sprites?.DrawShip(0x8C25 + 4 * piece, px, py);                     // $02:AFC8
        }
        return After.Keep;
    }
}
