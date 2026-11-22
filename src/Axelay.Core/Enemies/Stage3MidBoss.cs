using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 3's mid-boss (pool B type $92; docs/stage3-findings.md section 12): init $05:F5AA, step $05:F721. A machine drawn on BG1
/// (the picture side, the VRAM-queue writes $00:AC7E/ACB6/ACC1, belongs to the rendering pass; none of it is record data) that
/// takes over BG1's position: $1E22 follows its Y (the horizon words $060A/$060C are set at the start). Parts are pool-B records
/// of kind 1 (never stepped: the loop skips kinds below $10): the left pod (a position holder), two guns (128 hit points scaled).
/// Records: parent $15B8 (slot 0), pod $15D0 (1), left gun $15E8 (2), right gun $1600 (3). Parent fields: +0E state (0 waits for
/// BG1 to stop, 1 fights, 2 dies), +10 death counter.
/// Children: $91 (a shot's lamp that slides up the machine once both guns are gone), $14 and $BC (gun debris), $16 and $94
/// (the death), and pool A $1C (a falling bar of light).
/// </summary>
public sealed class Stage3MidBoss
{
    public const int Type = 0x92, Shooter = 0x91, Piece = 0x94, Spark = 0xBC;
    public const ushort Bar = 0x1C;

    private const int Parent = 0, Pod = 1, LeftGun = 2, RightGun = 3;

    private readonly EnemySystem _e;

    /// <summary>$0606, $0608, $060A, $060C: BG1's horizontal scroll for the IRQ, its vertical scroll, and the two bases they are
    /// worked from (picture side: $0606 is not used by the logic).</summary>
    public ushort Horizontal { get; private set; }
    public ushort Vertical { get; private set; }
    private ushort _baseX, _baseY;

    /// <summary>$060E: the bob's counter. $0610: the hit flash (the palette fade it drives is picture work). $0612: steps fighting.</summary>
    public ushort BobCounter { get; private set; }
    public ushort Flash { get; private set; }
    public ushort Steps { get; private set; }

    /// <summary>$0604: steps left of a laser bar's sweep.</summary>
    private ushort _sweep;

    public Stage3MidBoss(EnemySystem enemies)
    {
        _e = enemies;
        _e.RegisterInit(Type, Init);
        _e.RegisterEnemy(Type, Step);
        _e.RegisterEnemy(1, (_, _) => After.Keep);   // the parts: records the parent steps (the loop skips kinds below $10)
        _e.RegisterEnemy(Shooter, StepShooter);
        _e.RegisterEnemy(Piece, StepPiece);
        _e.RegisterEnemy(Spark, StepSpark);
        _e.RegisterBullet(Bar, StepBar);
    }

    private StageScroll Scroll => _e.Scroll ?? throw new InvalidOperationException("the mid-boss needs the stage scroll");

    // the rounding of a position into BG1 pixels: (v & $FF80) rotated left once, bytes swapped
    private static ushort Round(ushort v)
    {
        int a = (v & 0xFF80) << 1;
        a = (a & 0xFFFF) + (a >> 16);
        return (ushort)(a << 8 | a >> 8);
    }

    // $05:F5AA
    private void Init(ScriptRecord record)
    {
        foreach (var s in _e.PoolB.Slots) { s.Kind = 0; s.Mode = 0; }   // $02:BC29
        var r = _e.PoolB.Slots[Parent];
        r.Kind = Type;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        int v = (((2 * (record.Argument & 0xFF) - _e.ScrollPixels) & 0xFFFF) ^ 0x100) >> 1;
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        r.A = 0;
        r.B = 0;
        r.Vx = 0;
        r.Vy = 0x68;   // it sinks in at $68 a step, then the sway and bob take over +0A, +0C
        r.Y = 0x1800;
        var pod = _e.PoolB.Slots[Pod];
        pod.Kind = 1;
        pod.Mode = 0x1C1E;
        pod.Size = 1;
        pod.Hit = 0;
        foreach (int g in new[] { LeftGun, RightGun })
        {
            var gun = _e.PoolB.Slots[g];
            gun.Kind = 1;
            gun.Mode = 0x1A08;
            gun.Size = (byte)_e.ScaleHitPoints(0x80);
            gun.Hit = 0;
        }
        Scroll.Bg1.RampTarget = 0;   // $037A, $037C: both layers slow to a stop, 1 a step
        Scroll.Bg1.RampStep = 0xFFFF;
        Scroll.Bg2.RampTarget = 0;   // $037E, $0380
        Scroll.Bg2.RampStep = 0xFFFF;
        PlaceParts(r);
        _e.SectionMode = Type;
        _e.HScroll!.Quarter = 0;   // $0602
        _sweep = 0;
        Horizontal = _e.ScrollPixels;
        Vertical = Scroll.Bg1.Position;
        _baseX = (ushort)(_e.ScrollPixels + Round(r.X));
        _baseY = (ushort)(Scroll.Bg1.Position + Round(r.Y));
        BobCounter = 0;
        Flash = 0;
        Steps = 0;
    }

    // $05:F67B: the guns and the pod follow the parent
    private void PlaceParts(ObjectRecord r)
    {
        var left = _e.PoolB.Slots[LeftGun];
        left.X = (ushort)(r.X - 0xC00);
        left.Y = (ushort)(r.Y + 0x1000);
        var right = _e.PoolB.Slots[RightGun];
        right.X = (ushort)(r.X + 0xC00);
        right.Y = (ushort)(r.Y + 0x1000);
        PlacePod(r);
    }

    // $05:F6A3
    private void PlacePod(ObjectRecord r)
    {
        var pod = _e.PoolB.Slots[Pod];
        pod.X = r.X;
        pod.Y = (ushort)(r.Y - 0x1400);
    }

    // $05:F721
    private After Step(int slot, ObjectRecord r)
    {
        if (Flash != 0)
        {
            Flash -= 0x10;
            int m = 0xFF - Flash & 0xFF;
            var colours = _e.Data.Table("colours3b");
            for (int k = 1; k < 16; k++) _e.Palette.Set(48 + k, PaletteBuffer.Whiten(colours[k], m));   // $04:BDBB through $05:F6B4
        }
        r.Y = (ushort)(r.Y + _e.Offsets.ShiftY + r.Vy);   // moves like scenery (two adds, no carry between)
        r.X = (ushort)(r.X + _e.Offsets.ShiftX + r.Vx);
        Horizontal = (ushort)(_baseX - Round(r.X));
        Vertical = (ushort)(_baseY - Round(r.Y));
        Scroll.Bg1.SetPosition(Vertical);   // $1E22
        return r.A switch
        {
            0 => Wait(slot, r),
            1 => Fight(slot, r),
            _ => Dying(slot, r),
        };
    }

    // $05:F7A4: held until BG1 has stopped, then the hitboxes and hit points
    private After Wait(int slot, ObjectRecord r)
    {
        PlaceParts(r);
        if (Scroll.Bg1.Speed != 0) return After.Keep;
        r.A++;
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(0xC0);
        r.Hit = 0;
        var left = _e.PoolB.Slots[LeftGun];
        left.Size = (byte)_e.ScaleHitPoints(0x80);
        left.Hit = 0;
        return Fight(slot, r);
    }

    // $05:F7CD
    private After Fight(int slot, ObjectRecord r)
    {
        Steps++;
        if (Steps >= 0x2000) return Death(slot, r);
        var left = _e.PoolB.Slots[LeftGun];
        var right = _e.PoolB.Slots[RightGun];
        if (left.Kind != 1 && right.Kind != 1 && (_e.Clock & 0xF) == 0) Shoot(r);   // $05:FE58
        Scroll.Bg1.RebuildTable();   // $00:AE11
        Sway(r);
        BobCounter++;
        r.Vy = (ushort)((short)_e.Tables.SineE529[BobCounter >> 1 & 0xFF] >> 1);   // $02:BA77
        AnimateTiles();
        PlacePod(r);
        if ((_e.Clock & 1) == 0 && r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r))
            {
                _e.AddScore(0x2000);   // $05:FAF7
                return Death(slot, r);
            }
            _e.Sounds.Add(8);
            Flash = 0x80;
        }
        Gun(r, left, -0xC00);
        Gun(r, right, 0xC00);
        Volley(r);
        if (r.Y >= 0xC000) return After.Keep;
        SideShots(r);
        return After.Keep;
    }

    private int Tile(int address) => _e.Data.Table("tiles92")[(address - 0xFA24) / 2];

    private bool _leftGone, _rightGone;

    // VMAIN +32: a column of the tilemap
    private void Column(int word, int table, int count)
    {
        for (int k = 0; k < count; k++) _e.PictureWrites.Add((word + 32 * k, (ushort)Tile(table + 2 * k)));
    }

    private void Row(int word, int table, int count)
    {
        for (int k = 0; k < count; k++) _e.PictureWrites.Add((word + k, (ushort)Tile(table + 2 * k)));
    }

    // $05:FC52: three columns of the machine alternate every 4 steps, until near the time-out
    private void AnimateTiles()
    {
        if (Steps >= 0x1C00) return;
        int t = (_e.Clock & 4) << 3;
        Column(0x596, 0xFA24 + t, 2);
        Column(0x597, 0xFA28 + t, 5);
        Column(0x598, 0xFA32 + t, 5);
    }

    // $05:F883, $05:F921: a destroyed gun's picture goes: four columns of ten tiles
    private void GunGone(bool left)
    {
        if (left ? _leftGone : _rightGone) return;
        if (left) _leftGone = true;
        else _rightGone = true;
        for (int k = 0; k < 4; k++) Column((left ? 0x5D3 : 0x5D9) + k, (left ? 0xFA9C : 0xFAEC) + 0x14 * k, 10);
    }

    // $05:FDE9, $05:FDC4: a side gun's picture as it fires: three rows (2, 3 and 3 tiles; the second starts at word + step)
    private void SideTiles(int table, int word, int step)
    {
        Row(word, table, 2);
        Row(word + step, table + 4, 3);
        Row(word + step + 0x20, table + 0xA, 3);
    }

    // $05:FAD0: the sway: +0A is nudged by 2 toward the ship's X, within +-$C0
    private void Sway(ObjectRecord r)
    {
        int diff = (ushort)(r.X - _e.Ship.X);
        if (diff == 0) return;
        if ((diff & 0x8000) == 0)
        {
            if (((r.Vx - 0xFF40) & 0x8000) != 0) return;
            r.Vx -= 2;
        }
        else
        {
            if (((r.Vx - 0xC0) & 0x8000) == 0) return;
            r.Vx += 2;
        }
    }

    // $05:FE58: a lamp ($91) at the parent's X, high up the machine
    private void Shoot(ObjectRecord r)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var c = _e.PoolB.Slots[s];
        c.Kind = Shooter;
        c.Mode = 0x0C06;
        c.Size = (byte)_e.ScaleHitPoints(2);
        c.Hit = 0;
        c.Y = (ushort)(r.Y - 0x2800);
        c.X = r.X;
        c.Vx = 0;
        c.Vy = 0;
        c.A = 0;
        c.B = 0x1000;
    }

    // $05:F837..F974 (the guns' halves of the step; the tile writes of a destroyed gun are picture work)
    private void Gun(ObjectRecord parent, ObjectRecord gun, int dx)
    {
        ushort x = (ushort)(parent.X + dx);
        if (gun.Kind != 1)
        {
            if (_e.Tables != null && gun.Kind == 0) GunGone(dx < 0);
            if ((_e.Clock & 3) == 0) Debris(x, (ushort)(parent.Y + 0x800));
            return;
        }
        gun.X = x;
        gun.Y = (ushort)(parent.Y + 0x1000);
        if ((_e.Clock & 1) != 0 || gun.Hit == 0) return;
        if (!EnemySystem.TakeDamage(gun))
        {
            _e.Sounds.Add(3);
            return;
        }
        _e.Sounds.Add(0x39);
        _e.AddScore(0x0300);
        gun.Kind = 0;
        gun.Mode = 0;
        for (int n = 10; n > 0; n--) Debris(x, (ushort)(parent.Y + (n << 10)));
    }

    // $05:FA10: a piece of debris at X, Y: a burst blast ($5C + $13) or a spark ($5C + $BB), by a random bit
    private void Debris(ushort x, ushort y)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var d = _e.PoolB.Slots[s];
        d.X = x;
        d.Y = y;
        if ((_e.Rng.Next() & 1) == 0)
        {
            d.Kind = _e.Explosion(EnemySystem.BurstExplosion);
            d.Mode = 0;
            d.Vx = 0x14;
            d.B = _e.BurstOffset();
            d.C = _e.BurstOffset();
            d.D = _e.BurstOffset();
        }
        else
        {
            d.Kind = Spark;
            d.Mode = 0;
            d.Vx = 0x18;
        }
    }

    // $05:FD16: every 64 steps a shot at a fixed angle from each side of the machine, toward the side the ship is on
    private void Volley(ObjectRecord r)
    {
        if ((_e.Clock & 0x3F) != 0) return;
        ushort x = r.X, y = r.Y;
        r.Y = (ushort)(y - 0x1000);
        r.X = (ushort)(x - 0x1A00);
        int angle = _e.AngleToShip(r);
        if ((angle & 0x80) != 0)
        {
            if ((angle & 0xFF) < 0xA0) { FixedShot(r, 0xA0, 0); SideTiles(0xFA5C, 0x531, 0x1F); }
            else { FixedShot(r, 0xC0, 1); SideTiles(0xFA6C, 0x531, 0x1F); }
        }
        r.X = (ushort)(x + 0x1A00);
        angle = _e.AngleToShip(r);
        if ((angle & 0x80) == 0)
        {
            if ((angle & 0xFF) < 0x60) { FixedShot(r, 0x40, 0); SideTiles(0xFA8C, 0x53D, 0x20); }
            else { FixedShot(r, 0x60, 1); SideTiles(0xFA7C, 0x53D, 0x20); }
        }
        r.X = x;
        r.Y = y;
    }

    // $02:C46B with a fixed angle ($90 positive: $02:C314 aims nothing) and the carry the caller left: no shot when the ship is
    // close, else an aimed-bullet record ($5C + 1) with the velocity $02:BBC7 gives
    private void FixedShot(ObjectRecord at, int angle, int carry)
    {
        bool nearX = (ushort)(at.X - _e.Ship.X - (1 - carry) + 0x800) < 0x1000;
        bool nearY = (ushort)(at.Y - _e.Ship.Y - 1 + 0x1000) < 0x2000;
        if (nearX && nearY) return;
        int s = _e.PoolA.Allocate();
        if (s < 0) return;
        var b = _e.PoolA.Slots[s];
        b.Kind = EnemySystem.AimedBullet;
        b.Mode = 1;
        b.X = at.X;
        b.Y = at.Y;
        (b.Vx, b.Vy) = _e.Tables.VelocityE129(angle);
    }

    // $05:F983: now and then a gun's side shot: a sweep of sparks, then a bar of light dropped
    private void SideShots(ObjectRecord r)
    {
        var scroll = _e.HScroll!;
        if (scroll.Quarter == 0)
        {
            if ((_e.Rng.Next() & 0x3F) != 0) return;
            if ((_e.Rng.Next() & 0x80) != 0)
            {
                if (_e.PoolB.Slots[LeftGun].Kind != 1) return;
                scroll.Quarter = 0xF400;
            }
            else
            {
                if (_e.PoolB.Slots[RightGun].Kind != 1) return;
                scroll.Quarter = 0x0C00;
            }
            _sweep = 0x20;
        }
        _sweep--;
        if (_sweep == 0)
        {
            ushort x = (ushort)(r.X + scroll.Quarter);
            scroll.Quarter = 0;
            _e.Sounds.Add(0x1C);
            DropBar(r, x);
            return;
        }
        ushort sx = (ushort)(r.X + scroll.Quarter);
        if ((sx & 0x8000) != 0) return;
        int angle = (_e.Rng.Next() & 0x3F) + 0x60;
        _e.Effects?.Laser(sx, (ushort)(r.Y + 0x1C00), angle);   // $00:C6FE
    }

    // $05:FCEB
    private void DropBar(ObjectRecord r, ushort x)
    {
        int s = _e.PoolA.Allocate();
        if (s < 0) return;
        var b = _e.PoolA.Slots[s];
        b.Kind = Bar;
        b.Mode = 3;
        b.Size = 3;
        b.Hit = 0;
        b.X = x;
        b.Y = (ushort)(r.Y + 0x2800);
        b.Vx = 0;
        b.Vy = 0x400;
        b.A = 0;
    }

    // $05:FB00: the parts go, the explosion, then the dying steps
    private After Death(int slot, ObjectRecord r)
    {
        r.Mode = 0;
        foreach (int p in new[] { Pod, LeftGun, RightGun })
        {
            _e.PoolB.Slots[p].Kind = 0;
            _e.PoolB.Slots[p].Mode = 0;
        }
        Scroll.Bg1.RampTarget = 0x100;   // $05:FBDF: the scroll speeds back up
        Scroll.Bg1.RampStep = 4;
        Scroll.Bg2.RampTarget = 0x80;
        Scroll.Bg2.RampStep = 2;
        r.A = 2;
        _e.Sounds.Add(0x45);
        int s = _e.PoolB.Allocate();
        if (s >= 0)
        {
            var big = _e.PoolB.Slots[s];
            big.Kind = EnemySystem.LargeExplosion;
            big.Mode = 0;
            big.X = r.X;
            big.Y = r.Y;
            big.Vx = 0x18;
        }
        return Dying(slot, r);
    }

    // $05:FB2D: 12 steps of pieces thrown from four points round the centre, then it waits out the 64 steps
    private After Dying(int slot, ObjectRecord r)
    {
        r.B++;
        if (r.B == 0x40)
        {
            _e.SectionMode = 0;
            return After.Free;
        }
        if (r.B >= 0x0D) return After.Keep;
        _e.TileWrites.Add((0x570 + 32 * r.B, 32, 0));   // $05:FB44: the machine's rows blanked from the middle out
        _e.TileWrites.Add((0x590 - 32 * r.B, 32, 0));
        ushort d = (ushort)(r.B << 10);
        PieceAt((ushort)(r.X - 0xC00), (ushort)(r.Y + d));
        PieceAt((ushort)(r.X + 0xC00), (ushort)(r.Y + d));
        PieceAt((ushort)(r.X - 0xC00), (ushort)(r.Y - d));
        PieceAt((ushort)(r.X + 0xC00), (ushort)(r.Y - d));
        return After.Keep;
    }

    // $05:FC0D
    private void PieceAt(ushort x, ushort y)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var p = _e.PoolB.Slots[s];
        p.Kind = Piece;
        p.Mode = 0;
        p.X = x;
        p.Y = y;
        p.Vx = 5;
        p.B = RandomOffset();
        p.C = RandomOffset();
        p.D = RandomOffset();
    }

    private ushort RandomOffset() => (ushort)(_e.Rng.Next() & 0x1F07 | 0xE0F8);

    // $05:FE8D: the lamp: dies with the parent; state 0 slides up to +10 = $2000, state 1 swings round (+10 is the angle), state 2
    // slides back down and is gone at $1000. Drawn $B56B ($02:AFC8)
    private After StepShooter(int slot, ObjectRecord r)
    {
        var parent = _e.PoolB.Slots[Parent];
        if (parent.Kind != Type) return _e.Die(slot, r);   // $02:BC56
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        switch (r.A)
        {
            case 0:
                if (r.B >= 0x2000)
                {
                    r.A++;
                    r.B = 0x10;
                }
                else
                {
                    r.B += 0x100;
                    r.X = (ushort)(parent.X + 0xC00);
                    r.Y = (ushort)(parent.Y - 0x1800 - r.B);
                }
                break;
            case 1:
                r.B += 2;
                if (r.B == 0xF0)
                {
                    r.A++;
                    r.B = 0x2000;
                }
                else
                {
                    // $02:BBDA: 2 x table[a], 4 x table[(a ^ $80) + $40] ($01:E129)
                    int a = r.B & 0xFF;
                    int sx = _e.Tables.SineE129[a] << 1, sy = _e.Tables.SineE129[((a ^ 0x80) + 0x40) & 0xFF] << 2;
                    r.X = (ushort)(sx * 17 + parent.X);
                    r.Y = (ushort)(sy * 10 + parent.Y - 0x1800);
                }
                break;
            default:
                r.B -= 0x100;
                if (r.B == 0x1000) return After.Free;
                r.X = (ushort)(parent.X - 0xC00);
                r.Y = (ushort)(parent.Y - 0x1800 - r.B);
                break;
        }
        _e.Sprites?.DrawShip(0xB56B, r.X, r.Y);
        return After.Keep;
    }

    // $02:C757: three pieces at the offsets in +10..+15, picture $8C35 - 4 x timer, by the timer in +0A
    private After StepPiece(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (r.Y >= 0xF000 || --r.Vx == 0) return After.Free;
        int sum = (ushort)(-(r.Vx << 2)) + 0x8C35;
        int definition = sum & 0xFFFF, carry = sum >> 16;
        ushort[] offsets = [r.B, r.C, r.D];
        for (int i = 0; i < 3; i++)
        {
            int x = ((offsets[i] & 0xFF) << 8) + r.X + carry;
            carry = x >> 16;
            int y = (offsets[i] & 0xFF00) + r.Y + carry;
            _e.Sprites?.DrawAt(definition, (ushort)x, (ushort)y);
            definition += 4;
            carry = 0;
        }
        return After.Keep;
    }

    // $02:C800: a spark, drawn $8CC9 + 4 x (timer & 3)
    private After StepSpark(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (r.Y >= 0xF000 || --r.Vx == 0) return After.Free;
        _e.Sprites?.DrawShip(0x8CC9 + ((r.Vx & 3) << 2), r.X, r.Y);
        return After.Keep;
    }

    // $02:8D87 (pool A): the falling bar: grows by a piece a step (up to 8), drifts with the parent's sway, drawn upward in pieces
    private After StepBar(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000) return After.Free;
        if (r.A != 8)
        {
            r.A++;
            r.X = (ushort)(r.X + _e.PoolB.Slots[Parent].Vx);   // $15C2
        }
        ushort y = r.Y;
        int definition = 0xB5D3;
        for (int n = r.A; n > 0; n--)
        {
            _e.Sprites?.DrawLargeAll(definition, r.X, r.Y);
            r.Y = (ushort)(r.Y - 0x600);
            definition = 0xB5CF;
        }
        _e.Sprites?.DrawLargeAll(0xB5CB, r.X, r.Y);
        r.Y = y;
        return After.Keep;
    }
}
