namespace Axelay.Core.Objects;

/// <summary>
/// The particle list ($7E:0D00-$0DF9, 25 entries of 10 bytes: timer, X, Y, vx, vy; docs/enemy-findings.md section 4): small
/// sparks with screen positions in 1/256 pixel. Moved and drawn at the end of each step ($00:C876 from $02:ADF8) as 8x8
/// sprites (attribute word $300E). Added by: a spread shot that hits ($00:C636, three sprays), a shot-down bullet ($00:C764,
/// a ring of eight) and bosses ($00:C65C, aimed).
/// </summary>
public sealed class EffectList(MotionTables tables, Rng rng)
{
    public const int Count = 25;
    public const ushort SparkWord = 0x300E;

    public sealed class Particle
    {
        public ushort Timer, X, Y, Vx, Vy;
    }

    public Particle[] Slots { get; } = Enumerable.Range(0, Count).Select(_ => new Particle()).ToArray();

    /// <summary>$00:C876: every live particle counts down, moves (one leaving the screen sideways ends) and is drawn.</summary>
    public void Step(SpriteList? sprites)
    {
        for (int i = 0; i < Count; i++)
        {
            var p = Slots[i];
            if (p.Timer == 0) continue;
            p.Timer--;
            ushort x = (ushort)(p.X + p.Vx);
            if (((x ^ p.X) & 0x8000) != 0 && (x < 0x100 || x >= 0xFF00)) { p.Timer = 0; continue; }   // wrapped past an edge
            p.X = x;
            p.Y = (ushort)(p.Y + p.Vy);
            sprites?.SetOwner(SpritePool.Particles, i, 0);
            sprites?.DrawSpark(p.X >> 8, p.Y >> 8, SparkWord);
        }
    }

    private Particle? Free(int from, out int index)
    {
        for (index = from; index < Count; index++) if (Slots[index].Timer == 0) return Slots[index];
        return null;
    }

    /// <summary>$00:C636 (a spread shot hit something): up to three sparks thrown back from the object, with its Y high byte mapped
    /// through the perspective table; side view ($00:C625, a shot hit something) the same without the mapping.</summary>
    public void Spray(ObjectRecord r, bool perspective = true)
    {
        ushort y = perspective ? (ushort)(tables.Perspective[r.Y >> 8] << 8 | r.Y & 0xFF) : r.Y;
        int from = 0;
        for (int i = 0; i < 3; i++)
        {
            var p = Free(from, out from);
            if (p == null) return;   // the list is full: the remaining sparks are not made
            // $00:C80B: no spark (but no failure either) when the X position, doubled, would pass $FFFF
            int x = (ushort)(r.X - r.Vx);
            if ((x & 0x8000) != 0) continue;
            p.X = (ushort)(x << 1);
            p.Y = (ushort)(y - r.Vy);
            int vx = (rng.Next() & 0x03FC) - 0x200 + r.Vx;
            p.Vx = (ushort)-((short)vx >> 2);
            int vy = (rng.Next() & 0x07FC) - 0x400 + r.Vy;
            p.Vy = (ushort)-((short)vy >> 3);
            p.Timer = 8;
        }
    }

    /// <summary>$00:C764 (top view; a shot-down bullet): eight sparks in a ring, from the object's position with its Y high byte
    /// mapped through the perspective table; each needs a free entry (searched from the start each time).
    /// Returns the carry the last spark leaves (the shot collision goes on with it): 1 when the list was full, else bit 0 of its
    /// vertical velocity before halving.</summary>
    public int Ring(ObjectRecord r, bool topView = true)
    {
        ushort y = topView ? (ushort)(tables.Perspective[r.Y >> 8] << 8 | r.Y & 0xFF) : r.Y;
        int carry = 1;
        foreach (int angle in new[] { 0xA0, 0x60, 0xC0, 0x40, 0xE0, 0x20, 0x80, 0x00 })
        {
            var p = Free(0, out _);
            if (p == null) { carry = 1; continue; }
            var (vx, vy) = tables.VelocityBBAE(angle);
            carry = vy & 1;
            p.X = (ushort)(r.X << 1);
            p.Y = y;
            p.Vx = vx;
            p.Vy = (ushort)((short)vy >> 1);
            p.Timer = 0x10;
        }
        return carry;
    }

    /// <summary>$00:C65C (bosses): one spark at a position given in the object's units (X doubled for the screen), thrown along
    /// <paramref name="angle"/>: it starts out along the angle and flies back in over its 32 steps; none when the
    /// list is full.</summary>
    public void Throw(ushort x, ushort y, int angle)
    {
        var p = Free(0, out _);
        if (p == null) return;
        var (vx, vy) = tables.VelocityBBAE(angle);
        p.X = (ushort)((x << 1) + (vx << 6) + 0x400);
        p.Y = (ushort)((vy << 6) + y);
        p.Vx = (ushort)((-vx << 1) - 0x80);
        p.Vy = (ushort)(-vy << 1);
        p.Timer = 0x20;
    }

    /// <summary>$00:C6C0 (stage 4, the deep water): one spark from a position in the object's units (X doubled for the screen), moving
    /// along <paramref name="angle"/> for 32 steps; none when the list is full.</summary>
    public void Drift(ushort x, ushort y, int angle)
    {
        var p = Free(0, out _);
        if (p == null) return;
        var (vx, vy) = tables.VelocityBBAE(angle);
        p.X = (ushort)(x << 1);
        p.Y = y;
        p.Vx = (ushort)(vx << 1);
        p.Vy = (ushort)(vy << 1);
        p.Timer = 0x20;
    }

    /// <summary>$00:C6FE (stage 3 mid-boss, a laser spark): one spark thrown out along <paramref name="angle"/> from a position in the object's units (the screen Y through the perspective table; the Y word keeps its old low byte), lasting 12 steps.</summary>
    public void Laser(ushort x, ushort y, int angle)
    {
        var p = Free(0, out _);
        if (p == null) return;
        var (vx, vy) = tables.VelocityBBAE(angle);
        p.X = (ushort)(((vx << 4) + x) << 1);
        p.Y = (ushort)(((tables.Perspective[y >> 8] << 8) | (p.Y & 0xFF)) + (vy << 4));
        p.Vx = (ushort)(-vx << 1);
        p.Vy = (ushort)-vy;
        p.Timer = 0x0C;
    }

    /// <summary>Replay set-up and comparison: the 250 bytes as the original stores them.</summary>
    public byte[] ToBytes()
    {
        var b = new byte[Count * 10];
        for (int i = 0; i < Count; i++)
        {
            var p = Slots[i];
            ushort[] w = [p.Timer, p.X, p.Y, p.Vx, p.Vy];
            for (int k = 0; k < 5; k++) { b[i * 10 + 2 * k] = (byte)w[k]; b[i * 10 + 2 * k + 1] = (byte)(w[k] >> 8); }
        }
        return b;
    }

    public void FromBytes(byte[] b)
    {
        for (int i = 0; i < Count; i++)
        {
            ushort W(int k) => (ushort)(b[i * 10 + 2 * k] | b[i * 10 + 2 * k + 1] << 8);
            var p = Slots[i];
            p.Timer = W(0); p.X = W(1); p.Y = W(2); p.Vx = W(3); p.Vy = W(4);
        }
    }
}
