using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 4's boss, type $7E ($05:CD53 / $05:CE43; docs/stage4-findings.md section 13). A big machine drawn on BG1: its body rises from the water,
/// sways sideways by moving BG1, and is lit by palette flashes; two parts carry its hit points (slot 1 the armour, slot 2 the core, pool-B $01), four records ($51)
/// are its contact boxes. Children: $7F falling rocks, $80 swimmers, $82 a beam gun; pool A $0E splashes, $0D shots from its mouth.
/// </summary>
public sealed class Stage4Boss
{
    public const int Type = 0x7E, Box = 0x51, Rock = 0x7F, Swimmer = 0x80, BeamGun = 0x82;
    private const ushort Splash = 0x0E, MouthShot = 0x0D;
    private const ushort SmallBox = 0x0C06;
    private const int Armour = 1, Core = 2;
    private const int BossPool = 0;
    private const int ListBase = 0xFB93, ColourBase = 0xCE43;

    // $01:F8C5: the four contact boxes (X, sign of Y, Y, hitbox) by +0E / 8
    private static readonly ushort[,] Boxes = { { 0xFE00, 0xFFFF, 0xC800, 0x0C0C }, { 0xFC00, 0xFFFF, 0xE000, 0x1414 }, { 0x0000, 0x0000, 0x2000, 0x141A }, { 0xFC00, 0x0000, 0x3C00, 0x1006 } };

    // $01:F8E5 and $01:F8ED: the tile lists drawn on even steps by the clock
    private static readonly byte[] EvenLists = [0, 6, 0, 4, 0, 7, 5, 0];
    private static readonly byte[] SlowLists = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x0D, 0x0E, 0x0F, 0x10, 0x11, 0, 0, 0, 0, 0, 0, 0, 0x10, 0x0F, 0x0E, 0x0D, 0x0C, 0, 0, 0, 0];

    // $01:DD15: the mouth shots' places (height, X) by +14
    private static readonly (int Height, ushort X)[] Mouths = [(-0x30, 0xFB00), (-0x20, 0xF800), (0x20, 0xF800), (0x30, 0xFB00)];

    private readonly EnemySystem _e;
    private readonly Stage4Water? _water;
    private readonly IReadOnlyList<int> _lists, _colours;

    private ushort _height, _x, _damage, _life, _armourFlash, _coreFlash, _ramp, _anchorScroll, _anchorX, _age, _clock608;

    public Stage4Boss(EnemySystem enemies, Stage4Water? water)
    {
        _e = enemies;
        _water = water;
        _lists = enemies.Data.Tables?.ContainsKey("lists7E") == true ? enemies.Data.Table("lists7E") : [];
        _colours = enemies.Data.Tables?.ContainsKey("colours7E") == true ? enemies.Data.Table("colours7E") : [];
        _e.RegisterInit(Type, Init);
        _e.RegisterEnemy(Type, Step);
        _e.RegisterEnemy(Box, StepBox);
        _e.RegisterEnemy(Rock, StepRock);
        _e.RegisterEnemy(Swimmer, StepSwimmer);
        _e.RegisterEnemy(BeamGun, StepGun);
        _e.RegisterBullet(Splash, StepSplash);
        _e.RegisterBullet(MouthShot, StepMouthShot);
    }

    /// <summary>$0376 = $FFFF: the rank held at its top once the boss has lasted too long.</summary>
    public Action? HoldRank { get; set; }

    /// <summary>$0602: BG1's vertical position while the boss is on screen.</summary>
    public ushort Bg1Vertical { get; private set; }

    /// <summary>$7E:F580 and F582: the two sideways offsets of the death wave (the rows alternate between them).</summary>
    public (ushort A, ushort B) DeathWave { get; private set; }

    /// <summary>True from the death on: the per-line wave is on BG1.</summary>
    public bool DeathWaveOn { get; private set; }

    /// <summary>The picture request the boss runs under ($D2): the NMI $00:95D1 writes BG1's vertical scroll from $0602.</summary>
    public const int PictureRequest = 0x0C;

    /// <summary>$15C6 = 5: the boss is dying: BG1 is off the sub screen until the interrupt at line 24 ($00:95DD, $00:9117).</summary>
    public bool IsDying => Boss.Kind == Type && Boss.A == 5;

    /// <summary>$0605 < $28: the interrupt at line 128 takes BG1 off the sub screen for the rest of the picture ($00:913A).</summary>
    public bool Bg1Cut => _height >> 8 < 0x28;

    private SpriteList? Sprites => _e.Sprites;
    private ObjectRecord Boss => _e.PoolB.Slots[BossPool];

    private void DrawAll(int definition, ObjectRecord r) => Sprites?.DrawFlatAll(definition, r.X, r.Y >> 8);
    private void DrawFirst(int definition, ObjectRecord r) => Sprites?.DrawFirstFlat(definition, r.X, r.Y);

    private void PlaceHeight(ObjectRecord r, int height)
    {
        int v = height - _e.ScrollPosition & 0xFFFF;
        r.Y = (ushort)(v << 8);
        r.E = (ushort)(v >> 8 & 1);
    }

    private int BodyHeight => _height >> 7;   // the body's scaled height: bits 7-15 of $0604

    private int Word(int at) => _lists[at - ListBase] | _lists[at - ListBase + 1] << 8;

    // $05:D582: a tile list from bank $1A into BG1's video memory: a word with bit 15 set starts a run at that address (0 ends), the others are entries
    private void DrawList(int number)
    {
        int at = Word(ListBase + 2 * number), word = 0;
        while (true)
        {
            int v = Word(at);
            at += 2;
            if ((v & 0x8000) != 0)
            {
                v &= 0x7FFF;
                if (v == 0) return;
                word = v;
                continue;
            }
            _e.PictureWrites.Add((word++, (ushort)v));
        }
    }

    private int Colour(int address) => _colours[(address - ColourBase) / 2];

    private static int Lighter(int colour, int m)
    {
        static int Channel(int c, int m) => 0x1F - ((0x1F - c) * m >> 8);
        return Channel(colour & 0x1F, m) | Channel(colour >> 5 & 0x1F, m) << 5 | Channel(colour >> 10 & 0x1F, m) << 10;
    }

    private void Lit(int entry, int colourAddress, int m)
    {
        for (int k = 0; k < 3; k++) _e.Palette.Set(entry + k, Lighter(Colour(colourAddress + 2 * k), m & 0xFF));
    }

    // $05:CD53: clears pool B, then the boss in slot 0, its two parts in slots 1-2 and the four contact boxes in slots 3-6
    private void Init(ScriptRecord record)
    {
        foreach (var s in _e.PoolB.Slots) { s.Kind = 0; s.Mode = 0; }
        var r = Boss;
        r.Kind = Type;
        r.Mode = 0;
        r.Size = 0xFF;
        r.Hit = 0;
        r.X = 0xA000;
        PlaceHeight(r, 0x12);
        r.Vx = r.X;
        r.Vy = 0x1000;
        r.A = 0;
        r.B = 0;
        foreach (int slot in new[] { Armour, Core })
        {
            var part = _e.PoolB.Slots[slot];
            part.Kind = 1;
            part.Mode = 0;
            part.Size = 0xFF;
            part.Hit = 0;
        }
        for (int k = 0; k < 4; k++)
        {
            var box = _e.PoolB.Slots[3 + k];
            box.Kind = Box;
            box.Mode = 0;
            box.A = (ushort)(8 * k);
        }
        _e.SectionMode = Type;
        _clock608 = 0;
        _life = 0x1C0;
        _ramp = 0;
        _age = 0;
        _e.Script!.PaletteRequest = 0x0C;
    }

    private After Step(int slot, ObjectRecord r)
    {
        if ((_age & 0x4000) == 0)
        {
            _age++;
            if ((_age & 0x4000) != 0) HoldRank?.Invoke();
        }
        _clock608++;
        switch (r.A)
        {
            case 0: Waiting(r); break;
            case 1: Shaking(r); break;
            case 2: Rising(r); break;
            case 3: Settling(r); break;
            case 4: Fighting(r); break;
            default: Dying(r); break;
        }
        Common(r);
        return r.A == 4 ? Attacks(r) : After.Keep;
    }

    private void Next(ObjectRecord r)
    {
        r.A++;
        r.B = 0;
    }

    private void ShakeBackLayer() => _water?.SetBg2V((ushort)(_water.Bg2V + (_e.Rng.Next() & 3)));

    // state 0: drifts in with the scenery until the scroll stops; the last stretch shakes the far wall
    private void Waiting(ObjectRecord r)
    {
        r.X = (ushort)(r.X + _e.Offsets.ShiftX);
        if (_e.Scroll!.Bg1.Speed == 0) { Next(r); return; }
        if (_e.Scroll.Bg1.StagePosition >= 0x1D40) ShakeBackLayer();
    }

    // state 1: 256 steps of shaking and falling rocks
    private void Shaking(ObjectRecord r)
    {
        if (++r.B == 0x100) { Next(r); return; }
        ShakeBackLayer();
        _anchorScroll = _e.ScrollPixels;
        _anchorX = r.X;
        if ((_e.Rng.Next() & 7) != 0) return;
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var rock = _e.PoolB.Slots[s];
        rock.Kind = Rock;
        rock.Mode = SmallBox;
        rock.Size = 3;
        rock.Hit = 0;
        rock.X = (ushort)(_e.Rng.Next() & 0x7FFF);
        rock.Y = 0;
        rock.Vx = 0;
        rock.Vy = (ushort)((_e.Rng.Next() & 0xFF) + 0x100);
        int kind = _e.Rng.Next() & 3;
        if (kind == 3) { kind = 0; rock.Size = 6; }   // the flags of the CMP: only a rolled 3 is the big one
        rock.A = (ushort)kind;
    }

    // state 2: rises, faster and faster; while it breaks the surface, splashes spread either side
    private void Rising(ObjectRecord r)
    {
        r.B += 0x0C;
        r.Vy = (ushort)(r.Vy + r.B);
        _height = r.Vy;
        if (r.Vy >= 0xA000)
        {
            r.B >>= 2;
            r.A++;
            _e.PictureWrites.Add((0x13, 0));
            return;
        }
        if (r.Vy < 0x8000) return;
        Splashes(r, r.Vy - 0x8000);
    }

    // state 3: brakes, and sinks back to the fighting height
    private void Settling(ObjectRecord r)
    {
        r.B -= 4;
        r.Vy = (ushort)(r.Vy + r.B);
        _height = r.Vy;
        if (r.Vy < 0xA000) { Next(r); return; }
        if (r.Vy >= 0xC000) return;
        Splashes(r, r.Vy - 0xC000);
    }

    private void Splashes(ObjectRecord r, int distance)
    {
        int spread = (ushort)(-distance + 0x2000) >> 1;
        SplashAt((ushort)(spread + r.X));
        if ((_e.Clock & 3) == 0) _e.Sounds.Add(0x46);
        SplashAt((ushort)(-spread + r.X));
    }

    private void SplashAt(ushort x)
    {
        if ((_e.Clock & 3) != 0) return;
        int s = _e.PoolA.Allocate();
        if (s < 0) return;
        var b = _e.PoolA.Slots[s];
        b.Kind = Splash;
        b.Mode = 0;
        b.Size = b.Hit = 0;
        PlaceHeight(b, 0x140);
        b.X = (ushort)(x + 0x400);
        b.Vx = b.Vy = b.A = 0;
    }

    // state 4: bobs and sways on two sines; armour hits fill a damage count (and repaint the armour); from damage $40 the core can be hurt
    private void Fighting(ObjectRecord r)
    {
        r.Vy = (ushort)(_e.Tables.SineE329[(_clock608 & 0xFF) + 8 & 0xFF] + 0xA000);
        _height = r.Vy;
        int sway = (((ushort)_e.Tables.SineE129[(_clock608 >> 2) + 0x2F & 0xFF]) >> 2) + 0x20 & 0xFFFF;
        _e.Scroll!.Bg1.SetPosition((ushort)(sway + _anchorScroll));
        r.X = (ushort)(-sway * 128 + _anchorX);
        _x = r.X;
        var armour = _e.PoolB.Slots[Armour];
        PlaceHeight(armour, BodyHeight - 0x28);
        armour.X = (ushort)(_x - 0x1400);
        EnemySystem.Show(armour, SmallBox);
        var core = _e.PoolB.Slots[Core];
        PlaceHeight(core, BodyHeight);
        core.X = (ushort)(_x - 0x1A00);
        EnemySystem.Show(core, SmallBox);

        bool armourDrawn = true;
        if (armour.Hit != 0)
        {
            int damage = (armour.Hit << 2) + _damage;
            _damage = (ushort)Math.Min(damage, 0xFF);
            armour.Size = 0xFF;
            armour.Hit = 0;
            if (_damage >= 0xC1) armourDrawn = false;
            else
            {
                _e.Sounds.Add(3);
                _armourFlash = 0xF0;
            }
        }
        if (armourDrawn) DrawList((_damage >> 6) + 8);

        if (_damage < 0x40)
        {
            core.Size = 0xFF;
            core.Hit = 0;
            return;
        }
        if (core.Hit == 0) return;
        int hit = core.Hit;
        _damage = (ushort)Math.Max(_damage - hit, 0);
        _life = (ushort)(_life - hit);
        if (_life == 0 || (_life & 0x8000) != 0) { Next(r); return; }
        _e.Sounds.Add(9);
        _coreFlash = 0xE0;
        core.Size = 0xFF;
        core.Hit = 0;
    }

    // state 5: the parts blow up, the body sinks under a widening wave and fades; the stage ends at step $80
    private void Dying(ObjectRecord r)
    {
        r.B++;
        if (r.B == 1) { Death(r); return; }
        if (r.B == 0x80) { _e.Ship.StartStageEnd(); return; }
        int offset = r.B >> 4;
        DeathWave = ((ushort)(offset + r.C), (ushort)(-offset + r.C));
        r.Vy += 0x1C;
        int fade = Math.Min(r.B >> 1, 0xFF);
        int m = -fade & 0xFF;
        for (int run = 0; run < 3; run++)
            for (int k = 0; k < 16; k++)
                _e.Palette.Set(48 + 32 * run + k, PaletteBuffer.Scale(_colours[16 + 32 * run + k], m));
    }

    private void Death(ObjectRecord r)
    {
        for (int s = 1; s < _e.PoolB.Count; s++)
        {
            var o = _e.PoolB.Slots[s];
            if (o.Kind == 0) continue;
            o.Kind = 0x15;   // the large explosion + $5C (0 on the side view)
            o.Mode = 0;
            o.Vx = 0x18;
        }
        int scroll = (((ushort)_e.Tables.SineE129[(_clock608 >> 2) + 0x20 & 0xFF]) >> 2) + 0x20 + _anchorScroll & 0xFFFF;
        _e.Scroll!.Bg1.SetPosition((ushort)scroll);
        r.C = (ushort)scroll;
        DeathWave = ((ushort)scroll, (ushort)scroll);
        DeathWaveOn = true;
        for (int s = 3; s <= 6; s++) { _e.PoolB.Slots[s].Kind = 0; _e.PoolB.Slots[s].Mode = 0; }
        _e.Sounds.Add(EnemySystem.SoundQueueReset);   // $05:D55B: the queue reset, then the death's sound
        _e.Sounds.Add(0x60);
        _e.AddScore(0x5000);
        _e.Ship.HoldBlink();
    }

    // $05:D170: every state: the palette flashes and the body's height
    private void Common(ObjectRecord r)
    {
        if (_armourFlash != 0)
        {
            _armourFlash -= 4;
            Lit(61, 0xCE7D, _armourFlash ^ 0xFF);
        }
        if (_coreFlash != 0)
        {
            _coreFlash -= 4;
            Lit(93, 0xCEBD, _coreFlash ^ 0xFF);
        }
        if ((_ramp & 0xFF) == 0)
        {
            int t = _e.Clock & 0x7F;
            if ((t & 0x40) != 0) t = -t + 0x7F;
            int m = 2 * t + 0x80;
            for (int k = 0; k < 3; k++) _e.Palette.Set(125 + k, PaletteBuffer.Scale(Colour(0xCEFD + 2 * k), m & 0xFF));
        }
        _height = r.Vy;
        _x = r.X;
        PlaceHeight(r, BodyHeight);
        Bg1Vertical = (ushort)(-(BodyHeight - _e.ScrollPosition) + 0x150);
        EnemySystem.Show(r, 0x141A);
    }

    private After Attacks(ObjectRecord r)
    {
        bool longFight = (_age & 0x4000) != 0;
        if (longFight ? (_clock608 & 0xFF) == 0 : (_clock608 & 0x1FF) == 0x100) MakeGun();
        if (longFight || _life < 0xE0) MouthColours(r);
        if ((_clock608 & 1) == 0 && EvenLists[_clock608 >> 1 & 7] is var even and not 0) DrawList(even);
        if ((_clock608 & 7) == 0 && SlowLists[_clock608 >> 3 & 0x1F] is var slow and not 0) DrawList(slow);
        int beat = _clock608 & 0xFF;
        if (beat == 0xA0 || (beat == 0x80 && _e.Difficulty >= 2) || (beat == 0x90 && _e.Difficulty != 0)) MakeSwimmer();
        return After.Keep;
    }

    private void MouthColours(ObjectRecord r)
    {
        if ((_ramp & 0x100) == 0)
        {
            _ramp++;
            int v = _ramp;
            if ((v & 0x80) != 0) v = -v + 0xFF;
            Lit(125, 0xCEFD, -v + 0xFF);
            return;
        }
        int s = _e.PoolA.Allocate();
        if (s < 0) return;
        int random = _e.Rng.Next();
        if ((random & 0xF000) != 0) return;
        var b = _e.PoolA.Slots[s];
        b.D = (ushort)(random & 3);
        b.Kind = MouthShot;
        b.Mode = 0;
        b.Size = 1;
        b.Hit = 0;
        b.X = r.X;
        b.Y = r.Y;
        b.E = r.E;
        b.Vx = b.Vy = b.A = b.B = 0;
    }

    private void MakeGun()
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var n = _e.PoolB.Slots[s];
        n.Kind = BeamGun;
        n.Mode = SmallBox;
        n.Size = 2;
        n.Hit = 0;
        PlaceHeight(n, BodyHeight - 0x30);
        n.X = (ushort)(_x - 0x1000);
        n.Vx = n.Vy = n.A = n.B = 0;
        _e.Sounds.Add(0x2F);
    }

    private void MakeSwimmer()
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var n = _e.PoolB.Slots[s];
        n.Kind = Swimmer;
        n.Mode = SmallBox;
        n.Size = (byte)_e.ScaleHitPoints(8);
        n.Hit = 0;
        PlaceHeight(n, BodyHeight + 0x30);
        n.X = (ushort)(_x - 0x1000);
        n.Vx = n.Vy = n.A = n.B = 0;
    }

    // type $51, $05:CE08: a contact box at its offset from the boss; the upper two only while it fights
    private After StepBox(int slot, ObjectRecord r)
    {
        var boss = Boss;
        if (boss.A != 4 && r.A < 0x10) return After.Keep;
        int k = r.A / 8;
        r.X = (ushort)(Boxes[k, 0] + boss.X);
        int y = Boxes[k, 2] + boss.Y;
        r.Y = (ushort)y;
        r.E = (ushort)(Boxes[k, 1] + boss.E + (y >> 16));
        EnemySystem.Show(r, Boxes[k, 3]);
        return After.Keep;
    }

    // type $7F, $05:D5BF: a rock that falls under gravity and splashes at the surface
    private After StepRock(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000) return After.Free;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        r.Vy += 0x10;
        int height = (r.Y >> 8) + _e.ScrollPosition;
        if (height is >= 0x138 and < 0x148)
        {
            _e.Sounds.Add(0x46);
            int s = _e.PoolA.Allocate();
            if (s >= 0)
            {
                var b = _e.PoolA.Slots[s];
                b.Kind = Splash;
                b.Mode = 0;
                b.Size = b.Hit = 0;
                PlaceHeight(b, 0x140);
                b.X = r.X;
                b.Vx = b.Vy = b.A = 0;
            }
        }
        DrawAll(0xA66B + r.A * 4, r);
        return After.Keep;
    }

    private void Steer(ObjectRecord r)
    {
        if ((_e.Rng.Next() & 0xF800) == 0)
        {
            r.C = 0;
            if ((sbyte)(_e.AngleToShipWide(r) - r.B) >= 0) r.C = 1;
        }
        r.B = (ushort)(r.C * 4 - 2 + r.B);
    }

    // type $80, $05:D643: leaves the boss, then steers about, firing, resting and swimming up in four states
    private After StepSwimmer(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        switch (r.A)
        {
            case 0:
                if (++r.B == 0x20)
                {
                    r.B = 0xA0;
                    r.C = (ushort)(_e.Rng.Next() & 1);
                    r.A++;
                }
                else
                {
                    r.Vy = (ushort)((0x20 - r.B) << 4);
                    r.Vx = (ushort)((short)-r.Vy >> 1);
                }
                if (EnemySystem.Show(r, SmallBox)) DrawAll(0xA677, r);
                return After.Keep;
            case 1:
            {
                Steer(r);
                var (vx, vy) = _e.VelocityBullet(r.B);
                r.Vx = (ushort)((short)vx >> 1);
                r.Vy = (ushort)((short)vy >> 1);
                r.D++;
                int frame = (r.D >> 1 & 4) + 0xA677 + ((r.B & 0x80) == 0 ? 8 : 0);
                if (EnemySystem.Show(r, SmallBox))
                {
                    DrawAll(frame, r);
                    _e.MaybeFire(r);
                }
                int height = (r.E << 8 | r.Y >> 8) + _e.ScrollPosition & 0x1FF;
                if (height >= 0x1F8) return After.Free;
                if (height < 0x140) Rest(r);
                return After.Keep;
            }
            case 2:
            {
                if (++r.C == 0x40) { r.A++; r.C = 0; return After.Keep; }
                int frame = (r.C >> 2 & 0x0C) + 0xA687 + ((r.B & 0x80) == 0 ? 0x10 : 0);
                if (EnemySystem.Show(r, SmallBox)) DrawAll(frame, r);
                return After.Keep;
            }
            default:
            {
                Steer(r);
                (r.Vx, r.Vy) = _e.VelocityBullet(r.B);
                r.D++;
                int frame = (r.D >> 1 & 4) + 0xA68F + ((r.B & 0x80) == 0 ? 0x10 : 0);
                if (((r.E << 8 | r.Y >> 8) + _e.ScrollPosition & 0x1FF) >= 0x1F8) return After.Free;
                if (EnemySystem.Show(r, SmallBox))
                {
                    DrawAll(frame, r);
                    _e.MaybeFire(r);
                }
                return After.Keep;
            }
        }
    }

    private static void Rest(ObjectRecord r)
    {
        r.A++;
        r.C = 0;
        r.Vx = r.Vy = 0;
    }

    // type $82, $05:D865: fixed under the body; opens (tile lists), aims once, charges, then fires a beam for $80 steps: pieces wander from the aim down the screen
    private After StepGun(int slot, ObjectRecord r)
    {
        PlaceHeight(r, BodyHeight - 0x40);
        r.X = (ushort)(_x - 0x1800);
        _e.MoveWithSceneryWide(r);
        switch (r.A)
        {
            case 1:
                if (++r.B == 0x40) { r.A++; r.B = 0; return After.Keep; }
                if (EnemySystem.Show(r, SmallBox)) DrawAll(0xA6A7 + (r.B & 0x0C), r);
                return After.Keep;
            case 2:
                return Beam(r);
        }
        EnemySystem.Show(r, SmallBox);
        r.B++;
        if (r.B == 0x20)
        {
            r.A++;
            r.B = 0;
            r.C = (ushort)_e.AngleToShipWide(r);
        }
        else if ((r.B & 7) == 0) DrawList(r.B >> 3);
        return After.Keep;
    }

    private After Beam(ObjectRecord r)
    {
        if ((_e.Clock & 3) == 0) _e.Sounds.Add(0x30);
        if (++r.B == 0x80)
        {
            DrawList(0);
            return After.Free;
        }
        if (EnemySystem.Show(r, SmallBox)) DrawAll(0xA6AF + (r.B & 4), r);
        ushort x = r.X, y = r.Y, top = r.E;
        int angle = r.C;
        do
        {
            angle = angle + (_e.Rng.Next() & 0x0F) - 8 & 0xFFFF;
            r.X = (ushort)(r.X + _e.Tables.SineE329[angle & 0xFF]);
            int down = (ushort)_e.Tables.SineE329[(angle ^ 0x80) + 0x40 & 0xFF];
            int doubled = down << 1;
            int carry = doubled >> 16 & 1;
            int ny = r.Y + (doubled & 0xFFFF) + carry;
            r.Y = (ushort)ny;
            r.E = (ushort)(r.E + ((doubled & 0x8000) != 0 ? 0xFFFF : 0) + (ny >> 16) & 1);
            if (r.E == 0)
            {
                if (Apart(r.X, _e.Ship.X) < 0x800 && Apart(r.Y, _e.Ship.Y) < 0x1000)
                    _e.Ship.AutoMoveTimer = (ushort)((_e.Rng.Next() & 3) + 2);
                Sprites?.DrawPieceAtCentre(0xA6B7 + ((angle & 0xF0) >> 2), r.X, r.Y);   // $02:B104
            }
        } while ((r.X & 0x8000) == 0 && ((r.E << 8 | r.Y >> 8) + _e.ScrollPosition & 0x1FF) < 0x1F0);
        r.X = x;
        r.Y = y;
        r.E = top;
        if (r.B == 0x70) DrawList(1);
        else if (r.B == 0x60) DrawList(2);
        return After.Keep;
    }

    private static int Apart(int a, int b) { int d = (ushort)(a - b); return (d & 0x8000) != 0 ? (ushort)-d : d; }

    // type $0E pool A, $02:8897: a splash droplet: rises and falls for $20 steps
    private After StepSplash(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (r.A == 0)
        {
            r.A = 1;
            int n = _e.Rng.Next() & 0x0C;
            if ((n & 8) != 0) n += 4;
            if (EnemySystem.Show(r, 0)) DrawAll(0x9A2F + n, r);
            r.Vx = (ushort)((_e.Rng.Next() & 0x1F) - 0x10);
            r.Vy = (ushort)-((_e.Rng.Next() & 0x3F) + 0x100);
            return After.Keep;
        }
        if (++r.A == 0x20) return After.Free;
        if (EnemySystem.Show(r, 0)) DrawAll(0x9A37, r);
        r.Vy += 9;
        return After.Keep;
    }

    // type $0D pool A, $02:8B1D: grows in the mouth (place by +14), aims at the ship with a pause ($20 steps), then flies at twice speed until a ground tile ends it
    private After StepMouthShot(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if ((r.E << 8 | r.Y >> 8) + _e.ScrollPosition >= 0x1F0) return After.Free;
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (r.A == 1)
        {
            InMouth(r);
            if (--r.B != 0) { DrawAimed(r); return After.Keep; }
            r.A++;
            var (vx, vy) = _e.Tables.VelocityE129(r.C);
            r.Vx = (ushort)(vx << 1);
            r.Vy = (ushort)(vy << 1);
            _e.Sounds.Add(0x1B);
            DrawAimed(r);
            return After.Keep;
        }
        if (r.A == 2)
        {
            if (EnemySystem.Show(r, 1)) DrawFirst(0xA723 + (r.C >> 3), r);
            if (((_e.PoolA.AddressOf(slot) ^ _e.Offsets.Alternate) & 8) != 0 && _e.SideGroundUnderShot(r)) return After.Free;
            return After.Keep;
        }
        InMouth(r);
        r.B++;
        int t = r.B >> 1 & 0x0C;
        if (t == 0x0C)
        {
            r.A++;
            r.B = 0x20;
            r.C = (ushort)(_e.AngleToShipSide(r) + 0x10 & 0xE0);
            DrawAimed(r);
            return After.Keep;
        }
        if (EnemySystem.Show(r, 1)) DrawFirst(0xA6F7 + t, r);
        return After.Keep;
    }

    private void DrawAimed(ObjectRecord r)
    {
        if (EnemySystem.Show(r, 1)) DrawFirst(0xA703 + (r.C >> 3), r);
    }

    private void InMouth(ObjectRecord r)
    {
        var (height, x) = Mouths[r.D];
        PlaceHeight(r, BodyHeight + height);
        r.X = (ushort)(x + _x);
    }
}
