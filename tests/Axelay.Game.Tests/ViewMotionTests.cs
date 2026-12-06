using Axelay.Core.Enemies;
using Axelay.Core.Objects;
using Axelay.Core.Stage;
using Microsoft.Xna.Framework;

namespace Axelay.Game.Tests;

/// <summary>M16 step 4: the blended view's offsets (<see cref="ViewMotion"/>): wrap, cuts, jumps, sprites by owner, flicker.</summary>
public class ViewMotionTests
{
    private static StageFrameView Top(ushort bg1, ushort bg2, int h1 = 0, int h2 = 0, params (OamEntry Sprite, SpriteOwner Owner)[] sprites) =>
        new(bg1, bg2, true, 15, h1, h1, h2, sprites.Select(s => s.Sprite).ToArray()) { SpriteOwners = sprites.Select(s => s.Owner).ToArray() };

    private static StageFrameView Side(int bg1H, int bg2H, Mode7View? mode7 = null) =>
        new(0, 0, true, 15, 0, 0, 0) { Side = new SideViewFrame(bg1H, 0x3FF, bg2H, 0, null, false, null, null) { Mode7 = mode7 } };

    private static readonly SpriteOwner Ship = new(SpritePool.Ship, 0, 0, 0), Shot = new(SpritePool.PlayerObjects, 3, 2, 0), Enemy = new(SpritePool.Enemies, 5, 9, 0);

    [Fact]
    public void FractionOneOrNoPreviousIsNone()
    {
        var a = Top(100, 50);
        var b = Top(104, 52);
        Assert.Same(ViewMotion.None, ViewMotion.Build(null, a, b, 1));
        Assert.Same(ViewMotion.None, ViewMotion.Build(null, null, b, 0.3));
        Assert.True(ViewMotion.None.IsZero);
    }

    [Fact]
    public void LayersMoveBackByTheRestOfTheStep()
    {
        var m = ViewMotion.Build(null, Top(100, 50, h1: 10, h2: 20), Top(104, 52, h1: 12, h2: 19), 0.25);
        Assert.Equal(new Vector2(-2 * 0.75f, -4 * 0.75f), m.Bg1);
        Assert.Equal(-2 * 0.75f, m.Bg1TopX);
        Assert.Equal(new Vector2(1 * 0.75f, -2 * 0.75f), m.Bg2);
    }

    [Fact]
    public void WrapsTheShortWayRound()
    {
        // table positions 0xFFFE -> 0x0002 (16-bit wrap): moved 4, not -65532
        var m = ViewMotion.Build(null, Top(0xFFFE, 0), Top(0x0002, 0), 0.5);
        Assert.Equal(-2f, m.Bg1.Y);
        Assert.Equal(-1.5f, ViewMotion.Offset(510, 1, 512, 0.5f));   // a 512 ring: 510 -> 1 moved 3, back -3 x 0.5
        Assert.Equal(-2f, ViewMotion.Offset(254, 2, 256, 0.5f));     // stars on a 256 ring: 254 -> 2 moved 4, back -4 x 0.5
    }

    [Fact]
    public void JumpsSnap()
    {
        var m = ViewMotion.Build(null, Top(100, 50), Top(400, 51), 0.5);   // BG1 jumped 300 (the boss rush skip, a respawn)
        Assert.Equal(0f, m.Bg1.Y);
        Assert.Equal(-0.5f, m.Bg2.Y);   // BG2 still blends
    }

    [Fact]
    public void CutsSnapEverything()
    {
        // a top view and a side view (a stage change) never blend
        Assert.True(ViewMotion.Build(null, Top(100, 50), Side(10, 10), 0.5).IsZero);
        // the tables built in one step and not the other: the layers snap
        var notBuilt = Top(100, 50) with { TablesBuilt = false };
        Assert.True(ViewMotion.Build(null, notBuilt, Top(104, 52), 0.5).IsZero);
    }

    [Fact]
    public void SideViewScrollsAndMode7()
    {
        var map = new byte[128 * 128];
        var m7a = new Mode7View(new Mode7Matrix(256, 0, 0, 256), 128, 128, 0, 0, map, 0, 40);
        var m7b = m7a with { Matrix = new Mode7Matrix(250, 20, -20, 250), ScrollX = 3 };
        var m = ViewMotion.Build(null, Side(100, 40, m7a), Side(102, 41, m7b), 0.5);
        Assert.Equal(new Vector2(-1, 0), m.Bg1);
        Assert.Equal(new Vector2(-0.5f, 0), m.Bg2);
        Assert.Equal(new Mode7Motion(3, -10, 10, 3, 0, 0, -1.5f, 0), m.Mode7);
        // the shift of the line's map position is the moved minus the newest, exactly 0 without offsets
        Assert.Equal((0.0, 0.0), ViewMotion.Mode7Shift(m7b, default, 100));
        var (u, v) = ViewMotion.Mode7Shift(m7b, m.Mode7, 100);
        double x = 3 - 128, y = 101 - 128;
        Assert.Equal((253 * (x - 1.5) + 10 * y) - (250 * x + 20 * y), u, 9);
        Assert.Equal((-10 * (x - 1.5) + 253 * y) - (-20 * x + 250 * y), v, 9);
        // the picture appearing (no mode 7 before) or a matrix jump snaps it
        Assert.True(ViewMotion.Build(null, Side(100, 40), Side(100, 40, m7b), 0.5).Mode7.IsZero);
        var jump = m7a with { Matrix = new Mode7Matrix(100, 0, 0, 256) };
        Assert.True(ViewMotion.Build(null, Side(100, 40, m7a), Side(100, 40, jump), 0.5).Mode7.IsZero);
    }

    [Fact]
    public void Mode7ScrollMovingEveryOtherStepRampsSmoothly()
    {
        // M18: the boss's scroll goes 16,16,17,17,18,18 (hold, jump): positions drawn must rise evenly, never stand still
        var map = new byte[128 * 128];
        var at = (int s) => Side(0, 0, new Mode7View(new Mode7Matrix(256, 0, 0, 256), 128, 128, s, 0, map, 0, 40));
        var drawn = new List<double>();
        int[] steps = [16, 16, 17, 17, 18, 18, 19];
        for (int i = 2; i < steps.Length; i++)
            foreach (var f in new[] { 0.0, 0.5, 1.0 })
            {
                var m = ViewMotion.Build(at(steps[i - 2]), at(steps[i - 1]), at(steps[i]), f).Mode7;
                drawn.Add(steps[i] + m.ScrollX);
            }
        for (int i = 1; i < drawn.Count; i++) Assert.True(drawn[i] >= drawn[i - 1], $"{i}: {drawn[i - 1]} -> {drawn[i]}");
        Assert.True(drawn[^1] - drawn[0] > 1.5);
        // with no older view the plain blend stays
        Assert.Equal(-1.5f, ViewMotion.Build(null, at(0), at(3), 0.5).Mode7.ScrollX);
    }

    [Fact]
    public void SpritesMatchByOwner()
    {
        var prev = Top(0, 0, 0, 0, (new OamEntry(100, 100, 0, true), Ship), (new OamEntry(50, 60, 0, false), Enemy));
        // the order changed (the enemy now first), the ship moved 4 right, the enemy 2 up
        var now = Top(0, 0, 0, 0, (new OamEntry(50, 58, 0, false), Enemy), (new OamEntry(104, 100, 0, true), Ship));
        var m = ViewMotion.Build(null, prev, now, 0.5);
        Assert.Equal([new Vector2(0, 1), new Vector2(-2, 0)], m.Sprites!);
    }

    [Fact]
    public void SpritesWrapAndSnap()
    {
        // X 9 bits: 510 -> 2 moved 4 right; Y 8 bits: 254 -> 1 moved 3 down
        var m = ViewMotion.Build(null, Top(0, 0, 0, 0, (new OamEntry(510, 254, 0, true), Ship)), Top(0, 0, 0, 0, (new OamEntry(2, 1, 0, true), Ship)), 0);
        Assert.Equal([new Vector2(-4, -3)], m.Sprites!);
        // another size (a different picture of the object) or a jump: snap
        Assert.Null(ViewMotion.Build(null, Top(0, 0, 0, 0, (new OamEntry(100, 100, 0, false), Ship)), Top(0, 0, 0, 0, (new OamEntry(101, 100, 0, true), Ship)), 0).Sprites);
        Assert.Null(ViewMotion.Build(null, Top(0, 0, 0, 0, (new OamEntry(100, 100, 0, true), Ship)), Top(0, 0, 0, 0, (new OamEntry(200, 100, 0, true), Ship)), 0).Sprites);
        // a new object (no owner before) snaps; an unnamed one never moves
        var none = new SpriteOwner(SpritePool.None, 0, 0, 0);
        Assert.Null(ViewMotion.Build(null, Top(0, 0, 0, 0, (new OamEntry(100, 100, 0, true), none)), Top(0, 0, 0, 0, (new OamEntry(101, 100, 0, true), none)), 0).Sprites);
    }

    [Fact]
    public void AnObjectsPiecesMoveAsOne()
    {
        // a shot of two pieces: piece 0 moved 9 up, piece 1 moved 10 up (the shot stretched): both move by piece 0's, no line between them
        var p0 = Shot with { Piece = 0 };
        var p1 = Shot with { Piece = 1 };
        var prev = Top(0, 0, 0, 0, (new OamEntry(100, 109, 0, true), p0), (new OamEntry(100, 125, 0, true), p1));
        var now = Top(0, 0, 0, 0, (new OamEntry(100, 100, 0, true), p0), (new OamEntry(100, 115, 0, true), p1));
        Assert.Equal([new Vector2(0, 4.5f), new Vector2(0, 4.5f)], ViewMotion.Build(null, prev, now, 0.5).Sprites!);
        // a new third piece (not drawn before) moves with them too
        var now3 = Top(0, 0, 0, 0, (new OamEntry(100, 100, 0, true), p0), (new OamEntry(100, 115, 0, true), p1), (new OamEntry(100, 131, 0, true), Shot with { Piece = 2 }));
        Assert.Equal([new Vector2(0, 4.5f), new Vector2(0, 4.5f), new Vector2(0, 4.5f)], ViewMotion.Build(null, prev, now3, 0.5).Sprites!);
        // pieces that moved very differently (the object changed its picture): the whole object snaps
        var apart = Top(0, 0, 0, 0, (new OamEntry(100, 100, 0, true), p0), (new OamEntry(100, 105, 0, true), p1));
        Assert.Null(ViewMotion.Build(null, prev, apart, 0.5).Sprites);
    }

    [Fact]
    public void FlickeringShotsUseTheLastStepTheyWereDrawn()
    {
        // drawn at 100 two steps ago, not drawn in the step before, at 120 now: 10 a step, so the previous is estimated at 110
        var older = Top(0, 0, 0, 0, (new OamEntry(100, 80, 0, false), Shot));
        var prev = Top(0, 0);
        var now = Top(0, 0, 0, 0, (new OamEntry(120, 80, 0, false), Shot));
        Assert.Equal([new Vector2(-5, 0)], ViewMotion.Build(older, prev, now, 0.5).Sprites!);
        Assert.Null(ViewMotion.Build(null, prev, now, 0.5).Sprites);   // without the older view: snaps
    }

    [Fact]
    public void FloodedCamera()
    {
        StageFrameView Water(int bg1V, int bg2V) => new(0, 0, true, 15, 0, 0, 0)
        {
            Side = new SideViewFrame(0, (bg1V - 1) & 0x3FF, 0, bg2V, null, false, null, null) { Water = new WaterPicture(bg1V, bg2V, 0, 300, null) },
        };
        var m = ViewMotion.Build(null, Water(511, 20), Water(1, 22), 0.5);   // BG3 camera wraps at 512: moved 2
        Assert.Equal(-1f, m.Bg3Y);
        Assert.Equal(-1f, m.Bg1.Y);
        Assert.Equal(-1f, m.Bg2.Y);
    }
}
