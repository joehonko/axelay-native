using Axelay.Core.Objects;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 6's final boss <c>$BA</c> (M5 step 12al on, docs/stage6-findings.md section 16): the body in pool-B slot 0 runs the fight as a
/// state machine in <c>$0602</c>; phase 1 (state 0) is two rocks <c>$BE</c> that circle the body and two eye pods <c>$BF</c>, the targets.
/// Part of <see cref="Stage6Types"/>: the body shares the machine's work words <c>$0604</c>-<c>$0610</c>.
/// </summary>
public sealed partial class Stage6Types
{
    public const int Boss = 0xBA, Rock = 0xBE, Pod = 0xBF;
    private const int PodSlotA = 3, PodSlotB = 4;   // $1600, $1618

    private IReadOnlyList<int> _bossColours = [], _bossPulse = [], _thirdFormColours = [], _thirdForm = [];

    /// <summary>$0602 while the final boss is in pool B: its state (0 = phase 1).</summary>
    public int BossState => _e.HScroll!.Quarter;

    /// <summary>The fight's states ported so far (the replays stand in for the others).</summary>
    public static bool BossStatePorted(int state) => state <= 9;

    private void InitBoss()
    {
        _bossColours = _e.Data.Table("bossBAColours");
        _bossPulse = _e.Data.Table("bossBAPulse");
        _thirdFormColours = _e.Data.Table("paletteListEACE");
        _thirdForm = _e.Data.Table("bossBAFade");
        _bg1Tiles = _e.Data.Tables?.ContainsKey("bossBATilemap") == true ? _e.Data.Table("bossBATilemap") : null;
        _e.RegisterInit(Boss, InitBA);
        _e.RegisterEnemy(Boss, StepBA);
        _e.RegisterParts(Boss, _ => BossStatePorted(BossState));
        _e.RegisterEnemy(Rock, StepBE);
        _e.RegisterEnemy(Pod, StepBF);
        _e.RegisterEnemy(Drone, StepBD);
        _e.RegisterBullet(DroneSeeker, StepSeeker);
        _e.RegisterBullet(DroneDart, StepDart);
        _e.RegisterBullet(DroneWave, StepWave);
        _e.RegisterEnemy(Probe, StepC1);
        _e.RegisterEnemy(Shooter, StepC2);
        _e.RegisterEnemy(Mirror, StepC0);
        _e.RegisterBullet(MirrorShot, StepMirrorShot);
        _e.RegisterBullet(MirrorBomb, StepMirrorBomb);
        _e.RegisterBullet(LastShot, StepLastShot);
    }

    // $04:8070 (the script's type $BA): pool B cleared ($02:BC29), then B0 = the body (the script's type, hitbox $0C06, +04 = $00F0:
    // $F0 hit points, not scaled, X $A000, Y $7000; the rest of the slot left), B1/B2 the rocks $BE (no hitbox, $F0 hit points; placed
    // by the body), B3/B4 the eye pods $BF (hitbox $140A, $F0 hit points, X $A400, Y $4800 / $9800, +0E = 0); $0602-$0606, $060A,
    // $060E, $0610 = 0 ($0608, $060C kept); palette entries 28-31 cleared; the picture registers $212C = $10, $212D = 7, $2130 = 2,
    // $2131 = $30, $2132 = $E0 (the renderer's, 12am)
    private void InitBA(Stage.ScriptRecord record)
    {
        var p = _e.PoolB.Slots;
        foreach (var s in p) { s.Kind = 0; s.Mode = 0; }
        BossScreen = new(0x10, 7, 0x30);
        Bg1Wave = null;
        static void Set(ObjectRecord r, int kind, ushort mode)
        {
            r.Kind = (ushort)kind;
            r.Mode = mode;
            r.Size = 0xF0;
            r.Hit = 0;
        }
        Set(p[0], record.Type & 0xFF, 0x0C06);
        p[0].X = 0xA000;
        p[0].Y = 0x7000;
        _e.HScroll!.Quarter = 0;
        Height0604 = 0;
        _w0606 = _w060A = _w060E = _w0610 = 0;
        Set(p[1], Rock, 0);
        Set(p[2], Rock, 0);
        for (int k = PodSlotA; k <= PodSlotB; k++)
        {
            Set(p[k], Pod, 0x140A);
            p[k].X = 0xA400;
            p[k].Y = (ushort)(k == PodSlotA ? 0x4800 : 0x9800);
            p[k].A = 0;
        }
        for (int entry = 28; entry < 32; entry++) _e.Palette.Set(entry, 0);
    }

    // $04:818F, the body's step (r is B0), every state:
    // (1) $0610 counts down by 1 and $060E by $80 to 0;
    // (2) $060A bit 15 (set when the second pod dies) or bit 14 counts steps: at $8008 / $4001 a sound-driver upload starts ($00:8115:
    //     the sound program at $01:815F / $01:8168, M7's), from $8080 / $4080, once the upload is done ($40 no longer $FF), sound $5B /
    //     $5C and $060A = 0 (the upload's length is not modelled: Hypothesis, it ends within $78 steps; only sounds depend on it);
    // (3) it rides the scenery ($02:AEE9);
    // (4) the pulse: $060C + 4 (8 bits), its triangle (x 2) scales colour $04:E82B into entry 126 and its inverse colour $04:E82D into 127;
    // (5) the state $0602 ($04:8207): 0 = phase 1 below; the others are 12al2's.
    private After StepBA(int slot, ObjectRecord r)
    {
        if (_w0610 != 0) _w0610--;
        if (_w060E != 0) _w060E -= 0x80;
        if ((_w060A & 0x8000) != 0) Upload(0x8008, 0x815F, 0x8080, 0x5B);
        else if ((_w060A & 0x4000) != 0) Upload(0x4001, 0x8168, 0x4080, 0x5C);
        _e.MoveWithScenery(r);
        int pulse = (_w060C + 4) & 0xFF;
        _w060C = (ushort)(_w060C & 0xFF00 | pulse);
        int triangle = ((pulse & 0x80) != 0 ? pulse ^ 0xFF : pulse) << 1 & 0xFF;
        _e.Palette.Set(126, Stage.PaletteBuffer.Scale(_bossPulse[0], triangle));
        _e.Palette.Set(127, Stage.PaletteBuffer.Scale(_bossPulse[1], triangle ^ 0xFF));
        switch (BossState)
        {
            case 0: StepPhase1(r); break;
            case 1: StepState1(r); break;
            case 2: StepState2(r); break;
            case 3: StepState3(r); break;
            case 4: StepState4(r); break;
            case 5: StepState5(r); break;
            case 6: StepState6(r); break;
            case 7: StepState7(r); break;
            case 8: StepState8(r); break;
            case 9: StepState9(r); break;
        }
        return After.Keep;
    }

    // $04:8694, state 5 (the third form is the target): unless it still flashes ($0610): hit ($02:BC3F): sound $0D, $060E = $100,
    // $0610 = 8; destroyed ($04:86E7): state 6, $0606 = 0, BG1's speed ramps to 1 ($037A = 1, $037C = 1: the layer creeps from then
    // on), the body's hit points $F0, $060A = $4000 (the sound sequence) and $3000 points. Otherwise the picture registers ($2130 = 2,
    // $2132 = $E0, $2131 = $30, $212C = $10: 12am), the form drawn and pulsing ($04:8B59) and one step in 32 (random) a mirror $C0
    // ($04:93CF).
    private void StepState5(ObjectRecord r)
    {
        if (_w0610 == 0 && r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r))
            {
                _e.HScroll!.Quarter++;
                _w0606 = 0;
                var bg1 = _e.Scroll!.Bg1;
                bg1.RampTarget = 1;
                bg1.RampStep = 1;
                r.Size = 0xF0;
                r.Hit = 0;
                _w060A = 0x4000;
                _e.AddScore(0x3000);
                return;
            }
            _e.Sounds.Add(0x0D);
            _w060E = 0x100;
            _w0610 = 8;
        }
        BossScreen = BossScreen with { Main = 0x10, Maths = 0x30 };   // $04:86B8
        DrawThirdForm(r);
        if ((_e.Rng.Next() & 0x1F) == 0) MakeMirror(r);
    }

    // $04:8711, state 6 (the third form dies): it drifts right ($80 a step, drawn and pulsing) until X $9800; no hitbox; BG1's height
    // $1E22 = a random 0-3 (the shake); $0606 counts: at $1E0 state 7 ($04:8772: $0604 = $0606 = 0, $1E22 = 0, BG1's speed ramps to
    // $200, $037A/$037C). From $80 on: for the first 14 a video-memory copy ($04:8AA5: the form's tiles cleared, 12am), and a blast
    // ($02:AEAD, a random type: $15, $13, $BB, or none) as in state 2, without the sound.
    private void StepState6(ObjectRecord r)
    {
        if (r.X < 0x9800)
        {
            r.X += 0x80;
            DrawThirdForm(r);
        }
        r.Mode = 0;
        int shake = _e.Rng.Next() & 3;
        _e.Camera6?.SetBg1V((ushort)shake);
        if (++_w0606 == 0x1E0)
        {
            _e.HScroll!.Quarter++;
            Height0604 = 0;
            _w0606 = 0;
            _e.Camera6?.SetBg1V(0);
            var bg1 = _e.Scroll!.Bg1;
            bg1.RampTarget = 0x200;
            bg1.RampStep = 1;
            return;
        }
        if (_w0606 < 0x80) return;
        if (_w0606 - 0x80 < 0x0E) PatchWreckRow(_w0606 - 0x80);   // $04:8AA5
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        int kind = _e.Rng.Next() & 3;
        if (kind != 3) MakeBlast(_e.PoolB.Slots[s], kind switch { 0 => 1, 1 => 2, _ => 0 });
    }


    // ---- phase 3 (M5 step 12al3): the body becomes BG1's picture ----

    // $04:878E, state 7 (the last form comes in, BG1 carries it): from $0604 = $C00 a blast each step ($04:8A18) and BG1's position
    // $1E20 = $130 - ((X >> 7) & $1FF) (the layer follows the body); $0604 + 8 to $1000; BG2's position $1E24 + $0604's high byte (it
    // speeds up). At $C00: $7A = $FE00 (with $0600 = $BA the sideways shift stays: everything that rides the scenery drifts 2 pixels a
    // step; $212D = 6: the renderer's). At $1000: BG1 stops ($0810 = 0, its ramp $037A/$037C cleared), state 8, $0604 = 0, the body's
    // hit points $F0, hitbox $140E; the line wave table ($00:AE7C with 1, $00:AF8E) and HDMA ($3E = $800E) are the picture's (12am).
    private void StepState7(ObjectRecord r)
    {
        var scroll = _e.Scroll!;
        if (Height0604 >= 0xC00)
        {
            MakeLateBlast();
            scroll.Bg1.SetPosition(LayerFollows(r.X));
        }
        if (Height0604 != 0x1000) Height0604 += 8;
        scroll.Bg2.SetPosition((ushort)(scroll.Bg2.Position + (Height0604 >> 8)));
        if (Height0604 == 0xC00)
        {
            _e.Offsets.SetShiftX(0xFE00);
            BossScreen = BossScreen with { Sub = 6 };   // $04:880D: BG1 leaves the sub screen
            return;
        }
        if (Height0604 != 0x1000) return;
        scroll.Bg1.Speed = 0;
        scroll.Bg1.RampTarget = 0;
        scroll.Bg1.RampStep = 0;
        _e.HScroll!.Quarter++;
        Height0604 = 0;
        r.Size = 0xF0;
        r.Hit = 0;
        r.Mode = 0x140E;
        Wave(hit: true);   // $00:AE7C with 1, then $00:AF8E; $3E = $800E: HDMA channel 7 writes BG1's horizontal scroll from the table
    }

    /// <summary>BG1's horizontal scroll per line in phase 3 ($7E:F700-$F740 through the HDMA table $7E:F600 that $00:AE7C builds with 1): line 0 the word $F700,
    /// the lines after it the 32 words $F702-$F740 over and over (32 lines a block). Null until state 7 ends. Each word is BG1's position ($1E20) as the
    /// boss step began plus the wave.</summary>
    public ushort[]? Bg1Wave { get; private set; }

    /// <summary>The boss's writes into BG1's tilemap in video memory (word address 0-$7FF, BG1's 64 x 32 map at word 0 in the base part) through the
    /// copy queue ($00:AC7E): the core's patches (state 1), the third form's (state 3) and the wreck rows (state 6). They stand over the RAM
    /// tilemap's entries in the picture (the fetch is stopped by then). Picture only.</summary>
    public IReadOnlyDictionary<int, ushort> Bg1Patches => _bg1Patches;

    /// <summary>Counts the writes to <see cref="Bg1Patches"/>.</summary>
    public int Bg1PatchVersion { get; private set; }

    private readonly Dictionary<int, ushort> _bg1Patches = [];

    /// <summary>The fetch rewrote these RAM tilemap cells (column 0-63, row 0-31) and copied them on to video memory: the patches there are gone.</summary>
    public void DropBg1Patches(IEnumerable<(int Column, int Row)> cells)
    {
        if (_bg1Patches.Count == 0) return;
        bool any = false;
        foreach (var (column, row) in cells) any |= _bg1Patches.Remove((column & 32) << 5 | (row & 31) << 5 | column & 31);
        if (any) Bg1PatchVersion++;
    }
    private IReadOnlyList<int>? _bg1Tiles;   // pack table bossBATilemap ($1E:FDC8-$FEBF)

    private ushort TileWord(int address) => (ushort)(_bg1Tiles![address - 0xFDC8] | _bg1Tiles[address - 0xFDC8 + 1] << 8);

    // $04:83A5 / $04:85C5: increment-by-32 writes ($2115 = $81): `columns` columns from video-memory word `address` on, `rows` words each, from bank $1E
    private void PatchColumns(int address, int source, int columns, int rows)
    {
        if (_bg1Tiles == null) return;
        for (int c = 0; c < columns; c++)
            for (int row = 0; row < rows; row++, source += 2) _bg1Patches[address + c + 32 * row] = TileWord(source);
        Bg1PatchVersion++;
    }

    // $04:8AA5 (state 6, n = $0606 - $80 = 0-13): the third form's rows cleared from the middle out: row $5C0 + 32n and its mirror $5A0 - 32n (flipped,
    // $9E00), each 4 empty entries then 16 tile bytes (0 stays empty, others | $1E00) from $1E:FE60 for n < 8, else $FE60 + 16 (n - 8): the wreck's rows
    private void PatchWreckRow(int n)
    {
        if (_bg1Tiles == null) return;
        int source = n < 8 ? 0xFE60 : 0xFE60 + (n - 8) * 16;
        foreach (var (address, bits) in new[] { (0x5C0 + 32 * n, 0x1E00), (0x5A0 - 32 * n, 0x9E00) })
            for (int i = 0; i < 20; i++)
            {
                int b = i < 4 ? 0 : _bg1Tiles[source + i - 4 - 0xFDC8];
                _bg1Patches[address + i] = (ushort)(b == 0 ? 0 : b | bits);
            }
        Bg1PatchVersion++;
    }

    /// <summary>The picture registers the boss writes ($212C main screen, $212D sub screen, $2131 colour maths; its init sets $2130 = 2, the sub screen added,
    /// and $2132 = $E0, no fixed colour): all 0 before the boss. Bits: 1 BG1, 2 BG2, 4 BG3, $10 sprites, $20 the backdrop.</summary>
    public BossScreenRegisters BossScreen { get; private set; }

    private ushort _wavePhase;   // $7E:F7FE (not set by the stage: 0 here, Hypothesis)

    // $00:AF47 (calm: the phase + 4, 2 x the sine $01:E129) and $00:AF8E (hit: the phase + $10, 4 x the sine $01:E329) of the phase + 8k, its high byte
    // (signed) added to $1E20
    private void Wave(bool hit)
    {
        _wavePhase = (ushort)(_wavePhase + (hit ? 0x10 : 4));
        var table = new ushort[33];
        ushort position = _e.Scroll!.Bg1.Position;
        table[0] = position;
        for (int k = 0; k < 32; k++)
        {
            int a = _wavePhase + 8 * k & 0xFF;
            int v = hit ? _e.Tables.SineE329[a] << 2 : _e.Tables.SineE129[a] << 1;
            table[k + 1] = (ushort)(position + (sbyte)(v >> 8));
        }
        Bg1Wave = table;
    }


    public const int LastShot = 0x34;

    // $04:881A, state 8 (the last form is the target): a blast ($04:8A18); unless it still flashes ($0610): hit ($02:BC3F): the wave
    // table ($00:AF8E: the picture's), sound $0D, $0610 = $10; destroyed ($04:897F): $5000 points twice, then as at the time-out
    // below. While $0610 is $0E or more: sound $0D on odd values (the hit byte is kept); below $0E, or with no hit: the hit byte
    // cleared ($00:AF47, the calm wave: the picture's). Then ($2131 = $22, $212C = $16, $212D = 1: the renderer's) BG2's position
    // $1E24 + $10, $0604 + 1: at $1000 it ends unbeaten ($04:898F). It sways: Y = $7000 + 8 x the sine ($02:BA87) of $0604, BG1's height
    // $1E22 = $60 - Y's high byte, X - the sine ($02:BA77) of $0604 x 2 - $7A - 4 (the scenery's shift taken back, 4 more), BG1's
    // position from X ($1E20). One step in $40 / $20 / $10 (by the difficulty: 0, 1, 2-3; random) a shot $34 at the ship, from
    // the upper (1) or the lower (2) mouth, $1800 left and $5000 above / below the body, not when that point is off the screen.
    private void StepState8(ObjectRecord r)
    {
        MakeLateBlast();
        if (_w0610 == 0)
        {
            if (r.Hit != 0)
            {
                if (EnemySystem.TakeDamage(r))
                {
                    _e.AddScore(0x5000);
                    _e.AddScore(0x5000);
                    EndLastForm(r);
                    return;
                }
                _e.Sounds.Add(0x0D);
                _w0610 = 0x10;
                Wave(hit: true);
            }
            else { Wave(hit: false); r.Hit = 0; }
        }
        else if (_w0610 >= 0x0E) { Wave(hit: true); if ((_w0610 & 1) != 0) _e.Sounds.Add(0x0D); }
        else { Wave(hit: false); r.Hit = 0; }
        BossScreen = new(0x16, 1, 0x22);   // $04:8868: BG2, BG3 and sprites; BG1 on the sub screen, added onto BG2 and the backdrop
        var scroll = _e.Scroll!;
        scroll.Bg2.SetPosition((ushort)(scroll.Bg2.Position + 0x10));
        if (++Height0604 == 0x1000)
        {
            EndLastForm(r);
            return;
        }
        r.Y = (ushort)((_e.Tables.SineE329[Height0604 & 0xFF] << 3) + 0x7000);
        _e.Camera6?.SetBg1V((ushort)(0x60 - (r.Y >> 8)));
        r.X = (ushort)(r.X - _e.Tables.SineE529[Height0604 << 1 & 0xFF] - _e.Offsets.ShiftX - 4);
        scroll.Bg1.SetPosition(LayerFollows(r.X));
        int mask = _e.Difficulty == 0 ? 0x3F : (_e.Difficulty & 2) != 0 ? 0x0F : 0x1F;
        int mouth = _e.Rng.Next() & mask;
        if (mouth is 1 or 2) FireLastShot(r, mouth == 1);
    }

    // $04:8910-$897B: from $1800 left of the body and $5000 above (upper: not when that is above the screen, the sum negative) or
    // below (not when the sum is below $8000): the angle to the ship ($02:BAF4) and a pool-A record ($02:AE71) of type $34 there,
    // hitbox word 1, its velocity ($02:BBC7); the body's X/Y are put back
    private void FireLastShot(ObjectRecord r, bool upper)
    {
        ushort x = r.X, y = r.Y;
        r.X -= 0x1800;
        r.Y = (ushort)(upper ? y - 0x5000 : y + 0x5000);
        if (((r.Y & 0x8000) != 0) == upper)
        {
            r.X = x;
            r.Y = y;
            return;
        }
        int angle = _e.AngleToShipSide(r) & 0xFF;
        int s = _e.PoolA.Allocate();   // $02:AE71
        if (s >= 0)
        {
            var b = _e.PoolA.Slots[s];
            b.Kind = LastShot;
            b.Mode = 1;
            b.X = r.X;
            b.Y = r.Y;
            (b.Vx, b.Vy) = _e.Tables.VelocityE129(angle);
        }
        r.X = x;
        r.Y = y;
    }

    // $04:898F: the end of the last form (beaten, or unbeaten at $0604 = $1000): no hitbox, state 9, $0604 = 0, sound $60, the ship
    // blinks without end ($0324 = $FFFF: it cannot be hit)
    private void EndLastForm(ObjectRecord r)
    {
        r.Mode = 0;
        _e.HScroll!.Quarter++;
        Height0604 = 0;
        _e.Sounds.Add(0x60);
        _e.Ship.HoldBlink();
    }

    // pool A $34, $02:8420: ends on a ground tile (every other step, $02:8C2C); moves by its velocity only (not with the scenery:
    // no $02:AF18), Y first and X with its carry; the carry into Y is the one the ground check leaves (0) or, on the other steps, the
    // object loop's (taken as 0: Hypothesis); freed at Y $F000 or X $9000; +0E counts, drawn $DFD5 / $DFD9 by its bit 2
    // ($02:B276)
    private After StepLastShot(int slot, ObjectRecord r)
    {
        if (((_e.PoolA.AddressOf(slot) ^ _e.Offsets.Alternate) & 8) != 0 && _e.SideGroundUnderShot(r)) return After.Free;
        int y = r.Y + r.Vy;
        r.Y = (ushort)y;
        r.X = (ushort)(r.X + r.Vx + (y >> 16));
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        r.A++;
        _e.Sprites?.DrawBulletFlat(0xDFD5 + (r.A & 4), r.X, r.Y, carry: 0);
        return After.Keep;
    }

    // $04:89A8, state 9 (the death): BG2's position $1E24 + $10; $0606 + 7 while below $1800 (the blasts spread wider), a blast
    // ($04:8A18); the wave table ($00:AF8E: the picture's); X - $7A (the scenery's shift taken back). Outside X $A000-$CFFF the body
    // slides left $200 a step with BG1 ($1E20 from X); once it has wrapped round into that range it stays, and the first time
    // ($0604 = 0 -> 1) the stage end starts ($00:B9C1: on the last stage $0328 = $100, sound $74; no blink or stop).
    private void StepState9(ObjectRecord r)
    {
        var scroll = _e.Scroll!;
        scroll.Bg2.SetPosition((ushort)(scroll.Bg2.Position + 0x10));
        if (_w0606 < 0x1800) _w0606 += 7;
        MakeLateBlast();
        Wave(hit: true);
        r.X -= _e.Offsets.ShiftX;
        if (r.X < 0xA000 || r.X >= 0xD000)
        {
            r.X -= 0x200;
            scroll.Bg1.SetPosition(LayerFollows(r.X));
            return;
        }
        if (Height0604 != 0) return;
        Height0604 = 1;
        _e.Ship.StartLastStageEnd();   // $00:B9C1, the last stage's branch
        _e.Sounds.Add(0x74);
    }
    // BG1's horizontal position for the body at X (states 7-9): $130 - ((X >> 7) & $1FF)
    private static ushort LayerFollows(ushort x) => (ushort)(0x130 - (x >> 7 & 0x1FF));

    // $04:8A18 (states 7-9): $0606 + 1; a blast as $04:8492 ($02:AEAD; none when pool B is full) at X = a random number reduced
    // below $90 = $0606 x 4 + $800 (by repeated subtraction) plus $0606, Y random
    private void MakeLateBlast()
    {
        _w0606++;
        int spread = (_w0606 << 2) + 0x800 & 0xFFFF;
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        MakeBlast(_e.PoolB.Slots[s], _e.Rng.Next() & 3, spread);
    }
    // ---- the mirrors $C0 (state 5) and their shots, pool A $2E, $2F (M5 step 12al2) ----

    public const int Mirror = 0xC0, MirrorShot = 0x2E, MirrorBomb = 0x2F;

    // $04:93CF: the first free of pool-B slots 1-4 (none: no mirror) becomes a mirror, its index 0-3 in +0E: hitbox $0C06, hit
    // points $10 scaled, at the body's X, its Y + random & $FFF - $800, vx -$80, vy random & $7FF - $400 (odd index: & $3FF - $200),
    // +10 = 0
    private void MakeMirror(ObjectRecord body)
    {
        int index = 0;
        while (index < 4 && !_e.PoolB.Slots[1 + index].IsFree) index++;
        if (index == 4) return;
        var m = _e.PoolB.Slots[1 + index];
        m.Kind = Mirror;
        m.Mode = 0x0C06;
        m.Size = (byte)_e.ScaleHitPoints(0x10);
        m.Hit = 0;
        m.Y = (ushort)((_e.Rng.Next() & 0x0FFF) - 0x800 + body.Y);
        m.X = body.X;
        m.Vy = (index & 1) != 0 ? (ushort)((_e.Rng.Next() & 0x3FF) - 0x200) : (ushort)((_e.Rng.Next() & 0x7FF) - 0x400);
        m.Vx = 0xFF80;
        m.A = (ushort)index;
        m.B = 0;
    }

    // $04:944D, a mirror: moves ($02:AF18), freed once X + 8 pixels reaches $A000; hit ($02:BC3F): sound 3; destroyed: its death
    // ($02:BC56). For $18 steps it opens ($D407 + (+10 & $18) / 2, $02:B143), then it stops (vx -$C0) and copies the ship: dies when the
    // ship's frame $60 has bit 4 (Hypothesis: the ship's death frames); moves a line up or down with the pad's Up / Down ($0E70),
    // drawn $D413 ($02:B143) and its flame $DEA9 / $DEAD / $DEB1 ($02:B2B2); fires with the ship: on the fire button ($0E74) a shot
    // pool A $2E (vx -$800) in the first free of the four pool-A records 8 x its index on, on the second ($0E76) a bomb $2F (vx $60,
    // vy $300, +0E = $1000) in the four from the index read from the record the first search stopped at (+0E: the shot's 0, x 8 + 4).
    private After StepC0(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
            _e.Sounds.Add(3);
        }
        if (r.B < 0x18)
        {
            r.B++;
            _e.Sprites?.DrawFlatAll(0xD407 + ((r.B & 0x18) >> 1), r.X, r.Y >> 8);
            return After.Keep;
        }
        if (r.B == 0x18)
        {
            r.Vy = 0;
            r.Vx = 0xFF40;
        }
        if ((_e.Ship.Frame & 0x10) != 0) return _e.Die(slot, r);
        int pad = _e.PadWord, flame = 0xDEA9;
        if ((pad & 0x0800) != 0) { r.Y -= 0x100; flame = 0xDEAD; }
        else if ((pad & 0x0400) != 0) { r.Y += 0x100; flame = 0xDEB1; }
        _e.Sprites?.DrawFlatAll(0xD413, r.X, r.Y >> 8);
        _e.Sprites?.DrawSmallFlat(flame, r.X, r.Y, firstPieceOnly: false);
        var cursor = r;
        if ((pad & _e.FireButton) != 0)
        {
            int at = MirrorSlot(r.A << 3, out cursor);
            if (at >= 0)
            {
                var a = _e.PoolA.Slots[at];
                a.Kind = MirrorShot;
                a.Mode = 1;
                a.X = r.X;
                a.Y = r.Y;
                a.Vx = 0xF800;
                a.Vy = 0;
                a.A = 0;
            }
        }
        if ((pad & _e.SecondFireButton) != 0)
        {
            int at = MirrorSlot((cursor.A << 3) + 4, out _);
            if (at >= 0)
            {
                var a = _e.PoolA.Slots[at];
                a.Kind = MirrorBomb;
                a.Mode = 1;
                a.X = r.X;
                a.Y = r.Y;
                a.Vx = 0x60;
                a.Vy = 0x300;
                a.A = 0x1000;
                a.B = 0;
            }
        }
        return After.Keep;
    }

    // $04:955C: the first free of the four records from pool-A record `first` (-1 when none; `stop` is the record the search ended at,
    // the one after the four when none was free: pool A runs on into pool B)
    private int MirrorSlot(int first, out ObjectRecord stop)
    {
        for (int k = first; k < first + 4; k++)
        {
            var rec = RecordAt(k);
            if (rec.Kind == 0) { stop = rec; return k; }
        }
        stop = RecordAt(first + 4);
        return -1;
    }

    private ObjectRecord RecordAt(int index) =>
        index < _e.PoolA.Count ? _e.PoolA.Slots[index] : _e.PoolB.Slots[index - _e.PoolA.Count];   // pool B follows pool A in memory

    // pool A $2E, $02:89C5: moves ($02:AF18), freed at Y $F000 or X $9000; drawn $DF31 ($02:B2B2)
    private After StepMirrorShot(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        _e.Sprites?.DrawSmallFlat(0xDF31, r.X, r.Y, firstPieceOnly: false);
        return After.Keep;
    }

    // pool A $2F, $02:89E6: moves ($02:AF18), freed at Y $F000 or X $9000; while falling (+0E bit 0 clear) it stops on a ground tile 8
    // below ($00:E21C) or when +0F counts down to 0: +0E's low byte = 1, vy 0, vx -$400 (it skims off left); drawn $DF35 ($02:B2B2)
    private After StepMirrorBomb(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if ((r.A & 1) == 0)
        {
            bool stop = _e.GroundAhead(r, 8);
            if (!stop)
            {
                int count = (r.A >> 8) - 1 & 0xFF;
                r.A = (ushort)(count << 8 | r.A & 0xFF);
                stop = count == 0;
            }
            if (stop)
            {
                r.A = (ushort)(r.A & 0xFF00 | 1);
                r.Vy = 0;
                r.Vx = 0xFC00;
            }
        }
        _e.Sprites?.DrawSmallFlat(0xDF35, r.X, r.Y, firstPieceOnly: false);
        return After.Keep;
    }

    // $04:862A, state 4 (the third form opens; its probe $C1 is out): up to $0604 = $100 the form fades in (entries 240-255 = the
    // colours $04:F903 scaled by $0604's new low byte, $00:D294); from then on it pulses ($04:8B59) and one step in four (random) it
    // may make a shooter $C2 ($04:904D). Drawn either way. The probe ends the state when it is back.
    private void StepState4(ObjectRecord r)
    {
        if (Height0604 >= 0x100)
        {
            DrawThirdForm(r);
            if ((_e.Rng.Next() & 3) == 0) MakeShooter(r);
            return;
        }
        DrawThirdFormOnly(r);
        Height0604++;
        FadeThirdForm(Height0604 & 0xFF);
    }

    // $04:8B59: the form drawn, then $0604's low byte + 1 (8 bits) and the colours 240-255 scaled by its triangle + $80
    private void DrawThirdForm(ObjectRecord r)
    {
        DrawThirdFormOnly(r);
        int low = Height0604 + 1 & 0xFF;
        Height0604 = (ushort)(Height0604 & 0xFF00 | low);
        FadeThirdForm(((low & 0x80) != 0 ? low ^ 0xFF : low) + 0x80 & 0xFF);
    }

    // the third form: $D3E7 / $D3EB by its own counter +0E ($02:B143), $1200 + $060E to the right
    private void DrawThirdFormOnly(ObjectRecord r)
    {
        ushort x = r.X;
        r.X = (ushort)(r.X + 0x1200 + _w060E);
        r.A++;
        _e.Sprites?.DrawFlatAll(0xD3E7 + (r.A & 4), r.X, r.Y >> 8);
        r.X = x;
    }

    private void FadeThirdForm(int weight)
    {
        for (int k = 0; k < 16; k++) _e.Palette.Set(240 + k, Stage.PaletteBuffer.Scale(_thirdForm[k], weight));
    }

    // $04:904D: with the probe's state +0E above 3 - the difficulty setting, a shooter $C2 ($02:AEAD): hitbox $0C06, hit points 2
    // scaled, 12 pixels right of the body and 24 lines above or below it (random), heading $A0 + a random 0-$3F ($02:BBC7), +0E = 0
    private void MakeShooter(ObjectRecord body)
    {
        if (3 - _e.Difficulty >= _e.PoolB.Slots[ProbeSlot].A) return;
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var c = _e.PoolB.Slots[s];
        c.Kind = Shooter;
        c.Mode = 0x0C06;
        c.Size = (byte)_e.ScaleHitPoints(2);
        c.Hit = 0;
        c.X = (ushort)(body.X + 0xC00);
        c.Y = (_e.Rng.Next() & 1) != 0 ? (ushort)(body.Y - 0x1800) : (ushort)(body.Y + 0x1800);
        (c.Vx, c.Vy) = _e.Tables.VelocityE129((_e.Rng.Next() & 0x3F) + 0xA0);
        c.A = 0;
    }

    // ---- the third form's parts: the probe $C1, the shooters $C2 (M5 step 12al2) ----

    public const int Probe = 0xC1, Shooter = 0xC2;
    private const int ProbeSlot = 1;   // $15D0

    // $04:90B2, a shooter: moves ($02:AF18), freed at Y $F000 or X $9000; destroyed: its death ($02:BC56); drawn $D3F3 + (+0E / 2 & $0C)
    // ($02:B143), +0E counting
    private After StepC2(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        r.A++;
        _e.Sprites?.DrawFlatAll(0xD3F3 + (r.A >> 1 & 0x0C), r.X, r.Y >> 8);
        return After.Keep;
    }

    // $04:90E8, the probe (no hitbox), by its state +0E; it moves ($02:AF18) in each and is drawn as a pair of sparks around it
    // ($04:9378):
    //   0: flies at the ship ($02:BB12, no lead; $02:BBC7), the sparks turning (+10 + 8); within one pixel and two lines: state 1,
    //      +12 = 0, +14 = $40, sound $2B;
    //   1: sits on the ship while +10 turns once round (+1, 8 bits; state 2 at 0);
    //   2: a bar of three $D417/$D41B (by the clock) above, on and below it swings sideways: +12 + +14, turning at +-$C00; back at 0 with
    //      +14 positive: state 3 (+12 = 0, +14 = $40);
    //   3: sits on the ship while +10 counts to $40 (state 4);
    //   4: the bar $D41F/$D423 left of, on and right of it swings up and down (turning at +-$1000); back at 0: state 5, sound $43;
    //   5: flies back at the body (B0) as in 0; within one pixel and two lines of it: the body's state 5, sound $44, freed.
    private After StepC1(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        var ship = _e.Ship;
        switch (r.A)
        {
            case 0:
            case 5:
            {
                var target = r.A == 0 ? (ship.X, ship.Y) : (_e.PoolB.Slots[0].X, _e.PoolB.Slots[0].Y);
                (r.Vx, r.Vy) = _e.Tables.VelocityE129(_e.Angle(r.X >> 8, r.Y >> 9, target.Item1 >> 8, target.Item2 >> 9));
                r.B += 8;
                Sparks(r, r.B);
                if (Apart(r.X, target.Item1) >= 0x100 || Apart(r.Y, target.Item2) >= 0x200) return After.Keep;
                if (r.A == 5)
                {
                    _e.HScroll!.Quarter++;
                    _e.Sounds.Add(0x44);
                    return After.Free;
                }
                r.A = 1;
                r.C = 0;
                r.D = 0x40;
                _e.Sounds.Add(0x2B);
                return After.Keep;
            }
            case 1:
            case 3:
                r.X = ship.X;
                r.Y = ship.Y;
                r.B = (ushort)(r.B + 1 & 0xFF);
                if (r.A == 1 ? r.B == 0 : r.B == 0x40) r.A++;
                Sparks(r, r.B);
                return After.Keep;
            case 2:
            case 4:
            {
                bool sideways = r.A == 2;
                r.C += r.D;
                if (r.C == 0 && (r.D & 0x8000) == 0)
                {
                    r.A++;
                    r.X = ship.X;
                    r.Y = ship.Y;
                    if (sideways)
                    {
                        r.C = 0;
                        r.D = 0x40;
                        Sparks(r, 0);
                    }
                    else
                    {
                        Sparks(r, 0x40);
                        _e.Sounds.Add(0x43);
                    }
                    return After.Keep;
                }
                if (r.C != 0 && Apart(r.C, 0) == (sideways ? 0xC00 : 0x1000)) r.D = (ushort)-r.D;
                r.X = sideways ? (ushort)(r.C + ship.X) : ship.X;
                r.Y = sideways ? ship.Y : (ushort)(r.C + ship.Y);
                Sparks(r, sideways ? 0 : 0x40);
                int bar = (sideways ? 0xD417 : 0xD41F) + ((_e.Clock & 1) << 2);
                for (int k = -1; k <= 1; k++)
                {
                    ushort bx = sideways ? r.X : (ushort)(r.X + (k << 11));
                    ushort by = sideways ? (ushort)(r.Y + (k << 12)) : r.Y;
                    _e.Sprites?.DrawFirstFlat(bar, bx, by);
                }
                r.X = sideways ? (ushort)(r.C + ship.X) : ship.X;
                r.Y = sideways ? ship.Y : (ushort)(r.C + ship.Y);
                return After.Keep;
            }
            default: return After.Keep;
        }
    }

    // $04:9378: two sparks $D427 + (clock & $1C) ($02:B19B) at 2 x and -2 x the $02:BC02 vector of the angle from it
    private void Sparks(ObjectRecord r, int angle)
    {
        var (vx, vy) = _e.Tables.VelocityE329(angle);
        ushort x = r.X, y = r.Y;
        int definition = 0xD427 + (_e.Clock & 0x1C);
        r.X = (ushort)((vx << 1) + r.X);
        r.Y = (ushort)((vy << 1) + r.Y);
        _e.Sprites?.DrawFirstFlat(definition, r.X, r.Y);
        r.X = (ushort)(r.X - (vx << 2));
        r.Y = (ushort)(r.Y - (vy << 2));
        _e.Sprites?.DrawFirstFlat(definition, r.X, r.Y);
        r.X = x;
        r.Y = y;
    }

    /// <summary>Steps state 3 waits for the video-memory copy state 2 queued ($DB: the decompression of tile load $4B, then $2000 bytes
    /// at 1 KB a frame in the interrupt; not modelled). Taken from the capture (state 3 from 131,556, state 4 at 131,582): **Hypothesis**
    /// that it is constant.</summary>
    private const int CopySteps = 25;
    private int _copyWait;

    /// <summary>Replay seam (M6 step 9): when set, state 3 asks it whether the copy is still running instead of counting <see cref="CopySteps"/>
    /// (the wait was 26 steps at easy and hard, 25 at normal and beyond hard: the decompression's time, not the level).</summary>
    public Func<bool>? CopyRunning { get; set; }

    // $04:8451, state 2 (the core bursts): $0604 + 1; at $C0 ($04:84F8) tile load $4B ($04:A863 + $2EE: decompressed, $00:8910, and
    // copied to video memory, $DB: the next part's picture, 12am), state 3, $0604 = 0, the body's hit points $F0 (the hit byte 0) and
    // the third form's colours, the list $01:EACE ($00:8A2A: the whole palette, pack table paletteListEACE). Before that, every step: BG1's height $1E22 = a random 0-3 (the
    // shake); on the even ones an explosion ($02:AEAD; none when pool B is full): every 4 clock steps a random sound ($45, $39,
    // $24, $06, $04:8565), then a random type, $BB (+0A = $18), $15 (+0A = $18) or $13 (+0A = $14, its three blasts' offsets +10-+14
    // random & $0F07 | $F0F8), no hitbox, X $4000 + random & $3F80, Y random.
    /// <summary>The tile load state 2 starts ($04:A863 entry $4B: $19:AF22, $2000 bytes to video memory word $7000, sprite tiles 256-511).</summary>
    public const int ThirdFormLoad = 0x4B;

    private void StepState2(ObjectRecord r)
    {
        if (++Height0604 == 0xC0)
        {
            _e.HScroll!.Quarter++;
            Height0604 = 0;
            r.Size = 0xF0;
            r.Hit = 0;
            _copyWait = CopySteps;
            _e.Script?.AddTileLoad(ThirdFormLoad);   // the picture: sprite tiles 256-511 (video memory word $7000, $19:AF22)
            _e.Palette.LoadItems(_thirdFormColours);   // (copied in the same step: Hypothesis, as the script's lists)
            return;
        }
        int shake = _e.Rng.Next() & 3;
        _e.Camera6?.SetBg1V((ushort)shake);
        if ((shake & 1) != 0) return;
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        if ((_e.Clock & 3) == 0) _e.Sounds.Add((_e.Rng.Next() & 3) switch { 0 => 0x45, 1 => 0x39, 2 => 0x24, _ => 0x06 });
        MakeBlast(_e.PoolB.Slots[s], _e.Rng.Next() & 3);
    }

    // $04:8492-$84F3: a blast by the random 0-3 (1: $15, 2: $13, 0 and 3: $BB) in a fresh record; X $4000 + random & $3F80, or
    // ($04:8A8A, states 7-9) a random number reduced below the spread plus $0606
    private void MakeBlast(ObjectRecord b, int kind, int spread = 0)
    {
        b.Mode = 0;
        if (kind == 1) { b.Kind = 0x15; b.Vx = 0x18; }
        else if (kind == 2)
        {
            b.Kind = 0x13;
            b.Vx = 0x14;
            b.B = (ushort)(_e.Rng.Next() & 0x0F07 | 0xF0F8);
            b.C = (ushort)(_e.Rng.Next() & 0x0F07 | 0xF0F8);
            b.D = (ushort)(_e.Rng.Next() & 0x0F07 | 0xF0F8);
        }
        else { b.Kind = 0xBB; b.Vx = 0x18; }
        if (spread == 0) b.X = (ushort)((_e.Rng.Next() & 0x3F80) + 0x4000);
        else
        {
            int x = _e.Rng.Next();
            while (x >= spread) x -= spread;
            b.X = (ushort)(x + _w0606);
        }
        b.Y = (ushort)_e.Rng.Next();
    }

    // $04:8592, state 3: waits for the copy ($DB = 0), then state 4: pool-B slot 1 becomes the next part $C1 at the body (no hitbox,
    // no hit points, standing, +0E = 0), another copy into video memory ($1E:FE10, $00:AC7E; the picture registers $2130 = 2,
    // $2132 = $E0, $2131 = $30, $212C = $10: 12am), $0604 = 0 and the body's hitbox $140E.
    private void StepState3(ObjectRecord r)
    {
        bool running = _copyWait > 0;
        if (running) _copyWait--;
        if (CopyRunning?.Invoke() ?? running) return;
        _e.HScroll!.Quarter++;
        BossScreen = BossScreen with { Main = 0x10, Maths = 0x30 };   // $04:8605
        PatchColumns(0x529, 0xFE10, 4, 10);   // $04:85C5
        var c = _e.PoolB.Slots[1];
        c.Kind = 0xC1;
        c.Mode = 0;
        c.Size = 0;
        c.Hit = 0;
        c.X = r.X;
        c.Y = r.Y;
        c.Vx = c.Vy = 0;
        c.A = 0;
        Height0604 = 0;
        r.Mode = 0x140E;
    }

    // $04:837E, state 1 (the core open): $0608 counts up to $100 (at $C0 and $100 it copies tiles into video memory from $1E:FDC8 /
    // $1E:FDEC, $00:AC7E: the picture's, 12am); below $100 the body is only drawn. From $100, unless it still flashes ($0610): hit
    // ($02:BC3F): sound 3 ($04:9581), $060E = $100 (the recoil), $0610 = 8; destroyed: state 2, $0604 = $0606 = 0 ($212C = $10,
    // $212D = 7: the renderer's) and $1000 points ($02:B91F). Every $20 clock steps a drone $BD ($04:8BA8). Drawn $D2F7 ($02:B143)
    // $060E to the right.
    private void StepState1(ObjectRecord r)
    {
        int count = _w0608 + 1;
        if (count <= 0x100) _w0608 = (ushort)count;
        if (count is 0xC0 or 0x100) PatchColumns(0x568, count == 0xC0 ? 0xFDC8 : 0xFDEC, 3, 6);   // $04:8399 / $04:83A2
        if (count == 0xC0 || count >= 0x100)   // (the copy at $C0 goes on into the hit check too)
        {
            if (_w0610 == 0 && r.Hit != 0)
            {
                if (EnemySystem.TakeDamage(r))
                {
                    _e.HScroll!.Quarter++;
                    Height0604 = 0;
                    _w0606 = 0;
                    BossScreen = BossScreen with { Main = 0x10, Sub = 7 };   // $04:8436
                    _e.AddScore(0x1000);
                    return;
                }
                _e.Sounds.Add(3);
                _w060E = 0x100;
                _w0610 = 8;
            }
            if ((_e.Clock & 0x1F) == 0) MakeDrone(r);
        }
        ushort x = r.X;
        r.X += _w060E;
        _e.Sprites?.DrawFlatAll(0xD2F7, r.X, r.Y >> 8);
        r.X = x;
    }

    // ---- the drones $BD (state 1) and their shots, pool A $2C, $2D, $30 (M5 step 12al2) ----

    public const int Drone = 0xBD, DroneSeeker = 0x2C, DroneDart = 0x2D, DroneWave = 0x30;

    // $04:8BA8: a pool-B record ($02:AEAD) at the body: type $BD, no hitbox yet, hit points 2 scaled ($02:B7AE), heading +12 =
    // $A0 + a random 0-$3F, its velocity ($02:BBEF), +0E = 0 (the first behaviour), +10 = $27 steps, +14 = 0
    private void MakeDrone(ObjectRecord body)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var d = _e.PoolB.Slots[s];
        d.Kind = Drone;
        d.Mode = 0;
        d.Size = (byte)_e.ScaleHitPoints(2);
        d.Hit = 0;
        d.X = body.X;
        d.Y = body.Y;
        d.C = (ushort)((_e.Rng.Next() & 0x3F) + 0xA0);
        (d.Vx, d.Vy) = _e.VelocityBullet(d.C);
        d.A = 0;
        d.B = 0x27;
        d.D = 0;
    }

    // $04:8BED, a drone: moves ($02:AF18); once the body has left state 1, its death ($02:BC56); freed at Y $F000 or X + $2000 from
    // $D000. It takes no damage itself (its hitbox only stops shots). Its behaviour +0E ($04:8C22):
    //   0 ($8C34): drifts out for +10 steps, then takes the behaviour ($0604 + 1 & 7) + 1 ($0604 counts every drone) and the hitbox $0C06;
    //   1 ($8D00, not on the easiest setting): stops; +10 + 8 to $200 (freed); from $100 sound $2E every 4 clock steps and a bullet at
    //     the angle +10 every 16 ($02:C32A);
    //   2 ($8C7D, settings 2-3): homes in: +12 turns by 1 towards the ship ($02:BAF4, $02:BBA0) and gives the velocity ($02:BBEF) until
    //     it comes within 12 pixels and 24 lines (+14 = 1);
    //   3 ($8FC0): stops for $20 steps, aims ($02:BAF4: +12, $02:BBC7 doubled: +14/+16), at $30 a dart pool A $2D with that heading
    //     and velocity (sound $1B) and it is freed;
    //   4 ($8DE1): a beam: sound $2F at the start, the muzzle $D30B (+10 + 4 pixels ahead) for $20 steps, up to five links $D367-$D357
    //     (20 further on clock bit 2) 8 pixels apart, one more every 8 steps; drifts left (vx -$100);
    //   5 ($8D56): stops; from $20 two wave shots pool A $30 every 4 steps (+12 = 0 / 1), freed at $40;
    //   6 ($8F4F): stops; at $10 four seekers pool A $2C at $20, $60, $A0, $E0 (sound $27) and it is freed;
    //   7 ($8E60, settings 2-3): flies at the ship ($02:BAF4, $02:BBC7; sound $2D) and stretches into two, then three images;
    //   8 ($8C66): drifts as drawn.
    private After StepBD(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (BossState != 1) return _e.Die(slot, r);
        if (r.Y >= 0xF000 || (ushort)(r.X + 0x2000) >= 0xD000) return After.Free;
        switch (r.A)
        {
            case 0:
                if (--r.B == 0)
                {
                    Height0604++;
                    r.A = (ushort)((Height0604 & 7) + 1);
                    r.Mode = 0x0C06;
                }
                return DroneIdle(r);
            case 1: return _e.Difficulty == 0 ? DroneIdle(r) : DroneFire(r);
            case 2: return _e.Difficulty < 2 ? DroneIdle(r) : DroneHome(r);
            case 3: return DroneAim(r);
            case 4: return DroneBeam(r);
            case 5: return DroneWaves(r);
            case 6: return DroneBurst(r);
            case 7: return _e.Difficulty < 2 ? DroneIdle(r) : DroneLunge(r);
            default: return DroneIdle(r);
        }
    }

    // $04:8C66
    private After DroneIdle(ObjectRecord r)
    {
        _e.Sprites?.DrawFirstFlat(0xD30B - (r.B >> 1 & 0x1C), r.X, r.Y);
        return After.Keep;
    }

    // $04:8D00 (the bullet's carry is the CMP's: set)
    private After DroneFire(ObjectRecord r)
    {
        r.Vx = r.Vy = 0;
        r.B += 8;
        if (r.B == 0x200) return After.Free;
        if (r.B >= 0x100)
        {
            if ((_e.Clock & 3) == 0) _e.Sounds.Add(0x2E);
            if ((r.B & 0x0F) == 0) _e.Fire(r, borrowCarry: 1, aim: r.B);
        }
        _e.Sprites?.DrawFirstFlat(0xD387 + ((r.B + 8 & 0xF0) >> 2), r.X, r.Y);
        return After.Keep;
    }

    // $04:8C7D
    private After DroneHome(ObjectRecord r)
    {
        if (++r.B == 0x20) r.B = 4;
        _e.Sprites?.DrawFirstFlat(0xD3C7 + (r.B & 0x1C), r.X, r.Y);
        if (r.D != 0) return After.Keep;
        int target = _e.AngleToShipSide(r) & 0xFF;
        int heading = r.C & 0xFF;
        if (heading != target) heading = ((heading - target) & 0x80) != 0 ? heading + 1 & 0xFF : heading - 1 & 0xFF;
        r.C = (ushort)heading;
        (r.Vx, r.Vy) = _e.VelocityBullet(heading);
        if (Apart(r.X, _e.Ship.X) < 0xC00 && Apart(r.Y, _e.Ship.Y) < 0x1800) r.D = 1;
        return After.Keep;
    }

    // $04:8FC0
    private After DroneAim(ObjectRecord r)
    {
        r.B++;
        if (r.B == 0x30)
        {
            int s = _e.PoolA.Allocate();   // $02:AE71
            if (s >= 0)
            {
                var a = _e.PoolA.Slots[s];
                a.Kind = DroneDart;
                a.Mode = 1;
                a.X = r.X;
                a.Y = r.Y;
                a.A = r.C;
                a.Vx = r.D;
                a.Vy = r.E;
                _e.Sounds.Add(0x1B);
            }
            return After.Free;
        }
        if (r.B < 0x20)
        {
            _e.Sprites?.DrawFirstFlat(0xD30F + ((r.B & 0x10) >> 2), r.X, r.Y);
            r.Vx = r.Vy = 0;
            return After.Keep;
        }
        if (r.B == 0x20)
        {
            r.C = (ushort)_e.AngleToShipSide(r);
            var (vx, vy) = _e.Tables.VelocityE129(r.C);
            r.D = (ushort)(vx << 1);
            r.E = (ushort)(vy << 1);
        }
        _e.Sprites?.DrawFirstFlat(0xD317 + ((r.C + 8 & 0xF0) >> 2), r.X, r.Y);
        return After.Keep;
    }

    // $04:8DE1
    private After DroneBeam(ObjectRecord r)
    {
        ushort x = r.X;
        if (r.B == 0) _e.Sounds.Add(0x2F);
        if (r.B < 0x20)
        {
            r.X = (ushort)((r.B << 8) + r.X + 0x400);
            _e.Sprites?.DrawFirstFlat(0xD30B, r.X, r.Y);
            r.X = x;
        }
        r.B++;
        int links = (r.B >> 3) + 1;
        int extra = (_e.Clock & 4) != 0 ? 0x14 : 0;
        foreach (int definition in (ReadOnlySpan<int>)[0xD367, 0xD363, 0xD35F, 0xD35B, 0xD357])
        {
            if (--links < 0) continue;
            _e.Sprites?.DrawFirstFlat(definition + extra, r.X, r.Y);
            r.X += 0x800;
        }
        r.X = x;
        r.Vy = 0;
        r.Vx = 0xFF00;
        return After.Keep;
    }

    // $04:8D56
    private After DroneWaves(ObjectRecord r)
    {
        r.Vx = r.Vy = 0;
        if (++r.B == 0x40) return After.Free;
        if (r.B >= 0x20 && (r.B & 3) == 0)
            for (int k = 0; k < 2; k++)
            {
                int s = _e.PoolA.Allocate();   // $02:AE71
                if (s < 0) break;
                var a = _e.PoolA.Slots[s];
                a.Kind = DroneWave;
                a.Mode = 1;
                a.X = r.X;
                a.Y = r.Y;
                a.Vx = 0xFF80;
                a.Vy = 0;
                a.A = 0;
                a.B = r.Y;
                a.C = (ushort)k;
            }
        _e.Sprites?.DrawFirstFlat(0xD307 - (r.B >> 2 & 0x0C), r.X, r.Y);
        return After.Keep;
    }

    // $04:8F4F
    private After DroneBurst(ObjectRecord r)
    {
        r.Vx = r.Vy = 0;
        if (++r.B != 0x10)
        {
            _e.Sprites?.DrawFirstFlat(0xD37F + ((r.B & 8) >> 1), r.X, r.Y);
            return After.Keep;
        }
        foreach (int angle in (ReadOnlySpan<int>)[0x20, 0x60, 0xA0, 0xE0])
        {
            int s = _e.PoolA.Allocate();   // $02:AE71
            if (s < 0) continue;
            var a = _e.PoolA.Slots[s];
            a.Kind = DroneSeeker;
            a.Mode = 1;
            a.X = r.X;
            a.Y = r.Y;
            a.Vx = a.Vy = 0;
            a.B = a.C = (ushort)angle;
            a.A = 0x10;
        }
        _e.Sounds.Add(0x27);
        return After.Free;
    }

    // $04:8E60: the images lag behind along the heading +10 ($02:BC02; half the vector back for two, a whole one for three)
    private After DroneLunge(ObjectRecord r)
    {
        if (r.B == 0)
        {
            (r.Vx, r.Vy) = _e.Tables.VelocityE129(_e.AngleToShipSide(r));
            _e.Sounds.Add(0x2D);
        }
        r.B += 0x10;
        int definition = 0xD317 + ((r.B & 0xF0) >> 2);
        if (r.B < 0x100)
        {
            _e.Sprites?.DrawFirstFlat(definition, r.X, r.Y);
            return After.Keep;
        }
        ushort x = r.X, y = r.Y;
        var (vx, vy) = _e.Tables.VelocityE329(r.B);
        int images = r.B >= 0x200 ? 3 : 2;
        int backX = images == 3 ? vx : (short)vx >> 1, backY = images == 3 ? vy : (short)vy >> 1;
        r.X = (ushort)(r.X - backX);
        r.Y = (ushort)(r.Y - backY);
        for (int k = 0; k < images; k++)
        {
            _e.Sprites?.DrawFirstFlat(definition, r.X, r.Y);
            r.X += vx;
            r.Y += vy;
        }
        r.X = x;
        r.Y = y;
        return After.Keep;
    }

    // pool A $2C, $02:892A: velocity from its heading +10 ($02:BBEF), moves ($02:AF18), freed at Y $F000 or X $9000; after +0E steps it
    // aims once (+12 = $02:BAF4), then the heading turns by 4 a step towards that angle ($02:BBA0); drawn $DF21 + 4 x (+14 & 3) ($02:B2CB)
    private After StepSeeker(int slot, ObjectRecord r)
    {
        (r.Vx, r.Vy) = _e.VelocityBullet(r.B);
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        bool turn = r.A == 0;
        if (!turn && --r.A == 0)
        {
            r.C = (ushort)_e.AngleToShipSide(r);
            turn = true;
        }
        if (turn)
        {
            int heading = r.B & 0xFF, target = r.C & 0xFF;
            if (heading != target) heading = ((heading - target) & 0x80) != 0 ? heading + 4 & 0xFF : heading - 4 & 0xFF;
            r.B = (ushort)heading;
        }
        r.D++;
        _e.Sprites?.DrawSmallFlat(0xDF21 + ((r.D & 3) << 2), r.X, r.Y, firstPieceOnly: true);
        return After.Keep;
    }

    // pool A $2D, $02:898F: drawn $D317 + ((+0E + 8) & $F0) / 4 ($02:B19B) before and after it moves ($02:AF18 with the draw's carry);
    // freed at Y $F000 or X $9000
    private After StepDart(int slot, ObjectRecord r)
    {
        int definition = 0xD317 + ((r.A + 8 & 0xF0) >> 2);
        int carry = _e.Sprites?.DrawFirstFlat(definition, r.X, r.Y) ?? 0;
        _e.MoveWithVelocity(r, carry);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        _e.Sprites?.DrawFirstFlat(definition, r.X, r.Y);
        return After.Keep;
    }

    // pool A $30, $02:8388: moves ($02:AF18), freed at Y $F000 or X $9000; +0E + 8 a step, Y = the line +10 plus (+12 = 1) or minus
    // (+12 = 0) 4 x the sine ($02:BA87, $01:E329) of it; drawn $DFD5 / $DFD9 ($02:B276, with the addition's carry)
    private After StepWave(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        r.A += 8;
        int wave = _e.Tables.SineE329[r.A & 0xFF] << 2 & 0xFFFF;
        if (r.C == 0) wave = -wave & 0xFFFF;
        int y = wave + r.B;
        r.Y = (ushort)y;
        _e.Sprites?.DrawBulletFlat(r.C != 0 ? 0xDFD5 : 0xDFD9, r.X, r.Y, carry: y >> 16);
        return After.Keep;
    }

    // (the upload itself, at $8008 / $4001, is the sound driver's: M7)
    private void Upload(int loadAt, int list, int end, int sound)
    {
        _w060A++;
        if (_w060A == loadAt) _e.Sounds.Add(EnemySystem.SoundLoadDeferred(list));   // $04:8159 / $04:8185 -> $00:8115
        if (_w060A < end) return;
        _e.Sounds.Add(sound);
        _w060A = 0;
    }

    // $04:821B, state 0 (phase 1), only once BG1 has stopped ($0810 = 0): $74 = $1E20 (no sideways shift next step); at BG2's stage
    // position $1258 it becomes $1259 (BG2's creep ends), $0600 = $BA and $7A = 0. The rocks circle the point ($2800, $7000) at the angle
    // $0604 / 4 (negated while $0606 is 1): rock 1 at 4 x the $02:BC02 vector from it, rock 2 opposite. $0604 + 4 each step:
    //   to $FC: the rocks fade in (entries 208-223 = the 16 colours $04:F6C1 scaled by $0604), at $FC they get their hitbox $240A;
    //   $100-$3FF: shown (the colour maths off: $2131 = 0, $212C = $17); once both pods are gone, $0604 jumps to $300 or on and the rocks
    //     lose their hitbox;
    //   $400-$4FF: they fade out (weight $FF - ($0604 - $400)), without hitbox;
    //   $500: with a pod left: $0604 = 0 and the circling turns the other way ($0606 ^ 1); with both gone: state 1, the body's hit points
    //     $F0, the rocks cleared, $0604-$0608 = 0, then $0606 = 1.
    // The picture registers ($2131 = $30 / 0, $212C = $10 / $17 / $15, $212D = 2) are the renderer's (12am).
    private void StepPhase1(ObjectRecord r)
    {
        var scroll = _e.Scroll!;
        if (scroll.Bg1.Speed != 0) return;
        _e.Offsets.HoldPixels(scroll.Bg1.Position);
        if (scroll.Bg2.StagePosition == 0x1258)
        {
            scroll.Bg2.SetStagePosition(0x1259);
            _e.SectionMode = Boss;
            _e.Offsets.ClearShiftX();
        }
        var p = _e.PoolB.Slots;
        int angle = Height0604 >> 2;
        if (_w0606 != 0) angle = -angle;
        var (vx, vy) = _e.Tables.VelocityE329(angle);
        p[1].X = (ushort)((vx << 2) + 0x2800);
        p[1].Y = (ushort)((vy << 2) + 0x7000);
        p[2].X = (ushort)(-(vx << 2) + 0x2800);
        p[2].Y = (ushort)(-(vy << 2) + 0x7000);
        int count = Height0604 = (ushort)(Height0604 + 4);
        if (count < 0x100)
        {
            if (count == 0xFC) p[1].Mode = p[2].Mode = 0x240A;
            FadeRocks(count);
            return;
        }
        int past = count - 0x400;
        bool podsLeft = p[PodSlotA].Kind == Pod || p[PodSlotB].Kind == Pod;
        if (past < 0)
        {
            BossScreen = BossScreen with { Main = 0x17, Maths = 0 };   // $04:82A6: shown, no colour maths
            if (podsLeft) return;
            if (count < 0x300) Height0604 = (ushort)(count | 0x300);
            p[1].Mode = p[2].Mode = 0;
            return;
        }
        if (past == 0) p[1].Mode = p[2].Mode = 0;
        if (past != 0x100)
        {
            FadeRocks(0xFF - past);
            return;
        }
        if (!podsLeft)
        {
            _e.HScroll!.Quarter++;
            _w0606 = _w0608 = 0;
            r.Size = 0xF0;
            r.Hit = 0;
            p[1].Kind = p[1].Mode = 0;
            p[2].Kind = p[2].Mode = 0;
            BossScreen = BossScreen with { Main = 0x15, Sub = 2 };   // $04:8304
        }
        Height0604 = 0;
        _w0606 ^= 1;
    }

    // $04:834D: entries 208-223 = the rocks' colours scaled by the weight (its low byte)
    private void FadeRocks(int weight)
    {
        for (int k = 0; k < 16; k++) _e.Palette.Set(208 + k, Stage.PaletteBuffer.Scale(_bossColours[k], weight));
        BossScreen = BossScreen with { Main = 0x10, Maths = 0x30 };   // $04:836C: the sprites added onto the layers (the sub screen)
    }

    // $04:8000, a rock: drawn $D2DF ($02:B143) once BG1 has stopped; the body moves it
    private After StepBE(int slot, ObjectRecord r)
    {
        if (_e.Scroll!.Bg1.Speed == 0) _e.Sprites?.DrawFlatAll(0xD2DF, r.X, r.Y >> 8);
        return After.Keep;
    }

    // $04:8030, an eye pod: rides the scenery ($02:AEE9); hit ($02:BC3F): sound 3 and a recoil +0E = $180; destroyed ($04:8014): when
    // the other pod is gone too, $060A = $8000 (the body's sound sequence), then its death ($02:BC56). The recoil falls by $80 a step
    // and pushes it right; drawn $D2F3 there ($02:B143); it fires by chance ($02:C2E9) from 4 pixels further left.
    private After StepBF(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r))
            {
                var other = _e.PoolB.Slots[slot == PodSlotA ? PodSlotB : PodSlotA];
                if (other.Kind != Pod) _w060A = 0x8000;
                return _e.Die(slot, r);
            }
            r.A = 0x180;
            _e.Sounds.Add(3);
        }
        if (r.A != 0) r.A -= 0x80;
        ushort x = r.X;
        r.X += r.A;
        _e.Sprites?.DrawFlatAll(0xD2F3, r.X, r.Y >> 8);
        r.X -= 0x400;
        _e.MaybeFire(r);
        r.X = x;
        return After.Keep;
    }
}

/// <summary>The final boss's picture registers (<see cref="Stage6Types.BossScreen"/>).</summary>
public readonly record struct BossScreenRegisters(int Main, int Sub, int Maths);
