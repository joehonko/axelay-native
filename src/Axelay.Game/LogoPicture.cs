using Axelay.Assets.Pack;
using Axelay.Core.Flow;

namespace Axelay.Game;

/// <summary>
/// The Konami logo's picture (M6 step 5c; docs/flow-findings.md section 8): the pack's logo screen with what the animation changes.
/// BG2 (8 x 8 tiles, 64 x 64 map) holds the logo and BG1 (16 x 16 tiles, 64 x 64 map, only its first screen written) a curtain in
/// front of it: a field of tile 2 (colour 1, black until the end) below the beam, whose head (a 16 x 16 tile, four frames) and tail
/// slide in from the left (BG1's horizontal scroll, 8 a step) and then fall down the screen (BG1's vertical scroll, 2 a step) and
/// wipe the logo into view; the logo's colours come from the palette the logic rotates (the gold's bars), the backdrop and colour 1
/// rise to white at the end. Registers: BG1's vertical scroll is $1E22 - 1 (as the title's), BG2's is 0.
/// </summary>
public sealed class LogoPicture
{
    private readonly MenuPicture _picture;
    private readonly LogoFile _logo;

    public LogoPicture(Pack pack)
    {
        _picture = new MenuPicture(pack, "logo", new Dictionary<string, int>());
        _picture.SetLarge("bg1", 1024);
        _picture.SetWrap("bg2", 512);
        _logo = pack.Logo()!;
    }

    public MenuPicture Picture => _picture;

    public void Paint(LogoView v)
    {
        _picture.ResetMaps();
        if (v.Frame >= 0) _picture.Put(_logo.FrameWord, _logo.Frames[v.Frame][0]);
        _picture.SetHScroll("bg1", v.Scroll.Bg1H);
        _picture.SetVScroll("bg1", v.Scroll.Bg1V - 1);
        _picture.SetHScroll("bg2", v.Scroll.Bg2H);
        _picture.SetVScroll("bg2", 0);
        _picture.Compose([], null, v.Brightness, [.. v.Palette.Select(c => (int)c)]);
    }
}
