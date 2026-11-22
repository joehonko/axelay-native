namespace Axelay.RomTools;

/// <summary>An entry of the enemy kind table: hitbox half sizes (the record's +02/+03), hit points before the difficulty
/// scaling, and the placement mode that positions a new enemy from its script record.</summary>
public readonly record struct EnemyKind(int HalfWidth, int HalfHeight, int HitPoints, int Placement);

/// <summary>An entry of the death table, per object type from $10: score (BCD word), sound entry, explosion byte (bit 7 =
/// parting bullet when the rank allows, low 7 bits = explosion kind).</summary>
public readonly record struct EnemyDeath(int Score, int Sound, int Explosion);

/// <summary>
/// Enemy data tables (docs/enemy-findings.md section 2), all read through data bank $01 except the death table:
/// <list type="bullet">
/// <item>kinds $01:EE8B, 4 bytes each, read by the common init $03:B613 (A = kind);</item>
/// <item>death table $04:B3AE, 4 bytes per type from $10 ($02:BC56), death sounds $04:B398 (words, by the table's sound byte);</item>
/// <item>the angle table $01:E121 (16 bytes, by octant) of the angle routine $02:BB12.</item>
/// </list>
/// </summary>
public static class EnemyTables
{
    public const int KindTable = 0x01EE8B, DeathTable = 0x04B3AE, DeathSounds = 0x04B398, AngleTable = 0x01E121;

    /// <summary>Kinds read (the table's length is not marked; stage 1 uses kinds below this).</summary>
    public const int Kinds = 64;

    /// <summary>Object types with a handler: $10 up to the end of the init table $04:ADD7 (the run table $04:B050 follows it).</summary>
    public const int FirstType = 0x10, TypeCount = (0xB050 - 0xADD7) / 3;

    public static IReadOnlyList<EnemyKind> ReadKinds(SnesRom rom) =>
        Enumerable.Range(0, Kinds).Select(k =>
        {
            int a = (KindTable & 0xFFFF) + 4 * k;
            return new EnemyKind(rom.Byte(1, a), rom.Byte(1, a + 1), rom.Byte(1, a + 2), rom.Byte(1, a + 3));
        }).ToList();

    public static IReadOnlyList<EnemyDeath> ReadDeaths(SnesRom rom) =>
        Enumerable.Range(0, TypeCount).Select(t =>
        {
            int a = (DeathTable & 0xFFFF) + 4 * t;
            return new EnemyDeath(rom.Word(4, a), rom.Byte(4, a + 2), rom.Byte(4, a + 3));
        }).ToList();

    /// <summary>The sound numbers the death table's sound byte selects (index 0 = none).</summary>
    public static IReadOnlyList<int> ReadDeathSounds(SnesRom rom) =>
        Enumerable.Range(0, (DeathTable - DeathSounds) / 2).Select(i => rom.Word(4, (DeathSounds & 0xFFFF) + 2 * i)).ToList();

    public static IReadOnlyList<int> ReadAngles(SnesRom rom) =>
        Enumerable.Range(0, 16).Select(i => (int)rom.Byte(1, (AngleTable & 0xFFFF) + i)).ToList();
}

/// <summary>A small table enemy code reads (by name), its ROM address and entries: words (signed when <paramref name="Signed"/>) or bytes.</summary>
public sealed record EnemyDataTable(string Name, int Address, int Count, bool Words, bool Signed, string Use);

public static class EnemyDataTables
{
    /// <summary>The tables of the ported enemy code (grows with each ported type).</summary>
    public static readonly EnemyDataTable[] Stage1 =
    [
        new("frames88", 0x01EEDD, 8, Words: true, Signed: false, "type $88: definition offset by Y >> 13 ($03:B9EF)"),
        new("ring4CFirst", 0x02F9D6, 1, Words: false, Signed: false, "type $4C: the first ring member's angle index ($05:E64C reads $01:F9D7 + $FFFF, which crosses into bank $02)"),
        new("ring4COrder", 0x01F9D7, 16, Words: false, Signed: false, "type $4C: the other ring members' angle indexes ($05:E64C; the loop counts $96 from $FFFF to $0F, so 17 members in all)"),
        new("ring4CDelay", 0x01F9E7, 16, Words: false, Signed: false, "type $4C: steps before each falls, by angle index ($05:E68E)"),
        new("fort2CChunks", 0x01F0E5, 12, Words: false, Signed: false, "type $2C: the chunks' offsets from the fortress (word $01:F0E5 + 2 x count: X high, Y high), $03:E8E4"),
        new("fort2CShots", 0x01F0F3, 4, Words: false, Signed: false, "type $2C: its two ground bullets' offsets (words), $03:E9DB"),
        new("pods65", 0x01F93C, 0x20, Words: false, Signed: false, "type $65 (from type $64's death): per pod k offsets Y, X (words at $01:F93C + 4k, $F93E + 4k), first angle (byte $F94C + 4k), turn angle (byte $F950 + k)"),
        new("sweep84", 0x01F0F7, 4, Words: false, Signed: false, "type $84: the steps of its bullet sweep by difficulty ($03:EA5C)"),
        new("ring60Step", 0x01F9F7, 4, Words: true, Signed: false, "type $60: the angle step of its bullet ring by difficulty (low byte), $05:E8E0"),
        new("timer8D", 0x01EEEB, 4, Words: false, Signed: false, "type $8D: steps between its shots by difficulty, $03:BAAF"),
        new("shot8D", 0x01EEEF, 3, Words: true, Signed: false, "type $8D: its shot $26's offset (low byte to X high, high byte to Y high) by +12 (1 or 2; entry 0 is not read), $03:BA94"),
        new("drop4F", 0x01F935, 8, Words: false, Signed: false, "type $4F: its drop per unit of vy's low byte by (+10 & $70) >> 4; 0 ends the drop, $05:DF45"),
        new("tiles8CFrames", 0x0592DA, 10, Words: true, Signed: false, "type $8C: its ten BG1 tile pictures' addresses in bank $05 (0-3 aiming left/down, 4 wrecked, 5-8 aiming right, 9 wrecked), $05:E427"),
        new("tiles8C", 0x0592EE, 1210, Words: false, Signed: false, "type $8C: the ten tile pictures ($05:92EE-$97A7, read by $02:F83F: entry words, $FE + a byte = next row, $FF = end)"),
        new("fire8C", 0x01F954, 4, Words: false, Signed: false, "type $8C: random mask by difficulty, a shot when the random number's low byte & mask is 0, $05:E40F"),
        new("shot8C", 0x01F958, 18, Words: true, Signed: false, "type $8C: its shot $2B's offset (X word, Y word) by picture 0-8, $05:E45B"),
        new("angles8C", 0x01F97C, 9, Words: false, Signed: false, "type $8C: its shot $2B's angle by picture 0-8, $05:E493"),
        new("timer2B", 0x01F9CE, 1, Words: false, Signed: false, "pool A $2B: steps before its ground checks start (+10), $05:E48B"),
        new("debris8E", 0x01F986, 36, Words: true, Signed: false, "type $8E (type $8C's wreck): offsets X, Y from the turret and the step vx, vy by picture 0-8 (four words each), $05:E58D"),
        new("midBossSpread",0x01EE67, 4, Words: true, Signed: false, "type $2B: its aimed spread by difficulty (low byte count, high byte angle step), $03:B27F"),
        new("midBossOffsets", 0x01F0C1, 4, Words: true, Signed: false, "type $2B: offsets (X high, Y high bytes) of its falling shots and their pieces, entries 1-3 ($03:E6D4, $03:E489)"),
        // The colour blend $03:E233 (docs/enemy-findings.md section 9, "The boss's colours"): each list ("blend" + its $01 address)
        // is a source address in bank $04, a palette-buffer address ($7E:2200 + 2 x entry), then target colours (a word with
        // bit 15 set first = repeat count in its low byte), 0 at the end; "...Colours" holds the bank-$04 colours it reads.
        new("blendF0C9", 0x01F0C9, 5, Words: true, Signed: false, "type $2B: blend list, its fade on even steps (palette row 3), $03:E628"),
        new("blendF0C9Colours", 0x04D8B1, 16, Words: true, Signed: false, "type $2B: the colours blend list $F0C9 reads"),
        new("blendF0D3", 0x01F0D3, 5, Words: true, Signed: false, "type $2B: blend list, its fade on odd steps (palette row 4), $03:E628"),
        new("blendF0D3Colours", 0x04D8D1, 16, Words: true, Signed: false, "type $2B: the colours blend list $F0D3 reads"),
        new("blendF0DD", 0x01F0DD, 5, Words: true, Signed: false, "type $2B: blend list, its hit flash (palette rows 3 and 4), $03:E568"),
        new("blendF0DDColours", 0x04D8B1, 32, Words: true, Signed: false, "type $2B: the colours blend list $F0DD reads"),
        new("blend852E", 0x01852E, 5, Words: true, Signed: false, "type $87's shade $C0: blend list (palette entries 224-239), $00:C95C"),
        new("blend852EColours", 0x04EAF7, 16, Words: true, Signed: false, "the colours blend list $852E reads"),
        new("blend8542", 0x018542, 6, Words: true, Signed: false, "the fortress (section mode $2C): blend list (palette entries 77-79), weight from $D5/$D6, $00:C97A"),
        new("blend8542Colours", 0x04D9AD, 3, Words: true, Signed: false, "the colours blend list $8542 reads"),
        new("blend854E", 0x01854E, 6, Words: true, Signed: false, "the fortress (section mode $2C): blend list (palette entries 61-63), the same weight, $00:C982"),
        new("blend854EColours", 0x04D98D, 3, Words: true, Signed: false, "the colours blend list $854E reads"),
        new("blendF1C1", 0x01F1C1, 11, Words: true, Signed: false, "stage 2 boss $71: blend list, the fade-in toward white (palette entries 81-88) over its first $40 steps, $03:F09E"),
        new("blendF1C1Colours", 0x04CCFF, 8, Words: true, Signed: false, "the colours blend list $F1C1 reads"),
        new("blendF1D7", 0x01F1D7, 5, Words: true, Signed: false, "stage 2 boss $71: blend list, its init (entries 81-88 toward $1400, weight $40), $03:EC2D"),
        new("blendF1D7Colours", 0x04CCFF, 8, Words: true, Signed: false, "the colours blend list $F1D7 reads"),
        new("blendF095", 0x01F095, 5, Words: true, Signed: false, "final boss $3A: blend list, the body's hit flash (palette entries 48-87) on steps with flash bit 1 clear, $03:DB35"),
        new("blendF095Colours", 0x04BCF9, 40, Words: true, Signed: false, "the colours blend list $F095 reads"),
        new("blendF09F", 0x01F09F, 5, Words: true, Signed: false, "final boss $3A: blend list, the hit flash (palette entries 88-111) with flash bit 1 set, $03:DB3F"),
        new("blendF09FColours", 0x04BD49, 24, Words: true, Signed: false, "the colours blend list $F09F reads"),
        new("blendF0A9", 0x01F0A9, 5, Words: true, Signed: false, "final boss $3A: blend list, the hit flash (palette entries 224-239) with flash bit 1 set, $03:DB47"),
        new("blendF0A9Colours", 0x04C3E7, 16, Words: true, Signed: false, "the colours blend list $F0A9 reads"),
        new("blendF079", 0x01F079, 5, Words: true, Signed: false, "final boss $3A: blend list, the destruction (palette entries 48-111), weight 255 - its timer, $03:DC3E"),
        new("blendF079Colours", 0x04BCF9, 64, Words: true, Signed: false, "the colours blend list $F079 reads"),
        new("blendF083", 0x01F083, 5, Words: true, Signed: false, "final boss $3A: blend list, the destruction (palette entries 224-239), $03:DC46"),
        new("blendF083Colours", 0x04C3E7, 16, Words: true, Signed: false, "the colours blend list $F083 reads"),
        new("finalBoss", 0x01F031, 30, Words: false, Signed: false, "final boss $3A: $01:F031 four direction angles by the body's quarter ($03:D893), $F035 two words: the legs that bend (offsets from the body, $03:D90D), $F039 four words: the children $89's X offsets by count ($03:D9A1), $F040: the debris $15 offsets read as words at $F040 + 2i (X) and $F041 + 2i (Y) ($03:DCB3; one made at 60 hit points, seven at the end of the destruction, read on to $F04E)"),
        new("finalBossPieces", 0x1BF2F8, 16, Words: true, Signed: false, "final boss $3A: addresses (bank $1B) of its BG1 tilemap pieces for $03:EB3F: $F2F8 by the phase's bit 7, $F2FC the same (second half), $F300 and $F308 the mouth by its two counters (& 3), $F310 the eye by the clock ($03:DA4D-$DB05)"),
        new("hullPieces", 0x1BF199, 0xF318 - 0xF199, Words: false, Signed: false, "stage 6, the hulls' parts $CA-$D0 bursting ($03:FB3A) and the hatches $CE ($03:FEFA): bank $1B $F199-$F317, the hatch piece pointers $F199-$F1A1 and their pieces, the part piece pointers at $F1F9 by +0E & $3C (words) and the BG tilemap pieces $03:EB3F draws over the hull (same list format as finalBossPicture)"),
        new("finalBossPicture", 0x1BF318, 0xF726 - 0xF318, Words: false, Signed: false, "final boss $3A: bank $1B $F318-$F725, the BG1 tilemap pieces $03:EB3F draws (every list finalBossPieces, finalBossOpening and $F5C6 name; a list: a byte count, 0 ends, $FF a row down; after the count a word below $100 skips that many entries, then the entries)"),
        new("boss5PoseIndex", 0x01F7FD, 32, Words: false, Signed: false, "stage 5 boss $5B ($05:BA9F): $01:F7FD, the pose of $05:C218 by (hit points & $F0) / 8 + clock bit 3: 0-6, the row of $01:F88D"),
        new("frames40", 0x01DD05, 16, Words: false, Signed: false, "pool A $40 ($02:8632): $01:DD05, the picture by the sway angle >> 4 ($DABF + 4 x value; value $0A alternates with $0B)"),
        new("flame96", 0x01ED1D, 24, Words: false, Signed: false, "stage 5 chimney $96 ($03:A1C4): $01:ED1D, the picture of each flame of the chain ($C107 + 4 x value), by age / 8 + 8 x (the cycle & $0C) / 4"),
        new("crackOffsets", 0x1BFC52, 64, Words: true, Signed: false, "stage 5 crack $97 ($02:D672): bank $1B $FC52, per picture k (0-15) two words: the row offset added to the script word before $04:FCE4 ($A4, signed) and the X offset of its column ($A2, $E000 or 0)"),
        new("tiles1D", 0x1DF9F5, 0xFFCC - 0xF9F5, Words: false, Signed: false, "stage 5 BG1 tile pictures ($02:F7EB): bank $1D $F9F5-$FFCB: the streams (words: tile entries, $00FE = end of the row and a byte, the offset of the next row's start from this one's, $00FF = end) and the pointer tables at $FDC4 (16 words, the crack's pictures), $FDE4 (8, the vent's) and $FF38 (2, the second crack variant's)"),
        new("stage2BossPicture", 0x1BF750, 0xF8D2 - 0xF750, Words: false, Signed: false, "stage 2 boss $71: bank $1B $F750-$F8D1, the mode-7 tilemap pieces $03:EB46 draws (rows of $80 bytes; a list: a byte count, 0 ends, $FF a row down; then that many tile numbers, written to the low bytes of VRAM words from the destination): $F750 the beam's column, $F762 the body at word $20 (state 2), $F759 the cables (and a column of the beam erased), $F82F/$F878/$F88D/$F8A2/$F8A9/$F8B0/$F8C1 the gun, the core and the cannon (Stage2Boss)"),
        new("glowF08D", 0x01F08D, 8, Words: false, Signed: false, "final boss $3A: glow list $03:D710 (word: colour base in bank $04, then palette entries, 0 ends): entries 91-95 brightened by a triangle of $D6"),
        new("glowF08DColours", 0x04D851 + 2 * 0x5B, 5, Words: true, Signed: false, "the colours glow list $F08D reads ($04:D851 + 2 x entry, entries 91-95)"),
        new("finalBossOpening", 0x1BF5ED, 4, Words: true, Signed: false, "final boss $3A: the first four tilemap pieces drawn as it descends (bank $1B), $03:D832"),
        new("finalBossParts", 0x01F05E, 27, Words: false, Signed: false, "final boss $3A: $01:F05E the legs' placement by slot & 3 (words at $F05E + 2n: X offset (high byte), $F060 + 2n: Y offset added before the swap, $F067 + 2n: the lower pieces' definition; $03:E01F), $F06F four bytes: $89's fire rates by difficulty, $F073 three words: the contact boxes' offsets by slot - 2 (Vy; swapped, Vx; $03:E1F4)"),
        new("finalBossArm", 0x01F04F, 16, Words: false, Signed: false, "final boss $3A arm: $01:F04F four angle offsets of its chains, the low bytes of the words at $F04E + Y, Y = 4 down to 1 ($03:DE0A), $F053 its shots' angle offsets by $1E3A + 1 down to 1 ($F052 + Y; $03:DDB9), $F057 four words: the falling legs' vx by slot & 3 ($03:DF8D)"),
        new("chain87", 0x01EED6, 10, Words: false, Signed: false, "type $87: bytes $01:EED6.. read as words at odd and even addresses: the segments' hitbox ($EED7), their offsets from the head when made ($EED7 + 2k: X high, Y high) and drawn while waiting, and their sideways offsets ($EED6 + 2 x index)"),
        new("children83", 0x01EEF9, 5, Words: true, Signed: false, "type $83 (stage 2): $01:EEF9 word 0 the children's hitbox ($03:B21A), words 1-4 their offsets from the carrier by the count (X high, Y high; $03:B243), also drawn aboard"),
        new("frames17", 0x01EB63, 16, Words: false, Signed: false, "type $17 (stage 2): its frame by (angle to the ship + 8) / 16 ($02:DB70), x 4 from $A2C7 or $A2A3"),
        new("turns7B", 0x01EB73, 8, Words: false, Signed: false, "type $7B (stage 2): its gun's first angle and turn step by the argument (pairs at $01:EB73 + 2 x argument, $02:DE1D; the turn byte not sign-extended)"),
        new("blocksA5", 0x01EF35, 47, Words: true, Signed: false, "type $A5 (stage 2): $01:EF35 nine entries of four words by the argument's high byte & $7F ($03:C61C): vy (0: kept), hitbox, the address of its $17 children's list, the band value (low byte); then the lists $EF7D-$EF92 (words: a child's offset X, its bytes swapped Y; 0 ends)"),
        new("beam81", 0x01EEF5, 2, Words: true, Signed: false, "type $81 (stage 2): $01:EEF5 word 0 its beam's hitbox, word 1 the beam's offset from the emitter ($03:B21A with +12 = 1)"),
        new("frames0F", 0x01EF19, 8, Words: true, Signed: false, "type $0F (stage 2, $81's shot): $01:EF19 its frames, the words at +0, +4, +8, +12 by its step count ($03:BFFC, $02:B272)"),
        new("arm85", 0x01EF03, 22, Words: false, Signed: false, "type $85 (stage 2): $01:EF03 (bytes) word 0 its tentacles' hitbox, words 1-4 their offsets from the head by count ($03:B21A), $EF0D + 2 x (count - 1) their tips' frames, bytes $EF15-$EF18 their first angles by count ($03:C40F)"),
        new("moves7C", 0x01EB7B, 20, Words: true, Signed: false, "type $7C (stage 2): $01:EB7B two move lists by the argument's high byte (their addresses), then the lists $EB7F/$EB91: entries of vx, vy, steps ($02:DEF7, $02:DFC2)"),
        new("colours2", 0x04CBED, 53, Words: true, Signed: false, "stage 2's colour animation $00:C9EC: words $04:CBED-$CBF3 entries 42-45 (while $0358 = 1), $CC15 entry 62, $CC17 entry 63, $CC55 entry 94 (while $0358 != 1), each scaled by $00:D2A8"),
        new("colours6lo", 0x04E325, 66, Words: true, Signed: false, "stage 6's colour animation $00:D0EE (gate 1): words $04:E325-$E3A7: $E325-$E327 entries 46-47, $E32B five colours cycled into entries 49-53, $E347 entry 63 (whitened), $E359-$E35F entries 72-75, $E365-$E367 entries 78-79, $E3A5-$E3A7 entries 110-111"),
        new("colours6hi", 0x04E78B, 50, Words: true, Signed: false, "stage 6's colour animation $00:D016 (gates 2-5): words $04:E78B-$E7ED: entries 46-47, 60-63, 88-89, 95, each scaled by $00:D2A8/$D2AF"),
        new("blend8538", 0x018538, 5, Words: true, Signed: false, "stage 6, section mode $95 (gate 1): blend list (palette entries 235-236), weight from the clock, $03:E228"),
        new("hull95Lists", 0x01F1FF, 164, Words: false, Signed: false, "stage 6, type $95 (the two hulls $0618/$0630, $03:F9F8): its spawn lists $01:F1FF (the hull at $0618 unless the argument has bit 6) and $01:F251, 4-byte entries (the hull's X distance $80 - X high byte to reach, vy byte, type, +0E bits), a word 0 ends each"),
        new("wave95Types", 0x01F2A3, 42, Words: false, Signed: false, "stage 6, the hulls' wave types $CA-$D0 ($03:FABB): 6 bytes each, +14 word, +12 word (hitbox), hit points byte, unused byte"),
        new("wave95Misc", 0x01F2CD, 28, Words: false, Signed: false, "stage 6, the wave types' tables: $01:F2CD $CC's fire masks by difficulty (4 bytes, read as words & $FF), $F2D1 $CC's frame offsets by angle / 16 (16), $F2E1 $CC's picture bases by +0E bit 0 (2 words), $F2E5 $CD's launch delays by difficulty (4)"),
        new("delaysEFA5", 0x01EFA5, 8, Words: false, Signed: false, "stage 6: $01:EFA5 type $CF's fire delays by difficulty ($03:D1CC), $01:EFA9 pool-A $36's turn rates by difficulty ($03:D368)"),
        new("beam22", 0x01EBA3, 100, Words: false, Signed: false, "stage 6, type $22 (the swinging beam, $02:EFF8): $01:EBA3 by the variant (8 bytes each: the start angle, its step, the end angle, words), $EBC3 its pictures' indexes by variant x 16 + angle / 16 (64 bytes), $EC03 the picture at rest by variant (4)"),
        new("machine24", 0x1EFDA8, 16, Words: true, Signed: false, "stage 6, the machine $24 ($05:ACC9): its core's wreck, 4 rows of 4 BG1 tilemap entries drawn at rows 11-14, columns 32-35 of the RAM tilemap ($7E:45C0) when its core is first destroyed"),
        new("links2F", 0x01F7ED, 16, Words: false, Signed: false, "stage 6, the claws $2F ($05:B35F): the chain link picture index by angle / 16 (pictures $CBE7 + 4 x index)"),
        new("bossBAColours", 0x04F6C1, 16, Words: true, Signed: false, "stage 6, the final boss $BA ($04:834D): the 16 colours of its rocks' fade, scaled by the fade weight into palette entries 208-223"),
        new("bossBAPulse", 0x04E82B, 2, Words: true, Signed: false, "stage 6, the final boss $BA ($04:81CB): the two colours of its pulse, scaled by the triangle of $060C into palette entries 126 and 127"),
        new("flash24", 0x04E7AF, 64, Words: true, Signed: false, "stage 6, the machine $24 ($05:AB22): its hit flash's colours, words 1-15 ($04:E7B1) into entries 65-79 on even clocks, words 49-63 ($04:E811) into entries 113-127 on odd clocks, each whitened by $05:B909; words 62-63 ($04:E82B) are also its core's pulse ($05:B082)"),
        new("bossBAFade", 0x04F903, 16, Words: true, Signed: false, "stage 6, the final boss $BA ($04:8665, $04:8B93): the 16 colours of its third form, scaled into palette entries 240-255 (faded in by $0604, then pulsing)"),
        new("bossBATilemap", 0x1EFDC8, 0xF8, Words: false, Signed: false, "stage 6, the final boss $BA: its BG1 tilemap patches (bytes): $1E:FDC8 and $FDEC the core's 3 x 6 entries (state 1 at $0608 = $C0 / $100, $04:8399), $FE10 the third form's 4 x 10 entries (state 3, $04:85C5), $FE60-$FEBF the wreck rows' tile bytes (state 6, $04:8AA5)"),
        new("hatchD6", 0x01EC97, 16, Words: false, Signed: false, "stage 6, types $D6 and $D7 (the wall hatches): $01:EC97 the picture index by phase (8), $EC9F the waits by phase (8, $02:FA3C)"),
        new("hatchPictures", 0x1EFEC0, 0x130, Words: false, Signed: false, "stage 6, types $D6 and $D7 (the wall hatches): their BG1 video-memory pictures ($02:F76D, bytes): $1E:FEC0 $D7's and $FF58 $D6's pointer words (4 by the argument's high byte x the picture index), the death pictures $FF03/$FF47 ($D7) and $FF89/$FFD3 ($D6), the lists: tilemap words, $00FE + a byte (the next row: added to the row's start), $00FF the end"),
        new("lifts23", 0x01EC07, 64, Words: false, Signed: false, "stage 6, type $23 ($02:F169): $01:EC07 4-byte entries by the argument's byte 3 + the difficulty x 4: the start height byte, a speed word, the end height byte"),
        new("paths33", 0x01EC67, 33, Words: false, Signed: false, "stage 6, type $33 (an unseen emitter, $02:ECD2): $01:EC67 three path pointers (words, by the argument's low byte) and the paths of the craft $34 it lets out ($02:ECFA): a heading, a turn and a count, then turn/count pairs ($02:ED43)"),
        new("blend8538Colours", 0x04E49D, 2, Words: true, Signed: false, "the colours blend list $8538 reads"),
        new("flash71", 0x01F1A9, 8, Words: true, Signed: false, "stage 2 boss $71: the hit flash on even values ($03:F062: MVN to entries 81-88; entries 101 and 103 then $3CE0, $7DE0); odd values read the palette list $01:F1A0 (paletteListF1A0)"),
        new("wallTiles4", 0x01DD25, 16, Words: true, Signed: false, "stage 4: the tilemap pairs a shot leaves on a ground tile with flag 3 and up ($02:9A66, by (flag - 3) with the low bit cleared x 2)"),
        new("sparkle71", 0x01F1B9, 4, Words: true, Signed: false, "stage 2 boss $71 sinking ($03:F0E2): entries 223 and 255 from the words at $01:F1B9 + Y and $F1BB + Y, Y = a random number & 4"),
        new("cannon71", 0x04CD29, 1, Words: true, Signed: false, "stage 2 boss $71: the cannon erased ($03:F3DF): entry 102"),
        // stage 3 (M5 step 12e)
        new("tilesC5", 0x05A5DC, 0xAA08 - 0xA5DC, Words: false, Signed: false, "type $C5 (stage 3): bank $05 $A5DC-$AA07: 16 picture addresses (words; by 4 x the argument's nibble + the counter $0854 & 3), then the tile pictures $02:F83F draws (entry words; $FE + a byte next row; $FF ends)"),
        new("paramsC5", 0x1FFD83, 60, Words: false, Signed: false, "type $C5: bank $1F $FD83: 12 addresses (words) of 3-byte entries by the script argument's high byte ($02:CFD5): flags and nibble, +0A (row step), +0C (rounds)"),
        new("listsC5", 0x1FFDBF, 80, Words: false, Signed: false, "type $C5: bank $1F $FDBF: 4 addresses (words) of tile lists $02:F91F writes (a count byte, then that many entry words), by the nibble"),
        new("buildD8", 0x1FFCC9, 0xBA, Words: false, Signed: false, "type $D8 (stage 3): bank $1F $FCC9-$FD82: 9 addresses (words) of collapse scripts by the argument (a first pattern byte, then pairs), the blank-row lists $FD3D (3 words, then lists: count, row step.. $FF), $FD4B (4), $FD63 (4)"),
        new("smallD8", 0x01EB28, 0x1C, Words: false, Signed: false, "type $D8/$D9: $01:EB28 four frame offsets, $EB2C four pairs of words (a piece's vx, vy), $EB3C four row steps, $EB40 four row steps (bytes)"),
        new("tilesD8", 0x059E7E, 0xD0, Words: false, Signed: false, "type $D8: bank $05 $9E7E-$9F4D: two tables of four picture addresses ($9E7E, $9EC6) and the tile pictures ($02:F83F)"),
        new("aimEE68", 0x01EE68, 12, Words: false, Signed: false, "stage 3 types $DF, $4B..: $01:EE68, a fixed aim point record (+7 = X high byte, +9 = Y high byte), $03:B56A"),
        new("podEF93", 0x01EF93, 14, Words: false, Signed: false, "type $38 (stage 3): $01:EF93 gun offsets (words: dx low byte, dy high byte; by the guns left), $EF99 four frame offsets by the height"),
        new("tilesD4", 0x059F4E, 0xA5DC - 0x9F4E, Words: false, Signed: false, "type $D4 (stage 3): bank $05 $9F4E-$A5DB: 32 picture addresses (words; by 2 x the picture index + 32 x the record's bit 0) then the tile pictures $02:F83F draws, the destroyed ones at $9F8E and $9FFF"),
        new("boss41", 0x01EE1B, 0x4C, Words: false, Signed: false, "boss $41 (stage 3): $01:EE1B part angles, $EE23 load entries, $EE25 blast offsets, $EE3D pod angles, $EE41 column places, $EE49 emitter places, $EE61 shot angles"),
        new("lists7E", 0x1AFB93, 0x46D, Words: false, Signed: false, "boss $7E (stage 4): bank $1A $FB93-$FFFF: 18 addresses of tile lists and the lists $05:D582 writes to BG1's video memory (a word with bit 15 starts a run at that address, 0 ends)"),
        new("colours7E", 0x04CE43, 96, Words: true, Signed: false, "boss $7E (stage 4): $04:CE43 colours its flashes and death fade use"),
        new("tiles58", 0x1BFC92, 0xFEFE - 0xFC92, Words: false, Signed: false, "type $58 (stage 4): bank $1B $FC92-$FEFD: tables of list addresses ($FC92, $FDB8, $FDC2) and the tile lists $04:FD59 writes to BG1's video memory ($FE: next row, a byte offset follows; $FF: end)"),
        new("places58", 0x01F90D, 20, Words: true, Signed: false, "type $58 (stage 4): $01:F90D pairs by the argument's high byte: the screen height for its tiles and which set of lists"),
        new("perspective41", 0x1BF8D2, 256, Words: true, Signed: false, "boss $41: $1B:F8D2 words by Y high byte ($03:AF1E): the Y of its parts on the flat picture"),
        new("ringD079", 0x04D079, 5, Words: true, Signed: false, "stage 5 boss $5B: $04:D079 five colours, the ring $00:CE9D turns into entries 94-90 every 8 steps"),
        new("ringD0BB", 0x04D0BB, 4, Words: true, Signed: false, "stage 5 boss $5B: $04:D0BB four colours into entries 126-123 (a turn every 8 steps)"),
        new("ringCDD1", 0x04CDD1, 3, Words: true, Signed: false, "stage 5 boss $5B: $04:CDD1 three colours into entries 184-186 (a turn every 8 steps)"),
        new("ringCDD7", 0x04CDD7, 3, Words: true, Signed: false, "stage 5 boss $5B: $04:CDD7 three colours into entries 189-187 (the same turn)"),
        new("partOrigins41", 0x1FFE0F, 32, Words: false, Signed: false, "boss $41: $1F:FE0F eight X, Y word pairs: where the first form's parts start"),
        new("deltaC5", 0x01EB44, 4, Words: true, Signed: false, "type $C5: $01:EB44 the tilemap address step per move by the nibble ($02:D0E0)"),
        new("tiles92", 0x01FA24, 140, Words: true, Signed: false, "stage 3 mid-boss $92's BG1 tilemap entries: $01:FA24 the animated columns ($05:FC52), $FA5C-$FA8C the side guns ($05:FDC4, $FDE9), $FA9C and $FAEC the guns destroyed ($05:FA6D)"),
        new("colours3", 0x04F9C7, 146, Words: true, Signed: false, "stage 3 boss $41's colours: $04:F9C7-$FAEA (entries 208-239 at the second form, the fades $00:D495, $D5AC, $05:DAC6, $DBD9, $DC5F)"),
        new("colours3b", 0x04BDBB, 136, Words: true, Signed: false, "stage 3: $04:BDBB the mid-boss's flash (entries 48-63), $BDE3 entries 68-70, $BE6D entries 40-44, $BEBF the ring in entries 81-86 ($00:CB33)"),
        new("pillarFA04", 0x01FA04, 32, Words: false, Signed: false, "type $52 (stage 3): $01:FA04 sixteen picture words by the step row ($94 & $F0) / 8 (bit 15 set: a $02:B42C picture, else a $02:B565 one at +$8000)"),
    ];

    public static IReadOnlyList<int> Read(SnesRom rom, EnemyDataTable t) =>
        Enumerable.Range(0, t.Count).Select(i => t.Words
            ? (t.Signed ? (short)rom.Word(t.Address >> 16, (t.Address & 0xFFFF) + 2 * i) : rom.Word(t.Address >> 16, (t.Address & 0xFFFF) + 2 * i))
            : rom.Byte(t.Address >> 16, (t.Address & 0xFFFF) + i)).ToList();
}
