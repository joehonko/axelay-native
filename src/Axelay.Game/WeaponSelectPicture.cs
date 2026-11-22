using Axelay.Assets.Pack;
using Axelay.Core.Flow;

namespace Axelay.Game;

/// <summary>
/// The weapon select's picture (M6 step 4): the pack's screen with what <see cref="WeaponSelectView"/> says the selection wrote, through
/// the tables of screens/weapon/selection.json: each place's 4 x 4 picture (lit: the cursor's palette), the name rows with their small
/// pictures, STAGE n, the preview and its label, the slot labels' colours, the sprites, the brightness. BG1's vertical scroll is -1
/// ($02:F2A0), BG2's and BG3's 0. After a stage clear the original keeps the stage's colours 208-255 (Hypothesis, step 2): the pack's
/// palette has the title's, which no part of this screen uses as far as the maps and sprites show.
/// </summary>
public sealed class WeaponSelectPicture(Pack pack)
{
    private readonly MenuPicture _picture = new(pack, "weapon", new Dictionary<string, int> { ["bg1"] = -1 });
    private readonly WeaponSelectionFile _t = pack.WeaponSelection();

    public MenuPicture Picture => _picture;

    public void Paint(WeaponSelectView v)
    {
        _picture.ResetMaps();
        var options = _t.Options[v.PanelStage];
        for (int s = 0; s < options.Count; s++)
            for (int o = 0; o < options[s].Count; o++)
            {
                int place = 4 * s + o, high = _t.Highs[(v.Lit[place] ? 2 : 0) + (o == 0 ? 0 : 1)], first = _t.Pictures[options[s][o]];
                for (int k = 0; k < 16; k++) _picture.Put(_t.Places[place] + k / 4 * 32 + k % 4, high << 8 | (first + k & 0xFF));
            }
        for (int s = 0; s < v.Names.Count; s++)
        {
            int id = v.Names[s];
            if (id < 0) continue;
            int at = 0x58C6 + 96 * s;
            var small = _t.SmallPictures[id][v.Confirmed[s] ? 1 : 0];
            for (int i = 0; i < 6; i++) _picture.Put(at + i / 3 * 32 + i % 3, small.Count == 6 ? small[i] : 0);
            for (int i = 0; i < 16; i++) _picture.Put(at + 5 + i, _t.Names[id][i] | 0x2000);
        }
        for (int i = 0; i < _t.StageCharacters.Count; i++) _picture.Put(_t.StageWord + i, _t.StageCharacters[i] | 0x2000);
        _picture.Put(_t.StageWord + 6, v.Stage + 2);
        if (v.Preview >= 0)
        {
            var preview = _t.Previews[_t.PreviewTypes[v.Preview]];
            for (int i = 0; i < preview.Count; i++) _picture.Put(_t.PreviewWord + i / 8 * 32 + i % 8, preview[i]);
        }
        if (v.Label >= 0) foreach (var pair in _t.Labels[v.Label]) _picture.Put(_t.LabelWord + pair[0], pair[1]);
        // $00:9655 and the interrupts $00:9268: above line $70 the sprites are on the sub screen only; colour maths add inside window 1
        // (the HDMA table); the current slot's row gets the fixed colour (7, 7, 7) from line $0E04 for $1F lines
        int bandTop = v.Band >= 0 ? 0x78 + 0x20 * v.Band : -1;
        _picture.Compose(v.Sprites, v.Colours, v.Brightness, math: new MenuMath(_t.Window, 0x70,
            y => bandTop >= 0 && y >= bandTop && y < bandTop + 0x1F ? 7 | 7 << 5 | 7 << 10 : 0));
    }
}
