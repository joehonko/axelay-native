using Axelay.Core.Objects;

namespace Axelay.Core.Flow;

/// <summary>The continue screen's tables the logic needs (the pack's screens/continue/countdown.json; RomTools ContinueScreen).</summary>
/// <param name="RingRows">Ten rows of 16 colours: the ring's colour cycle ($04:D6AF).</param>
/// <param name="Sparks">Per spark (6): X, Y (the original's units), frame set (0/1), draw variant (0 as defined, 1 mirrored left-right,
/// 2 upside down, 3 both).</param>
/// <param name="SparkFrames">30 sprite definitions (frame k of set s at 15 s + k).</param>
public sealed record ContinueTables(IReadOnlyList<IReadOnlyList<int>> RingRows, IReadOnlyList<(int X, int Y, int Set, int Variant)> Sparks,
    IReadOnlyList<IReadOnlyList<SpritePiece>> SparkFrames);

/// <summary>What the continue (or game over) screen shows (the frame view; M6 step 4).</summary>
/// <param name="GameOver">No continues left: the map without CONTINUE? and CREDIT ($09:E27D).</param>
/// <param name="Score">The score and hi score as BCD, drawn at the screen's set-up ($00:A876).</param>
/// <param name="CountdownDigit">The countdown's digit (-1: not drawn yet).</param>
/// <param name="CreditDigit">CREDIT's digit (the continues left).</param>
/// <param name="FadeFactor">The palette is each target colour faded towards white: channel 31 - (31 - c) x factor / 256 ($00:D2FF),
/// as the last fade step left it.</param>
/// <param name="RingRow">The ring's colour row in entries 16-31 (-1: the target's own, faded).</param>
/// <param name="Brightness">The screen's brightness ($1E00, as play left it).</param>
public sealed record ContinueView(bool GameOver, uint Score, uint HiScore, int CountdownDigit, int CreditDigit, int FadeFactor, int RingRow,
    IReadOnlyList<OamEntry> Sprites, int Brightness);

/// <summary>
/// The continue screen's drawing (mode 7 sub-states 4-8; docs/flow-findings.md section 7, docs/enemy-findings.md section 14): the
/// set-up draws the scores and CREDIT n; sub-state 7 fades the palette in from white; each countdown step ($00:A73E) runs and draws the
/// sparks (with continues left; $05:8F4C), copies the ring's next colour row, draws one random number (below 6: that spark starts),
/// counts down and draws the digit every 64 steps. <see cref="GameFlow"/> runs the timers; this class holds what the screen shows.
/// </summary>
public sealed class ContinueScreen(ContinueTables tables)
{
    private readonly (int State, int Count)[] _sparks = new (int, int)[6];
    private readonly List<OamEntry> _sprites = [];
    private bool _gameOver;
    private uint _score, _hiScore;
    private int _countdownDigit = -1, _creditDigit, _ringRow = -1;

    /// <summary>The fade factor the palette was last written with ($0E00's low byte in sub-states 3 and 7).</summary>
    public int FadeFactor { get; set; }

    /// <summary>The fade to white starts (sub-state 2): nothing of an earlier countdown stays (its ring colours, its sparks), so the first
    /// frame of the next continue screen shows only the palette as the fade left it.</summary>
    public void Hide()
    {
        _ringRow = -1;
        _countdownDigit = -1;
        Array.Clear(_sparks);
        _sprites.Clear();
    }

    /// <summary>$00:A4B3-$A6CF (sub-states 4-6): the objects cleared, the sparks placed (not running), the scores and CREDIT drawn.</summary>
    public void SetUp(int continues, uint score, uint hiScore)
    {
        _gameOver = continues == 0;
        _score = score;
        _hiScore = hiScore;
        _creditDigit = continues;
        _countdownDigit = -1;
        _ringRow = -1;
        Array.Clear(_sparks);
        _sprites.Clear();
    }

    /// <summary>One countdown step's drawing before its random draw: the sparks (with continues left) and the ring's row for
    /// <paramref name="ringStep"/> ($0E02 after its count).</summary>
    public void StepSparks(bool continuesLeft, int ringStep)
    {
        _sprites.Clear();
        if (continuesLeft)
            for (int k = 0; k < _sparks.Length; k++)
            {
                if (_sparks[k].State == 0) continue;
                if (++_sparks[k].Count == 0x3C) { _sparks[k] = (0, 0); continue; }
                var (x, y, set, variant) = tables.Sparks[k];
                foreach (var p in tables.SparkFrames[15 * set + ((_sparks[k].Count & 0x3C) >> 2)])
                {
                    // $02:B661 / $B6CE / $B738: X = x - dx x 128 - 16 (in 1/128 pixels: its +8 and -8 are not pixels), Y = Y high - dy
                    // - 16; the flip bits ORed in
                    int sx = (variant & 1) != 0 ? (ushort)(x - (p.Dx << 7) - 16) >> 7 : (ushort)(x + (p.Dx << 7)) >> 7;
                    // $05:91E7 (variant 0) reads Y in 1/128 pixels as X and skips a piece unless dy / 2 + Y high + 8 is below $78;
                    // the mirroring routines read Y's high byte in pixels
                    if (variant == 0 && ((p.Dy >> 1) + (y >> 8) + 8 & 0xFF) >= 0x78) continue;
                    int sy = variant == 0 ? ((y >> 7) + p.Dy) & 0xFF : ((y >> 8) + ((variant & 2) != 0 ? -p.Dy - 16 : p.Dy)) & 0xFF;
                    int word = p.Word | ((variant & 1) != 0 ? 0x4000 : 0) | ((variant & 2) != 0 ? 0x8000 : 0);
                    _sprites.Add(new OamEntry(sx, sy, (ushort)word, true));
                }
            }
        _ringRow = (ringStep & 0xF8) >> 3;
    }

    /// <summary>The countdown's random number ($00:A773): below 6 (of its low 5 bits) that spark starts (state 2; a running one runs on).</summary>
    public void Spark(ushort random)
    {
        int r = random & 0x1F;
        if (r < 6) _sparks[r].State = 2;
    }

    public void Digit(int digit) => _countdownDigit = digit;

    /// <summary>Start was taken: CREDIT shows one less ($00:A7E9).</summary>
    public void TakeCredit() => _creditDigit--;

    public ContinueView View(int brightness) =>
        new(_gameOver, _score, _hiScore, _countdownDigit, _creditDigit, FadeFactor, _ringRow, [.. _sprites], brightness);
}
