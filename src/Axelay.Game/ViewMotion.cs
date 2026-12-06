using Axelay.Core.Enemies;
using Axelay.Core.Objects;
using Axelay.Core.Stage;
using Microsoft.Xna.Framework;

namespace Axelay.Game;

/// <summary>A mode-7 picture's offsets (matrix elements in 8.8, centre and scrolls in pixels).</summary>
public readonly record struct Mode7Motion(float A, float B, float C, float D, float CentreX, float CentreY, float ScrollX, float ScrollY)
{
    public bool IsZero => this == default;
}

/// <summary>
/// The offsets that move the newest step's picture back towards the step before it (M16 step 4, decision 0008): each is
/// (previous - newest) x (1 - fraction), in original pixels, so the renderers draw the newest view plus these and show a moment
/// between the two steps. At fraction 1, at a cut or with blending off every offset is 0 and the picture is exactly today's.
/// Built by <see cref="Build"/>, a pure function of the views (no graphics). What blends (milestone-16.md "Research results"):
/// layer positions and scrolls, per-line position tables element by element, the side view's band and star scrolls, the mode-7
/// matrix, centre and scroll, stage 4's water camera, and sprites matched by owner; everything else snaps (shows the newest).
/// </summary>
public sealed class ViewMotion
{
    /// <summary>A layer value moving more than this in a step jumps (a respawn, the boss rush skip, the map ring): it snaps.</summary>
    public const float LayerJump = 32;

    /// <summary>A sprite moving more than this in a step is taken for another object or a jump: it snaps.</summary>
    public const float SpriteJump = 32;

    /// <summary>A mode-7 matrix element changing more than this (8.8: a quarter) in a step snaps the mode-7 picture.</summary>
    public const float MatrixJump = 64;

    public static readonly ViewMotion None = new();

    /// <summary>BG1's offset (top view: the ground's horizontal scroll and the table position; side view: the scrolls outside the band; stage 4: the camera).</summary>
    public Vector2 Bg1 { get; init; }

    /// <summary>The top view's BG1 horizontal scroll above the ground line.</summary>
    public float Bg1TopX { get; init; }

    public Vector2 Bg2 { get; init; }

    /// <summary>Stage 4's BG3 vertical scroll (the water's camera).</summary>
    public float Bg3Y { get; init; }

    /// <summary>The side view's BG1 band scrolls (only when both steps have the same band).</summary>
    public Vector2 Band { get; init; }

    /// <summary>Per-line or per-entry tables, index for index with the newest view's table (null: none, or snapped).</summary>
    public float[]? Bg1VLines { get; init; }
    public float[]? Bg2HLines { get; init; }
    /// <summary>BG1's horizontal wave: stage 3's boss (32 entries), stage 6's final boss (33 words), stage 4's death wave (even, odd).</summary>
    public float[]? Wave { get; init; }
    public float[]? Stars { get; init; }
    public float[]? Ripple { get; init; }
    /// <summary>The mode-2 band's column offsets (vertical scroll per tile column).</summary>
    public float[]? Columns { get; init; }

    public Mode7Motion Mode7 { get; init; }

    /// <summary>One offset per sprite of the newest view (null: none move).</summary>
    public Vector2[]? Sprites { get; init; }

    /// <summary>Everything is 0: the picture is the newest step's.</summary>
    public bool IsZero =>
        Bg1 == Vector2.Zero && Bg1TopX == 0 && Bg2 == Vector2.Zero && Bg3Y == 0 && Band == Vector2.Zero && Mode7.IsZero &&
        Zero(Bg1VLines) && Zero(Bg2HLines) && Zero(Wave) && Zero(Stars) && Zero(Ripple) && Zero(Columns) &&
        (Sprites == null || Sprites.All(s => s == Vector2.Zero));

    private static bool Zero(float[]? t) => t == null || t.All(v => v == 0);

    private enum Kind { Top, Side, Flooded }

    private static Kind KindOf(StageFrameView v) => v.Side == null ? Kind.Top : v.Side.Water != null ? Kind.Flooded : Kind.Side;

    /// <summary>
    /// The offsets for a picture at <paramref name="fraction"/> (0-1) of the way from <paramref name="previous"/> to
    /// <paramref name="newest"/> (the views after the last two steps; null previous: a cut, nothing blends).
    /// <paramref name="older"/> (the view a step before <paramref name="previous"/>, may be null) is for sprites drawn every
    /// other step: one missing from the previous view but drawn in the older one moves half the way between them per step.
    /// </summary>
    public static ViewMotion Build(StageFrameView? older, StageFrameView? previous, StageFrameView newest, double fraction)
    {
        if (previous is not { } prev || KindOf(prev) != KindOf(newest)) return None;
        if (fraction >= 1) return HeldMode7(older, prev, newest);
        float keep = (float)(1 - Math.Clamp(fraction, 0, 1));
        var sprites = SpriteOffsets(older is { } o && KindOf(o) == KindOf(newest) ? o : null, prev, newest, keep);
        var motion = KindOf(newest) switch
        {
            Kind.Top => Top(prev, newest, keep),
            Kind.Side => Side(prev.Side!, newest.Side!, keep, older is { } os && KindOf(os) == Kind.Side ? os.Side : null),
            _ => Flooded(prev.Side!, newest.Side!, keep),
        };
        return motion is null ? new ViewMotion { Sprites = sprites } : CopyWith(motion, sprites);
    }

    private static ViewMotion CopyWith(ViewMotion m, Vector2[]? sprites) => new()
    {
        Bg1 = m.Bg1, Bg1TopX = m.Bg1TopX, Bg2 = m.Bg2, Bg3Y = m.Bg3Y, Band = m.Band, Bg1VLines = m.Bg1VLines, Bg2HLines = m.Bg2HLines,
        Wave = m.Wave, Stars = m.Stars, Ripple = m.Ripple, Columns = m.Columns, Mode7 = m.Mode7, Sprites = sprites,
    };

    /// <summary>The offset of one value: (previous - newest) x keep, the difference taken the short way round
    /// <paramref name="modulus"/>; 0 when it jumps more than <paramref name="jump"/>.</summary>
    public static float Offset(double previous, double newest, double modulus, float keep, float jump = LayerJump)
    {
        double d = previous - newest;
        d -= modulus * Math.Floor(d / modulus + 0.5);
        return Math.Abs(d) > jump ? 0 : (float)(d * keep);
    }

    private static float[]? Table<T>(IReadOnlyList<T>? previous, IReadOnlyList<T>? newest, Func<T, double> value, double modulus, float keep)
    {
        if (previous == null || newest == null || previous.Count != newest.Count) return null;
        var t = new float[newest.Count];
        for (int i = 0; i < t.Length; i++) t[i] = Offset(value(previous[i]), value(newest[i]), modulus, keep);
        return t;
    }

    private const double Word = 65536;

    // top view: the table positions and horizontal scrolls (16 bits), the per-line tables; a different layout of the layers
    // (tables built, BG1 flat, the stage 3 boss, stage 5's strip, a table appearing or going) snaps them
    private static ViewMotion? Top(StageFrameView p, StageFrameView n, float keep)
    {
        if (p.TablesBuilt != n.TablesBuilt || p.Bg1Flat != n.Bg1Flat || (p.Boss3 == null) != (n.Boss3 == null) || p.Bg2Strip != n.Bg2Strip ||
            (p.Bg1VLines == null) != (n.Bg1VLines == null) || (p.Bg2HLines == null) != (n.Bg2HLines == null) || (p.Boss3?.Wave == null) != (n.Boss3?.Wave == null))
            return null;
        return new ViewMotion
        {
            Bg1 = new(Offset(p.Bg1HScrollGround, n.Bg1HScrollGround, Word, keep), Offset((short)p.Bg1TablePosition, (short)n.Bg1TablePosition, Word, keep)),
            Bg1TopX = Offset(p.Bg1HScrollTop, n.Bg1HScrollTop, Word, keep),
            Bg2 = new(Offset(p.Bg2HScroll, n.Bg2HScroll, Word, keep), Offset((short)p.Bg2TablePosition, (short)n.Bg2TablePosition, Word, keep)),
            Bg1VLines = Table(p.Bg1VLines, n.Bg1VLines, v => v, Word, keep),
            Bg2HLines = Table(p.Bg2HLines, n.Bg2HLines, v => (short)v, Word, keep),
            Wave = Table(p.Boss3?.Wave, n.Boss3?.Wave, v => v & 0xFFFF, Word, keep),
        };
    }

    // side view (stages 2 and 6): the scrolls, the band's, the stars, stage 6's wave (its maps wrap at 512), the column offsets, mode 7
    private static ViewMotion? Side(SideViewFrame p, SideViewFrame n, float keep, SideViewFrame? o = null)
    {
        if ((p.Six == null) != (n.Six == null) || (p.Stars == null) != (n.Stars == null) || p.ArenaScreen != n.ArenaScreen) return null;
        double wrap = n.Six != null ? 512 : Word;
        bool sameBand = p.Band is { } pb && n.Band is { } nb && pb.FirstLine == nb.FirstLine && pb.EndLine == nb.EndLine && pb.OffsetPerTile == nb.OffsetPerTile;
        float[]? columns = null;
        if (p.ColumnOffsets is { } pc && n.ColumnOffsets is { } nc && pc.Count == nc.Count)
        {
            columns = new float[nc.Count];
            for (int c = 0; c < nc.Count; c++)
                columns[c] = (pc[c] & 0x2000) == (nc[c] & 0x2000) ? Offset(pc[c] & 0x3FF, nc[c] & 0x3FF, 1024, keep) : 0;
        }
        return new ViewMotion
        {
            Bg1 = new(Offset(p.Bg1HScroll, n.Bg1HScroll, wrap, keep), Offset(p.Bg1VScroll, n.Bg1VScroll, wrap, keep)),
            Bg2 = new(Offset(p.Bg2HScroll, n.Bg2HScroll, wrap, keep), Offset(p.Bg2VScroll, n.Bg2VScroll, wrap, keep)),
            Band = sameBand ? new(Offset(p.Band!.Value.HScroll, n.Band!.Value.HScroll, wrap, keep), Offset(p.Band.Value.VScroll, n.Band.Value.VScroll, wrap, keep)) : Vector2.Zero,
            Stars = n.Six != null ? Table(p.Six!.Stars, n.Six.Stars, v => v, 256, keep) : Table(p.Stars, n.Stars, v => v, 256, keep),
            Wave = Table(p.Six?.Bg1Wave, n.Six?.Bg1Wave, v => v & 0x3FF, 512, keep),
            Columns = columns,
            Mode7 = Mode7Offsets(p.Mode7, n.Mode7, keep, o?.Mode7),
        };
    }

    /// <summary>The boss moves its mode-7 scroll and centre only every other step (hold, jump, hold, jump), so blending the last two
    /// steps alone stands still half the time. With the older step known, these four values follow the average of two steps
    /// instead (half a step behind, a straight ramp): offset = (previous - newest) / 2 + (older - newest) / 2 x keep. Without it, the plain blend.</summary>
    private static Mode7Motion Mode7Offsets(Mode7View? p, Mode7View? n, float keep, Mode7View? o = null)
    {
        if (p == null || n == null || p.Split != n.Split) return default;
        var (a, b) = (p.Matrix, n.Matrix);
        if (Math.Abs(a.A - b.A) > MatrixJump || Math.Abs(a.B - b.B) > MatrixJump || Math.Abs(a.C - b.C) > MatrixJump || Math.Abs(a.D - b.D) > MatrixJump) return default;
        bool smooth = o != null && o.Split == n.Split;
        float Whole(int pv, int nv, int ov)
        {
            if (Math.Abs(pv - nv) > LayerJump) return float.NaN;
            if (!smooth) return (pv - nv) * keep;
            return Math.Abs(ov - nv) > LayerJump ? float.NaN : (pv - nv) / 2f + (ov - nv) / 2f * keep;
        }
        var m = new Mode7Motion((a.A - b.A) * keep, (a.B - b.B) * keep, (a.C - b.C) * keep, (a.D - b.D) * keep,
            Whole(p.CentreX, n.CentreX, o?.CentreX ?? 0), Whole(p.CentreY, n.CentreY, o?.CentreY ?? 0),
            Whole(p.ScrollX, n.ScrollX, o?.ScrollX ?? 0), Whole(p.ScrollY, n.ScrollY, o?.ScrollY ?? 0));
        return float.IsNaN(m.CentreX + m.CentreY + m.ScrollX + m.ScrollY) ? default : m;
    }

    /// <summary>At the end of a step (fraction 1) only the mode-7 scroll still lags by half a step, see <see cref="Mode7Offsets"/>.</summary>
    private static ViewMotion HeldMode7(StageFrameView? older, StageFrameView prev, StageFrameView newest)
    {
        if (KindOf(newest) != Kind.Side || older is not { } o || KindOf(o) != Kind.Side) return None;
        var m = Mode7Offsets(prev.Side!.Mode7, newest.Side!.Mode7, 0, o.Side!.Mode7);
        return m.IsZero ? None : new ViewMotion { Mode7 = m };
    }

    /// <summary>How far the mode-7 map position at screen x 0 of <paramref name="line"/> moves with the offsets, in 1/256 pixels
    /// (u, v): M (sx - cx, line + 1 + sy - cy) + 256 c with the offsets added, minus the same without (exactly 0 for no offsets).</summary>
    public static (double U, double V) Mode7Shift(Mode7View m, Mode7Motion d, int line)
    {
        if (d.IsZero) return (0, 0);
        (double U, double V) At(double a, double b, double c, double dd, double cx, double cy, double sx, double sy)
        {
            double x = sx - cx, y = line + 1 + sy - cy;
            return (a * x + b * y + 256 * cx, c * x + dd * y + 256 * cy);
        }
        var mm = m.Matrix;
        var now = At(mm.A, mm.B, mm.C, mm.D, m.CentreX, m.CentreY, m.ScrollX, m.ScrollY);
        var moved = At(mm.A + d.A, mm.B + d.B, mm.C + d.C, mm.D + d.D, m.CentreX + d.CentreX, m.CentreY + d.CentreY, m.ScrollX + d.ScrollX, m.ScrollY + d.ScrollY);
        return (moved.U - now.U, moved.V - now.V);
    }

    // stage 4: the camera (BG1 and BG3 from the water's BG1 scroll, BG2's), the ripple and the death wave; its layers wrap at 512
    private static ViewMotion? Flooded(SideViewFrame p, SideViewFrame n, float keep)
    {
        var (pw, nw) = (p.Water!, n.Water!);
        if (pw.WaterLine != nw.WaterLine || (pw.Ripple == null) != (nw.Ripple == null) || (pw.Bg1Wave == null) != (nw.Bg1Wave == null)) return null;
        return new ViewMotion
        {
            Bg1 = new(Offset(p.Bg1HScroll, n.Bg1HScroll, 512, keep), Offset(p.Bg1VScroll, n.Bg1VScroll, 512, keep)),
            Bg2 = new(Offset(p.Bg2HScroll, n.Bg2HScroll, Word, keep), Offset(p.Bg2VScroll, n.Bg2VScroll, 512, keep)),
            Bg3Y = Offset(pw.Bg1V, nw.Bg1V, 512, keep),
            Ripple = Table(pw.Ripple, nw.Ripple, v => v, Word, keep),
            Wave = pw.Bg1Wave is { } pv && nw.Bg1Wave is { } nv
                ? [Offset(pv.Even, nv.Even, 512, keep), Offset(pv.Odd, nv.Odd, 512, keep)] : null,
        };
    }

    /// <summary>A sprite's pieces whose own movements differ by more than this (pixels a step) mean the object changed its shape:
    /// it snaps instead of moving as one.</summary>
    public const float ShapeChange = 2;

    /// <summary>The sprites' offsets, object by object (pool, slot and kind): each piece whose owner drew a sprite of the same size in
    /// the previous view (or, not drawn there, in the older one: half the distance per step) gives that object's movement; X wraps at
    /// 512, Y at 256. The object moves as one, all its pieces by its first matched piece's movement x keep, so no piece drifts from
    /// the others (M16 step 5: pieces moved apart showed lines through shots and enemies). An object snaps when a piece moved more than
    /// <see cref="SpriteJump"/> a step, its pieces' movements differ by more than <see cref="ShapeChange"/>, or none matched; unnamed
    /// sprites never move.</summary>
    private static Vector2[]? SpriteOffsets(StageFrameView? older, StageFrameView previous, StageFrameView newest, float keep)
    {
        if (newest.Sprites is not { Count: > 0 } now || newest.SpriteOwners is not { } owners || owners.Count != now.Count) return null;
        var before = Index(previous);
        var before2 = older is { } o ? Index(o) : null;
        // each object's movement per step from its matched pieces; null: it snaps
        var moves = new Dictionary<(SpritePool, int, int), Vector2?>();
        for (int i = 0; i < now.Count; i++)
        {
            var owner = owners[i];
            if (owner.Pool == SpritePool.None) continue;
            var key = (owner.Pool, owner.Slot, owner.Kind);
            if (moves.TryGetValue(key, out var known) && known == null) continue;
            var s = now[i];
            int steps;
            OamEntry was;
            if (before != null && before.TryGetValue(owner, out var b)) (was, steps) = (b, 1);
            else if (before2 != null && before2.TryGetValue(owner, out var b2)) (was, steps) = (b2, 2);
            else continue;
            if (was.Large != s.Large) continue;
            float dx = (((was.X - s.X) + 256) & 511) - 256, dy = (((was.Y - s.Y) + 128) & 255) - 128;
            var move = new Vector2(dx / steps, dy / steps);
            if (Math.Abs(move.X) > SpriteJump || Math.Abs(move.Y) > SpriteJump) moves[key] = null;
            else if (known is not { } first) moves[key] = move;
            else if (Math.Abs(first.X - move.X) > ShapeChange || Math.Abs(first.Y - move.Y) > ShapeChange) moves[key] = null;
        }
        var offsets = new Vector2[now.Count];
        bool any = false;
        for (int i = 0; i < now.Count; i++)
        {
            var owner = owners[i];
            if (owner.Pool == SpritePool.None || !moves.TryGetValue((owner.Pool, owner.Slot, owner.Kind), out var m) || m is not { } move) continue;
            offsets[i] = move * keep;
            any |= offsets[i] != Vector2.Zero;
        }
        return any ? offsets : null;
    }

    private static Dictionary<SpriteOwner, OamEntry>? Index(StageFrameView v)
    {
        if (v.Sprites is not { } sprites || v.SpriteOwners is not { } owners || owners.Count != sprites.Count) return null;
        var d = new Dictionary<SpriteOwner, OamEntry>(sprites.Count);
        for (int i = 0; i < sprites.Count; i++) d.TryAdd(owners[i], sprites[i]);
        return d;
    }
}
