namespace Axelay.Game;

/// <summary>How a panel of rows is drawn: the size of a font pixel, and the rows themselves (fewer and shorter in a very small window).</summary>
public readonly record struct MenuFit(int Scale, IReadOnlyList<MenuRow> Rows);

/// <summary>
/// Fits the options menu and the first-run screen (<see cref="ToastOverlay.DrawMenu"/>) into the window: the largest size of the
/// built-in font at which every row shows, up to the size used for messages. A window too small for that even at the smallest size (1x,
/// 256x224) gets the long lines wrapped and scrolls the items around the chosen one, with the description and key hint staying in view.
/// </summary>
public static class MenuLayout
{
    /// <summary>A character's and a row's size, and the panel's margins, in font pixels.</summary>
    public const int CharWidth = 6, RowHeight = 11, MarginX = 6, MarginY = 4;

    /// <summary>Font pixels between one row's letters and the next row's (not needed under the last row).</summary>
    private const int RowGap = 4;

    /// <summary>The size used for messages: about 1/300 of the window's height, at least 2.</summary>
    public static int MessageScale(int height) => Math.Max(2, height / 300);

    public static int Width(IReadOnlyList<MenuRow> rows) => rows.Max(r => r.Text.Length) * CharWidth + 2 * MarginX;
    public static int Height(IReadOnlyList<MenuRow> rows) => rows.Count * RowHeight - RowGap + 2 * MarginY;

    public static MenuFit Fit(IReadOnlyList<MenuRow> rows, int width, int height)
    {
        int scale = Math.Min(MessageScale(height), Math.Min(width / Width(rows), height / Height(rows)));
        if (scale >= 1) return new(scale, rows);

        int columns = Math.Max(8, (width - 2 * MarginX) / CharWidth), lines = Math.Max(3, (height - 2 * MarginY + RowGap) / RowHeight);
        int footerStart = 1 + rows.ToList().FindLastIndex(r => r.Kind is not (MenuRowKind.Description or MenuRowKind.Hint or MenuRowKind.Blank));
        var body = rows.Take(footerStart).SelectMany(r => Wrapped(r, columns)).ToList();
        var footer = new List<MenuRow>();
        foreach (var kind in new[] { MenuRowKind.Description, MenuRowKind.Hint })
        {
            var text = string.Join(" ", rows.Skip(footerStart).Where(r => r.Kind == kind).Select(r => r.Text.Trim()).Where(t => t.Length > 0));
            if (text.Length > 0) footer.AddRange(Wrapped(new(text, kind), columns));
        }
        if (footer.Count > 0) footer.Insert(0, new("", MenuRowKind.Blank));
        int room = Math.Max(1, lines - footer.Count);
        int chosen = Math.Max(0, body.FindIndex(r => r.Kind == MenuRowKind.Selected));
        int first = Math.Clamp(chosen - room / 2, 0, Math.Max(0, body.Count - room));
        return new(1, [.. body.Skip(first).Take(room), .. footer]);
    }

    private static IEnumerable<MenuRow> Wrapped(MenuRow row, int columns) =>
        row.Text.Length <= columns ? [row] : FirstRunSetup.Wrap(row.Text, columns).Select(line => row with { Text = line });
}
