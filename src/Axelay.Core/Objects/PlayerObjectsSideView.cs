namespace Axelay.Core.Objects;

/// <summary>
/// The player-object loop on side-view stages ($02:98E9 -> $02:9944, handlers through $02:9B16; docs/ship-findings.md
/// section 9): the ground check runs on every side-view stage, with Y in pixels, and the handlers move in screen units (X in
/// half pixels) and draw without the perspective table. Stage 2's kinds are ported (the shots of weapon ids 2, 3, 7, the
/// lost-weapon shot, sparks, the bomb and its blast); others throw. Not here: the $0600 = $95 path (BG1 and BG2 both checked,
/// with the offsets $0602/$0604), stage 4's ground values 3 and up.
/// </summary>
public sealed partial class PlayerObjects
{
    /// <summary>Side view ($5C = 0): the side-view loop, handlers and spark motion.</summary>
    public bool SideView { get; set; }

    /// <summary>Stage 4's camera ($1E22) this step; null on the other stages.</summary>
    public ushort? WaterCamera { get; set; }

    /// <summary>Stage 4's tilemap pairs for ground flags from 3 up (the table $01:DD25).</summary>
    public IReadOnlyList<int>? WallTiles { get; set; }

    // $02:98E9 (stage 4, every record, every step): an object at the water's surface draws a ripple there, one of four frames at random.
    // The carry into the height is the subtraction's for the first record and clear for the others; the X subtraction borrows 1.
    private void DrawSurfaceRipples(ushort camera)
    {
        var y = (ushort)((WaterLineForRipples - camera) << 8);
        for (int s = 0; s < Count; s++)
        {
            var r = Slots[s];
            if (r.IsFree) continue;
            int height = (r.Y >> 8) + camera + (s == 0 ? 1 : 0);
            if (height is < RippleFrom or >= RippleTo) continue;
            Sprites?.SetOwner(SpritePool.Ripples, s, r.Kind);
            int frame = _rng.Next() & 0x0C;
            Sprites?.DrawAtFlat(RippleFrames + frame, (ushort)(r.X - 0x401), y);
        }
    }

    private const int WaterLineForRipples = 0x136, RippleFrom = 0x138, RippleTo = 0x148, RippleFrames = 0x9A1B;

    private void StepSide(ushort clock)
    {
        if (WaterCamera is { } camera) DrawSurfaceRipples(camera);
        for (int s = (clock & 1) != 0 ? 0 : 1; s < Count; s += 2)
        {
            var r = Slots[s];
            if (r.IsFree) continue;
            if (Hull != null) { if (r.Mode != 0 && r.X < 0x8000 && Hull.FlagAt(r.X >> 8, r.Y >> 8) is { Flag: not 0 } h) r.Hit = (byte)(h.Layer == 1 ? 0xFF : 0xFE); }   // $02:9971: the hulls (BG1 $FF, BG2 $FE)
            else if (!GroundOff && Ground != null && GroundTable != null && r.Mode != 0) CheckGroundSide(r);
            Sprites?.SetOwner(SpritePool.PlayerObjects, s, r.Kind);
            RunSide(s, r);
        }
    }

    // $02:9A0F-$9A3C: the BG1 tile under the object (Y halved: the table counts 2-pixel units); 1 = hit, 2 = hit and the tile
    // is erased; 3 and up only on stage 4 ($1E62 = 3), nothing elsewhere
    private void CheckGroundSide(ObjectRecord r)
    {
        int xHigh = r.X >> 8;
        if (xHigh >= 0x80) return;
        int row = (((r.Y >> 9) + _offsets.GroundY) & 0xFF) >> 2;
        int column = ((xHigh + _offsets.GroundX) & 0xFC) >> 2;
        int flag = GroundTable![Ground!.EntryAt(column, row) & 0x3FF];
        if (flag == 0) return;
        if (flag > 2)
        {
            if (WaterCamera == null || WallTiles == null) return;   // $02:9A4A
            BreakWall(column, row, flag);
            r.Hit = 0xFF;
            return;
        }
        if (flag == 2)
        {
            ErasedTiles.Add((column, row));
            Ground.Erase(column, row);
        }
        r.Hit = 0xFF;
    }

    // $02:9A56 (stage 4): flags 3 and up replace two tiles side by side with a pair from the table; an even flag's pair starts one tile
    // to the left (the RAM offset - 2, so column 0 reaches the end of the row before), then the sound $0B; the video-memory copy is <see cref="Stage.Bg1VideoMemory"/>
    private void BreakWall(int column, int row, int flag)
    {
        int index = flag - 3;
        int offset = row * 64 + column;
        if ((index & 1) != 0) { index--; offset--; }
        for (int i = 0; i < 2; i++, offset++)
            Ground!.Write(offset & 63, offset >> 6, (ushort)WallTiles![index + i]);
        Sounds.Add(0x0B);   // $02:9AB3
    }

    private void RunSide(int s, ObjectRecord r)
    {
        switch (r.Kind)
        {
            case Shot or Shot6: StepStraightShotSide(r); break;
            case SideShot: StepSideShotSide(r); break;
            case LaserShot: StepLaserShotSide(r); break;
            case SpreadShot: StepSpreadShotSide(r); break;
            case Spark: StepSparkSide(r); break;
            case Bomb: if (r.Mode != 0) StepBombSide(r); else StepBombTrailSide(r); break;
            case Fragment: StepFragmentSide(r); break;
            case Blast: StepBlastSide(s, r); break;
            case WindBeam: StepWindBeam(r); break;   // $02:A692 serves both views
            case ExplosionBomb: StepExplosionBombSide(s, r); break;
            case ClusterBomb: StepClusterBombSide(r); break;
            case Fireball: StepFireballSide(r); break;
            case Orb: StepOrbSide(r); break;
            case Needle: StepNeedleSide(r); break;
            default: throw new NotSupportedException($"side-view player object type ${r.Kind:X2} in slot {s} is not ported");
        }
    }

    /// <summary>$02:AB12: Y += scenery Y + vy, X += vx with the carries (entering a handler the carry is 0). Returns the last carry.</summary>
    private int MoveSide(ObjectRecord r, int carry = 0)
    {
        int y = r.Y + _offsets.Y + carry;
        int y2 = (ushort)y + r.Vy + (y >> 16);
        r.Y = (ushort)y2;
        int x = r.X + r.Vx + (y2 >> 16);
        r.X = (ushort)x;
        return x >> 16;
    }

    // the shots' right edge ($02:9CFC, $02:A802, $02:9FC4): gone once X + 8 px passes $A000
    private static bool PastRightEdge(ObjectRecord r) => (ushort)(r.X + 0x0800) >= 0xA000;

    // types 4 and 6, $02:9CF9 (the lost-weapon shot): a hit leaves sparks ($00:C625)
    private void StepStraightShotSide(ObjectRecord r)
    {
        MoveSide(r);
        if (PastRightEdge(r)) { r.Free(); return; }
        if (r.Hit != 0) { Effects?.Spray(r, perspective: false); r.Free(); return; }
        Sprites?.DrawSmallFlat(0xDEED, r.X, r.Y, firstPieceOnly: false);
    }

    // type 7, $02:A7FF (weapon 2): four frames by E's low byte
    private void StepLaserShotSide(ObjectRecord r)
    {
        MoveSide(r);
        if (PastRightEdge(r) || r.Hit != 0) { r.Free(); return; }
        int e = (r.E + 1) & 0xFF;
        r.E = (ushort)(r.E & 0xFF00 | e);
        Sprites?.DrawFlat(0x879D + ((e << 1) & 0x0C), r.X, r.Y, PaletteOffset033C);
    }

    // type 8, $02:9C65 (weapon 3): straight move without the scenery offset; A = angle (frame); a hit leaves sparks
    private void StepSpreadShotSide(ObjectRecord r)
    {
        int y = r.Y + r.Vy;
        r.Y = (ushort)y;
        r.X = (ushort)(r.X + r.Vx + (y >> 16));
        if (OffScreen(r)) { r.Free(); return; }
        if (r.Hit != 0) { Effects?.Spray(r, perspective: false); r.Free(); return; }
        Sprites?.DrawCentredFlat(0x87D5 + (((r.A + 8) & 0xF0) >> 2), r.X, r.Y, PaletteOffset033E, carry: 0);
    }

    // type 5, $02:9E89 (second fire of weapons 2 and 3): down and back for A's high byte updates (or until the ground is ahead),
    // then straight right; when hit it stops and explodes over B
    private void StepSideShotSide(ObjectRecord r)
    {
        MoveSide(r);
        if (OffScreen(r)) { r.Free(); return; }
        if (r.B != 0)
        {
            Sprites?.DrawSmallFlat(0xDEFD + (r.B & 0xFC), r.X, r.Y, firstPieceOnly: false);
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
                Sprites?.DrawSmallFlat(0xDEF1, r.X, r.Y, firstPieceOnly: false);
                return;
            }
            r.A = (ushort)(r.A & 0xFF00 | 1);
            r.Vy = 0;
            r.Vx = 0x0400;
        }
        r.E = (ushort)(r.E & 0xFF00 | ((r.E + 1) & 0xFF));
        Sprites?.DrawSmallFlat(0xDEF1 + ((r.E & 1) << 2), r.X, r.Y, firstPieceOnly: false);
    }

    // type 9, $02:9D49 (sparks): animation by A (0-6); the subtractions run with the carry clear (one more)
    private void StepSparkSide(ObjectRecord r)
    {
        MoveSide(r);
        if (OffScreen(r)) { r.Free(); return; }
        switch (r.A)
        {
            case 0:
                if (++r.B == 20) { r.Free(); return; }
                Sprites?.DrawSmallFlat(0xDEFD + (r.B & 0x1C), r.X, r.Y, firstPieceOnly: true);
                break;
            case 1 or 2:
                if (++r.B == 20) { r.Free(); return; }
                Sprites?.DrawSmallFlat((r.B & 4) + r.C, r.X, r.Y, firstPieceOnly: true);
                break;
            case 3 or 4:
                r.Vx -= 0x21;
                Sprites?.DrawFirstFlat(r.C, r.X, r.Y);
                break;
            case 5:
                r.Vx -= 0x19;
                Sprites?.DrawSmallFlat(r.C, r.X, r.Y, firstPieceOnly: false);
                break;
            case 6:
                r.Vy -= 0x19;
                Sprites?.DrawSmallFlat(r.C, r.X, r.Y, firstPieceOnly: true);
                break;
            default:
                throw new NotSupportedException($"spark animation {r.A} is not ported");
        }
    }

    // type $0C with a mode word, $02:9FB9 (weapon 7's bomb): bobs by the sine of C and speeds up to the right
    private void StepBombSide(ObjectRecord r)
    {
        MoveSide(r);
        if (PastRightEdge(r)) { BecomeBlast(r, visible: false); return; }
        if (r.Hit != 0) { BecomeBlast(r, visible: true); return; }
        r.C = (ushort)((r.C + 4) & 0xFF);
        r.Vy = (ushort)_tables.SineE129[r.C];
        r.Vx += 0x40;
        Sprites?.DrawCentredFlat(0x8871 + (r.C & 4), r.X, r.Y, PaletteOffset0346, carry: 0);
    }

    // type $0C without a mode word, $02:A137: the bomb's trail, as the top view's ($02:A313) turned sideways: it restarts
    // half a tile behind the bomb (B = the bomb's record) and drifts left
    private void StepBombTrailSide(ObjectRecord r)
    {
        r.A -= 2;
        if ((short)r.A < 0)
        {
            var bomb = Slots[SlotOf(r.B)];
            if (bomb.Kind != Bomb) { r.Free(); return; }
            r.X = (ushort)(bomb.X - 0x400);
            r.Y = bomb.Y;
            r.Vx = 0xFC00;
            r.Vy = 0;
            r.A = 0x0F;
            return;
        }
        int definition = (ushort)(0x8885 - (r.A & 0x0C));
        int noBorrow = r.X >= r.Vx ? 1 : 0;   // SEC; SBC: the carry $02:B0CA borrows with
        r.X -= r.Vx;
        Sprites?.DrawCentredFlat(definition, r.X, r.Y, PaletteOffset0346, noBorrow);
        MoveSide(r);   // the carry after $02:B0CA is taken as 0 (it comes from adding the palette offset to an attribute word)
        r.X += r.Vx;
        Sprites?.DrawPieceAgainFlat(definition, r.X, r.Y, PaletteOffset0346);   // $02:B08B
    }

    // type $12, $02:A02C: the blast; visible (B != 0) it jitters at random and throws a fragment into a free record behind it
    private void StepBlastSide(int s, ObjectRecord r)
    {
        if (--r.A == 0) { r.Free(); return; }
        if (r.B == 0) return;
        MoveScenery(r);
        ushort x = r.X, y = r.Y;
        (r.X, _) = Jitter(r.X, 0x0700, 0x0400);
        (r.Y, int carry) = Jitter(r.Y, 0x0F00, 0x0800);
        Sprites?.DrawCentredFlat(0x8885, r.X, r.Y, PaletteOffset0346, carry);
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
            f.X = (ushort)(r.X - f.Vx);   // the free record's old velocity ($02:A0C6)
            f.Y = r.Y;
            int angle = (_rng.Next() & 0x3F) + 0x20;
            var (vx, vy) = _tables.VelocityE129(angle);
            f.Vx = (ushort)(vx << 1);
            f.Vy = (ushort)(vy << 1);
            f.A = 8;
            return;
        }
    }

    // type $11, $02:A0F6: a fragment of the blast, drawn twice (behind and ahead)
    private void StepFragmentSide(ObjectRecord r)
    {
        if (--r.A == 0) { r.Free(); return; }
        r.X -= r.Vx;
        int noBorrow = r.Y >= r.Vy ? 1 : 0;
        r.Y -= r.Vy;
        Sprites?.DrawCentredFlat(0x8889, r.X, r.Y, PaletteOffset0346, noBorrow);
        MoveSide(r);   // carry after $02:B0CA taken as 0, as for the trail
        r.X += r.Vx;
        int sum = r.Y + r.Vy;
        r.Y = (ushort)sum;
        Sprites?.DrawCentredFlat(0x888D, r.X, r.Y, PaletteOffset0346, sum >> 16);
    }
}
