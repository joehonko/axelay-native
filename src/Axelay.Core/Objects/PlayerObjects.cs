namespace Axelay.Core.Objects;

/// <summary>The original's sprite routines a draw goes through (the renderer maps them in M3 step 7).</summary>
public enum DrawRoutine
{
    /// <summary>$02:B5AE</summary>
    B5AE,
    /// <summary>$02:B5C7</summary>
    B5C7,
    /// <summary>$02:B37C (with the palette offset $92)</summary>
    B37C,
    /// <summary>$02:B3E0</summary>
    B3E0,
    /// <summary>$02:B034 (with the palette offset $92)</summary>
    B034,
}


/// <summary>The BG1 tile entries under objects (the original's RAM tilemap $7E:4000: 64 entries per row, 64 rows).</summary>
public interface IGroundTiles
{
    ushort EntryAt(int column, int row);

    /// <summary>The ground check cleared this tilemap entry (ground byte 2).</summary>
    void Erase(int column, int row);

    /// <summary>Enemy code wrote this tilemap entry into the RAM tilemap ($04:FC7E: type $8C's pictures).</summary>
    void Write(int column, int row, ushort entry);
}

/// <summary>
/// The player-object pool ($1018-$12B7, 28 records: shots, sparks, the bomb and its blast) and its loop ($02:98E9 ->
/// $02:9B62; docs/ship-findings.md section 6b). Each step only every second record runs, so each object moves every other
/// step. Stage 1's object kinds are ported; others throw.
/// </summary>
public sealed partial class PlayerObjects
{
    public const int Count = 28;
    public const int FirstAddress = 0x1018, RecordSize = 24;

    public const ushort Shot = 4, SideShot = 5, Shot6 = 6, LaserShot = 7, SpreadShot = 8, Spark = 9, Bomb = 0x0C,
        Fragment = 0x11, Blast = 0x12;

    /// <summary>The unlockable weapons' kinds (M6 step 6, PlayerObjectsWeapons.cs): the wind laser's beam, the explosion bomb, the
    /// cluster bomb, the explosion bomb's fireballs, the morning star's orbs, the needle cracker's needles.</summary>
    public const ushort WindBeam = 0x0A, ExplosionBomb = 0x0B, ClusterBomb = 0x0E, Fireball = 0x10, Orb = 0x13, Needle = 0x14;

    private readonly MotionTables _tables;

    public MotionTables Tables => _tables;
    private readonly Rng _rng;
    private readonly SceneryOffsets _offsets;

    public ObjectRecord[] Slots { get; } = Enumerable.Range(0, Count).Select(_ => new ObjectRecord()).ToArray();

    /// <summary>The particle list (a spread shot that hits leaves sparks).</summary>
    public EffectList? Effects { get; set; }

    /// <summary>Where the objects draw (the step's sprite list, after the ship's sprites).</summary>
    public SpriteList? Sprites { get; set; }

    /// <summary>The stage's ground: the tilemap and the per-tile table (0 nothing, 1 stops shots, 2 stops and erases). Null
    /// when the stage has no ground check (only stages 1 and 3 have one).</summary>
    public IGroundTiles? Ground { get; set; }

    /// <summary>Stage 6's opening ($0600 = $95): the shots check the two hulls instead ($02:9971; null otherwise).</summary>
    public Stage.HullGround? Hull { get; set; }

    /// <summary>Stage 6 section mode $95 (the opening hull): the shots meet the hull by another routine (step 12aj); the plain BG1 tile checks are off.</summary>
    public bool GroundOff { get; set; }
    public IReadOnlyList<byte>? GroundTable { get; set; }

    /// <summary>Tiles erased by the ground check this step (column, row of the BG1 tilemap); stage 1 has none.</summary>
    public List<(int Column, int Row)> ErasedTiles { get; } = [];

    /// <summary>(M7) The sound commands the objects pushed this step ($00:9C0E), in order; the run hands them to its queue and clears them.</summary>
    public List<int> Sounds { get; } = [];

    /// <summary>Per weapon id (1-11), the tile offset its shots' draw routines add ($033A + 2 x (id - 1)): the first sprite tile of
    /// the slot the weapon was chosen in, 32 x (slot + 1) (weapon screen $05:9AB9; docs/ship-findings.md section 7).</summary>
    public ushort[] WeaponTileOffsets { get; } = new ushort[12];

    private ushort PaletteOffset033C => WeaponTileOffsets[2];
    private ushort PaletteOffset033E => WeaponTileOffsets[3];
    private ushort PaletteOffset0346 => WeaponTileOffsets[7];

    public PlayerObjects(MotionTables tables, Rng rng, SceneryOffsets offsets)
    {
        _tables = tables;
        _rng = rng;
        _offsets = offsets;
    }

    public static int SlotOf(int address) => (address - FirstAddress) / RecordSize;
    public static int AddressOf(int slot) => FirstAddress + slot * RecordSize;

    /// <summary>$02:AE4F: the first free record among <paramref name="count"/> from <paramref name="firstSlot"/>, or -1.</summary>
    public int Allocate(int firstSlot, int count)
    {
        for (int s = firstSlot; s < firstSlot + count; s++)
            if (Slots[s].IsFree) return s;
        return -1;
    }

    /// <summary>$00:BE64: a spark near the ship at random offsets; false when the pool is full.</summary>
    public bool SpawnSpark(ushort shipX, ushort shipY, out ObjectRecord spark)
    {
        int s = Allocate(0, Count);
        spark = s < 0 ? null! : Slots[s];
        if (s < 0) return false;
        spark.Kind = Spark;
        spark.Mode = 0x0804;
        spark.Size = 2;
        spark.Hit = 0;
        if (SideView)
        {
            // $00:BE8A: +-8 both ways, drifting left
            spark.X = (ushort)(shipX + ((_rng.Next() & 0x0FFF) - 0x0800));
            spark.Y = (ushort)(shipY + ((_rng.Next() & 0x0FFF) - 0x0800));
            spark.Vx = 0xFE00;
            spark.Vy = 0;
        }
        else
        {
            spark.X = (ushort)(shipX + ((_rng.Next() & 0x07FF) - 0x0400));
            spark.Y = (ushort)(shipY + ((_rng.Next() & 0x0FFF) - 0x0800));
            spark.Vx = 0;
            spark.Vy = 0x0200;
        }
        spark.A = 0;
        spark.B = 0;
        return true;
    }

    /// <summary>One step of the loop ($02:9B62) with the game clock of this step.</summary>
    public void Step(ushort clock)
    {
        ErasedTiles.Clear();
        _clock = clock;
        if (SideView)
        {
            StepSide(clock);
            return;
        }
        for (int s = (clock & 1) != 0 ? 0 : 1; s < Count; s += 2)
        {
            var r = Slots[s];
            if (r.IsFree) continue;
            if (Ground != null && GroundTable != null && r.Mode != 0) CheckGround(r);
            Sprites?.SetOwner(SpritePool.PlayerObjects, s, r.Kind);
            Run(s, r);
        }
    }

    // $02:9B89-$9C0B: the BG1 tile under the object; 1 = hit, 2 = hit and the tile is erased
    private void CheckGround(ObjectRecord r)
    {
        int xHigh = r.X >> 8;
        if (xHigh >= 0x80) return;
        int row = ((r.Y >> 8) + _offsets.GroundY & 0xFF) >> 2;
        int column = ((xHigh + _offsets.GroundX) & 0xFC) >> 2;
        int flag = GroundTable![Ground!.EntryAt(column, row) & 0x3FF];
        if (flag == 0) return;
        if (flag == 2)
        {
            ErasedTiles.Add((column, row));
            Ground.Erase(column, row);
        }
        if (flag is 1 or 2) r.Hit = 0xFF;
    }

    /// <summary>$00:E21C: is the tile <paramref name="ahead"/> units ahead of the object a ground tile (any non-zero flag)?</summary>
    private bool ProbeGround(ObjectRecord r, int ahead)
    {
        if (GroundOff || Ground == null || GroundTable == null) return false;
        int row = ((((ahead + (r.Y >> 8)) & 0xFF) >> 1) + _offsets.GroundY & 0xFF) >> 2;
        int column = (((r.X >> 8) + _offsets.GroundX) & 0xFC) >> 2;
        return GroundTable[Ground.EntryAt(column, row) & 0x3FF] != 0;
    }

    private void Run(int s, ObjectRecord r)
    {
        switch (r.Kind)
        {
            case Shot or Shot6: StepStraightShot(s, r, 0xDF15); break;
            case SideShot: StepSideShot(s, r); break;
            case LaserShot: StepLaserShot(s, r); break;
            case SpreadShot: StepSpreadShot(s, r); break;
            case Spark: StepSpark(s, r); break;
            case Bomb: if (r.Mode != 0) StepBomb(s, r); else StepBombTrail(s, r); break;
            case Fragment: StepFragment(s, r); break;
            case Blast: StepBlast(s, r); break;
            case WindBeam: StepWindBeam(r); break;
            case ExplosionBomb: StepExplosionBomb(s, r); break;
            case ClusterBomb: StepClusterBomb(r); break;
            case Fireball: StepFireball(r); break;
            case Orb: StepOrb(r); break;
            case Needle: StepNeedle(r); break;
            default: throw new NotSupportedException($"player object type ${r.Kind:X2} in slot {s} is not ported");
        }
    }

    // ---- moves (the carry chains of the 65816 code are kept: entering a handler the carry is 0) ----

    /// <summary>$02:AB21: Y += vy, X += scenery X + vy's carry, then + vx with that carry.</summary>
    private int MoveWithScenery(ObjectRecord r, int carry = 0)
    {
        int y = r.Y + r.Vy + carry;
        r.Y = (ushort)y;
        int x = r.X + _offsets.X + (y >> 16);
        int x2 = (ushort)x + r.Vx + (x >> 16);
        r.X = (ushort)x2;
        return x2 >> 16;
    }

    /// <summary>$02:AB03: scenery only.</summary>
    private void MoveScenery(ObjectRecord r)
    {
        r.Y = (ushort)(r.Y + _offsets.Y);
        r.X = (ushort)(r.X + _offsets.X);
    }

    private void Draw(ObjectRecord r, int definition, DrawRoutine routine, ushort palette = 0, int carry = 0)
    {
        var sprites = Sprites;
        if (sprites == null) return;
        switch (routine)
        {
            case DrawRoutine.B5AE: sprites.DrawSmall(definition, r.X, r.Y, firstPieceOnly: false); break;
            case DrawRoutine.B5C7: sprites.DrawSmall(definition, r.X, r.Y, firstPieceOnly: true); break;
            case DrawRoutine.B3E0: sprites.DrawLarge(definition, r.X, r.Y); break;
            case DrawRoutine.B034: sprites.DrawFlat(definition, r.X, r.Y, palette); break;
            case DrawRoutine.B37C: sprites.DrawCentred(definition, r.X, r.Y, palette, carry); break;
        }
    }

    private static bool OffScreen(ObjectRecord r) => r.Y >= 0xF000 || r.X >= 0x9000;

    // ---- kinds ----

    // types 4 and 6, $02:9D25 (the lost-weapon shot)
    private void StepStraightShot(int s, ObjectRecord r, int definition)
    {
        MoveWithScenery(r);
        if (r.Y >= 0xF000 || r.Hit != 0) { r.Free(); return; }
        Draw(r, definition, DrawRoutine.B5AE);
    }

    // type 7, $02:A83B (weapon 2): the frame depends on the height on screen (perspective table, Y high byte / 18)
    private void StepLaserShot(int s, ObjectRecord r)
    {
        MoveWithScenery(r);
        if (r.Y >= 0xF000 || r.Hit != 0) { r.Free(); return; }
        int yHigh = r.Y >> 8;
        int definition = (ushort)(0x8891 + 4 * (9 - yHigh / 0x12));
        Sprites?.DrawFlat(definition, r.X, (ushort)(_tables.Perspective[yHigh] << 8), PaletteOffset033C);
    }

    // type 8, $02:9CAF (weapon 3): straight move without the scenery offset; A = angle (frame)
    private void StepSpreadShot(int s, ObjectRecord r)
    {
        int y = r.Y + r.Vy;
        r.Y = (ushort)y;
        r.X = (ushort)(r.X + r.Vx + (y >> 16));
        if (OffScreen(r)) { r.Free(); return; }
        if (r.Hit != 0) { Effects?.Spray(r); r.Free(); return; }   // $00:C636: sparks
        Draw(r, 0x87D5 + (((r.A + 8) & 0xF0) >> 2), DrawRoutine.B37C, PaletteOffset033E);
    }

    // type 5, $02:9F21 (second fire of weapons 2 and 3): sideways for A's high byte updates (or until the ground is ahead),
    // then straight up; when hit it stops and explodes over B
    private void StepSideShot(int s, ObjectRecord r)
    {
        MoveWithScenery(r);
        if (OffScreen(r)) { r.Free(); return; }
        if (r.B != 0)
        {
            Draw(r, 0xDEFD + (r.B & 0xFC), DrawRoutine.B5AE);
            r.B += 2;
            if (r.B == 0x13) r.Free();
            return;
        }
        if (r.Hit != 0)
        {
            r.B++;
            r.Mode = 0;
            r.Vx = 0;
            r.Vy = 0;
            return;
        }
        if ((r.A & 1) == 0)
        {
            bool turn = ProbeGround(r, 8);
            if (!turn)
            {
                int high = ((r.A >> 8) - 1) & 0xFF;
                r.A = (ushort)(high << 8 | (r.A & 0xFF));
                turn = high == 0;
            }
            if (!turn)
            {
                Draw(r, 0xDF19, DrawRoutine.B5AE);
                return;
            }
            r.A = (ushort)(r.A & 0xFF00 | 1);
            r.Vy = 0xF800;
            r.Vx = 0;
        }
        r.E = (ushort)(r.E & 0xFF00 | ((r.E + 1) & 0xFF));
        Draw(r, 0xDF19 + ((r.E & 1) << 2), DrawRoutine.B5AE);
    }

    // type 9, $02:9DE9 (sparks): animation by A (0-6)
    private void StepSpark(int s, ObjectRecord r)
    {
        MoveWithScenery(r);
        if (OffScreen(r)) { r.Free(); return; }
        switch (r.A)
        {
            case 0:
                if (++r.B == 20) { r.Free(); return; }
                Draw(r, 0xDEFD + (r.B & 0x1C), DrawRoutine.B5C7);
                break;
            case 1 or 2:
                if (++r.B == 20) { r.Free(); return; }
                Draw(r, (r.B & 4) + r.C, DrawRoutine.B5C7);
                break;
            case 3 or 4:
                r.Vy += 0x20;
                Draw(r, r.C, DrawRoutine.B3E0);
                break;
            case 5:
                r.Vy += 0x18;
                Draw(r, r.C, DrawRoutine.B5AE);
                break;
            case 6:
                r.Vy -= 0x19;   // SBC #$18 with the carry clear
                Draw(r, r.C, DrawRoutine.B5C7);
                break;
            default:
                throw new NotSupportedException($"spark animation {r.A} is not ported");
        }
    }

    // type $0C with a mode word, $02:A199 (weapon 7's bomb): sways by the sine of C and climbs faster and faster
    private void StepBomb(int s, ObjectRecord r)
    {
        MoveWithScenery(r);
        if (r.Y >= 0xF000) { BecomeBlast(r, visible: false); return; }
        if (r.Hit != 0) { BecomeBlast(r, visible: true); return; }
        r.C = (ushort)((r.C + 4) & 0xFF);
        r.Vx = (ushort)((short)_tables.SineE129[r.C] >> 1);
        r.Vy -= 0x50;
        Draw(r, 0x8871 + (r.C & 4), DrawRoutine.B37C, PaletteOffset0346);
    }

    private static void BecomeBlast(ObjectRecord r, bool visible)
    {
        r.Kind = Blast;
        r.Mode = 0;
        r.A = 0x10;
        r.B = (ushort)(visible ? 0x10 : 0);
    }

    // type $0C without a mode word, $02:A313: the bomb's trail; A counts down by 2, then the segment jumps back under the
    // bomb (B = the bomb's record) and starts again
    private void StepBombTrail(int s, ObjectRecord r)
    {
        r.A -= 2;
        if ((short)r.A < 0)
        {
            var bomb = Slots[SlotOf(r.B)];
            if (bomb.Kind != Bomb) { r.Free(); return; }
            r.X = bomb.X;
            r.Y = (ushort)(bomb.Y + 0x400);
            r.Vy = 0x400;
            r.Vx = 0;
            r.A = 0x0F;
            return;
        }
        int definition = (ushort)(0x8885 - (r.A & 0x0C));
        int noBorrow = r.Y >= r.Vy ? 1 : 0;   // SEC; SBC: the carry $02:B37C borrows with
        r.Y -= r.Vy;
        Draw(r, definition, DrawRoutine.B37C, PaletteOffset0346, noBorrow);
        MoveWithScenery(r);   // the carry after $02:B37C is taken as 0 (it comes from adding the palette offset to an attribute word)
        r.Y += r.Vy;
        Sprites?.DrawPieceAgain(definition, r.X, r.Y, PaletteOffset0346);   // $02:B331
    }

    // type $12, $02:A20C: the blast; visible (B != 0) it jitters at random and throws a fragment into a free record behind it
    private void StepBlast(int s, ObjectRecord r)
    {
        if (--r.A == 0) { r.Free(); return; }
        if (r.B == 0) return;
        MoveScenery(r);
        ushort x = r.X, y = r.Y;
        (r.X, _) = Jitter(r.X);
        (r.Y, int carry) = Jitter(r.Y);
        Draw(r, 0x8885, DrawRoutine.B37C, PaletteOffset0346, carry);
        r.X = x;
        r.Y = y;
        for (int back = 1; back <= 5; back++)
        {
            var f = Slots[s - back];
            if (!f.IsFree) continue;
            f.Kind = Fragment;
            f.Mode = 0x0C06;
            f.Size = 1;
            f.Hit = 0;
            f.X = r.X;
            f.Y = r.Y;
            int angle = (ushort)((_rng.Next() & 0x3F) - 0x20);
            var (vx, vy) = _tables.VelocityE129(angle);
            f.Vx = (ushort)(vx << 1);
            f.Vy = (ushort)(vy << 1);
            f.A = 8;
            return;
        }
    }

    // $02:A228: (random & mask) - half ($700 / $400; the side view's Y $F00 / $800) with the generator's carry as the borrow,
    // added with the subtraction's carry
    private (ushort Value, int Carry) Jitter(ushort value, int mask = 0x0700, int half = 0x0400)
    {
        int random = _rng.Next(out int carry) & mask;
        int difference = random - half - (1 - carry);
        int noBorrow = difference >= 0 ? 1 : 0;
        int sum = value + (ushort)difference + noBorrow;
        return ((ushort)sum, sum >> 16);
    }

    // type $11, $02:A2D2: a fragment of the blast, drawn twice (behind and ahead)
    private void StepFragment(int s, ObjectRecord r)
    {
        if (--r.A == 0) { r.Free(); return; }
        r.X -= r.Vx;
        int noBorrow = r.Y >= r.Vy ? 1 : 0;
        r.Y -= r.Vy;
        Draw(r, 0x8889, DrawRoutine.B37C, PaletteOffset0346, noBorrow);
        MoveWithScenery(r);   // carry after $02:B37C taken as 0, as for the trail
        r.X += r.Vx;
        int sum = r.Y + r.Vy;
        r.Y = (ushort)sum;
        Draw(r, 0x888D, DrawRoutine.B37C, PaletteOffset0346, sum >> 16);
    }
}
