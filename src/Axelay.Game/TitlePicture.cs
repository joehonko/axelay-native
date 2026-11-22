using Axelay.Assets.Pack;
using Axelay.Core.Flow;

namespace Axelay.Game;

/// <summary>
/// The title's picture (M6 step 5): the pack's title screen with the view's palette (rows 2 and 9 change in the fly-in, row 9 cycles at
/// the menu), BG2 (space) scrolled a line a step ($1E26), the gold sprite, and from fly-in state 4 on the texts (START / SET UP with the
/// cursor's line, the copyright lines, the TM mark, CREDIT and its digit, $1E60 + 1 at word $5B5D; after Start the digit shows $1E60:
/// one credit less, $00:9F52). BG1's vertical scroll is -1 ($1E22 - 1).
/// </summary>
public sealed class TitlePicture
{
    private readonly MenuPicture _picture;
    private readonly TextsFile _texts;
    private readonly List<string> _menu;
    private readonly ScreenFile _screen;

    public TitlePicture(Pack pack)
    {
        _picture = new MenuPicture(pack, "title", new Dictionary<string, int> { ["bg1"] = -1 });
        _texts = pack.Texts()!;
        _menu = _texts.Tables.First(t => t.Name == "titleMenu").Records;
        _screen = _picture.Screen;
    }

    public MenuPicture Picture => _picture;

    public void Paint(TitleView v, bool chosen)
    {
        _picture.ResetMaps();
        if (!v.MenuShown)
        {
            // before fly-in state 4 none of the texts is drawn: BG3 empty, the TM mark's entries blank
            Array.Clear(_picture.Maps["bg3"]);
            foreach (var use in _screen.Texts.Where(t => t.Base == 0x2B00))
                foreach (var run in _texts.Records[use.Text])
                    for (int i = 0; i < run.Entries.Count; i++) _picture.Put(run.Word + i, 0);
        }
        else
        {
            Text(_menu[v.Cursor], 0x2000);
            _picture.Put(0x5B5D, (chosen ? v.Credit : v.Credit + 1) | 0x2000);
        }
        _picture.SetVScroll("bg2", (short)v.Bg2Scroll);
        _picture.Compose(v.Sprites, null, v.Brightness, [.. v.Palette.Select(c => (int)c)]);
    }

    private void Text(string key, int textBase)
    {
        foreach (var run in _texts.Records[key])
            for (int i = 0; i < run.Entries.Count; i++)
                _picture.Put(run.Word + i, run.Entries[i] >= 0x10000 ? run.Entries[i] & 0xFFFF : run.Entries[i] | textBase);
    }
}
