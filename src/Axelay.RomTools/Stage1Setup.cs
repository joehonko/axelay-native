namespace Axelay.RomTools;

/// <summary>
/// How stage 1's graphics, palette and stage data are set up, as found in M1 (docs/stage-data-findings.md, rom-notes).
/// Every address here was read in the disassembly and checked against the stage 1 snapshot or a headless capture.
/// </summary>
public static class Stage1Setup
{
    /// <summary>Stage 1 entry of the per-stage loader ($00:F38E jumps through $00:F3A0): six data blocks into $7E:7000-$EBBF,
    /// three BG tile blocks into $7F:8000-$DFFF, then 24 KB uploaded to VRAM word $2000. Ends with RTL at $00:F450.</summary>
    public const int LoaderStart = 0x00F3AC, LoaderEnd = 0x00F450;

    /// <summary>Common loads that stage 1 relies on: the sprite tile page $0C:8000 to VRAM word $7000 ($00:DDA5-$DDC7) and the
    /// HUD font $06:8000 to VRAM word $5000 ($00:B730-$B75B).</summary>
    public static readonly (int Start, int End)[] CommonLoads = [(0x00DDA5, 0x00DDC7), (0x00B730, 0x00B75B)];

    /// <summary>Palette requests in effect on stage 1: request 0 (whole palette, item $04:BA2B) before the stage, then the
    /// stage list, then request $15 set by the stage script's first command $1A ($00D2 = $15; the copy of item $04:EA95 to
    /// $7E:2360 was seen on the same frame).</summary>
    public const int RequestBeforeStage = 0x00, RequestFromScript = 0x15;

    /// <summary>Colours the game changes while playing (not from the lists): 1.13-1.15 (HUD) and 8.14 (a ship colour pulsed
    /// every frame by $00:BAF0-$BB19). As palette row.index.</summary>
    public static readonly int[] RunTimeColours = [1 * 16 + 13, 1 * 16 + 14, 1 * 16 + 15, 8 * 16 + 14];

    /// <summary>Sprite definitions (bank $01) drawn in stage 1 in the headless capture objs-20261011 (log-objects.lua: Y at
    /// $02:AFC8). A capture-derived list until the object-type-to-frame tables are read (M4).</summary>
    public static readonly int[] SpriteDefinitionsSeen = [0x8785, 0x8949, 0x894D, 0x8951, 0x8955, 0x8959, 0x895D, 0x8961, 0x8965, 0x8969, 0x896D, 0x8C25, 0x8C29, 0x8C2D, 0x8C31, 0x91C3, 0x91C7, 0x91CB, 0x91E3, 0x91E7, 0x91EB, 0x91F3, 0x91F7, 0x91FB, 0x91FF, 0x9203, 0x920B, 0x920F, 0x9213, 0x921B, 0x921F, 0x92B3, 0x92C3, 0x92FB, 0x92FF, 0x9303, 0x9307, 0x930B, 0x930F, 0x9427, 0x942B];

    /// <summary>Enemy definitions drawn by the ported enemy code (M4; grows with each ported type): the explosions $12/$14 ($8C19-$8C3D
    /// by their timers) and $16 ($8C41).</summary>
    public static readonly int[] EnemyDefinitions =
    [
        .. Enumerable.Range(0, 11).Select(i => 0x8C19 + 4 * i),          // explosions $12/$14/$16
        .. Enumerable.Range(0, 12).Select(i => 0x91E3 + 4 * i),         // type $88: $91E3/$91FB + $01:EEDD by height, or + $10/$14
        0x926B, 0x9283,                                                  // type $A0 (left, right)
        0x9277,                                                          // type $4C
        0x9213, 0x921B, 0x921F, 0x9223, 0x9227, 0x922B, 0x922F, 0x9233, 0x9237, // type $87 (head, segments, bombs)
        0x8C25, 0x8C29, 0x8C2D, 0x8C31,                                 // shadows
        0x9313, 0x9317, 0x931B, 0x931F, 0x9323, 0x9327, 0x932B, 0x932F, // bullet type $1B, pods $65, type $4F ($9313-$9323)
        .. Enumerable.Range(0, 16).Select(i => 0x929B + 4 * i),         // ground bullets $28 by angle
        .. Enumerable.Range(0, 8).Select(i => 0x92DB + 4 * i),          // type $84: 4 frames, walking or blocked
        0x9373, 0x9377,                                                  // type $A2 (its shockwave $A6 draws the shadows $8C29-$8C35)
        0x928B, 0x928F, 0x9293, 0x9297,                                  // type $60: still, or shaking (+ random & $0C)
        0x923F, 0x9243, 0x9247, 0x924B, 0x924F,                          // type $8D: by +12 (0-2), its flame on odd steps
        0x91CF, 0x91D3, 0x91D7, 0x91DB,                                  // type $77: by its 20-step clock
        0x9257, 0x925B, 0x925F, 0x9263,                                  // pool A $26 (type $8D's shot), by the clock
        0x9367, 0x936B, 0x936F,                                          // pool A $2B (type $8C's shot): $936F while its timer runs, then $9367/$936B (type $8E draws $8C29-$8C3D)
        0x92FB, 0x92FF, 0x9303, 0x9307, 0x930B, 0x930F, 0x9313,          // type $64 (two looks)
        0x937B, 0x937F,                                                  // mid-boss $2B: the falling shots before they fall
        0x9383, 0x9387,                                                  // falling shot, pool A $05
        0x938B, 0x938F, 0x9393, 0x9397,                                 // mid-boss debris $47 (+10 = 0)
        .. Enumerable.Range(0, 32).Select(i => 0x93A7 + 4 * i),         // homing missile $4D: by angle (16) x 2 frames
        0x8F13, 0x8F17, 0x8F1B, 0x8F1F,                                  // pool A $10 made by the final boss's parts (its +16, 9c/9d)
        .. Enumerable.Range(0, 8).Select(i => 0x8F33 + 4 * i),          // final boss $3A: the thread above the body ($8F33 + random & $1C)
        0x8F63, 0x8F67, 0x8F6B,                                          // final boss child $89: $8F5F + ($D6 & $0C, 0 as 4)
        0x8F23, 0x8F27, 0x8F2B, 0x8F2F,                                  // final boss $3A legs: the lower two pieces ($01:F067, + 4)
        .. Enumerable.Range(0, 16).Select(i => 0x8F6F + 4 * i),         // final boss $3A legs: the upper piece by its angle ($8F6F + (+14 >> 4) x 4)
        .. Enumerable.Range(0, 32).Select(i => 0x8E93 + 4 * i),         // final boss $3A arm: its chains' pieces by angle ($8E93 + ((angle + 4) & $F8) / 2, $03:DF20)
    ];

    /// <summary>Enemy definitions drawn with 8x8 pieces ($02:B5C7): debris type $3A ($DF3D + 0/4/8).</summary>
    public static readonly int[] EnemySmallDefinitions = [0xDF3D, 0xDF41, 0xDF45];

    /// <summary>Bare pieces (no definition header) the enemy draw routine $02:B569 reads directly: bullet type $02 ($DFD5/$DFD9).</summary>
    public static readonly int[] EnemyPieces = [0xDFD5, 0xDFD9];

    /// <summary>Definitions the ship's weapons and sparks draw (M3, docs/ship-findings.md section 6b), with the piece size of the
    /// routine that draws them (8 for $02:B5AE/$B5C7, else 16), what uses them, and the weapon whose tile offset ($033A + 2 x (id - 1))
    /// the drawing routine adds (0 = none).</summary>
    public static readonly (int Address, int Size, string Use, int Weapon)[] PlayerObjectDefinitions =
    [
        (0xDF15, 8, "type 4 straight shot", 0), (0xDF19, 8, "type 5 side shot", 0), (0xDF1D, 8, "type 5 side shot", 0),
        .. Enumerable.Range(0, 8).Select(i => (0xDEFD + 4 * i, 8, "type 5 explosion / spark animation", 0)),
        .. Enumerable.Range(0, 11).Select(i => (0x888D + 4 * i, 16, "type 7 shot by height", 2)),
        .. Enumerable.Range(0, 16).Select(i => (0x87D5 + 4 * i, 16, "type 8 spread shot by angle", 3)),
        (0x8871, 16, "bomb", 7), (0x8875, 16, "bomb", 7), (0x8879, 16, "bomb trail", 7), (0x887D, 16, "bomb trail", 7), (0x8881, 16, "bomb trail", 7),
        (0x8885, 16, "bomb trail / blast", 7), (0x8889, 16, "blast fragment", 7),
        (0x8971, 16, "explosion spark", 0), (0x8975, 16, "explosion spark", 0), (0xDF39, 8, "explosion spark", 0), (0xDF49, 8, "explosion spark", 0),
        (0xDF4D, 8, "debris spark", 0), (0xDF51, 8, "debris spark", 0),
        // M6 step 6: the unlockable weapons (docs/ship-findings.md section 10), both views draw them
        (0x8839, 16, "type $0B explosion bomb", 6), (0x883D, 16, "type $0B explosion bomb", 6),
        .. Enumerable.Range(0, 12).Select(i => (0x8841 + 4 * i, 16, "type $10 fireball by its count", 6)),
        .. Enumerable.Range(0, 8).Select(i => (0x88B9 + 4 * i, 16, "type $0E cluster bomb (falling, spinning, bursting)", 9)),
        .. Enumerable.Range(0, 13).Select(i => (0xDFE1 + 4 * i, 8, "type $13 morning star orb", 10)),
        .. Enumerable.Range(0, 16).Select(i => (0x8D19 + 4 * i, 16, "type $14 needle by angle", 11)),
    ];

    /// <summary>The loadout a weapon's definitions are pictured with (frames.json, for viewing): the capture's, with the weapon in its
    /// own slot (pod 2/11/5, side 3/10, bay 7/6/9).</summary>
    public static int[] LoadoutFor(int weapon) => weapon switch
    {
        11 or 5 => [weapon, 3, 7],
        10 => [2, 10, 7],
        6 or 9 => [2, 3, weapon],
        _ => CaptureLoadout,
    };

    /// <summary>The loadout of the save state the captures start from (weapon ids in slots 0-2).</summary>
    public static readonly int[] CaptureLoadout = [2, 3, 7];

    /// <summary>The brightness setting $7E:1E5E in every capture (2; brightness = 2 x setting + 7 = 11). Nothing writes it
    /// with an absolute store; probably a menu setting (Hypothesis, docs/scroll-findings.md 5b).</summary>
    public const int BrightnessSetting = 2;

    public static LoadedMemory LoadMemory(SnesRom rom)
    {
        var memory = new LoadedMemory();
        foreach (var (start, end) in CommonLoads) LoadRoutines.Run(rom, LoadRoutines.Parse(rom, start, end), memory);
        LoadRoutines.Run(rom, LoadRoutines.Parse(rom, LoaderStart, LoaderEnd), memory);
        return memory;
    }

    /// <summary>The 512-byte palette as stage 1 plays (before the run-time changes); without <paramref name="withScript"/>, as
    /// the stage starts, before the script's first list.</summary>
    public static byte[] Palette(SnesRom rom, bool withScript = true)
    {
        var palette = new byte[512];
        Palettes.Apply(palette, Palettes.ReadList(rom, Palettes.RequestList(rom, RequestBeforeStage)));
        Palettes.Apply(palette, Palettes.ReadList(rom, Palettes.StageList(rom, 0)));
        if (withScript) Palettes.Apply(palette, Palettes.ReadList(rom, Palettes.RequestList(rom, RequestFromScript)));
        return palette;
    }
}
