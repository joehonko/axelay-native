namespace Axelay.RomTools.Tests;

public class MetaspritesTests
{
    [Fact]
    public void PieceFieldsAreDecoded()
    {
        var p = new SpritePiece(-8, 4, 0x80, 0x7D);
        Assert.Equal(0x180, p.Tile);
        Assert.Equal(6, p.Palette);
        Assert.Equal(3, p.Priority);
        Assert.True(p.FlipX);
        Assert.False(p.FlipY);
        Assert.True(p.OnFixedPage);
    }

    /// <summary>The ship (rom-notes, Spike B: header $01:8785, pieces at $01:8989, tiles 06/04/02/00, attribute $30).</summary>
    [SkippableFact]
    public void ShipDefinition()
    {
        var ship = Metasprites.Read(TestFiles.Rom(), 0x8785);
        Assert.Equal(0x8989, ship.PiecesAddress);
        Assert.Equal(new[] { 6, 4, 2, 0 }, ship.Pieces.Select(p => p.Tile));
        Assert.All(ship.Pieces, p => Assert.Equal(0x30, p.Attributes));
        Assert.False(ship.UsesOnlyFixedPage);
    }

    /// <summary>The definitions seen in stage 1: 26 of 41 draw only from the fixed page (renderable from the ROM now); the ship
    /// ($8785-$896D) and four one-piece sprites ($8C25-$8C31) use
    /// streamed tiles (M3/M4).</summary>
    [SkippableFact]
    public void Stage1DefinitionsDecode()
    {
        var rom = TestFiles.Rom();
        var defs = Stage1Setup.SpriteDefinitionsSeen.Select(a => Metasprites.Read(rom, a)).ToList();
        Assert.All(defs, d => Assert.InRange(d.Pieces.Length, 1, 10));
        Assert.Equal(26, defs.Count(d => d.UsesOnlyFixedPage));
    }
}
