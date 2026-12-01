using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Axelay.Game;

/// <summary>A short message drawn over the window's top-left corner with a built-in 5x7 pixel font (upper case, digits and a few
/// symbols), so option changes (fullscreen, vsync, bend, rebinding) are readable without looking at the title bar.</summary>
public sealed class ToastOverlay(GraphicsDevice device) : IDisposable
{
    private readonly SpriteBatch _batch = new(device);
    private readonly Texture2D _white = MakeWhite(device);

    private static Texture2D MakeWhite(GraphicsDevice device)
    {
        var t = new Texture2D(device, 1, 1);
        t.SetData([Color.White]);
        return t;
    }

    private static readonly Dictionary<char, string> Font = Build();

    private static Dictionary<char, string> Build()
    {
        // 7 rows of 5 columns per glyph, '#' = lit
        string[] g =
        [
            "A .###. #...# #...# ##### #...# #...# #...#", "B ####. #...# #...# ####. #...# #...# ####.",
            "C .#### #.... #.... #.... #.... #.... .####", "D ####. #...# #...# #...# #...# #...# ####.",
            "E ##### #.... #.... ####. #.... #.... #####", "F ##### #.... #.... ####. #.... #.... #....",
            "G .#### #.... #.... #.### #...# #...# .###.", "H #...# #...# #...# ##### #...# #...# #...#",
            "I ##### ..#.. ..#.. ..#.. ..#.. ..#.. #####", "J ..### ...#. ...#. ...#. ...#. #..#. .##..",
            "K #...# #..#. #.#.. ##... #.#.. #..#. #...#", "L #.... #.... #.... #.... #.... #.... #####",
            "M #...# ##.## #.#.# #...# #...# #...# #...#", "N #...# ##..# #.#.# #..## #...# #...# #...#",
            "O .###. #...# #...# #...# #...# #...# .###.", "P ####. #...# #...# ####. #.... #.... #....",
            "Q .###. #...# #...# #...# #.#.# #..#. .##.#", "R ####. #...# #...# ####. #.#.. #..#. #...#",
            "S .#### #.... #.... .###. ....# ....# ####.", "T ##### ..#.. ..#.. ..#.. ..#.. ..#.. ..#..",
            "U #...# #...# #...# #...# #...# #...# .###.", "V #...# #...# #...# #...# #...# .#.#. ..#..",
            "W #...# #...# #...# #...# #.#.# ##.## #...#", "X #...# #...# .#.#. ..#.. .#.#. #...# #...#",
            "Y #...# #...# .#.#. ..#.. ..#.. ..#.. ..#..", "Z ##### ....# ...#. ..#.. .#... #.... #####",
            "0 .###. #...# #..## #.#.# ##..# #...# .###.", "1 ..#.. .##.. ..#.. ..#.. ..#.. ..#.. .###.",
            "2 .###. #...# ....# ...#. ..#.. .#... #####", "3 ####. ....# ....# .###. ....# ....# ####.",
            "4 ...#. ..##. .#.#. #..#. ##### ...#. ...#.", "5 ##### #.... ####. ....# ....# #...# .###.",
            "6 ..##. .#... #.... ####. #...# #...# .###.", "7 ##### ....# ...#. ..#.. .#... .#... .#...",
            "8 .###. #...# #...# .###. #...# #...# .###.", "9 .###. #...# #...# .#### ....# ...#. .##..",
            "( ...#. ..#.. .#... .#... .#... ..#.. ...#.", ") .#... ..#.. ...#. ...#. ...#. ..#.. .#...",
            "- ..... ..... ..... ##### ..... ..... .....", ". ..... ..... ..... ..... ..... .##.. .##..",
            ": ..... .##.. .##.. ..... .##.. .##.. .....", "/ ....# ...#. ...#. ..#.. .#... .#... #....",
            ", ..... ..... ..... ..... .##.. ..#.. .#...", "> #.... .#... ..#.. ...#. ..#.. .#... #....",
            "+ ..... ..#.. ..#.. ##### ..#.. ..#.. .....", "< ...#. ..#.. .#... #.... .#... ..#.. ...#.",
            "% ##..# ##.#. ...#. ..#.. .#... .#.## #..##",
            // M17 step 2: lower case and the symbols of file paths, for the first-run screen (paths are case-sensitive on Linux)
            "a ..... ..... .###. ....# .#### #...# .####", "b #.... #.... #.##. ##..# #...# #...# ####.",
            "c ..... ..... .###. #.... #.... #...# .###.", "d ....# ....# .##.# #..## #...# #...# .####",
            "e ..... ..... .###. #...# ##### #.... .###.", "f ..##. .#..# .#... ###.. .#... .#... .#...",
            "g ..... ..... .#### #...# .#### ....# .###.", "h #.... #.... #.##. ##..# #...# #...# #...#",
            "i ..#.. ..... .##.. ..#.. ..#.. ..#.. .###.", "j ...#. ..... ..##. ...#. ...#. #..#. .##..",
            "k #.... #.... #..#. #.#.. ##... #.#.. #..#.", "l .##.. ..#.. ..#.. ..#.. ..#.. ..#.. .###.",
            "m ..... ..... ##.#. #.#.# #.#.# #...# #...#", "n ..... ..... #.##. ##..# #...# #...# #...#",
            "o ..... ..... .###. #...# #...# #...# .###.", "p ..... ..... ####. #...# ####. #.... #....",
            "q ..... ..... .#### #...# .#### ....# ....#", "r ..... ..... #.##. ##..# #.... #.... #....",
            "s ..... ..... .###. #.... .###. ....# ####.", "t .#... .#... ###.. .#... .#... .#..# ..##.",
            "u ..... ..... #...# #...# #...# #..## .##.#", "v ..... ..... #...# #...# #...# .#.#. ..#..",
            "w ..... ..... #...# #...# #.#.# #.#.# .#.#.", "x ..... ..... #...# .#.#. ..#.. .#.#. #...#",
            "y ..... ..... #...# #...# .#### ....# .###.", "z ..... ..... ##### ...#. ..#.. .#... #####",
            "\\ #.....#... .#... ..#.. ...#. ...#. ....#", "_ ..... ..... ..... ..... ..... ..... #####",
            "~ ..... ..... .#... #.#.# ...#. ..... .....", "! ..#.. ..#.. ..#.. ..#.. ..#.. ..... ..#..",
            "' ..#.. ..#.. .#... ..... ..... ..... .....", "? .###. #...# ....# ...#. ..#.. ..... ..#..",
            "\" .#.#. .#.#. ..... ..... ..... ..... .....", "= ..... ..... ##### ..... ##### ..... .....",
            "[ .###. .#... .#... .#... .#... .#... .###.", "] .###. ...#. ...#. ...#. ...#. ...#. .###.",
        ];
        var d = new Dictionary<char, string>();
        foreach (var line in g) d[line[0]] = line[2..].Replace(" ", "");
        return d;
    }

    /// <summary>Draws <paramref name="text"/> (upper-cased) at the top-left of a <paramref name="width"/> x <paramref name="height"/> window.</summary>
    public void Draw(string text, int width, int height)
    {
        text = text.ToUpperInvariant();
        int scale = Math.Max(2, height / 300), x0 = 8 * scale, y0 = 6 * scale, advance = 6 * scale;
        int textWidth = text.Length * advance;
        _batch.Begin(samplerState: SamplerState.PointClamp);
        _batch.Draw(_white, new Rectangle(x0 - 3 * scale, y0 - 3 * scale, Math.Min(textWidth, width - x0) + 5 * scale, 13 * scale), new Color(0, 0, 0, 170));
        int x = x0;
        foreach (char ch in text)
        {
            if (Font.TryGetValue(ch, out var rows))
                for (int i = 0; i < rows.Length; i++)
                    if (rows[i] == '#')
                        _batch.Draw(_white, new Rectangle(x + i % 5 * scale, y0 + i / 5 * scale, scale, scale), Color.White);
            x += advance;
        }
        _batch.End();
    }

    /// <summary>True when the font draws <paramref name="ch"/> (after upper-casing); a space draws nothing and counts as drawable.
    /// (Lower case has its own glyphs since M17 step 2, used only by <see cref="DrawMenu"/> with <c>keepCase</c>.)</summary>
    public static bool CanDraw(char ch) => ch == ' ' || Font.ContainsKey(char.ToUpperInvariant(ch));

    /// <summary>True when <see cref="DrawMenu"/> with <c>keepCase</c> draws <paramref name="ch"/> as it is (M17 step 2).</summary>
    public static bool CanDrawKeepingCase(char ch) => ch == ' ' || Font.ContainsKey(ch);

    /// <summary>Draws a centred panel of <paramref name="rows"/> (the options menu, <see cref="OptionsMenu.Rows"/>), each in its
    /// kind's colour: title gold, headings blue, the chosen item white, the others grey, the description pale green.
    /// <paramref name="keepCase"/> draws lower case as lower case (the first-run screen's file paths) instead of upper-casing.</summary>
    public void DrawMenu(IReadOnlyList<MenuRow> rows, int width, int height, bool keepCase = false)
    {
        int scale = Math.Max(2, height / 300), advance = 6 * scale, rowHeight = 11 * scale;
        int chars = rows.Max(r => r.Text.Length);
        int pw = Math.Min(chars * advance + 12 * scale, width), ph = Math.Min(rows.Count * rowHeight + 8 * scale, height);
        int px = (width - pw) / 2, py = (height - ph) / 2;
        _batch.Begin(samplerState: SamplerState.PointClamp);
        _batch.Draw(_white, new Rectangle(px, py, pw, ph), new Color(0, 0, 0, 215));
        for (int row = 0; row < rows.Count; row++)
        {
            int x = px + 6 * scale, y = py + 4 * scale + row * rowHeight;
            var colour = rows[row].Kind switch
            {
                MenuRowKind.Title => new Color(255, 220, 90),
                MenuRowKind.Heading => new Color(120, 180, 255),
                MenuRowKind.Selected => Color.White,
                MenuRowKind.Description => new Color(170, 230, 170),
                _ => new Color(190, 190, 190),
            };
            foreach (char ch in keepCase ? rows[row].Text : rows[row].Text.ToUpperInvariant())
            {
                if (Font.TryGetValue(ch, out var glyph))
                    for (int i = 0; i < glyph.Length; i++)
                        if (glyph[i] == '#')
                            _batch.Draw(_white, new Rectangle(x + i % 5 * scale, y + i / 5 * scale, scale, scale), colour);
                x += advance;
            }
        }
        _batch.End();
    }

    public void Dispose()
    {
        _white.Dispose();
        _batch.Dispose();
    }
}
