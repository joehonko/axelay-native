namespace Axelay.RomTools;

/// <summary>
/// Sprite tiles 0-255 (VRAM $C000-$DFFF, "page 0") as stage 1 fills them for the ship and its weapons (docs/ship-findings.md
/// section 7): tiles 0-31 the ship's streamed frames (<see cref="ShipGraphics"/>); tiles 32-127 the graphics of the three
/// weapons chosen before the stage, 32 tiles per slot ($00:DCB1: each weapon's block from the table $01:8760 by weapon id,
/// decompressed one after another to $7F:8000, then $C00 bytes to VRAM word $6200; the slot's first tile is also the
/// weapon's tile offset $033A + 2 x (id - 1), set on the weapon screen at $05:9AB9); tiles 128-135 and 144-151 from
/// $0C:EC88 + $1000 and + $1200 ($00:DD61-$DD8B: sparks and debris). Tiles 192-255 are enemy streams (M4).
/// </summary>
public static class SpritePage
{
    /// <summary>Weapon graphics blocks by weapon id for top-view stages ($01:8760; side view $01:873F), 3 bytes each from id 1.</summary>
    public const int TopViewWeaponTable = 0x018760, SideViewWeaponTable = 0x01873F;
    public const int WeaponIds = 12, TilesPerWeapon = 32;

    /// <summary>Stage 1's static uploads from the decompressed $0C:EC88 (at $7F:8000): (block offset, first tile, tile count).</summary>
    public static readonly (int Offset, int Tile, int Count)[] Stage1Uploads = [(0x1000, 128, 8), (0x1200, 144, 8)];

    /// <summary>The explosions' tiles: $0A:8C6A decompressed to $7F:8000 and copied to sprite tiles 226-255 ($00:DBA5, $3C0 bytes
    /// to VRAM word $6E20) before the stage; 240-241 are then the enemies' animated tiles (M4 step 12).</summary>
    public const int ExplosionTilesBlock = 0x0A8C6A, ExplosionTilesFirst = 226, ExplosionTilesCount = 30;

    /// <summary>The graphics block of weapon <paramref name="id"/> (1-12), or 0 when it has none; <paramref name="sideView"/>
    /// reads the side-view table (stage 2, Verified for ids 2, 3, 7 against its video-memory dumps).</summary>
    public static int WeaponBlock(SnesRom rom, int id, bool sideView = false)
    {
        int entry = ((sideView ? SideViewWeaponTable : TopViewWeaponTable) & 0xFFFF) + 3 * (id - 1);
        return rom.Byte(1, entry) | rom.Byte(1, entry + 1) << 8 | rom.Byte(1, entry + 2) << 16;
    }

    public static byte[] WeaponTiles(SnesRom rom, int id, bool sideView = false)
    {
        int block = WeaponBlock(rom, id, sideView);
        return block == 0 ? [] : Lz.Decompress(rom, block >> 16, block & 0xFFFF).Data;
    }

    /// <summary>Tiles 0-255 (32 bytes each) for a loadout, with the ship's tiles after frame <paramref name="shipFrame"/> and the
    /// enemies' animated tiles at cycle frame <paramref name="enemyFrame"/>.</summary>
    public static byte[] Stage1(SnesRom rom, IReadOnlyList<int> loadout, int shipFrame, int enemyFrame = 0)
    {
        var page = new byte[256 * 32];
        var source = ShipGraphics.Stage1Source(rom);
        var offsets = ShipGraphics.FrameOffsets(rom);
        var spawned = ShipGraphics.Tiles(source, offsets, ShipGraphics.HalfFrame);
        ShipGraphics.Tiles(source, offsets, shipFrame, spawned).CopyTo(page, 0);
        for (int slot = 0; slot < 3; slot++)
            if (loadout[slot] != 0) WeaponTiles(rom, loadout[slot]).CopyTo(page, (slot + 1) * TilesPerWeapon * 32);
        var explosion = Lz.Decompress(rom, ShipGraphics.ExplosionBlock >> 16, ShipGraphics.ExplosionBlock & 0xFFFF).Data;
        foreach (var (offset, tile, count) in Stage1Uploads) explosion.AsSpan(offset, count * 32).CopyTo(page.AsSpan(tile * 32));
        Lz.Decompress(rom, ExplosionTilesBlock >> 16, ExplosionTilesBlock & 0xFFFF).Data.AsSpan(0, ExplosionTilesCount * 32)
            .CopyTo(page.AsSpan(ExplosionTilesFirst * 32));
        // the enemies' animated tiles at cycle frame <paramref name="enemyFrame"/>
        var cycle = EnemyGraphics.Stage1Cycle(rom).AsSpan(enemyFrame * EnemyGraphics.FrameBytes, EnemyGraphics.FrameBytes);
        cycle[..0x440].CopyTo(page.AsSpan(EnemyGraphics.FirstTile * 32));
        cycle[0x440..].CopyTo(page.AsSpan(EnemyGraphics.SecondTile * 32));
        return page;
    }

    /// <summary>Stage 2's tiles 0-255 (docs/stage2-findings.md section 8): the side-view ship (<see cref="ShipGraphics.Stage2Source"/>),
    /// the side-view weapons, the uploads from $0A:F65A, the explosions' tiles and the enemies' animated tiles as on stage 1.</summary>
    public static byte[] Stage2(SnesRom rom, IReadOnlyList<int> loadout, int shipFrame, int enemyFrame = 0)
    {
        var page = Stage1(rom, [0, 0, 0], 0, enemyFrame);
        var source = ShipGraphics.Stage2Source(rom);
        var offsets = ShipGraphics.FrameOffsets(rom);
        var spawned = ShipGraphics.Tiles(source, offsets, ShipGraphics.HalfFrame);
        ShipGraphics.Tiles(source, offsets, shipFrame, spawned).CopyTo(page, 0);
        for (int slot = 0; slot < 3; slot++)
            if (loadout[slot] != 0) WeaponTiles(rom, loadout[slot], sideView: true).CopyTo(page, (slot + 1) * TilesPerWeapon * 32);
        var sparks = Lz.Decompress(rom, Stage2Setup.SparksBlock >> 16, Stage2Setup.SparksBlock & 0xFFFF).Data;
        foreach (var (offset, tile, count) in Stage1Uploads) sparks.AsSpan(offset, count * 32).CopyTo(page.AsSpan(tile * 32));
        return page;
    }
}
