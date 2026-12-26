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
            "{ ..##. .#... .#... #.... .#... .#... ..##.", "} .##.. ...#. ...#. ....# ...#. ...#. .##..",
            "& .##.. #..#. #.#.. .#... #.#.# #..#. .##.#", "# .#.#. .#.#. ##### .#.#. ##### .#.#. .#.#.",
            "@ .###. #...# #.### #.#.# #.### #.... .###.", "$ ..#.. .#### #.#.. .###. ..#.# ####. ..#..",
            "; ..... .##.. .##.. ..... .##.. ..#.. .#...", "^ ..#.. .#.#. #...# ..... ..... ..... .....",
            "` .#... ..#.. ...#. ..... ..... ..... .....",
        ];
        var d = new Dictionary<char, string>();
        foreach (var line in g) d[line[0]] = line[2..].Replace(" ", "");
        // letters with accents (in folder names) are drawn as the plain letter
        string[] accented =
        [
            "AÀÁÂÃÄÅĀĂĄÆ", "CÇĆĈĊČ", "DÐĎĐ", "EÈÉÊËĒĔĖĘĚ", "GĜĞĠĢ", "HĤĦ", "IÌÍÎÏĨĪĬĮİ", "JĴ", "KĶ", "LĹĻĽĿŁ", "NÑŃŅŇ",
            "OÒÓÔÕÖØŌŎŐŒ", "RŔŖŘ", "SŚŜŞŠȘ", "TŢŤŦȚ", "UÙÚÛÜŨŪŬŮŰŲ", "WŴ", "YÝŶŸ", "ZŹŻŽ",
        ];
        foreach (var letters in accented)
            foreach (char ch in letters[1..])
            {
                d[ch] = d[letters[0]];
                d.TryAdd(char.ToLowerInvariant(ch), d[char.ToLowerInvariant(letters[0])]);
            }
        d['ß'] = d['s'];
        return d;
    }

    /// <summary>The picture of a character; '?' for one the font does not have, null for a space.</summary>
    private static string? Glyph(char ch) => ch == ' ' ? null : Font.TryGetValue(ch, out var glyph) ? glyph : Font['?'];

    private void DrawRow(string text, int x, int y, int scale, Color colour)
    {
        foreach (char ch in text)
        {
            if (Glyph(ch) is { } glyph)
                for (int i = 0; i < glyph.Length; i++)
                    if (glyph[i] == '#')
                        _batch.Draw(_white, new Rectangle(x + i % 5 * scale, y + i / 5 * scale, scale, scale), colour);
            x += MenuLayout.CharWidth * scale;
        }
    }

    /// <summary>Draws <paramref name="text"/> (upper-cased) at the top-left of a <paramref name="width"/> x <paramref name="height"/> window,
    /// on more than one line when it is wider than the window.</summary>
    public void Draw(string text, int width, int height)
    {
        int scale = MenuLayout.MessageScale(height), x0 = 8 * scale, y0 = 6 * scale, advance = MenuLayout.CharWidth * scale;
        var lines = FirstRunSetup.Wrap(text.ToUpperInvariant(), Math.Max(8, (width - x0) / advance)).ToList();
        if (lines.Count == 0) return;
        _batch.Begin(samplerState: SamplerState.PointClamp);
        _batch.Draw(_white, new Rectangle(x0 - 3 * scale, y0 - 3 * scale, lines.Max(l => l.Length) * advance + 5 * scale,
            (13 + (lines.Count - 1) * MenuLayout.RowHeight) * scale), new Color(0, 0, 0, 170));
        for (int i = 0; i < lines.Count; i++) DrawRow(lines[i], x0, y0 + i * MenuLayout.RowHeight * scale, scale, Color.White);
        _batch.End();
    }

    /// <summary>True when the font draws <paramref name="ch"/> (after upper-casing); a space draws nothing and counts as drawable.
    /// (Lower case has its own glyphs since M17 step 2, used only by <see cref="DrawMenu"/> with <c>keepCase</c>.)</summary>
    public static bool CanDraw(char ch) => ch == ' ' || Font.ContainsKey(char.ToUpperInvariant(ch));

    /// <summary>True when <see cref="DrawMenu"/> with <c>keepCase</c> draws <paramref name="ch"/> as it is (M17 step 2).</summary>
    public static bool CanDrawKeepingCase(char ch) => ch == ' ' || Font.ContainsKey(ch);

    /// <summary>Draws a centred panel of <paramref name="rows"/> (the options menu, <see cref="OptionsMenu.Rows"/>), each in its
    /// kind's colour: title gold, headings blue, the chosen item white, the others grey, the description pale green.
    /// <paramref name="keepCase"/> draws lower case as lower case (the first-run screen's file paths) instead of upper-casing.
    /// <see cref="MenuLayout"/> chooses the size, so that every row fits the window.</summary>
    public void DrawMenu(IReadOnlyList<MenuRow> rows, int width, int height, bool keepCase = false)
    {
        (int scale, rows) = MenuLayout.Fit(rows, width, height);
        int pw = Math.Min(MenuLayout.Width(rows) * scale, width), ph = Math.Min(MenuLayout.Height(rows) * scale, height);
        int px = (width - pw) / 2, py = (height - ph) / 2;
        _batch.Begin(samplerState: SamplerState.PointClamp);
        _batch.Draw(_white, new Rectangle(px, py, pw, ph), new Color(0, 0, 0, 215));
        for (int row = 0; row < rows.Count; row++)
        {
            var colour = rows[row].Kind switch
            {
                MenuRowKind.Title => new Color(255, 220, 90),
                MenuRowKind.Heading => new Color(120, 180, 255),
                MenuRowKind.Selected => Color.White,
                MenuRowKind.Description => new Color(170, 230, 170),
                _ => new Color(190, 190, 190),
            };
            DrawRow(keepCase ? rows[row].Text : rows[row].Text.ToUpperInvariant(), px + MenuLayout.MarginX * scale,
                py + (MenuLayout.MarginY + row * MenuLayout.RowHeight) * scale, scale, colour);
        }
        _batch.End();
    }

    public void Dispose()
    {
        _white.Dispose();
        _batch.Dispose();
    }
}
