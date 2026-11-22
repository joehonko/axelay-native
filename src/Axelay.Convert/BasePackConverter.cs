using Axelay.Assets.Pack;
using Axelay.Assets.Png;
using Axelay.RomTools;

namespace Axelay.Convert;

/// <summary>
/// Writes the base pack from the ROM (docs/pack-format.md). Version 1 holds stage 1: palette, tile sheets, both map layers
/// with their metatiles, the stage script and the sprite definitions seen in stage 1 (frames drawn where their tiles are
/// fixed) and, from M2, the stage's scroll data. Everything comes from the ROM through Axelay.RomTools; nothing from captures
/// except the brightness setting (Stage1Setup.BrightnessSetting) and the list of sprite
/// definitions (Stage1Setup.SpriteDefinitionsSeen, until the type-to-frame tables are read).
/// </summary>
public static partial class BasePackConverter
{
    public const string Generator = "Axelay.Convert 1";

    private static readonly int[] GreyPreview = Enumerable.Range(0, 16).Select(i => unchecked((int)0xFF000000) | (i * 17) * 0x010101).ToArray();
    private static readonly int[] GreyPreview256 = Enumerable.Range(0, 256).Select(i => unchecked((int)0xFF000000) | i * 0x010101).ToArray();

    /// <param name="bootRom">The sound chip's boot ROM (not in the game ROM); null looks for the dump file (<see cref="BootRomFile.Load"/>).</param>
    public static Manifest Convert(SnesRom rom, string outDir, byte[]? bootRom = null)
    {
        if (!rom.IsReference)
            throw new InvalidDataException($"This is not the reference ROM (SHA-1 {rom.Sha1}, expected {SnesRom.ReferenceSha1}).");

        var w = new PackWriter(outDir);
        var memory = Stage1Setup.LoadMemory(rom);
        var palette = Stage1Setup.Palette(rom);
        int[] argb = Enumerable.Range(0, 256).Select(c =>
        {
            var (r, g, b) = Bgr555.ToRgb(Palettes.Colour(palette, c));
            return unchecked((int)0xFF000000) | r << 16 | g << 8 | b;
        }).ToArray();

        w.WriteJson("palettes/stage1.json", new PaletteFile("stage1",
            Enumerable.Range(0, 256).Select(c => Bgr555.ToHex(Palettes.Colour(palette, c))).ToList(),
            Enumerable.Range(0, 256).Select(c => Palettes.Colour(palette, c)).ToList(),
            [.. Stage1Setup.RunTimeColours],
            "Request 0 (whole palette $04:BA2B), stage 1 list ($01:8DED), request $15 (from the script's first command). " +
            "runTimeColours change while playing: 8.14 pulsed every frame by $00:BAF0-$BB19, 1.13-1.15 (HUD) by code not yet read."));

        // tile sheets
        var chr = new SortedDictionary<string, ChrSheetInfo>(StringComparer.Ordinal);
        var written = new HashSet<string>(StringComparer.Ordinal);
        // a sheet under a stage's key; the file is written once even when several stages list it
        void StageSheet(SortedDictionary<string, ChrSheetInfo> into, string key, string fileName, byte[] data, int start, int bytes, int bpp, string source)
        {
            int size = bpp switch { 8 => Tiles.BytesMode7, 4 => Tiles.Bytes4bpp, _ => Tiles.Bytes2bpp }, count = bytes / size;
            var file = $"chr/{fileName}.png";
            if (written.Add(file)) w.WritePng(file, TileSheet(data, start, count, bpp));
            into[key] = new ChrSheetInfo(file, bpp, count, source);
        }
        void Sheet(string name, byte[] data, int start, int bytes, int bpp, string source) => StageSheet(chr, name, name, data, start, bytes, bpp, source);
        Sheet("stage1-bg", memory.Vram, 0x4000, 0x6000, 4, "VRAM word $2000 (BG1/BG2 tile 0): $0B:C41C, $0B:D264, $0B:E0B2 via $7F:8000, uploaded by the stage 1 loader");
        Sheet("hud", memory.Vram, 0xA000, 0x1000, 2, "VRAM word $5000 (BG3 tile 0): $06:8000 ($00:B744)");
        Sheet("obj-fixed", memory.Vram, 0xE000, 0x2000, 4, "VRAM word $7000 (sprite tiles 256-511): $0C:8000 ($00:DDB0)");
        foreach (var (bank, address, use) in new[]
        {
            (0x0A, 0xECBB, "$7F:0000 ($00:DD3E)"), (0x0A, 0xE29D, "$7F:0000 ($00:DD1E, other case)"),
            (0x0A, 0x8FB0, "$7F:2000 ($00:DB87)"), (0x0A, 0x9FE8, "$7F:4000 ($00:DB96)"),
            (0x0A, 0x8C6A, "$7F:8000 ($00:DBA5): the explosions' tiles 226-255"),
        })
        {
            var data = Lz.Decompress(rom, bank, address).Data;
            Sheet($"obj-stream-{bank:X2}{address:X4}", data, 0, data.Length - data.Length % 32, 4,
                $"${bank:X2}:{address:X4} decompressed to {use}: source of the streamed sprite tiles 0-255 (M3/M4)");
        }
        // M4: the enemies' animated tiles (13 frames of 36 tiles)
        var cycle = EnemyGraphics.Stage1Cycle(rom);
        Sheet("enemy-cycle", cycle, 0, cycle.Length, 4,
            "the 13 frames of the enemies' animated sprite tiles, 36 tiles each, from $7F:(word $01:DCEB + 2 x frame) (stage 1: $0A:8FB0 at $7F:2000, $0A:9FE8 at $7F:4000); $02:8085 copies tiles 0-33 of a frame to sprite tiles 192-225 and 34-35 to 240-241");
        // M3: the ship's explosion frames and stage 1's spark tiles, and the weapons' graphics (sprites.json says where they go)
        var explosion = Lz.Decompress(rom, ShipGraphics.ExplosionBlock >> 16, ShipGraphics.ExplosionBlock & 0xFFFF).Data;
        Sheet("obj-stream-0CEC88", explosion, 0, explosion.Length - explosion.Length % 32, 4,
            "$0C:EC88 decompressed to $7F:8000 ($00:DD4D): first $C00 bytes copied to $7F:6000 (ship explosion frames), + $1000 and + $1200 uploaded to sprite tiles 128 and 144");
        var weapons = new List<WeaponGraphics>();
        for (int id = 1; id <= 11; id++)
        {
            var tiles = SpritePage.WeaponTiles(rom, id);
            if (tiles.Length == 0) continue;
            int block = SpritePage.WeaponBlock(rom, id);
            Sheet($"weapon-{id:D2}", tiles, 0, tiles.Length, 4,
                $"weapon {id}: ${block >> 16:X2}:{block & 0xFFFF:X4} from the top-view table $01:8760, 32 tiles at sprite tile 32 x (slot + 1) ($00:DCB1)");
            weapons.Add(new WeaponGraphics(id, $"weapon-{id:D2}"));
        }

        // stage 1 maps
        var (bg1, bg2) = StageMaps.Stage1(memory.Wram7E);
        var layers = new List<StageLayerInfo>
        {
            WriteLayer(w, "stage1", bg1, argb, memory.Vram, 0x4000, "stage1-bg", bg1.RowCount - 1, StageLayerInfo.Up, "Rows in memory order. Read from the last row back (the stage starts at the bottom); the boss was reached at map address $7E:8A90 (row 209) in the M1 capture; rows 0-63 ($7E:7000-$77FF) are read just before the final boss (enemy-findings section 10)."),
            WriteLayer(w, "stage1", bg2, argb, memory.Vram, 0x4000, "stage1-bg", bg2.RowCount - 1, StageLayerInfo.Up, "Read from the last row back; rows 23-26 ($7E:9770-$97AF) are a cloud filler repeated at the start and later; rows 0-22 ($7E:9600-$976F) were never read as map in the captures (other data)."),
        };

        // script
        var records = StageScript.Read(rom, 0);
        w.WriteJson("stages/stage1/script.json", new ScriptFile(
            "Records from $1C:" + StageScript.Start(rom, 0).ToString("X4") + " up to the next stage's list (stage 1 ends with two guard records the stage never reaches; positions need not be in order: a passed position fires at once). " +
            "Fires when the stage position reaches `position`; skipped when the whole trigger word >= $7E:0378 ($7FFF in the captures).",
            records.Select(r => new ScriptEntry($"$1C:{r.Address:X4}", r.Position, r.LevelFlags, r.IsCommand ? "command" : "object",
                r.IsCommand ? r.Command : r.Type, r.IsCommand ? r.CommandArgument : r.Argument, System.Convert.ToHexString(r.Bytes))).ToList()));

        // M4: the ground-table blocks script sub-command $0A loads during the stage ($02:C048, table $04:AD59)
        List<GroundLoadInfo> GroundLoadsOf(IReadOnlyList<ScriptRecord> records)
        {
            var groundLoads = new List<GroundLoadInfo>();
            foreach (int argument in records.Where(r => r.IsCommand && r.Command == GroundLoads.Command).Select(r => r.CommandArgument).Distinct().Order())
            {
                var entry = GroundLoads.Read(rom, argument);
                int first = GroundLoads.FirstTile(entry)
                    ?? throw new InvalidDataException($"sub-command $0A argument {argument}: destination ${entry.Destination:X6} is not the ground table");
                groundLoads.Add(new GroundLoadInfo(argument, first, [.. GroundLoads.Data(rom, entry, first).Select(b => (int)b)],
                    $"sub-command $0A argument ${argument:X2}: ${entry.Source >> 16:X2}:{entry.Source & 0xFFFF:X4} to ${entry.Destination:X6}"));
            }
            return groundLoads;
        }
        var groundLoads = GroundLoadsOf(records);

        // M4: the tiles script sub-command 8 loads during the stage ($02:BFD7, table $04:A863), one sheet per block
        List<TileLoadInfo> TileLoadsOf(IReadOnlyList<ScriptRecord> records, SortedDictionary<string, ChrSheetInfo> chr, int bgWord, int bgEnd, string stage,
            int? bg2MapWord = null, IEnumerable<int>? extra = null)
        {
            var tileLoads = new List<TileLoadInfo>();
            foreach (int argument in records.Where(r => r.IsCommand && r.Command == TileLoads.Command).Select(r => r.CommandArgument).Concat(extra ?? []).Distinct().Order())
            {
                var entry = TileLoads.Read(rom, argument);
                var source = $"${entry.Source >> 16:X2}:{entry.Source & 0xFFFF:X4}";
                var data = TileLoads.Data(rom, entry);
                (string target, int first)? place = entry.VramWord switch
                {
                    _ when entry.VramWord >= bgWord && entry.VramWord < bgEnd => (TileLoadInfo.Bg, (entry.VramWord - bgWord) / 16),
                    >= 0x6000 and < 0x8000 => (TileLoadInfo.Obj, (entry.VramWord - 0x6000) / 16),
                    _ => null,
                };
                if (entry.VramWord == bg2MapWord && data.Length == 0x1000)
                {
                    // M5 step 9d: a copy over BG2's 64x32 tilemap (stage 2's load 60 brings the HUD font for the boss arena's HUD, whose tiles
                    // sit at word $4000 after sub-command $13; BG2 shows those bytes as map entries until the boss)
                    tileLoads.Add(new TileLoadInfo(argument, TileLoadInfo.Bg2Map, 0, data.Length / 2, "",
                        $"sub-command 8 argument ${argument:X2}: {source} to VRAM word ${entry.VramWord:X4}, BG2's tilemap",
                        [.. Enumerable.Range(0, data.Length / 2).Select(i => data[2 * i] | data[2 * i + 1] << 8)]));
                    continue;
                }
                if (place == null || entry.VramWord % 16 != 0 || data.Length < 32)
                {
                    w.Skip($"{stage} tile load {argument} ({source})", $"not a BG1/BG2 or sprite tile load (VRAM word ${entry.VramWord:X4}, ${entry.Bytes:X} bytes)");
                    continue;
                }
                int tiles = data.Length / 32;
                var name = $"load-{entry.Source:X6}-{tiles * 32:X4}";
                if (!chr.ContainsKey(name))
                    StageSheet(chr, name, name, data, 0, tiles * 32, 4, $"{source} decompressed by script sub-command 8 ($02:BFD7, table $04:A863), the part copied to VRAM");
                var stale = tiles * 32 < entry.Bytes ? $"; the copy is ${entry.Bytes:X} bytes, the last ${entry.Bytes - tiles * 32:X} come from the buffer ${entry.Buffer:X6}'s older contents (not modelled: those tiles keep what they held)" : "";
                tileLoads.Add(new TileLoadInfo(argument, place.Value.target, place.Value.first, tiles, name,
                    $"sub-command 8 argument ${argument:X2}: entry $04:{(TileLoads.Table & 0xFFFF) + TileLoads.EntryBytes * argument:X4}, {source} to VRAM word ${entry.VramWord:X4}{stale}"));
            }
            return tileLoads;
        }
        var tileLoads = TileLoadsOf(records, chr, 0x2000, 0x5000, "stage1");

        // scrolling and line colours (M2)
        var scroll = StageScrollData.Stage1(rom);
        w.WriteJson("stages/stage1/scroll.json", new ScrollFile(
            "From the ROM (docs/scroll-findings.md): curves from $1B:F8D2/$1B:FA92 minus the line ($00:ACD1); sky lines and value " +
            "from $00:ACD1; start speed from the per-stage inits; trigger speeds $01:8E7B and distance ($00:FA41: BG2 travelled); " +
            "ramps $01:E929 (script sub-commands 24 BG1, 25 BG2); backdrop = CGRAM 0 per line from $1E:FAB7 (15-bit BGR); haze = " +
            "the $2132 byte per line from $01:861A (bits 5-7 channels, 0-4 intensity). Brightness = 2 x setting $1E5E plus " +
            scroll.BrightnessBase + " with setting " + Stage1Setup.BrightnessSetting + " as in every capture (a menu setting: " +
            "Hypothesis), faded in one level per " + scroll.FadeStepsPerLevel + " steps. BG2 hidden and the BG1 ground scroll: " +
            "IRQ routine $00:8F07 at lines 32/36, lines as matched in Spike A.",
            scroll.SkyLines, scroll.SkyScroll,
            [
                new ScrollLayer("bg1", [.. scroll.CurveBg1], scroll.StartSpeed, scroll.Bg1SpeedAfterTrigger),
                new ScrollLayer("bg2", [.. scroll.CurveBg2], scroll.StartSpeed, scroll.Bg2SpeedAfterTrigger),
            ],
            scroll.TriggerDistance,
            scroll.Ramps.Select(r => new SpeedRampEntry(r.Target, r.Step)).ToList(),
            [.. scroll.Backdrop], [.. scroll.Haze],
            2 * Stage1Setup.BrightnessSetting + scroll.BrightnessBase, scroll.FadeStepsPerLevel,
            Bg2HiddenFirstLine: 33, Bg2HiddenLastLine: 36, Bg1GroundHScrollLine: 37));

        // object tables and the ground table (M3)
        var tables = ObjectTables.Read(rom);
        w.WriteJson("tables.json", new ObjectTablesFile(
            "From the ROM (docs/ship-findings.md section 6): signed word tables read by angle (0-255 = a full turn) through data " +
            "bank $01: $01:E129 ($02:BA55), $01:E329 ($02:BA87), $01:E529 ($02:BA77); perspective bytes $01:E729 by Y high byte.",
            [.. tables.SineE129], [.. tables.SineE329], [.. tables.SineE529], [.. tables.Perspective],
            System.Convert.ToHexString(WindLaser.Data(rom))));   // M6 step 6: bank $13 $8000-$9FFF (the wind laser's pieces, path table, paths)
        // enemy tables (M4)
        w.WriteJson("enemies.json", new EnemiesFile(
            "From the ROM (docs/enemy-findings.md section 2): kinds $01:EE8B (hitbox half width and height, hit points before " +
            "the difficulty scaling $02:B7AE, placement mode of $03:B613 through $01:EE75); deaths $04:B3AE per type from firstType " +
            "(score BCD, sound entry of deathSounds $04:B398, explosion byte: bit 7 parting bullet, low bits the explosion " +
            "$02:BCA9); angles $01:E121 (octant table of $02:BB12).",
            EnemyTables.ReadKinds(rom).Select(k => new EnemyKindEntry(k.HalfWidth, k.HalfHeight, k.HitPoints, k.Placement)).ToList(),
            EnemyTables.FirstType,
            EnemyTables.ReadDeaths(rom).Select(d => new EnemyDeathEntry(d.Score, d.Sound, d.Explosion)).ToList(),
            [.. EnemyTables.ReadDeathSounds(rom)], [.. EnemyTables.ReadAngles(rom)],
            EnemyTableEntries(rom, [.. records, .. StageScript.Read(rom, Stage2Setup.StageIndex), .. StageScript.Read(rom, Stage3Setup.StageIndex), .. StageScript.Read(rom, Stage4Setup.StageIndex), .. StageScript.Read(rom, Stage5Setup.StageIndex), .. StageScript.Read(rom, Stage6Setup.StageIndex)])));
        // M4 step 10e: the HUD (BG3 rows 1-2; docs/enemy-findings.md section 13)
        int Row(int offset) => offset >> 5;
        int Column(int offset) => offset & 31;
        w.WriteJson("hud.json", new HudFile(
            "From the ROM (RomTools Hud): score $02:B989/$B9B8, lives $00:BAAE, weapon icons $02:90AA with the table $01:DD31. " +
            "fixed: \"1P\", \"HI\" and the trailing zeros in the font's letters (digits value + 1, letters from $0B); seen in the " +
            "capture's video-memory dumps, their writer at the stage start is not read yet (Hypothesis).",
            "chr/hud.png", Hud.Priority,
            [.. new[] { (1, 1, '1'), (1, 2, 'P'), (1, 9, '0'), (1, 11, 'H'), (1, 12, 'I'), (1, 19, '0') }
                .Select(f => new HudEntry(f.Item1, f.Item2, Hud.FontEntry(f.Item3)))],
            new HudNumber(Row(Hud.ScoreOffset), Column(Hud.ScoreOffset), 6, Hud.FontEntry('0')),
            new HudNumber(Row(Hud.HiScoreOffset), Column(Hud.HiScoreOffset), 6, Hud.FontEntry('0')),
            new HudLives(Row(Hud.LivesOffset), Column(Hud.LivesOffset), Hud.LivesEntry, Hud.MaxLivesShown),
            new HudIcons(Row(Hud.IconsOffset), Column(Hud.IconsOffset), 3, Hud.ReadIcons(rom))));
        w.WriteJson("stages/stage1/ground.json", new GroundFile(
            "Ground table $7E:FC00-$FFFF, one byte per BG1 tile number: 0 nothing, 1 stops shots, 2 stops shots and erases the " +
            "tile. Stage 1 ($00:DD90): all quarters from $06:96E8 (zeros), tiles 512-767 from $0D:948C. loads: script sub-command $0A " +
            "($02:C048, table $04:AD59) during the stage, in effect from the next step.",
            [.. ObjectTables.Stage1Ground(rom).Select(b => (int)b)], groundLoads));

        w.WriteJson("stages/stage1/stage.json", new StageFile("stage1", "palettes/stage1.json", "script.json", chr, layers, "scroll.json", "ground.json", tileLoads, 0, StageFile.Top));

        // M5: stage 2 (side view; docs/stage2-findings.md section 8)
        var memory2 = Stage2Setup.LoadMemory(rom);
        var palette2 = Stage2Setup.Palette(rom);
        int[] argb2 = Enumerable.Range(0, 256).Select(c =>
        {
            var (r, g, b) = Bgr555.ToRgb(Palettes.Colour(palette2, c));
            return unchecked((int)0xFF000000) | r << 16 | g << 8 | b;
        }).ToArray();
        w.WriteJson("palettes/stage2.json", new PaletteFile("stage2",
            Enumerable.Range(0, 256).Select(c => Bgr555.ToHex(Palettes.Colour(palette2, c))).ToList(),
            Enumerable.Range(0, 256).Select(c => Palettes.Colour(palette2, c)).ToList(),
            [.. Stage2Setup.RunTimeColours],
            "Request 0 (whole palette $04:BA2B), stage 2 list ($01:8E3F entry 1 = $01:8DFE), colours 28-31 from $01:86F4 (stage setup " +
            "$00:DE86). runTimeColours change while playing (seen in the capture; writers not read yet): 42-45, 62-63, 94, 104, 111, 142."));
        var chr2 = new SortedDictionary<string, ChrSheetInfo>(StringComparer.Ordinal);
        StageSheet(chr2, "stage2-bg", "stage2-bg", memory2.Vram, 0, 0x8000, 4, "VRAM word $0000 (BG1/BG2 tile 0): $0D:B288, $0D:C4DF, $0D:DA0F, $0D:EDEC via $7F:8000, uploaded by the stage 2 loader $00:F451");
        chr2["hud"] = chr["hud"];
        StageSheet(chr2, "stage2-stars", "stage2-stars", Stage2Setup.StarTiles(rom), 0, Stage2Setup.StarTileCount * Tiles.Bytes2bpp, 2,
            "$0D:FACF to VRAM word $57B8 ($00:DE3C): BG3 tiles 247-255 (the stars), over the HUD font's");
        var fixed2 = Lz.Decompress(rom, Stage2Setup.FixedPageBlock >> 16, Stage2Setup.FixedPageBlock & 0xFFFF).Data;
        StageSheet(chr2, "obj-fixed", "stage2-obj-fixed", fixed2, 0, 0x2000, 4, "VRAM word $7000 (sprite tiles 256-511): $0E:8000 ($00:DE18)");
        var bossTiles = RingLz.Decompress(rom, Stage2Setup.BossTilesBlock >> 16, Stage2Setup.BossTilesBlock & 0xFFFF).Data;
        StageSheet(chr2, "boss-mode7", "stage2-boss-mode7", bossTiles, 0, Stage2Setup.BossTileBytes, 8,
            "the boss's mode-7 tiles (8 bits per pixel, the full palette index): $0D:9EC8 unpacked by the ring decompressor $00:866C to $7F:C000, " +
            "the first $35C0 bytes uploaded to the high bytes of VRAM words 0-$35BF by boss state 3 ($03:F92E); tilemap: table stage2BossPicture");
        foreach (var (block, use) in new[]
        {
            (Stage2Setup.ShipTilesBlock, "$7F:0000 ($00:DD1E): the side-view ship's streamed tiles (step 4)"),
            (Stage2Setup.SparksBlock, "$7F:8000 ($00:DD2D): + $1000 and + $1200 uploaded to sprite tiles 128 and 144, the first $C00 bytes copied to $7F:6000"),
            (SpritePage.ExplosionTilesBlock, "$7F:8000 ($00:DBA5, all stages): the explosions' tiles 226-255"),
        })
        {
            var data = Lz.Decompress(rom, block >> 16, block & 0xFFFF).Data;
            var name = $"obj-stream-{block:X6}";
            StageSheet(chr2, name, name, data, 0, data.Length - data.Length % 32, 4, $"${block >> 16:X2}:{block & 0xFFFF:X4} decompressed to {use}");
        }
        chr2["enemy-cycle"] = chr["enemy-cycle"];
        var weapons2 = new List<WeaponGraphics>();
        for (int id = 1; id <= 11; id++)
        {
            var tiles = SpritePage.WeaponTiles(rom, id, sideView: true);
            if (tiles.Length == 0) continue;
            int block = SpritePage.WeaponBlock(rom, id, sideView: true);
            StageSheet(chr2, $"weapon-{id:D2}", $"weapon-side-{id:D2}", tiles, 0, tiles.Length, 4,
                $"weapon {id}: ${block >> 16:X2}:{block & 0xFFFF:X4} from the side-view table $01:873F, 32 tiles at sprite tile 32 x (slot + 1) ($00:DCB1)");
            weapons2.Add(new WeaponGraphics(id, $"weapon-{id:D2}"));
        }
        var (s2bg1, s2bg2) = StageMaps.Stage2(memory2.Wram7E);
        var layers2 = new List<StageLayerInfo>
        {
            WriteLayer(w, "stage2", s2bg1, argb2, memory2.Vram, 0, "stage2-bg", 0, StageLayerInfo.Right,
                "Side view: 8 screen rows, columns from the stage start ($7E:8000, 31 pages of 8 x 8 metatiles; metatiles $7E:B000). The scroll stops at position 8,064, past the map's 248 columns (7,936 px): the boss arena is drawn in mode 7 (step 8)."),
            WriteLayer(w, "stage2", s2bg2, argb2, memory2.Vram, 0, "stage2-bg", 0, StageLayerInfo.Right,
                "Side view: 8 screen rows, columns from the stage start ($7E:8F80, 14 pages; metatiles $7E:C6E0). Moves at half BG1's speed; what it shows past column 111 is open."),
        };
        var records2 = StageScript.Read(rom, Stage2Setup.StageIndex);
        w.WriteJson("stages/stage2/script.json", new ScriptFile(
            "Records from $1C:" + StageScript.Start(rom, Stage2Setup.StageIndex).ToString("X4") + " up to the next stage's list (the last real record at position 8,064, then two guard records). " +
            "Fires when the stage position reaches `position` (not negated on side-view stages, $5C = 0); skipped when the whole trigger word >= $7E:0378.",
            records2.Select(r => new ScriptEntry($"$1C:{r.Address:X4}", r.Position, r.LevelFlags, r.IsCommand ? "command" : "object",
                r.IsCommand ? r.Command : r.Type, r.IsCommand ? r.CommandArgument : r.Argument, System.Convert.ToHexString(r.Bytes))).ToList()));
        var tileLoads2 = TileLoadsOf(records2, chr2, Stage2Setup.BgTileWord, 0x4000, "stage2", Stage2Setup.Bg2MapWord);
        if (records2.Any(r => r.IsCommand && r.Command == GroundLoads.Command))
            throw new InvalidDataException("stage 2 has ground loads: not handled yet");
        w.WriteJson("stages/stage2/ground.json", new GroundFile(
            "Ground table $7E:FC00-$FFFF as stage 2's setup ($00:DDDC) leaves it: quarters from $0E:CE0D, $0E:CE4D, $0E:CE55, $0E:CE9C " +
            "(ROM read; not checked against a capture: Hypothesis). Meaning as stage 1's.",
            [.. Stage2Setup.Ground(memory2).Select(b => (int)b)], []));
        w.WriteJson("stages/stage2/bg3.json", new Bg3File(
            "The starfield: BG3 map rows 4-31 from $0E:C31C (uploaded to VRAM word $5880 by $00:DE60); the HUD is rows 0-3 (hud.json). " +
            "BG3 scrolls per line in the open-space sections (HDMA $7E:F600, step 3); in the mode-2 sections BG3 is not shown.",
            "stage2-stars", Stage2Setup.StarFirstTile, Stage2Setup.StarFirstRow, 32, Stage2Setup.StarRows, [.. Stage2Setup.StarMap(rom).Select(e => (int)e)]));
        w.WriteJson("stages/stage2/sprites.json", new SpritesFile(
            "Sprite tiles 0-255 on stage 2 (docs/stage2-findings.md section 8). shipFrames: the side-view ship, streamed as on stage 1 " +
            "($02:8001, the same table $01:DCBF) from $0A:E29D at $7F:0000 and the first $C00 bytes of $0A:F65A at $7F:6000 (explosion frames; " +
            "Verified against the video-memory dumps, M5 step 4). stageUploads as on stage 1 but from $0A:F65A ($00:DD13). weapons: the side-view table $01:873F. enemyCycle: the same 13 frames as stage 1 (Verified).",
            ShipGraphics.FrameOffsets(rom).Select((o, i) => o >= ShipGraphics.ExplosionAddress
                ? new ShipFrameEntry(i, $"obj-stream-{Stage2Setup.SparksBlock:X6}", (o - ShipGraphics.ExplosionAddress) / 32)
                : new ShipFrameEntry(i, $"obj-stream-{Stage2Setup.ShipTilesBlock:X6}", o / 32)).ToList(),
            [.. SpritePage.Stage1Uploads.Select(u => new SpriteUpload(u.Tile, u.Count, $"obj-stream-{Stage2Setup.SparksBlock:X6}", u.Offset / 32)),
                new SpriteUpload(SpritePage.ExplosionTilesFirst, SpritePage.ExplosionTilesCount, $"obj-stream-{SpritePage.ExplosionTilesBlock:X6}", 0)],
            weapons2,
            new EnemyCycle("enemy-cycle", EnemyGraphics.CycleFrames, EnemyGraphics.TilesPerFrame, EnemyGraphics.FirstTile,
                EnemyGraphics.FirstTileCount, EnemyGraphics.SecondTile)));
        var scroll2 = StageScrollData.Stage2(rom);
        w.WriteJson("stages/stage2/scroll.json", new SideScrollFile(
            "From the ROM (docs/stage2-findings.md section 9): the start speed of every per-stage init, speeds after the trigger from entry 1 of " +
            "$01:8E7B, the trigger $00:F9D9 (BG2's position $080E >= the distance), the ramp table $01:E929, brightness as stage 1's. " +
            "Map x = (h-scroll + mapXOffset) mod 512 in the 64-tile tilemap (Verified, dumps). Stars: $00:B02A/$00:B087, starLines per-line " +
            "scrolls from line starsFirstLine on, repeated (speeds random at the setup: game logic). Gradient: $1E:FA78 (HDMA channel 7 -> $2132) " +
            "as the fixed colour per line, added to BG2 ($2131 = 2) after sub-command $0C. bandFirstLine: the mode-2 band's IRQ line ($00:9396).",
            [new SideScrollLayer("bg1", scroll2.StartSpeed, scroll2.Bg1SpeedAfterTrigger), new SideScrollLayer("bg2", scroll2.StartSpeed, scroll2.Bg2SpeedAfterTrigger)],
            scroll2.TriggerDistance,
            scroll2.Ramps.Select(r => new SpeedRampEntry(r.Target, r.Step)).ToList(),
            2 * Stage1Setup.BrightnessSetting + scroll2.BrightnessBase, scroll2.FadeStepsPerLevel,
            MapXOffset: 128, StarLines: 19, StarsFirstLine: 24, [.. scroll2.Gradient], "bg2", BandFirstLine: 24));
        w.WriteJson("stages/stage2/stage.json", new StageFile("stage2", "palettes/stage2.json", "script.json", chr2, layers2, "scroll.json", "ground.json", tileLoads2,
            Stage2Setup.StageIndex, StageFile.Side, "sprites.json", "bg3.json"));

        // M5 step 12b: stage 3 (top view like stage 1; docs/stage3-findings.md section 8)
        var memory3 = Stage3Setup.LoadMemory(rom);
        var palette3 = Stage3Setup.Palette(rom);
        int[] argb3 = Enumerable.Range(0, 256).Select(c =>
        {
            var (r, g, b) = Bgr555.ToRgb(Palettes.Colour(palette3, c));
            return unchecked((int)0xFF000000) | r << 16 | g << 8 | b;
        }).ToArray();
        w.WriteJson("palettes/stage3.json", new PaletteFile("stage3",
            Enumerable.Range(0, 256).Select(c => Bgr555.ToHex(Palettes.Colour(palette3, c))).ToList(),
            Enumerable.Range(0, 256).Select(c => Palettes.Colour(palette3, c)).ToList(),
            [.. Stage3Setup.RunTimeColours],
            "Request 0 (whole palette $04:BA2B), stage 3 list ($01:8E3F entry 2 = $01:8E0F), HUD colours 29-31 from $04:C25F as on stage 1 " +
            "(writer not read). Verified: equal to the capture's palette as play starts. runTimeColours change while playing (seen in the capture; writers not read yet)."));
        var chr3 = new SortedDictionary<string, ChrSheetInfo>(StringComparer.Ordinal);
        StageSheet(chr3, "stage3-bg", "stage3-bg", memory3.Vram, 0x4000, 0x6000, 4,
            "VRAM word $2000 (BG1/BG2 tile 0): $0F:BCD1 (tiles 0-154), $0F:C9AA (469-511), $0F:CD72 (512-623) via $7F:8000, uploaded by the stage 3 loader $00:F4F6; " +
            "155-255 the fixed page's tail left at $7F:9360 by the setup; 256-468 and 624-767 blank here (older $7F contents in the original, replaced by the script's tile loads)");
        chr3["hud"] = chr["hud"];
        var fixed3 = Lz.Decompress(rom, Stage3Setup.FixedPageBlock >> 16, Stage3Setup.FixedPageBlock & 0xFFFF).Data;
        StageSheet(chr3, "obj-fixed", "stage3-obj-fixed", fixed3, 0, 0x2000, 4, "VRAM word $7000 (sprite tiles 256-511): $0F:9DE2 ($00:DF30)");
        var spriteTiles3 = Lz.Decompress(rom, Stage3Setup.SpriteTilesBlock >> 16, Stage3Setup.SpriteTilesBlock & 0xFFFF).Data;
        var spriteSheet3 = $"obj-stream-{Stage3Setup.SpriteTilesBlock:X6}";
        StageSheet(chr3, spriteSheet3, spriteSheet3, spriteTiles3, 0, spriteTiles3.Length - spriteTiles3.Length % 32, 4,
            "$0F:B180 decompressed to $7F:8000 ($00:DEF7): + 0 uploaded to sprite tiles 136-143, + $200 to tiles 152-191");
        foreach (var key in new[] { "obj-stream-0AECBB", "obj-stream-0CEC88", "obj-stream-0A8C6A", "enemy-cycle" }) chr3[key] = chr[key];
        foreach (var weapon in weapons) chr3[weapon.Sheet] = chr[weapon.Sheet];
        var (s3bg1, s3bg2) = StageMaps.Stage3(memory3.Wram7E);
        var layers3 = new List<StageLayerInfo>
        {
            WriteLayer(w, "stage3", s3bg1, argb3, memory3.Vram, 0x4000, "stage3-bg", s3bg1.RowCount - 1, StageLayerInfo.Up,
                "Rows in memory order ($7E:8000-$A2FF, metatiles $7E:B700). Read from the last row back (base $0828 = $22F0). Past row 0 the fetch reads metatile 0 " +
                "(stage index 2 fetches anyway, $00:FACA); the boss is drawn on BG1 (step 12h). Drawn with the tiles as the stage starts: later rows use the script's tile loads."),
            WriteLayer(w, "stage3", s3bg2, argb3, memory3.Vram, 0x4000, "stage3-bg", s3bg2.RowCount - 1, StageLayerInfo.Up,
                "Rows in memory order ($7E:A300-$B6FF, the same metatiles as BG1). Read from the last row back (base $082A = $36F0); the top-view fetch with 16 metatiles per row as BG1 (stage 1's BG2 has 8)."),
        };
        var records3 = StageScript.Read(rom, Stage3Setup.StageIndex);
        w.WriteJson("stages/stage3/script.json", new ScriptFile(
            "Records from $1C:" + StageScript.Start(rom, Stage3Setup.StageIndex).ToString("X4") + " up to the next stage's list (the last real record at position 10,192, then two guard records; positions need not be in order: a passed position fires at once). " +
            "Fires when the stage position reaches `position`; skipped when the whole trigger word >= $7E:0378.",
            records3.Select(r => new ScriptEntry($"$1C:{r.Address:X4}", r.Position, r.LevelFlags, r.IsCommand ? "command" : "object",
                r.IsCommand ? r.Command : r.Type, r.IsCommand ? r.CommandArgument : r.Argument, System.Convert.ToHexString(r.Bytes))).ToList()));
        var tileLoads3 = TileLoadsOf(records3, chr3, Stage3Setup.BgTileWord, 0x5000, "stage3");
        // M5 step 12i: the copies from work RAM (sub-command 7, no decompression of their own: they send on what the tile loads and
        // sub-command 6 left in the buffer), in script order, and the boss's two load entries ($01:EE23): argument VideoCopyLoad + n
        var ram7F = new byte[0x10000];
        void Into7F(TileLoadEntry entry)
        {
            if (entry.Source == 0 || entry.Buffer >> 16 != 0x7F) return;
            var block = Lz.Decompress(rom, entry.Source >> 16, entry.Source & 0xFFFF).Data;
            Array.Copy(block, 0, ram7F, entry.Buffer & 0xFFFF, Math.Min(block.Length, 0x10000 - (entry.Buffer & 0xFFFF)));
        }
        void CopyFrom7F(TileLoadEntry entry, int argument)
        {
            int tiles = entry.Bytes / 32;
            var name = $"copy3-{argument:X3}";
            StageSheet(chr3, name, name, ram7F, entry.Buffer & 0xFFFF, tiles * 32, 4, $"work RAM ${entry.Buffer:X6} (what the script's loads left there), copied to VRAM word ${entry.VramWord:X4} by entry $04:{(TileLoads.Table & 0xFFFF) + TileLoads.EntryBytes * entry.Argument:X4}");
            bool bg = entry.VramWord < 0x5000;
            tileLoads3.Add(new TileLoadInfo(argument, bg ? TileLoadInfo.Bg : TileLoadInfo.Obj, bg ? (entry.VramWord - Stage3Setup.BgTileWord) / 16 : (entry.VramWord - 0x6000) / 16, tiles, name,
                $"entry ${entry.Argument:X2}: copied from work RAM"));
        }
        int copies3 = 0;
        foreach (var record in records3.Where(r => r.IsCommand && r.Command is TileLoads.Command or 6 or 7))
        {
            var entry = TileLoads.Read(rom, record.CommandArgument);
            Into7F(entry);
            if (record.Command == 7) CopyFrom7F(entry, 0x100 + copies3++);
        }
        var late3 = TileLoads.Read(rom, 0x1A);
        Into7F(late3);
        CopyFrom7F(late3, 0x1A);
        CopyFrom7F(TileLoads.Read(rom, 0x4D), 0x4D);
        w.WriteJson("stages/stage3/ground.json", new GroundFile(
            "Ground table $7E:FC00-$FFFF as stage 3's setup leaves it ($00:DEB0: all quarters from $06:96E8, zeros). loads: script sub-command $0A " +
            "($02:C048, table $04:AD59) during the stage, in effect from the next step. Meaning as stage 1's.",
            [.. Stage3Setup.Ground(memory3).Select(b => (int)b)], GroundLoadsOf(records3)));
        w.WriteJson("stages/stage3/sprites.json", new SpritesFile(
            "Sprite tiles 0-255 on stage 3 (docs/stage3-findings.md section 8). shipFrames, weapons and enemyCycle as stage 1 (the same $00:DD33 and " +
            "top-view weapon table; the cycle frames Verified in every dump). stageUploads: stage 1's, then $0F:B180's tiles 136-143 and 152-191 ($00:DEF7; Verified).",
            ShipGraphics.FrameOffsets(rom).Select((o, i) => o >= ShipGraphics.ExplosionAddress
                ? new ShipFrameEntry(i, "obj-stream-0CEC88", (o - ShipGraphics.ExplosionAddress) / 32)
                : new ShipFrameEntry(i, "obj-stream-0AECBB", o / 32)).ToList(),
            [.. SpritePage.Stage1Uploads.Select(u => new SpriteUpload(u.Tile, u.Count, "obj-stream-0CEC88", u.Offset / 32)),
                .. Stage3Setup.SpriteUploads.Select(u => new SpriteUpload(u.Tile, u.Count, spriteSheet3, u.Offset / 32)),
                new SpriteUpload(SpritePage.ExplosionTilesFirst, SpritePage.ExplosionTilesCount, "obj-stream-0A8C6A", 0)],
            weapons,
            new EnemyCycle("enemy-cycle", EnemyGraphics.CycleFrames, EnemyGraphics.TilesPerFrame, EnemyGraphics.FirstTile,
                EnemyGraphics.FirstTileCount, EnemyGraphics.SecondTile)));
        w.WriteJson("stages/stage3/stage.json", new StageFile("stage3", "palettes/stage3.json", "script.json", chr3, layers3, "scroll.json", "ground.json", tileLoads3,
            Stage3Setup.StageIndex, StageFile.Top, "sprites.json"));
        // M5 step 12c: stage 3's scroll (docs/stage3-findings.md section 9)
        var scroll3 = StageScrollData.Stage3(rom);
        w.WriteJson("stages/stage3/scroll.json", new ScrollFile(
            "From the ROM (docs/stage3-findings.md section 9): the curves, sky lines and ramps are stage 1's (the builders $00:ACD1 and " +
            "$02:C22B do not depend on the stage); BG2 starts at the speed $00:FA24 stores and the trigger measures BG1 (distance " +
            "from its CMP); speeds after it from $01:8E7B entry 2; the sideways scroll stays within horizontalRange pixels and " +
            "horizontalBase is added to the registers ($00:CAA2); backdrop = CGRAM 0 per line from $1E:FB04; haze from $01:8664 " +
            "($00:DC52). Brightness and fade as stage 1.",
            scroll3.SkyLines, scroll3.SkyScroll,
            [
                new ScrollLayer("bg1", [.. scroll3.CurveBg1], scroll3.StartSpeed, scroll3.Bg1SpeedAfterTrigger),
                new ScrollLayer("bg2", [.. scroll3.CurveBg2], scroll3.Bg2StartSpeed ?? scroll3.StartSpeed, scroll3.Bg2SpeedAfterTrigger),
            ],
            scroll3.TriggerDistance,
            scroll3.Ramps.Select(r => new SpeedRampEntry(r.Target, r.Step)).ToList(),
            [.. scroll3.Backdrop], [.. scroll3.Haze],
            2 * Stage1Setup.BrightnessSetting + scroll3.BrightnessBase, scroll3.FadeStepsPerLevel,
            Bg2HiddenFirstLine: 33, Bg2HiddenLastLine: 36, Bg1GroundHScrollLine: 37,
            TriggerLayer: scroll3.TriggerOnBg1 ? "bg1" : "bg2", HorizontalRange: scroll3.HorizontalRange, HorizontalBase: scroll3.HorizontalBase, BackdropMaths: false));

        // M5 step 12m: stage 4 (side view like stage 2, 16 metatile rows; docs/stage4-findings.md section 8)
        var memory4 = Stage4Setup.LoadMemory(rom);
        var palette4 = Stage4Setup.Palette(rom);
        int[] argb4 = Enumerable.Range(0, 256).Select(c =>
        {
            var (r, g, b) = Bgr555.ToRgb(Palettes.Colour(palette4, c));
            return unchecked((int)0xFF000000) | r << 16 | g << 8 | b;
        }).ToArray();
        w.WriteJson("palettes/stage4.json", new PaletteFile("stage4",
            Enumerable.Range(0, 256).Select(c => Bgr555.ToHex(Palettes.Colour(palette4, c))).ToList(),
            Enumerable.Range(0, 256).Select(c => Palettes.Colour(palette4, c)).ToList(),
            [.. Stage4Setup.RunTimeColours],
            "Request 0 (whole palette $04:BA2B), colours 28-31 from $04:BA65 (stage setup $00:E032), then the stage 4 list ($01:8E3F entry 3 = " +
            "$01:8E20, which rewrites 29-31). Verified: equal to the capture's palette as play starts. runTimeColours change every step (81-86 and " +
            "113-118 cycle, 142 the ship's pulse; writers not read yet)."));
        var chr4 = new SortedDictionary<string, ChrSheetInfo>(StringComparer.Ordinal);
        StageSheet(chr4, "stage4-bg", "stage4-bg", memory4.Vram, 2 * Stage4Setup.BgTileWord, Stage4Setup.LoadedBgTiles * 32, 4,
            "VRAM word $1000 (BG1/BG2 tile 0): $11:B8E1, $11:D6A1, $0F:DC57, $12:F3AC via $7F:8000, uploaded by the stage 4 loader $00:F5AA; tiles 0-810 " +
            "(811-895 hold older $7F contents in the original, 896-1023 are BG2's tilemap at word $4800)");
        chr4["hud"] = chr["hud"];
        StageSheet(chr4, "stage4-water", "stage4-water", Stage4Setup.WaterTiles(rom), 0, Stage4Setup.WaterTileCount * Tiles.Bytes2bpp, 2,
            "BG3 tiles 247-255 (the water): the HUD font block $06:8000's own tiles, uploaded again to VRAM word $57B8 by the setup ($00:DFBA)");
        var fixed4 = Lz.Decompress(rom, Stage4Setup.FixedPageBlock >> 16, Stage4Setup.FixedPageBlock & 0xFFFF).Data;
        StageSheet(chr4, "obj-fixed", "stage4-obj-fixed", fixed4, 0, 0x2000, 4, "VRAM word $7000 (sprite tiles 256-511): $12:CF7B ($00:DFC9)");
        var spriteTiles4 = Lz.Decompress(rom, Stage4Setup.SpriteTilesBlock >> 16, Stage4Setup.SpriteTilesBlock & 0xFFFF).Data;
        var spriteSheet4 = $"obj-stream-{Stage4Setup.SpriteTilesBlock:X6}";
        StageSheet(chr4, spriteSheet4, spriteSheet4, spriteTiles4, 0, spriteTiles4.Length - spriteTiles4.Length % 32, 4,
            "$12:EF32 decompressed to $7F:8000 ($00:DFED): + 0 uploaded to sprite tiles 136-143, + $200 to tiles 152-191");
        foreach (var key in new[] { $"obj-stream-{Stage4Setup.ShipTilesBlock:X6}", $"obj-stream-{Stage4Setup.SparksBlock:X6}", $"obj-stream-{SpritePage.ExplosionTilesBlock:X6}", "enemy-cycle" })
            chr4[key] = chr2[key];
        foreach (var weapon in weapons2) chr4[weapon.Sheet] = chr2[weapon.Sheet];
        var (s4bg1, s4bg2) = StageMaps.Stage4(memory4.Wram7E);
        var layers4 = new List<StageLayerInfo>
        {
            WriteLayer(w, "stage4", s4bg1, argb4, memory4.Vram, 2 * Stage4Setup.BgTileWord, "stage4-bg", 0, StageLayerInfo.Right,
                "Side view: 16 screen rows (the 64-tile tilemap at word 0), columns from the stage start ($7E:8000, 31 pages of 8 columns x 16 rows, " +
                "column fetch $00:F76D; metatiles $7E:B000). Rows 8-15 of columns 240-247 lie past the loaded block (zero here; the scroll stops at " +
                "position 7,536, before them). Drawn with the tiles as the stage starts: later columns use the script's tile loads."),
            WriteLayer(w, "stage4", s4bg2, argb4, memory4.Vram, 2 * Stage4Setup.BgTileWord, "stage4-bg", 0, StageLayerInfo.Right,
                "Side view: 16 screen rows (the 32x64 tilemap at word $4800), columns from $7E:9F00 (the same metatiles as BG1). Columns 0-31 repeat " +
                "every 4; rows 8-15 of columns 32-39 lie past the loaded block (zero here); whether the fetch reaches them: step 12n."),
        };
        var records4 = StageScript.Read(rom, Stage4Setup.StageIndex);
        w.WriteJson("stages/stage4/script.json", new ScriptFile(
            "Records from $1C:" + StageScript.Start(rom, Stage4Setup.StageIndex).ToString("X4") + " up to the next stage's list (the last real record at position 7,536, then two guard records). " +
            "Fires when the stage position reaches `position` (not negated on side-view stages, $5C = 0); skipped when the whole trigger word >= $7E:0378.",
            records4.Select(r => new ScriptEntry($"$1C:{r.Address:X4}", r.Position, r.LevelFlags, r.IsCommand ? "command" : "object",
                r.IsCommand ? r.Command : r.Type, r.IsCommand ? r.CommandArgument : r.Argument, System.Convert.ToHexString(r.Bytes))).ToList()));
        var tileLoads4 = TileLoadsOf(records4, chr4, Stage4Setup.BgTileWord, Stage4Setup.Bg2MapWord, "stage4", Stage4Setup.Bg2MapWord);
        // the video copy (sub-command 7, argument $1D: $7F:8C00 to sprite tiles 384-415) sends on what the tile loads left in the buffer
        {
            var ram7F4 = new byte[0x10000];
            int copies4 = 0;
            foreach (var record in records4.Where(r => r.IsCommand && r.Command is TileLoads.Command or 7).OrderBy(r => r.Position))
            {
                var entry = TileLoads.Read(rom, record.CommandArgument);
                if (record.Command == TileLoads.Command)
                {
                    if (entry.Source != 0 && entry.Buffer >> 16 == 0x7F)
                    {
                        var block = Lz.Decompress(rom, entry.Source >> 16, entry.Source & 0xFFFF).Data;
                        Array.Copy(block, 0, ram7F4, entry.Buffer & 0xFFFF, Math.Min(block.Length, 0x10000 - (entry.Buffer & 0xFFFF)));
                    }
                    continue;
                }
                int tiles = entry.Bytes / 32, argument = 0x100 + copies4++;
                var name = $"copy4-{argument:X3}";
                StageSheet(chr4, name, name, ram7F4, entry.Buffer & 0xFFFF, tiles * 32, 4,
                    $"work RAM ${entry.Buffer:X6} (what the script's loads left there), copied to VRAM word ${entry.VramWord:X4} by entry $04:{(TileLoads.Table & 0xFFFF) + TileLoads.EntryBytes * entry.Argument:X4}");
                bool bg = entry.VramWord < Stage4Setup.Bg2MapWord;
                tileLoads4.Add(new TileLoadInfo(argument, bg ? TileLoadInfo.Bg : TileLoadInfo.Obj, bg ? (entry.VramWord - Stage4Setup.BgTileWord) / 16 : (entry.VramWord - 0x6000) / 16, tiles, name,
                    $"sub-command 7 argument ${entry.Argument:X2} at position {record.Position}: copied from work RAM"));
            }
        }
        w.WriteJson("stages/stage4/ground.json", new GroundFile(
            "Ground table $7E:FC00-$FFFF as stage 4's setup ($00:DF69) leaves it: quarters from $13:C64C, $13:C663, $13:C69F, $13:C6E6 " +
            "(ROM read; not checked against a capture: Hypothesis). loads: script sub-command $0A ($02:C048, table $04:AD59). Meaning as stage 1's.",
            [.. Stage4Setup.Ground(memory4).Select(b => (int)b)], GroundLoadsOf(records4)));
        var surface4 = Stage4Setup.WaterSurfaceFrameEntries(rom);
        int waterRows = Stage4Setup.WaterRows - Stage4Setup.WaterSurfaceRow;
        w.WriteJson("stages/stage4/bg3.json", new Bg3File(
            "The water: BG3 map (32x64 at VRAM word $5800) rows 40-63 below the HUD (rows 0-2, hud.json; rows 3-39 empty): the surface rows 40-41 " +
            "(animation) and the water body (entry $3CF7, tile 247) to row 63. Its tiles 247-255 are the HUD font block's own. On the main screen alone, " +
            "added onto the sub screen with the cave (colour maths $2131 = $27); the IRQ at line 24 sets its vertical scroll (step 12n). Verified (dumps).",
            "stage4-water", Stage4Setup.WaterFirstTile, Stage4Setup.WaterSurfaceRow, 32, waterRows,
            [.. surface4.Take(64).Select(e => (int)e), .. Enumerable.Repeat((int)Stage4Setup.WaterBodyEntry, (waterRows - 2) * 32)],
            MapRows: Stage4Setup.WaterRows,
            Animation: new Bg3Animation(Stage4Setup.WaterSurfaceRow, 2, 4, 1,
                [.. Enumerable.Range(0, Stage4Setup.WaterSurfaceFrames).Select(f => surface4.Skip(64 * f).Take(64).Select(e => (int)e).ToList())],
                "The stage routine $00:CC29 copies 128 bytes from $1E:FBA6 + 32 x (($C2 + 1) & $0C) to the map buffer every step (Verified: rows 40-41 equal one frame in every play dump).")));
        w.WriteJson("stages/stage4/sprites.json", new SpritesFile(
            "Sprite tiles 0-255 on stage 4 (docs/stage4-findings.md section 8). shipFrames and weapons as stage 2 (the same $00:DD13 and side-view " +
            "weapon table). stageUploads: stage 2's, then $12:EF32's tiles 136-143 and 152-191 ($00:DFED; Verified). enemyCycle: the same 13 frames as stage 1 (Verified, every dump).",
            ShipGraphics.FrameOffsets(rom).Select((o, i) => o >= ShipGraphics.ExplosionAddress
                ? new ShipFrameEntry(i, $"obj-stream-{Stage4Setup.SparksBlock:X6}", (o - ShipGraphics.ExplosionAddress) / 32)
                : new ShipFrameEntry(i, $"obj-stream-{Stage4Setup.ShipTilesBlock:X6}", o / 32)).ToList(),
            [.. SpritePage.Stage1Uploads.Select(u => new SpriteUpload(u.Tile, u.Count, $"obj-stream-{Stage4Setup.SparksBlock:X6}", u.Offset / 32)),
                .. Stage4Setup.SpriteUploads.Select(u => new SpriteUpload(u.Tile, u.Count, spriteSheet4, u.Offset / 32)),
                new SpriteUpload(SpritePage.ExplosionTilesFirst, SpritePage.ExplosionTilesCount, $"obj-stream-{SpritePage.ExplosionTilesBlock:X6}", 0)],
            weapons2,
            new EnemyCycle("enemy-cycle", EnemyGraphics.CycleFrames, EnemyGraphics.TilesPerFrame, EnemyGraphics.FirstTile,
                EnemyGraphics.FirstTileCount, EnemyGraphics.SecondTile)));
        var scroll4 = StageScrollData.Stage4(rom);
        w.WriteJson("stages/stage4/scroll.json", new SideScrollFile(
            "From the ROM (docs/stage4-findings.md section 9): the start speed of every per-stage init, speeds after the trigger from entry 3 of " +
            "$01:8E7B, the trigger $00:FA58 (BG2's position >= bg2StopDistance ends BG2's fetch, then BG1's >= triggerDistance), the ramp table " +
            "$01:E929, brightness as stage 1's. fetchShift 1: one metatile per 2 pixels of position (16 rows per 32 px). cameraStart: $59 ($00:E812). " +
            "waterColours: the colour cycle's two runs of 7 words ($04:C875, $04:C8B5). Stage 4 has no stars and no gradient: starLines 1 and the " +
            "gradient of zeros are unused; the water and the ripple are game logic (Stage4Water).",
            [new SideScrollLayer("bg1", scroll4.Scroll.StartSpeed, scroll4.Scroll.Bg1SpeedAfterTrigger), new SideScrollLayer("bg2", scroll4.Scroll.StartSpeed, scroll4.Scroll.Bg2SpeedAfterTrigger)],
            scroll4.Scroll.TriggerDistance,
            scroll4.Scroll.Ramps.Select(r => new SpeedRampEntry(r.Target, r.Step)).ToList(),
            2 * Stage1Setup.BrightnessSetting + scroll4.Scroll.BrightnessBase, scroll4.Scroll.FadeStepsPerLevel,
            MapXOffset: 128, StarLines: 1, StarsFirstLine: 24, [.. scroll4.Scroll.Gradient], "bg2", BandFirstLine: 24,
            FetchShift: 1, Bg2StopDistance: scroll4.Bg2StopDistance, CameraStart: scroll4.CameraStart, WaterColours: [.. scroll4.Colours]));
        w.WriteJson("stages/stage4/stage.json", new StageFile("stage4", "palettes/stage4.json", "script.json", chr4, layers4, "scroll.json", "ground.json", tileLoads4,
            Stage4Setup.StageIndex, StageFile.Side, "sprites.json", "bg3.json"));

        // M5 step 12w: stage 5 (top view like stage 1 and 3, 8-metatile-wide layers; docs/stage5-findings.md section 8)
        var memory5 = Stage5Setup.LoadMemory(rom);
        var palette5 = Stage5Setup.Palette(rom);
        int[] argb5 = Enumerable.Range(0, 256).Select(c =>
        {
            var (r, g, b) = Bgr555.ToRgb(Palettes.Colour(palette5, c));
            return unchecked((int)0xFF000000) | r << 16 | g << 8 | b;
        }).ToArray();
        w.WriteJson("palettes/stage5.json", new PaletteFile("stage5",
            Enumerable.Range(0, 256).Select(c => Bgr555.ToHex(Palettes.Colour(palette5, c))).ToList(),
            Enumerable.Range(0, 256).Select(c => Palettes.Colour(palette5, c)).ToList(),
            [.. Stage5Setup.RunTimeColours],
            "Request 0 (whole palette $04:BA2B), stage 5 list ($01:8E3F entry 4 = $01:8E29), HUD colours 29-31 from $04:C25F as on stage 3. Verified: equal to " +
            "the capture's palette as play starts except colours 209-255 (stage 4's leftovers; the script's commands $24 and $25 and its lists replace them). " +
            "runTimeColours change while playing (41-45 and 75-78 cycle, 142 the ship's pulse; writers not read yet)."));
        var chr5 = new SortedDictionary<string, ChrSheetInfo>(StringComparer.Ordinal);
        StageSheet(chr5, "stage5-bg", "stage5-bg", memory5.Vram, 2 * Stage5Setup.BgTileWord, Stage5Setup.LoadedBgTiles * 32, 4,
            "VRAM word $1000 (BG1/BG2 tile 0): $14:9064, $14:A5F3, $14:DF73, $16:BE8D via $7F:8000, uploaded by the stage 5 loader $00:F640; tiles 0-811 " +
            "(812-1023 hold older $7F contents in the original; blank here, replaced by the script's tile loads)");
        chr5["hud"] = chr["hud"];
        var fixed5 = Lz.Decompress(rom, Stage5Setup.FixedPageBlock >> 16, Stage5Setup.FixedPageBlock & 0xFFFF).Data;
        StageSheet(chr5, "obj-fixed", "stage5-obj-fixed", fixed5, 0, 0x2000, 4, "VRAM word $7000 (sprite tiles 256-511): $14:8000 ($00:E05F)");
        var spriteTiles5 = Lz.Decompress(rom, Stage5Setup.SpriteTilesBlock >> 16, Stage5Setup.SpriteTilesBlock & 0xFFFF).Data;
        var spriteSheet5 = $"obj-stream-{Stage5Setup.SpriteTilesBlock:X6}";
        StageSheet(chr5, spriteSheet5, spriteSheet5, spriteTiles5, 0, spriteTiles5.Length - spriteTiles5.Length % 32, 4,
            "$15:C056 decompressed to $7F:8000 ($00:E083), uploaded to sprite tiles 160-191 (VRAM word $6A00)");
        chr5[spriteSheet4] = chr4[spriteSheet4];   // tiles 136-143 and 152-159 hold what stage 4's setup uploaded ($12:EF32 + 0 and + $200; Verified in the dumps)
        foreach (var key in new[] { "obj-stream-0AECBB", "obj-stream-0CEC88", "obj-stream-0A8C6A", "enemy-cycle" }) chr5[key] = chr[key];
        foreach (var weapon in weapons) chr5[weapon.Sheet] = chr[weapon.Sheet];
        var (s5bg1, s5bg2) = StageMaps.Stage5(memory5.Wram7E);
        var layers5 = new List<StageLayerInfo>
        {
            WriteLayer(w, "stage5", s5bg1, argb5, memory5.Vram, 2 * Stage5Setup.BgTileWord, "stage5-bg", s5bg1.RowCount - 1, StageLayerInfo.Up,
                "Rows in memory order ($7E:8000-$93FF, 320 rows of 8 metatiles, metatiles $7E:B000), the tilemap 32 x 64 at word 0. Read from the last row back " +
                "(Hypothesis: the scroll routine is read in step 12x). Drawn with the tiles as the stage starts: later rows use the script's tile loads."),
            WriteLayer(w, "stage5", s5bg2, argb5, memory5.Vram, 2 * Stage5Setup.BgTileWord, "stage5-bg", s5bg2.RowCount - 1, StageLayerInfo.Up,
                "Rows in memory order ($7E:9400-$A7FF, the same metatiles as BG1), the tilemap 32 x 64 at word $0800: the lava. Read from the last row back " +
                "(Hypothesis); the picture's wobble (HDMA channel 1 -> BG2's horizontal scroll) is step 12x."),
        };
        var records5 = StageScript.Read(rom, Stage5Setup.StageIndex);
        w.WriteJson("stages/stage5/script.json", new ScriptFile(
            "Records from $1C:" + StageScript.Start(rom, Stage5Setup.StageIndex).ToString("X4") + " up to the next stage's list (the last real record at position 10,176, then two guard records; positions need not be in order: a passed position fires at once). " +
            "Fires when the stage position reaches `position`; skipped when the whole trigger word >= $7E:0378.",
            records5.Select(r => new ScriptEntry($"$1C:{r.Address:X4}", r.Position, r.LevelFlags, r.IsCommand ? "command" : "object",
                r.IsCommand ? r.Command : r.Type, r.IsCommand ? r.CommandArgument : r.Argument, System.Convert.ToHexString(r.Bytes))).ToList()));
        var tileLoads5 = TileLoadsOf(records5, chr5, Stage5Setup.BgTileWord, 0x5000, "stage5");
        // the copies from work RAM (sub-command 7: no decompression of their own, they send on what the tile loads and sub-command 6
        // left in the buffer), in script order, as stage 3's: argument VideoCopyLoad + n (stages 5 and 6)
        void AddVideoCopies(IReadOnlyList<ScriptRecord> records, SortedDictionary<string, ChrSheetInfo> chrs, List<TileLoadInfo> loads, int bgWord, string prefix)
        {
            var ram7F = new byte[0x10000];
            int copies = 0;
            foreach (var record in records.Where(r => r.IsCommand && r.Command is TileLoads.Command or 6 or 7).OrderBy(r => r.Position))
            {
                var entry = TileLoads.Read(rom, record.CommandArgument);
                if (entry.Source != 0 && entry.Buffer >> 16 == 0x7F)
                {
                    var block = Lz.Decompress(rom, entry.Source >> 16, entry.Source & 0xFFFF).Data;
                    Array.Copy(block, 0, ram7F, entry.Buffer & 0xFFFF, Math.Min(block.Length, 0x10000 - (entry.Buffer & 0xFFFF)));
                }
                if (record.Command != 7) continue;
                int tiles = entry.Bytes / 32, argument = 0x100 + copies++;
                var name = $"{prefix}-{argument:X3}";
                StageSheet(chrs, name, name, ram7F, entry.Buffer & 0xFFFF, tiles * 32, 4,
                    $"work RAM ${entry.Buffer:X6} (what the script's loads left there), copied to VRAM word ${entry.VramWord:X4} by entry $04:{(TileLoads.Table & 0xFFFF) + TileLoads.EntryBytes * entry.Argument:X4}");
                bool bg = entry.VramWord < 0x5000;
                if (bg && entry.VramWord < bgWord) continue;   // a tilemap (stage 6's $3B at the base part's set-up: words 0-$FFF, BG1's and BG2's maps): the picture draws the RAM tilemaps
                loads.Add(new TileLoadInfo(argument, bg ? TileLoadInfo.Bg : TileLoadInfo.Obj, bg ? (entry.VramWord - bgWord) / 16 : (entry.VramWord - 0x6000) / 16, tiles, name,
                    $"sub-command 7 argument ${entry.Argument:X2} at position {record.Position}: copied from work RAM"));
            }
        }
        AddVideoCopies(records5, chr5, tileLoads5, Stage5Setup.BgTileWord, "copy5");
        w.WriteJson("stages/stage5/ground.json", new GroundFile(
            "Ground table $7E:FC00-$FFFF as stage 5's setup leaves it ($00:DEB0: all quarters from $06:96E8, zeros). loads: script sub-command $0A " +
            "($02:C048, table $04:AD59) during the stage, in effect from the next step. Stage 5's script has none. Meaning as stage 1's.",
            [.. Stage5Setup.Ground(memory5).Select(b => (int)b)], GroundLoadsOf(records5)));
        w.WriteJson("stages/stage5/sprites.json", new SpritesFile(
            "Sprite tiles 0-255 on stage 5 (docs/stage5-findings.md section 8). shipFrames, weapons and enemyCycle as stage 1 (the same $00:DD33 and " +
            "top-view weapon table). stageUploads: stage 1's, then stage 4's tiles 136-143 and 152-159 (left in video memory: Verified in the dumps), then " +
            "$15:C056's tiles 160-191 ($00:E083; Verified).",
            ShipGraphics.FrameOffsets(rom).Select((o, i) => o >= ShipGraphics.ExplosionAddress
                ? new ShipFrameEntry(i, "obj-stream-0CEC88", (o - ShipGraphics.ExplosionAddress) / 32)
                : new ShipFrameEntry(i, "obj-stream-0AECBB", o / 32)).ToList(),
            [.. SpritePage.Stage1Uploads.Select(u => new SpriteUpload(u.Tile, u.Count, "obj-stream-0CEC88", u.Offset / 32)),
                new SpriteUpload(136, 8, spriteSheet4, 0), new SpriteUpload(152, 8, spriteSheet4, 0x200 / 32),
                .. Stage5Setup.SpriteUploads.Select(u => new SpriteUpload(u.Tile, u.Count, spriteSheet5, u.Offset / 32)),
                new SpriteUpload(SpritePage.ExplosionTilesFirst, SpritePage.ExplosionTilesCount, "obj-stream-0A8C6A", 0)],
            weapons,
            new EnemyCycle("enemy-cycle", EnemyGraphics.CycleFrames, EnemyGraphics.TilesPerFrame, EnemyGraphics.FirstTile,
                EnemyGraphics.FirstTileCount, EnemyGraphics.SecondTile)));
        // M5 step 12x: stage 5's scroll (docs/stage5-findings.md section 9)
        var scroll5 = StageScrollData.Stage5(rom);
        var lava5 = StageScrollData.Stage5Colours(rom);
        const int Stage5LavaStartPhase = 0x1FE0, Stage5PulseClock = 63, Stage5LavaClock = 39;   // fitted to the capture (docs/stage5-findings.md section 9): work RAM left by stage 4
        w.WriteJson("stages/stage5/scroll.json", new ScrollFile(
            "From the ROM (docs/stage5-findings.md section 9): stage 1's scroll routine, trigger ($00:FA41: BG2 travelled) and curves " +
            "($00:ACD1, $02:C22B; BG2 reads BG1's table: HDMA channels 6 and 7 both use $7E:F000), speeds after the trigger from $01:8E7B entry 4, backdrop = CGRAM 0 per line from $1E:FB59, haze from " +
            "$01:86A6 ($00:DC52). Brightness and fade as stage 1.",
            scroll5.SkyLines, scroll5.SkyScroll,
            [
                new ScrollLayer("bg1", [.. scroll5.CurveBg1], scroll5.StartSpeed, scroll5.Bg1SpeedAfterTrigger),
                new ScrollLayer("bg2", [.. scroll5.CurveBg1], scroll5.StartSpeed, scroll5.Bg2SpeedAfterTrigger),   // both channels read $7E:F000 (BG1's curve)
            ],
            scroll5.TriggerDistance,
            scroll5.Ramps.Select(r => new SpeedRampEntry(r.Target, r.Step)).ToList(),
            [.. scroll5.Backdrop], [.. scroll5.Haze],
            2 * Stage1Setup.BrightnessSetting + scroll5.BrightnessBase, scroll5.FadeStepsPerLevel,
            Bg2HiddenFirstLine: 33, Bg2HiddenLastLine: 32, Bg1GroundHScrollLine: 37, BackdropMaths: false, HazeSubtracts: true,   // stage 5: BG2 is never hidden (the range is empty), the haze subtracts ($2131 bit 7; docs/stage5-findings.md section 15)
            Lava: new LavaFile([.. lava5.Pulse], [.. lava5.Forward], [.. lava5.Reverse], 48, Stage5LavaStartPhase, Stage5PulseClock, Stage5LavaClock)));
        w.WriteJson("stages/stage5/stage.json", new StageFile("stage5", "palettes/stage5.json", "script.json", chr5, layers5, "scroll.json", "ground.json", tileLoads5,
            Stage5Setup.StageIndex, StageFile.Top, "sprites.json"));

        // M5 step 12ag: stage 6 (side view; docs/stage6-findings.md section 8). The space part's layers, the script, the ground table and BG3;
        // the base part's 32 x 64 maps, the scroll and the enemy tables follow in steps 12ah-12ak.
        var memory6 = Stage6Setup.LoadMemory(rom);
        var palette6 = Stage6Setup.Palette(rom);
        int[] argb6 = Enumerable.Range(0, 256).Select(c =>
        {
            var (r, g, b) = Bgr555.ToRgb(Palettes.Colour(palette6, c));
            return unchecked((int)0xFF000000) | r << 16 | g << 8 | b;
        }).ToArray();
        w.WriteJson("palettes/stage6.json", new PaletteFile("stage6",
            Enumerable.Range(0, 256).Select(c => Bgr555.ToHex(Palettes.Colour(palette6, c))).ToList(),
            Enumerable.Range(0, 256).Select(c => Palettes.Colour(palette6, c)).ToList(),
            [.. Stage6Setup.RunTimeColours],
            "Request 0 (whole palette $04:BA2B), then the stage 6 list ($01:8E3F entry 5). Verified: equal to the capture's palette at 100,019 except the " +
            "runTimeColours, which the game rewrites while playing (writers not read yet; 142 is the ship's pulse)."));
        var chr6 = new SortedDictionary<string, ChrSheetInfo>(StringComparer.Ordinal);
        StageSheet(chr6, "stage6-bg", "stage6-bg", memory6.Vram, 2 * Stage6Setup.BgTileWord, Stage6Setup.LoadedBgTiles * 32, 4,
            "VRAM word $2000 (BG1/BG2 tile 0): $18:92DB, $18:A903, $18:C04C via $7F:8000, uploaded by the stage 6 loader $00:F6C7; tiles 0-634 " +
            "(635-767 of the 768 uploaded hold older $7F contents in the original; blank here, replaced by the script's tile loads)");
        chr6["hud"] = chr["hud"];
        var font6 = Lz.Decompress(rom, Stage6Setup.FontBlock >> 16, Stage6Setup.FontBlock & 0xFFFF).Data.ToArray();
        var overlay6 = Stage6Setup.Bg3Tiles(rom);
        Array.Copy(overlay6, 0, font6, Stage6Setup.Bg3FirstTile * Tiles.Bytes2bpp, overlay6.Length);
        StageSheet(chr6, "stage6-bg3", "stage6-bg3", font6, 0, 256 * Tiles.Bytes2bpp, 2,
            "BG3 tiles 0-255 (VRAM word $5000): the HUD font block $06:8000 with tiles 224-255 replaced by $19:F635 (setup $00:E121). Verified (dumps).");
        var fixed6 = Lz.Decompress(rom, Stage6Setup.FixedPageBlock >> 16, Stage6Setup.FixedPageBlock & 0xFFFF).Data;
        StageSheet(chr6, "obj-fixed", "stage6-obj-fixed", fixed6, 0, 0x2000, 4, "VRAM word $7000 (sprite tiles 256-511): $18:CDDE ($00:E0FD)");
        foreach (var key in new[] { $"obj-stream-{Stage6Setup.ShipTilesBlock:X6}", $"obj-stream-{Stage6Setup.SparksBlock:X6}", $"obj-stream-{SpritePage.ExplosionTilesBlock:X6}", "enemy-cycle" })
            chr6[key] = chr2[key];
        foreach (var weapon in weapons2) chr6[weapon.Sheet] = chr2[weapon.Sheet];
        chr6[spriteSheet4] = chr4[spriteSheet4];   // what stage 5 left in video memory (M5 step 12an): stage 4's tiles 136-143, 152-159 and $15:C056's 160-191
        chr6[spriteSheet5] = chr5[spriteSheet5];
        var (s6bg1, s6bg2) = StageMaps.Stage6(memory6.Wram7E);
        var layers6 = new List<StageLayerInfo>
        {
            WriteLayer(w, "stage6", s6bg1, argb6, memory6.Vram, 2 * Stage6Setup.BgTileWord, "stage6-bg", 0, StageLayerInfo.Right,
                "Side view, the space part: 16 screen rows (the 64 x 64 tilemap at word 0), columns from the stage start ($7E:8000, 12 pages of 8 columns x 16 rows, " +
                "column fetch $00:F893; metatiles $7E:B000). Verified against the tilemaps of the dumps at 100,018 and 100,200; the base part's 32 x 64 maps are step 12ah's."),
            WriteLayer(w, "stage6", s6bg2, argb6, memory6.Vram, 2 * Stage6Setup.BgTileWord, "stage6-bg", 0, StageLayerInfo.Right,
                "Side view, the space part: 16 screen rows (the 64 x 64 tilemap at word $1000), columns from $7E:8F80 (the second copy of BG1's block, " +
                "$160 bytes of it zeroed by the loader), the same metatiles. A few entries of columns 10-13 differ in the dumps (Hypothesis: animated)."),
        };
        // the base part (the interior from position 3,840; docs/stage6-findings.md section 9): its own tiles, metatiles and maps
        var memory6b = Stage6Setup.LoadBaseMemory(rom);
        StageSheet(chr6, "stage6-base-bg", "stage6-base-bg", memory6b.Vram, 2 * Stage6Setup.BaseTileWord, 1024 * 32, 4,
            "VRAM word $1000 (BG1/BG2 tile 0) in the base part: the script's tile loads $34, $35, $36, $37 at positions 3,520-3,712 ($17:8000, $17:9BB6, $18:8000, " +
            "$17:D6E9); later loads replace parts (stage.json tileLoads). Verified: equal to the dumps 106,200-112,200.");
        var (b6bg1, b6bg2) = StageMaps.Stage6Base(memory6b.Wram7E);
        layers6.Add(WriteLayer(w, "stage6", b6bg1, argb6, memory6b.Vram, 2 * Stage6Setup.BaseTileWord, "stage6-base-bg", 0, StageLayerInfo.Right,
            "Side view, the base part: 8 screen rows (the 64 x 32 tilemap at word 0), stage 2's format (pages of 8 columns x 8 rows, $00:C3E5); column 0 = stage column 120 " +
            "(position 3,840), 27 pages from $7E:8780 (script load $39), metatiles $7E:B000 (loads $33, $5E, $64). Verified against the dumps 106,200-112,200."));
        layers6.Add(WriteLayer(w, "stage6", b6bg2, argb6, memory6b.Vram, 2 * Stage6Setup.BaseTileWord, "stage6-base-bg", 0, StageLayerInfo.Right,
            "Side view, the base part: 8 screen rows (the 64 x 32 tilemap at word $0800); column 0 = stage column 120, 3 pages from $7E:9500 (script load $41; " +
            "$082C = $0D80), the same metatiles. Verified against the dumps 109,800 and 112,200."));
        var records6 = StageScript.Read(rom, Stage6Setup.StageIndex);
        w.WriteJson("stages/stage6/script.json", new ScriptFile(
            "Records from $1C:" + StageScript.Start(rom, Stage6Setup.StageIndex).ToString("X4") + " up to the guard record at position 16,383 (the last real record at position 10,656; " +
            "positions need not be in order: a passed position fires at once). Fires when the stage position reaches `position` (not negated on side-view stages, $5C = 0); " +
            "skipped when the whole trigger word >= $7E:0378.",
            records6.Select(r => new ScriptEntry($"$1C:{r.Address:X4}", r.Position, r.LevelFlags, r.IsCommand ? "command" : "object",
                r.IsCommand ? r.Command : r.Type, r.IsCommand ? r.CommandArgument : r.Argument, System.Convert.ToHexString(r.Bytes))).ToList()));
        var tileLoads6 = TileLoadsOf(records6, chr6, Stage6Setup.BaseTileWord, 0x5000, "stage6", extra: [0x4B]);   // the loads are the base part's: BG tile numbers count from VRAM word $1000; $4B is the final boss's (state 2, M5 step 12am)
        AddVideoCopies(records6, chr6, tileLoads6, Stage6Setup.BaseTileWord, "copy6");   // M5 step 12an: the flyers $B9 and the base's turrets draw what these send
        w.WriteJson("stages/stage6/ground.json", new GroundFile(
            "Ground table $7E:FC00-$FFFF as stage 6's setup ($00:E0C1) leaves it: quarters from $18:F8DB, $18:F90C, $19:F617 and $06:96E8 (ROM read; not checked " +
            "against a capture: Hypothesis). loads: script sub-command $0A ($02:C048, table $04:AD59). Meaning as stage 1's.",
            [.. Stage6Setup.Ground(memory6).Select(b => (int)b)], GroundLoadsOf(records6)));
        w.WriteJson("stages/stage6/bg3.json", new Bg3File(
            "BG3 (32 x 64 map at VRAM word $5800, tiles at word $5000): rows 0-2 the HUD (hud.json), rows 4-35 the stage's own map ($19:F6B0, setup $00:E145), " +
            "the stars (Hypothesis: seen as the starfield). Verified: the loaded map and tiles equal the dumps at 100,018, 100,200 and 105,000.",
            "stage6-bg3", 0, Stage6Setup.Bg3MapFirstRow, 32, Stage6Setup.Bg3MapRows, [.. Stage6Setup.Bg3Map(rom).Select(e => (int)e)], MapRows: 64));
        w.WriteJson("stages/stage6/sprites.json", new SpritesFile(
            "Sprite tiles 0-255 on stage 6 (docs/stage6-findings.md section 8). shipFrames and weapons as stage 2 (the same $00:DD13 and side-view " +
            "weapon table). stageUploads: stage 2's (sparks) and the explosion tiles; then what stage 5 left in video memory: stage 4's tiles 136-143 and 152-159 and $15:C056's 160-191 (Verified: the dumps at 100,018-103,800 hold stage 5's 97,200 tiles 136-191; M5 step 12an); stage 6's setup uploads no other sprite tiles, the script's loads and copies (sub-command 7) replace them from position 3,168.",
            ShipGraphics.FrameOffsets(rom).Select((o, i) => o >= ShipGraphics.ExplosionAddress
                ? new ShipFrameEntry(i, $"obj-stream-{Stage6Setup.SparksBlock:X6}", (o - ShipGraphics.ExplosionAddress) / 32)
                : new ShipFrameEntry(i, $"obj-stream-{Stage6Setup.ShipTilesBlock:X6}", o / 32)).ToList(),
            [.. SpritePage.Stage1Uploads.Select(u => new SpriteUpload(u.Tile, u.Count, $"obj-stream-{Stage6Setup.SparksBlock:X6}", u.Offset / 32)),
                new SpriteUpload(136, 8, spriteSheet4, 0), new SpriteUpload(152, 8, spriteSheet4, 0x200 / 32),
                .. Stage5Setup.SpriteUploads.Select(u => new SpriteUpload(u.Tile, u.Count, spriteSheet5, u.Offset / 32)),
                new SpriteUpload(SpritePage.ExplosionTilesFirst, SpritePage.ExplosionTilesCount, $"obj-stream-{SpritePage.ExplosionTilesBlock:X6}", 0)],
            weapons2,
            new EnemyCycle("enemy-cycle", EnemyGraphics.CycleFrames, EnemyGraphics.TilesPerFrame, EnemyGraphics.FirstTile,
                EnemyGraphics.FirstTileCount, EnemyGraphics.SecondTile)));
        var scroll6 = StageScrollData.Stage6(rom);
        w.WriteJson("stages/stage6/scroll.json", new SideScrollFile(
            "From the ROM (docs/stage6-findings.md section 9): stage 2's trigger $00:F9D9 (BG2's position >= triggerDistance, then the speeds of $01:8E7B entry 5) and fly-in, " +
            "and the operands of the two-part routine $00:EAE2 (phases: the base part from position 3,840, its triggers and the commands $1E/$1F). Brightness as stage 1's. " +
            "Stage 6's stars are BG3's map (bg3.json); gradient, band and camera are not read yet (step 12ah2 notes): starLines 1 and the gradient of zeros are unused.",
            [new SideScrollLayer("bg1", scroll6.Scroll.StartSpeed, scroll6.Scroll.Bg1SpeedAfterTrigger), new SideScrollLayer("bg2", scroll6.Scroll.StartSpeed, scroll6.Scroll.Bg2SpeedAfterTrigger)],
            scroll6.Scroll.TriggerDistance,
            scroll6.Scroll.Ramps.Select(r => new SpeedRampEntry(r.Target, r.Step)).ToList(),
            2 * Stage1Setup.BrightnessSetting + scroll6.Scroll.BrightnessBase, scroll6.Scroll.FadeStepsPerLevel,
            MapXOffset: 128, StarLines: 1, StarsFirstLine: 24, [.. scroll6.Scroll.Gradient], "bg2", BandFirstLine: 24,
            FetchShift: 1,   // $00:F893 (the space part; the base part's $00:F838 shifts by 2: StageScroll)
            Phases: new Stage6PhaseData(scroll6.BaseStart, scroll6.BaseBg1Speed, scroll6.BaseBg2Speed, scroll6.BaseTrigger, scroll6.BaseBg2SpeedAfter,
                scroll6.MainOffSpeed, scroll6.MainOnSpeed, scroll6.Bg2StopPosition, scroll6.Bg2Creep)));
        w.WriteJson("stages/stage6/stage.json", new StageFile("stage6", "palettes/stage6.json", "script.json", chr6, layers6, "scroll.json", "ground.json", tileLoads6,
            Stage6Setup.StageIndex, StageFile.Side, "sprites.json", "bg3.json"));

        // sprite definitions and frames: the ones seen in stage 1 (M1) and the ship's weapons and sparks (M3)
        var defs = new List<SpriteDefinitionEntry>();
        var shipFrameOf = new Dictionary<int, int> { [0x8785] = 6 };   // the ship level; explosion definitions at their frames
        foreach (var (frameNumber, def) in new[] { (0x15, 0x896D), (0x15, 0x8969), (0x15, 0x8965), (0x15, 0x8961), (0x14, 0x895D),
                     (0x14, 0x8959), (0x13, 0x8955), (0x13, 0x8951), (0x12, 0x894D), (0x12, 0x8949) })
            shipFrameOf[def] = frameNumber;
        var player = Stage1Setup.PlayerObjectDefinitions.GroupBy(d => d.Address).ToDictionary(g => g.Key, g => g.First());
        var side = Stage2Setup.SideViewDefinitions.ToDictionary(d => d.Address);   // M5 step 4: drawn with stage 2's page
        foreach (var (address, entry) in side) player[address] = entry;
        foreach (int address in Stage1Setup.SpriteDefinitionsSeen.Concat(Stage1Setup.EnemyDefinitions).Concat(Stage1Setup.EnemySmallDefinitions)
                     .Concat(Stage2Setup.EnemyDefinitions).Concat(Stage3Setup.EnemyDefinitions).Concat(Stage4Setup.EnemyDefinitions).Concat(Stage5Setup.EnemyDefinitions).Concat(Stage6Setup.EnemyDefinitions).Concat(player.Keys).Distinct().Order())
        {
            var d = Metasprites.Read(rom, address);
            var pieces = d.Pieces.Select(p => new PieceEntry(p.Dx, p.Dy, p.Tile, p.Palette, p.Priority, p.FlipX, p.FlipY)).ToList();
            var (size, use, weapon) = player.TryGetValue(address, out var p) ? (p.Size, p.Use, p.Weapon)
                : (Stage1Setup.EnemySmallDefinitions.Contains(address) ? 8 : 16, (string?)null, 0);
            var weaponLoadout = Stage1Setup.LoadoutFor(weapon);
            int tileOffset = weapon == 0 ? 0 : 32 * (Array.IndexOf(weaponLoadout, weapon) + 1);
            FrameImage? frame;
            if (Stage4Setup.EnemyDefinitions.Contains(address) && !side.ContainsKey(address))
                frame = null;   // stage 4's sprite tiles change with the loads: no single picture
            else if (Stage6Setup.EnemyDefinitions.Contains(address) && !side.ContainsKey(address) && !Stage2Setup.EnemyDefinitions.Contains(address) && !Stage5Setup.EnemyDefinitions.Contains(address) && !Stage3Setup.EnemyDefinitions.Contains(address) && !Stage1Setup.SpriteDefinitionsSeen.Contains(address) && !Stage1Setup.EnemyDefinitions.Contains(address))
                frame = null;   // stage 6's pictures come with the renderer step (12am)
            else if (Stage5Setup.EnemyDefinitions.Contains(address) && !side.ContainsKey(address) && !Stage2Setup.EnemyDefinitions.Contains(address) && !Stage3Setup.EnemyDefinitions.Contains(address) && !Stage1Setup.SpriteDefinitionsSeen.Contains(address) && !Stage1Setup.EnemyDefinitions.Contains(address))
                frame = null;   // stage 5's sprite tiles change with the loads: no single picture
            else if (Stage3Setup.EnemyDefinitions.Contains(address) && !side.ContainsKey(address) && !Stage2Setup.EnemyDefinitions.Contains(address) && !Stage1Setup.SpriteDefinitionsSeen.Contains(address) && !Stage1Setup.EnemyDefinitions.Contains(address))
                frame = null;   // stage 3's sprite tiles change with the loads: no single picture
            else if (side.ContainsKey(address) || Stage2Setup.EnemyDefinitions.Contains(address))
                frame = WriteFrame(w, d, memory2.Vram, SpritePage.Stage2(rom, weaponLoadout, 6), argb, size, tileOffset);
            else if (d.UsesOnlyFixedPage && size == 16) frame = WriteFrame(w, d, memory.Vram, null, argb, 16, 0);
            else
            {
                var page0 = SpritePage.Stage1(rom, weaponLoadout, shipFrameOf.GetValueOrDefault(address, 6));
                frame = WriteFrame(w, d, memory.Vram, page0, argb, size, tileOffset);
            }
            defs.Add(new SpriteDefinitionEntry($"$01:{address:X4}", d.Flag, pieces, frame, size, use));
        }
        foreach (int address in Stage1Setup.EnemyPieces.Concat(Stage2Setup.EnemyPieces).Concat(Stage3Setup.EnemyPieces).Concat(Stage4Setup.EnemyPieces))
        {
            var d = Metasprites.ReadBarePiece(rom, address);
            if (defs.Any(e => e.Address == $"$01:{address:X4}")) throw new InvalidOperationException($"piece $01:{address:X4} is also a definition");
            var pieces = d.Pieces.Select(p => new PieceEntry(p.Dx, p.Dy, p.Tile, p.Palette, p.Priority, p.FlipX, p.FlipY)).ToList();
            bool stage2 = Stage2Setup.EnemyPieces.Contains(address) || Stage4Setup.EnemyPieces.Contains(address);
            var frame = stage2 ? WriteFrame(w, d, memory2.Vram, SpritePage.Stage2(rom, Stage1Setup.CaptureLoadout, 6), argb, 8, 0)
                : WriteFrame(w, d, memory.Vram, SpritePage.Stage1(rom, Stage1Setup.CaptureLoadout, 6), argb, 8, 0);
            defs.Add(new SpriteDefinitionEntry($"$01:{address:X4}", d.Flag, pieces, frame, 8,
                stage2 ? "bare piece read directly by $02:B276 (no header; stage 2)" : "bare piece read directly by $02:B569 (no header)"));
        }
        // M6 step 6: the wind laser's bare pieces in bank $13 (pictured with the side view's page, the weapon in slot 0)
        foreach (var (address, size) in WindLaser.Pieces(rom))
        {
            var d = new SpriteDefinition(WindLaser.Bank << 16 | address, address, -1, [new SpritePiece((sbyte)rom.Byte(WindLaser.Bank, address),
                (sbyte)rom.Byte(WindLaser.Bank, address + 1), rom.Byte(WindLaser.Bank, address + 2), rom.Byte(WindLaser.Bank, address + 3))]);
            var pieces = d.Pieces.Select(p => new PieceEntry(p.Dx, p.Dy, p.Tile, p.Palette, p.Priority, p.FlipX, p.FlipY)).ToList();
            var frame = WriteFrame(w, d, memory2.Vram, SpritePage.Stage2(rom, Stage1Setup.LoadoutFor(5), 6), argb, size, 32);
            defs.Add(new SpriteDefinitionEntry($"${WindLaser.Bank:X2}:{address:X4}", d.Flag, pieces, frame, size,
                "wind laser beam piece read directly by $02:B232 (8x8) or $02:B08B (16x16) from its path ($02:A692)"));
        }
        w.WriteJson("frames.json", new FramesFile(
            "Sprite definitions drawn in stage 1 (headless captures objs-20261011, ship-20261012) and stage 2 (its capture, M5 step 9d). Piece top left at object point + " +
            "(dx, dy); 16x16 pieces, or 8x8 where pieceSize is 8 (the small-sprite routines). Tiles 0-255 are page 0 (sprites.json; enemy frames drawn with the animated tiles at cycle frame 0), " +
            "256-511 the fixed page (chr obj-fixed). Frame images: ship definitions at a typical frame, weapon definitions with the " +
            "capture's loadout (2, 3, 7) and their weapon's tile offset; for viewing only.", defs));

        // sprite page 0 for the ship and its weapons (M3)
        var offsets = ShipGraphics.FrameOffsets(rom);
        w.WriteJson("sprites.json", new SpritesFile(
            "Sprite tiles 0-255 (VRAM $C000-$DFFF) in stage 1 (docs/ship-findings.md section 7). shipFrames: the per-frame interrupt " +
            "($02:8001) streams frame number $60 on even steps: tiles 0-7 from sheet tiles firstTile.., 16-23 from firstTile+16..; frame " +
            "1 (each spawn) fills 8-15 and 24-31 the same way; frame 0 streams nothing. stageUploads: loaded once ($00:DD61-$DD8B; the explosions' tiles 226-255 by $00:DBA5). " +
            "weapons: 32 tiles at page tile 32 x (slot + 1) for the slot chosen on the weapon screen ($00:DCB1); that tile is also the " +
            "weapon's tile offset added by the routines that draw its shots. enemyCycle: the enemies' animated tiles 192-225 and 240-241 by the cycle $62 (on odd steps, $02:8085).",
            offsets.Select((o, i) => o >= ShipGraphics.ExplosionAddress
                ? new ShipFrameEntry(i, "obj-stream-0CEC88", (o - ShipGraphics.ExplosionAddress) / 32)
                : new ShipFrameEntry(i, "obj-stream-0AECBB", o / 32)).ToList(),
            [.. SpritePage.Stage1Uploads.Select(u => new SpriteUpload(u.Tile, u.Count, "obj-stream-0CEC88", u.Offset / 32)),
                new SpriteUpload(SpritePage.ExplosionTilesFirst, SpritePage.ExplosionTilesCount, "obj-stream-0A8C6A", 0)],
            weapons,
            new EnemyCycle("enemy-cycle", EnemyGraphics.CycleFrames, EnemyGraphics.TilesPerFrame, EnemyGraphics.FirstTile,
                EnemyGraphics.FirstTileCount, EnemyGraphics.SecondTile)));

        WriteMenuScreens(rom, w);   // M6 step 2
        WriteIntro(rom, w);         // M6 step 7
        WriteEnding(rom, w);        // M6 step 8
        WriteSound(rom, w, bootRom ?? BootRomFile.Load(romPath: null));         // M7 step 1
        return w.Finish(Generator, rom.Sha1);
    }

    /// <summary>The enemies.json tables: the ROM tables of the ported enemy code, plus the palette loads of stage 1 (M4 step
    /// 10b, enemy-findings.md section 12) as items (<see cref="Palettes.Encode"/>): every list script sub-command 5 reads,
    /// the copy of sub-command $26 and type $87's init, and the colours as the stage starts (entries 176-255 before the
    /// script's list $15, which the pack's palette already holds, and the HUD colours 29-31).</summary>
    private static Dictionary<string, EnemyTableEntry> EnemyTableEntries(SnesRom rom, IReadOnlyList<ScriptRecord> records)
    {
        var tables = EnemyDataTables.Stage1.ToDictionary(t => t.Name, t => new EnemyTableEntry($"${t.Address >> 16:X2}:{t.Address & 0xFFFF:X4}", t.Use,
            [.. EnemyDataTables.Read(rom, t)]));
        foreach (int list in records.Where(r => r.IsCommand && r.Command == 5).Select(r => r.CommandArgument).Distinct().Order())
        {
            int address = Palettes.RequestList(rom, list);
            tables[$"paletteList{list:X2}"] = new EnemyTableEntry($"$01:{address:X4}",
                $"script sub-command 5 argument ${list:X2} ($02:BF4D, list $01:E9CE + 2 x argument, copied by $00:8A2A): items as (buffer byte offset, byte count, bytes)",
                Palettes.Encode(Palettes.ReadList(rom, address)));
        }
        tables["paletteListF1A0"] = new EnemyTableEntry("$01:F1A0",
            "stage 2 boss $71: the hit flash on odd values ($03:F082, copied by $00:8A2A): items as (buffer byte offset, byte count, bytes)",
            Palettes.Encode(Palettes.ReadList(rom, 0xF1A0)));
        tables["paletteListEACE"] = new EnemyTableEntry("$01:EACE",
            "stage 6 final boss $BA: the third form's colours as the core's burst ends ($04:8559, copied by $00:8A2A): items as (buffer byte offset, byte count, bytes)",
            Palettes.Encode(Palettes.ReadList(rom, 0xEACE)));
        tables["paletteCopy87"] = new EnemyTableEntry("$04:EAF7",
            "script sub-command $26 ($02:C219) and type $87's init ($03:B721): MVN of $21 bytes to $7E:2360 (entries 176-191 and the low byte of 192), as one item",
            Palettes.Encode([new Palettes.Item(0xEAF7, 0x2360, Enumerable.Range(0, 0x21).Select(i => rom.Byte(0x04, 0xEAF7 + i)).ToArray())]));
        // M5 step 12y: stage 5's script sub-commands $23, $24 and $25 ($02:C85C, $C86E, $C880): MVN of $20 bytes from bank $04 into the palette buffer
        foreach (var (name, command, source, target) in new[] { ("paletteCopy23", 0x23, 0xE68D, 0x2360), ("paletteCopy24", 0x24, 0xE6CD, 0x23A0), ("paletteCopy25", 0x25, 0xFEBB, 0x23C0) })
            tables[name] = new EnemyTableEntry($"$04:{source:X4}",
                $"stage 5 script sub-command ${command:X2}: MVN of $20 bytes to $7E:{target:X4} (entries {(target - 0x2200) / 2}-{(target - 0x2200) / 2 + 15}), as one item",
                Palettes.Encode([new Palettes.Item(source, target, Enumerable.Range(0, 0x20).Select(i => rom.Byte(0x04, source + i)).ToArray())]));
        var start = Stage1Setup.Palette(rom, withScript: false);
        tables["paletteStageStart"] = new EnemyTableEntry("$04:BA2B",
            "as the stage starts: entries 176-255 (request 0 and the stage list, before the script's list $15 at its first records; the pack's palette holds $15) and the HUD colours 29-31 ($04:C25F, inside item $04:C223; their writer is not known, enemy-findings.md section 12), as items",
            Palettes.Encode([new Palettes.Item(0, 0x2360, start[0x160..0x200]),
                new Palettes.Item(0xC25F, 0x223A, Enumerable.Range(0, 6).Select(i => rom.Byte(0x04, 0xC25F + i)).ToArray())]));
        // M5 step 12i: stage 3 boss $41's BG1 picture: what $04:B899 writes for each of its lists (VRAM word, entry pairs). The metatiles are
        // the block sub-command 6 argument $4C puts at $7E:C200 with the four priority bits the init ($03:A394) sets
        var meta = Stage3Setup.LoadMemory(rom).Wram7E;
        var block = TileLoads.Read(rom, 0x4C);
        var blockData = Lz.Decompress(rom, block.Source >> 16, block.Source & 0xFFFF).Data;
        Array.Copy(blockData, 0, meta, block.Buffer & 0xFFFF, blockData.Length);
        foreach (int at in new[] { 0xC2E8, 0xC2F0, 0xC88E, 0xC896 }) meta[at + 1] |= 0x20;
        foreach (int list in new[] { 0xED9D, 0xED8F, 0xED81, 0xED73, 0xED65, 0xEDAB, 0xEDFB, 0xEDED, 0xEDDF, 0xEDD1, 0xEDC3, 0xEE09 })
        {
            int table = rom.Word(0x01, list), word = rom.Word(0x01, list + 2), columns = rom.Byte(0x01, list + 4), rows = rom.Byte(0x01, list + 5);
            if ((columns & 0x80) != 0) throw new InvalidDataException($"list {list:X4}: the low-byte form is not expected");
            var writes = new List<int>();
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < columns; c++)
                {
                    int metatile = table + 32 * rom.Byte(0x01, list + 6 + r * columns + c);
                    for (int y = 0; y < 4; y++)
                        for (int x = 0; x < 4; x++)
                        {
                            writes.Add(word + 0x80 * r + 0x20 * y + 4 * c + x);
                            writes.Add(meta[metatile + 8 * y + 2 * x] | meta[metatile + 8 * y + 2 * x + 1] << 8);
                        }
                }
            tables[$"picture{list:X4}"] = new EnemyTableEntry($"$01:{list:X4}", "stage 3 boss $41: what $04:B899 writes into BG1's tilemap for this list: VRAM word, entry pairs", writes);
        }
        // M5 step 12ac2: stage 5's boss body, its BG1 blocks ($05:C0AC and $05:C218; docs/stage5-findings.md section 16): the poses
        // of the tables $01:F81D (14 rows of three words, sources in work RAM bank $7E, the loader's block at $DB00-$E1BF) and $01:F88D
        // (7 rows, sources in bank $7F: the boss's tile block the script's loads leave at $F080-$F3FF), as VRAM word, entry pairs
        {
            var ram7E = Stage5Setup.LoadMemory(rom).Wram7E;
            var ram7F = new byte[0x10000];
            foreach (var record in StageScript.Read(rom, Stage5Setup.StageIndex).Where(r => r.IsCommand && r.Command is TileLoads.Command or 6 or 7).OrderBy(r => r.Position))
            {
                var entry = TileLoads.Read(rom, record.CommandArgument);
                if (entry.Source == 0 || entry.Buffer >> 16 != 0x7F) continue;
                var data = Lz.Decompress(rom, entry.Source >> 16, entry.Source & 0xFFFF).Data;
                Array.Copy(data, 0, ram7F, entry.Buffer & 0xFFFF, Math.Min(data.Length, 0x10000 - (entry.Buffer & 0xFFFF)));
            }
            int Entry(byte[] ram, int at) => ram[at] | ram[at + 1] << 8;
            // one DMA of a row: words from two source rows ($20 bytes apart), a copier's count each
            void Row(List<int> writes, byte[] ram, int source, int word, int first, int second)
            {
                for (int i = 0; i < first; i++) { writes.Add(word + i); writes.Add(Entry(ram, source + 2 * i)); }
                for (int i = 0; i < second; i++) { writes.Add(word + first + i); writes.Add(Entry(ram, source + 0x20 + 2 * i)); }
            }
            for (int row = 0; row < 14; row++)
            {
                var writes = new List<int>();
                for (int g = 0; g < 3; g++)
                {
                    int source = rom.Word(0x01, 0xF81D + 8 * row + 2 * g);
                    for (int k = 0; k < 4; k++)
                    {
                        bool short7 = g == 2 && k >= 2;   // $05:C16D and $C1C1 copy 4 + 3 words
                        Row(writes, ram7E, source + 8 * k, 0x2C + 0x80 * g + 0x20 * k, 4, short7 ? 3 : 4);
                    }
                }
                tables[$"boss5PoseA{row}"] = new EnemyTableEntry("$01:F81D", "stage 5 boss $5B: what $05:C0AC writes into BG1's tilemap for table row " + row + ": VRAM word, entry pairs", writes);
            }
            for (int row = 0; row < 7; row++)
            {
                var writes = new List<int>();
                int s0 = rom.Word(0x01, 0xF88D + 8 * row), s1 = rom.Word(0x01, 0xF88D + 8 * row + 2), s2 = rom.Word(0x01, 0xF88D + 8 * row + 4);
                // $05:C310 copies two words from the second source row; $C2B6 eight
                for (int i = 0; i < 2; i++) { writes.Add(0x173 + i); writes.Add(Entry(ram7F, s0 + 8 + 0x20 + 2 * i)); }
                for (int i = 0; i < 2; i++) { writes.Add(0x193 + i); writes.Add(Entry(ram7F, s0 + 0x10 + 0x20 + 2 * i)); }
                Row(writes, ram7F, s0 + 0x18, 0x1AF, 4, 4);
                for (int k = 0; k < 4; k++) Row(writes, ram7F, s1 + 8 * k, 0x1CF + 0x20 * k, 4, 4);
                for (int k = 0; k < 4; k++) Row(writes, ram7F, s2 + 8 * k, 0x24F + 0x20 * k, 4, 4);
                tables[$"boss5PoseB{row}"] = new EnemyTableEntry("$01:F88D", "stage 5 boss $5B: what $05:C218 writes into BG1's tilemap for table row " + row + ": VRAM word, entry pairs", writes);
            }
        }
        return tables;
    }

    private static PngImage TileSheet(byte[] data, int start, int count, int bpp)
    {
        int rows = (count + 15) / 16, width = 128, height = rows * 8;
        var pixels = new byte[width * height];
        for (int t = 0; t < count; t++)
        {
            var tile = bpp switch { 8 => Tiles.DecodeMode7(data, start + t * 64), 4 => Tiles.Decode4bpp(data, start + t * 32), _ => Tiles.Decode2bpp(data, start + t * 16) };
            for (int i = 0; i < 64; i++) pixels[((t / 16) * 8 + i / 8) * width + (t % 16) * 8 + i % 8] = tile[i];
        }
        return PngImage.CreateIndexed(width, height, pixels, bpp == 8 ? GreyPreview256 : GreyPreview);
    }

    private static StageLayerInfo WriteLayer(PackWriter w, string stage, StageLayer layer, int[] argb, byte[] vram, int bgByte, string chrKey,
        int firstRowRead, string direction, string note)
    {
        var used = layer.Rows.SelectMany(r => r).Select(c => c.Metatile).Distinct().Order().ToList();
        w.WriteJson($"stages/{stage}/{layer.Name}-metatiles.json", new MetatileFile(layer.TableStart,
            used.Select(n => new MetatileEntry(n, layer.RawMetatile(n).Select(e => (int)e.Value).ToArray())).ToList()));

        // tileset: every number 0..max, 16 per row, drawn with the stage palette (colour 0 transparent)
        int count = used.Max() + 1, columns = 16, rows = (count + columns - 1) / columns;
        var image = new int[columns * 32 * rows * 32];
        for (int n = 0; n < count; n++)
        {
            var entries = layer.RawMetatile(n);
            for (int i = 0; i < 16; i++)
                DrawTile(image, columns * 32, (n % columns) * 32 + (i % 4) * 8, (n / columns) * 32 + (i / 4) * 8, entries[i], vram, bgByte, argb);
        }
        w.WritePng($"stages/{stage}/{layer.Name}-metatiles.png", PngImage.CreateArgb(columns * 32, rows * 32, image));

        var data = new List<long>();
        foreach (var row in layer.Rows)
            foreach (var cell in row)
                data.Add((long)(cell.Metatile + 1) + (cell.MirrorX ? StageGrid.FlipHorizontal : 0L) + (cell.FlipY ? StageGrid.FlipVertical : 0L));
        var map = new TiledMap("map", "1.10", "orthogonal", "right-down", layer.WidthInMetatiles, layer.RowCount, 32, 32, false, 2, 1,
            [new TiledLayer(1, layer.Name, "tilelayer", layer.WidthInMetatiles, layer.RowCount, 0, 0, 1, true, data)],
            [new TiledTileset(1, $"{layer.Name}-metatiles", $"{layer.Name}-metatiles.png", columns * 32, rows * 32, 32, 32, count, columns, 0, 0)]);
        w.WriteJson($"stages/{stage}/{layer.Name}.tmj", map);
        return new StageLayerInfo(layer.Name, $"{layer.Name}.tmj", $"{layer.Name}-metatiles.json", chrKey,
            layer.WidthInMetatiles, layer.RowCount, firstRowRead, note, direction);
    }

    /// <summary>One 8x8 BG tile (4 bpp, BG tile 0 at VRAM byte <paramref name="bgByte"/>) into an ARGB image.</summary>
    private static void DrawTile(int[] image, int stride, int x0, int y0, TileEntry e, byte[] vram, int bgByte, int[] argb)
    {
        var px = Tiles.Decode4bpp(vram, (bgByte + e.Tile * 32) & 0xFFFF);
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                int v = px[(e.FlipY ? 7 - y : y) * 8 + (e.FlipX ? 7 - x : x)];
                image[(y0 + y) * stride + x0 + x] = v == 0 ? 0 : argb[e.Palette * 16 + v];
            }
    }

    /// <summary>
    /// A sprite frame for viewing: pieces drawn last to first (the first piece is on top, as in OAM order). Pieces are
    /// <paramref name="size"/> pixels (16: tiles n, n+1, n+16, n+17 with the row wrapping within 16; 8: one tile); tiles 0-255 come
    /// from <paramref name="page0"/> (sprite page 0 as built for the stage), 256-511 from the fixed page in VRAM;
    /// <paramref name="tileOffset"/> is the weapon tile offset the drawing routine adds.
    /// </summary>
    private static FrameImage WriteFrame(PackWriter w, SpriteDefinition d, byte[] vram, byte[]? page0, int[] argb, int size, int tileOffset)
    {
        int left = d.Pieces.Min(p => (int)p.Dx), top = d.Pieces.Min(p => (int)p.Dy);
        int width = d.Pieces.Max(p => p.Dx + size) - left, height = d.Pieces.Max(p => p.Dy + size) - top;
        var pixels = new byte[width * height];
        foreach (var p in d.Pieces.Reverse())
        {
            int number = (p.Tile + tileOffset) & 0x1FF;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int sx = p.FlipX ? size - 1 - x : x, sy = p.FlipY ? size - 1 - y : y;
                    int tile = (number & 0x1F0) + (((number & 0x0F) + sx / 8) & 0x0F) + (sy / 8) * 16;
                    var (data, start) = tile >= 256 ? (vram, 0xE000 + (tile & 0xFF) * 32) : (page0 ?? vram, page0 != null ? (tile & 0xFF) * 32 : 0xC000 + (tile & 0xFF) * 32);
                    int v = Tiles.Decode4bpp(data, start)[(sy % 8) * 8 + sx % 8];
                    if (v != 0) pixels[(p.Dy - top + y) * width + p.Dx - left + x] = (byte)(128 + p.Palette * 16 + v);
                }
        }
        var palette = (int[])argb.Clone();
        palette[0] = 0;   // transparent
        var file = $"frames/{d.Address:X4}.png";
        w.WritePng(file, PngImage.CreateIndexed(width, height, pixels, palette));
        return new FrameImage(file, width, height, -left, -top);
    }
}
