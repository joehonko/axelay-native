namespace Axelay.Core.Objects;

/// <summary>A piece of a sprite definition (bank $01): Y and X offsets and the attribute word (tile low byte | attributes &lt;&lt; 8,
/// attributes = vhoopppN with N = tile bit 8).</summary>
public readonly record struct SpritePiece(sbyte Dy, sbyte Dx, ushort Word);

/// <summary>Sprite definitions by address (from the pack's frames.json). A definition the pack lacks draws one blank piece
/// (so the buffer order stays right) and is listed in <see cref="Missing"/>: enemies' frames come into the pack in M4 step 5.</summary>
public sealed class SpriteDefinitions(IReadOnlyDictionary<int, IReadOnlyList<SpritePiece>> pieces)
{
    private static readonly IReadOnlyList<SpritePiece> Blank = [new SpritePiece(0, 0, 0)];

    public SortedSet<int> Missing { get; } = [];

    /// <summary>The key of a definition written "$BB:AAAA": the address for bank $01 (where almost all live), else bank &lt;&lt; 16 | address
    /// (the wind laser's pieces in bank $13).</summary>
    public static int Key(string address)
    {
        int bank = Convert.ToInt32(address[1..3], 16), at = Convert.ToInt32(address[4..], 16);
        return bank == 1 ? at : bank << 16 | at;
    }

    public IReadOnlyList<SpritePiece> this[int address]
    {
        get
        {
            if (pieces.TryGetValue(address, out var p)) return p;
            Missing.Add(address);
            return Blank;
        }
    }
}

/// <summary>Which loop drew a sprite (<see cref="SpriteOwner"/>). None: drawn outside the stage's pool loops (the menu screens).</summary>
public enum SpritePool : byte
{
    None,
    /// <summary>Pool A: the enemies' bullets ($02:C4C8).</summary>
    Bullets,
    /// <summary>Pool B: the enemies, bosses and their parts ($02:BE58).</summary>
    Enemies,
    /// <summary>The ship's objects: shots, weapons, options ($02:98E9).</summary>
    PlayerObjects,
    /// <summary>Stage 4's surface ripples, drawn before the ship's objects.</summary>
    Ripples,
    /// <summary>The particles ($00:C876).</summary>
    Particles,
    /// <summary>The ship and its flame.</summary>
    Ship,
}

/// <summary>The object a sprite entry belongs to: the loop (<paramref name="Pool"/>), the slot in it, the object's kind (type) and
/// the entry's index among that object's sprites in the step. Not part of the original's buffer: kept beside it for blending
/// motion between steps (M16, decision 0008).</summary>
public readonly record struct SpriteOwner(SpritePool Pool, int Slot, int Kind, int Piece);

/// <summary>One hardware sprite as the original writes it to its sprite buffer ($7E:1A00): X 0-511 (bit 8 in the high table),
/// Y, attribute word (tile and attributes), large (16x16) or small (8x8).</summary>
public readonly record struct OamEntry(int X, int Y, ushort Word, bool Large)
{
    public int Tile => (Word & 0xFF) | (Word >> 8 & 1) << 8;
    public int Palette => Word >> 9 & 7;
    public int Priority => Word >> 12 & 3;
    public bool FlipX => (Word & 0x4000) != 0;
    public bool FlipY => (Word & 0x8000) != 0;
}

/// <summary>
/// The sprites the ship and its objects draw in one logic step, in the original's order, with its draw routines' placement
/// (docs/ship-findings.md section 7). Positions are in the original's units: screen X = (object X + 128 x dx) &gt;&gt; 7, screen Y
/// through the perspective table by the Y high byte. Entries are resolved against their absolute index in the sprite
/// buffer (<see cref="Resolve"/>): the enemies (M4) draw first, and $02:B37C places every fourth sprite one line higher.
/// </summary>
public sealed class SpriteList(MotionTables tables, SpriteDefinitions definitions)
{
    public SpriteDefinitions Definitions => definitions;

    // one entry before resolving: the Y of a $02:B37C sprite depends on its buffer index
    // BorrowIndex: for the routines that map Y through the perspective table with a subtraction that borrows on every fourth
    // buffer index ($02:B37C, $02:B569): the table index before that borrow; NoBorrow for the others
    private readonly record struct Item(int X, int Y, ushort Word, bool Large, int BorrowIndex, bool Flat = false);
    private const int NoBorrow = int.MinValue;

    private readonly List<Item> _items = [];
    private readonly List<SpriteOwner> _owners = [];
    private SpriteOwner _owner;

    public int Count => _items.Count;

    public void Clear()
    {
        _items.Clear();
        _owners.Clear();
        _owner = default;
    }

    /// <summary>Names the object whose sprites follow (until the next call or <see cref="Clear"/>): set once per object by the
    /// loops that run the pools, so the drawing can match an object's sprites between two steps (M16). The piece index counts
    /// the sprites drawn since this call. It changes nothing in the entries or their order.</summary>
    public void SetOwner(SpritePool pool, int slot, int kind) => _owner = new SpriteOwner(pool, slot, kind, 0);

    /// <summary>For a handler that draws another slot's object (a boss placing its parts): the sprites drawn until the scope ends
    /// belong to that slot; then the handler's own owner goes on where it was.</summary>
    public OwnerScope Borrow(SpritePool pool, int slot, int kind)
    {
        var scope = new OwnerScope(this, _owner);
        SetOwner(pool, slot, kind);
        return scope;
    }

    public readonly struct OwnerScope(SpriteList list, SpriteOwner saved) : IDisposable
    {
        public void Dispose() => list._owner = saved;
    }

    /// <summary>The owner of each entry, in the same order as the entries (<see cref="SetOwner"/>).</summary>
    public IReadOnlyList<SpriteOwner> Owners => _owners;

    private void Add(Item item)
    {
        _items.Add(item);
        _owners.Add(_owner);
        _owner = _owner with { Piece = _owner.Piece + 1 };
    }

    /// <summary>The last sprite's attribute word AND $EFFF (its priority one lower; $02:DB90 writes the buffer entry back).</summary>
    public void LowerLastPriority()
    {
        if (_items.Count > 0) _items[^1] = _items[^1] with { Word = (ushort)(_items[^1].Word & 0xEFFF) };
    }

    private int Perspective(int index) => tables.Perspective[index & 0xFF];

    private static int ScreenX(ushort objectX, sbyte dx) => (ushort)(objectX + (dx << 7)) >> 7;

    /// <summary>$02:AFC8 (the ship): all pieces, 16x16, Y = perspective[Y high] + dy.</summary>
    public void DrawShip(int definition, ushort x, ushort y)
    {
        int baseY = Perspective(y >> 8);
        foreach (var p in definitions[definition])
            Add(new Item(ScreenX(x, p.Dx), (baseY + p.Dy) & 0xFF, p.Word, true, NoBorrow));
    }


    /// <summary>$02:B143: all pieces, 16x16, X as everywhere, Y = (<paramref name="yHigh"/> + dy) &amp; $FF (no perspective; callers
    /// pass a Y high byte already mapped when they want one).</summary>
    public void DrawFlatAll(int definition, ushort x, int yHigh)
    {
        foreach (var p in definitions[definition])
            Add(new Item(ScreenX(x, p.Dx), (yHigh + p.Dy) & 0xFF, p.Word, true, NoBorrow));
    }

    /// <summary>$02:B19B: the first piece, 16x16, X as everywhere, Y = (Y high + dy) &amp; $FF. Returns the routine's carry out (of Y high
    /// + dy as bytes), which some callers move with next.</summary>
    public int DrawFirstFlat(int definition, ushort x, ushort y)
    {
        var p = definitions[definition][0];
        Add(new Item(ScreenX(x, p.Dx), ((y >> 8) + p.Dy) & 0xFF, p.Word, true, NoBorrow));
        return ((y >> 8) + (byte)p.Dy) >> 8;
    }

    /// <summary>$02:B104: the first piece's tile (its offsets are not used) with X - 8 pixels, Y - 8: a piece centred on the point.</summary>
    public void DrawPieceAtCentre(int definition, ushort x, ushort y)
    {
        var p = definitions[definition][0];
        Add(new Item((ushort)(x - 0x400) >> 7, ((y >> 8) - 8) & 0xFF, p.Word, true, NoBorrow));
    }

    /// <summary>$02:B4B9: the first piece's tile at a position given in the original's units, without its offsets: X = x &gt;&gt; 7,
    /// Y = perspective[y high].</summary>
    public void DrawAt(int definition, ushort x, ushort y)
    {
        var p = definitions[definition][0];
        Add(new Item(x >> 7, Perspective(y >> 8), p.Word, true, NoBorrow));
    }

    /// <summary>$02:B1DB: as <see cref="DrawAt"/> without the perspective: X = x &gt;&gt; 7, Y = y high.</summary>
    public void DrawAtFlat(int definition, ushort x, ushort y)
    {
        var p = definitions[definition][0];
        Add(new Item(x >> 7, y >> 8, p.Word, true, NoBorrow));
    }

    /// <summary>$02:B276: <see cref="DrawBullet"/> without the perspective: one bare 8x8 piece at X - $200 (the caller's carry as the
    /// borrow), Y = Y high - 4, one less on every fourth buffer index.</summary>
    public void DrawBulletFlat(int piece, ushort x, ushort y, int carry)
    {
        var p = definitions[piece][0];
        int screenX = (ushort)(x - 0x200 - (1 - carry)) >> 7;
        Add(new Item(screenX, 0, p.Word, false, (y >> 8) - 4, Flat: true));
    }

    /// <summary>$05:CBD4 (stage 5's arms): one 16x16 sprite from the routine's own variables: X in 1/128 pixels (9 bits), Y high byte, the attribute word.</summary>
    public void DrawGridCell(ushort x, ushort y, ushort word) => Add(new Item(x >> 7, y >> 8, word, true, NoBorrow));

    /// <summary>$00:C8B7: a particle, one 8x8 sprite at a screen position (X below 256).</summary>
    public void DrawSpark(int x, int y, ushort word) => Add(new Item(x & 0xFF, y & 0xFF, word, false, NoBorrow));
    /// <summary>$02:B5AE (all pieces) / $02:B5C7 (first piece only): 8x8, Y = perspective[Y high + dy / 2].</summary>
    public void DrawSmall(int definition, ushort x, ushort y, bool firstPieceOnly)
    {
        var pieces = definitions[definition];
        for (int i = 0; i < (firstPieceOnly ? 1 : pieces.Count); i++)
            Add(new Item(ScreenX(x, pieces[i].Dx), Perspective((pieces[i].Dy >> 1) + (y >> 8)), pieces[i].Word, false, NoBorrow));
    }

    /// <summary>$02:B3E0: first piece, 16x16, Y = perspective[Y high + dy / 2].</summary>
    public void DrawLarge(int definition, ushort x, ushort y)
    {
        var p = definitions[definition][0];
        Add(new Item(ScreenX(x, p.Dx), Perspective((p.Dy >> 1) + (y >> 8)), p.Word, true, NoBorrow));
    }


    /// <summary>$02:B3C7: all pieces as $02:B3E0 draws the first (16x16, Y = perspective[Y high + dy / 2]).</summary>
    public void DrawLargeAll(int definition, ushort x, ushort y)
    {
        foreach (var p in definitions[definition])
            Add(new Item(ScreenX(x, p.Dx), Perspective((p.Dy >> 1) + (y >> 8)), p.Word, true, NoBorrow));
    }
    /// <summary>$02:B034: all pieces, 16x16, Y = Y high + dy (no perspective), attribute word + palette offset.</summary>
    public void DrawFlat(int definition, ushort x, ushort y, ushort palette)
    {
        foreach (var p in definitions[definition])
            Add(new Item(ScreenX(x, p.Dx), ((y >> 8) + p.Dy) & 0xFF, (ushort)(p.Word + palette), true, NoBorrow));
    }

    /// <summary>$02:B37C: the first piece at a fixed offset (X - $400 with the caller's carry as the borrow, Y high - 4 through
    /// the perspective table), 16x16, attribute word + palette offset.</summary>
    public void DrawCentred(int definition, ushort x, ushort y, ushort palette, int carry)
    {
        var p = definitions[definition][0];
        int screenX = (ushort)(x - 0x400 - (1 - carry)) >> 7;
        Add(new Item(screenX, 0, (ushort)(p.Word + palette), true, (y >> 8) - 4));
    }


    /// <summary>$02:B430 (type $4B's parts; $02:B42C, the pillar's pictures, enters one instruction earlier with the definition's
    /// address): one 16x16 sprite at X - $400 (screen X) and Y high - 4 (one less on every fourth buffer index) through the
    /// perspective table, with the attribute word of the first piece of <paramref name="definition"/> (its offsets are not used).
    /// Returns the routine's carry out (1 when the Y high byte subtraction does not borrow), which the caller's arithmetic goes
    /// on with.</summary>
    public int DrawPart(int definition, ushort x, ushort y)
    {
        int borrow = _items.Count % 4 == 3 ? 1 : 0;
        Add(new Item((ushort)(x - 0x400) >> 7, 0, definitions[definition][0].Word, true, (y >> 8) - 4));
        return (y >> 8) >= 4 + borrow ? 1 : 0;
    }

    /// <summary>$02:B569: one bare piece (read at <paramref name="piece"/> directly), 8x8: X = X - $200 (with the caller's carry as
    /// the borrow), Y high - 2 through the perspective table (one less on every fourth buffer index, as $02:B37C).</summary>
    public void DrawBullet(int piece, ushort x, ushort y, int carry)
    {
        var p = definitions[piece][0];
        int screenX = (ushort)(x - 0x200 - (1 - carry)) >> 7;
        Add(new Item(screenX, 0, p.Word, false, (y >> 8) - 2));
    }
    /// <summary>$02:B331, after $02:B37C: the same piece again with its offsets (Y = perspective[Y high + dy / 2]).</summary>
    public void DrawPieceAgain(int definition, ushort x, ushort y, ushort palette)
    {
        var p = definitions[definition][0];
        Add(new Item(ScreenX(x, p.Dx), Perspective((p.Dy >> 1) + (y >> 8)), (ushort)(p.Word + palette), true, NoBorrow));
    }

    /// <summary>$02:B314: every piece of <paramref name="definition"/> as $02:B331 draws one (16x16, Y = perspective[Y high + dy / 2],
    /// attribute word + palette offset).</summary>
    public void DrawAllPiecesAgain(int definition, ushort x, ushort y, ushort palette)
    {
        foreach (var p in definitions[definition])
            Add(new Item(ScreenX(x, p.Dx), Perspective((p.Dy >> 1) + (y >> 8)), (ushort)(p.Word + palette), true, NoBorrow));
    }

    /// <summary>$02:B515 (from a definition) / $02:B519 (the piece): the first piece, 8x8, Y = perspective[Y high + dy / 2],
    /// attribute word + palette offset.</summary>
    public void DrawPieceSmall(int definition, ushort x, ushort y, ushort palette)
    {
        var p = definitions[definition][0];
        Add(new Item(ScreenX(x, p.Dx), Perspective((p.Dy >> 1) + (y >> 8)), (ushort)(p.Word + palette), false, NoBorrow));
    }

    // ---- side view: the same placements without the perspective table ----

    /// <summary>$02:B22E (from a definition) / $02:B232 (the piece, also a bare one): the first piece, 8x8, Y = (Y high + dy) &amp; $FF,
    /// attribute word + palette offset.</summary>
    public void DrawPieceSmallFlat(int definition, ushort x, ushort y, ushort palette)
    {
        var p = definitions[definition][0];
        Add(new Item(ScreenX(x, p.Dx), ((y >> 8) + p.Dy) & 0xFF, (ushort)(p.Word + palette), false, NoBorrow));
    }

    /// <summary>$02:B2B2 (all pieces) / $02:B2CB (first piece only): 8x8, Y = (Y high + dy) & $FF.</summary>
    public void DrawSmallFlat(int definition, ushort x, ushort y, bool firstPieceOnly)
    {
        var pieces = definitions[definition];
        for (int i = 0; i < (firstPieceOnly ? 1 : pieces.Count); i++)
            Add(new Item(ScreenX(x, pieces[i].Dx), ((y >> 8) + pieces[i].Dy) & 0xFF, pieces[i].Word, false, NoBorrow));
    }

    /// <summary>$02:B0CA: as $02:B37C without the perspective table: the first piece at X - $400 (with the caller's carry as the borrow),
    /// Y high - 8 (one line higher on every fourth buffer index), 16x16, attribute word + palette offset.</summary>
    public void DrawCentredFlat(int definition, ushort x, ushort y, ushort palette, int carry)
    {
        var p = definitions[definition][0];
        int screenX = (ushort)(x - 0x400 - (1 - carry)) >> 7;
        Add(new Item(screenX, 0, (ushort)(p.Word + palette), true, (y >> 8) - 8, Flat: true));
    }

    /// <summary>$02:B08B, after $02:B0CA: the same piece again with its offsets (Y = Y high + dy), 16x16, attribute word + palette.</summary>
    public void DrawPieceAgainFlat(int definition, ushort x, ushort y, ushort palette)
    {
        var p = definitions[definition][0];
        Add(new Item(ScreenX(x, p.Dx), ((y >> 8) + p.Dy) & 0xFF, (ushort)(p.Word + palette), true, NoBorrow));
    }

    /// <summary>The entries as they land in the sprite buffer when the first of them is at index <paramref name="firstIndex"/>.</summary>
    public IReadOnlyList<OamEntry> Resolve(int firstIndex = 0)
    {
        var result = new OamEntry[_items.Count];
        for (int i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            int y = it.Y;
            if (it.BorrowIndex != NoBorrow)
            {
                // the subtraction borrows when this sprite completes a high-table byte (every fourth buffer index)
                int borrow = ((firstIndex + i) % 4 + 4) % 4 == 3 ? 1 : 0;
                y = it.Flat ? (it.BorrowIndex - borrow) & 0xFF : Perspective(it.BorrowIndex - borrow);
            }
            result[i] = new OamEntry(it.X & 0x1FF, y, it.Word, it.Large);
        }
        return result;
    }
}
