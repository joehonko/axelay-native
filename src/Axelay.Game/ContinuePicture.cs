using Axelay.Assets.Pack;
using Axelay.Core.Flow;

namespace Axelay.Game;

/// <summary>
/// The continue / game over screen's picture (M6 step 4): the pack's "continue" or "gameover" screen with the scores ($00:A876: six BCD
/// digits from word $0423 and $042D, leading zeros blank, the text's trailing 0 after them), the countdown digit (word $06D6) and CREDIT's
/// (word $075D), the palette faded from white by the view's factor ($00:D2FF) with the ring's colour row in entries 16-31, the sparks and
/// the brightness. BG1's vertical scroll is -1 (as in the dump at 17,700), BG2's 0; no colour maths.
/// </summary>
public sealed class ContinuePicture(Pack pack)
{
    private const int Digit = 0x3460, Blank = 0x3400;
    private readonly MenuPicture _continue = new(pack, "continue", new Dictionary<string, int> { ["bg1"] = -1 });
    private readonly MenuPicture _gameOver = new(pack, "gameover", new Dictionary<string, int> { ["bg1"] = -1 });
    private readonly ContinueCountdownFile _t = pack.ContinueCountdown();
    private readonly List<int> _target = pack.ReadJson<PaletteFile>(pack.Screen("continue").Palette).Raw;

    public MenuPicture Picture { get; private set; } = null!;

    public void Paint(ContinueView v)
    {
        Picture = v.GameOver ? _gameOver : _continue;
        Picture.ResetMaps();
        Score(0x0423, v.Score);
        Score(0x042D, v.HiScore);
        if (!v.GameOver)
        {
            if (v.CountdownDigit >= 0) Picture.Put(0x06D6, Digit + v.CountdownDigit);
            Picture.Put(0x075D, Digit + v.CreditDigit);
        }
        var palette = new int[256];
        for (int i = 0; i < 256; i++) palette[i] = Fade(_target[i], v.FadeFactor);
        if (v.RingRow >= 0) for (int i = 0; i < 16; i++) palette[16 + i] = _t.RingRows[v.RingRow][i];
        Picture.Compose(v.Sprites, null, v.Brightness, palette);
    }

    // $00:A89B: the digits from the top, blank until the first that is not 0 (all six blank for a score of 0)
    private void Score(int word, uint bcd)
    {
        bool shown = false;
        for (int i = 0; i < 6; i++)
        {
            int d = (int)(bcd >> (20 - 4 * i) & 0xF);
            shown |= d != 0;
            Picture.Put(word + i, shown ? Digit + d : Blank);
        }
    }

    /// <summary>$00:D2FF: each 5-bit channel 31 - (31 - c) x factor / 256 (rounded down): factor 0 white, 256 the colour.</summary>
    public static int Fade(int colour, int factor)
    {
        int Channel(int c) => 31 - ((31 - c) * factor >> 8);
        return Channel(colour & 31) | Channel(colour >> 5 & 31) << 5 | Channel(colour >> 10 & 31) << 10;
    }
}
