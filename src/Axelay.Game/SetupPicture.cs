using Axelay.Assets.Pack;
using Axelay.Core.Flow;

namespace Axelay.Game;

/// <summary>
/// The set-up screen's picture (M6 step 5): the pack's set-up screen with the lines as the screen's logic leaves them ($00:D97D-$DA8C):
/// every line's label and the values of lines 4-7 in base $3C00, then the cursor's line (and its value) in base $2000 with the cursor entry
/// $2025 at the line's first word, the four button pictures ($1E:FA48, three entries each at words $5915, $5935, $5955, $5975), the
/// brightness. BG1's vertical scroll is -1.
/// </summary>
public sealed class SetupPicture
{
    private static readonly string[] ValueTables = ["setup-triggerSpeed", "setup-level", "setup-sound", "setup-brightness"];
    private static readonly int[] ButtonWords = [0x5915, 0x5935, 0x5955, 0x5975];
    private readonly MenuPicture _picture;
    private readonly TextsFile _texts;

    public SetupPicture(Pack pack)
    {
        _picture = new MenuPicture(pack, "setup", new Dictionary<string, int> { ["bg1"] = -1 });
        _texts = pack.Texts()!;
    }

    public MenuPicture Picture => _picture;

    private List<string> Table(string name) => _texts.Tables.First(t => t.Name == name).Records;

    public void Paint(SetupView v)
    {
        _picture.ResetMaps();
        var lines = Table("setupLines");
        for (int line = 0; line < 9; line++)
        {
            Text(lines[line], 0x3C00);
            if (line is >= 4 and < 8) Text(Table(ValueTables[line - 4])[v.Values[line]], 0x3C00);
        }
        if (v.Cursor < lines.Count)
        {
            Text(lines[v.Cursor], 0x2000);
            if (v.Cursor is >= 4 and < 8) Text(Table(ValueTables[v.Cursor - 4])[v.Values[v.Cursor]], 0x2000);
            _picture.Put(_texts.Records[lines[v.Cursor]][0].Word, 0x2025);
        }
        var pictures = _texts.Tables.First(t => t.Name == "setupButtonPictures").Entries!;
        for (int b = 0; b < 4; b++)
            for (int i = 0; i < 3; i++) _picture.Put(ButtonWords[b] + i, pictures[v.Values[b]][i]);
        _picture.Compose([], null, v.Brightness);
    }

    private void Text(string key, int textBase)
    {
        foreach (var run in _texts.Records[key])
            for (int i = 0; i < run.Entries.Count; i++)
                _picture.Put(run.Word + i, run.Entries[i] >= 0x10000 ? run.Entries[i] & 0xFFFF : run.Entries[i] | textBase);
    }
}
