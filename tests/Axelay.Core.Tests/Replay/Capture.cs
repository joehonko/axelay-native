using System.Globalization;

namespace Axelay.Core.Tests.Replay;

/// <summary>One recorded video frame from tools/mesen/log-player.lua.</summary>
public sealed record CaptureFrame(
    int Frame,
    int Segment,
    string Buttons,
    IReadOnlyDictionary<string, byte[]> Watch)
{
    public ushort Word(string name, int offset) =>
        (ushort)(Watch[name][offset] | Watch[name][offset + 1] << 8);

    /// <summary>The game's frame/logic-step counter ($0036, 16 bits).</summary>
    public ushort Counter => Word("frame_counter", 0);

    /// <summary>The joypad word the game uses ($0E70): low byte A X L R, high byte B Y Select Start Up Down Left Right.</summary>
    public ushort Joy => Word("joy", 0);

    /// <summary>Ship X in the original's units: word at offset 6 of the ship object record at $1000.</summary>
    public ushort ShipX => Word("ship_obj", 6);

    /// <summary>Ship Y: word at offset 8 of the ship object record.</summary>
    public ushort ShipY => Word("ship_obj", 8);

    /// <summary>Ship state byte (offset 2 of the ship record): 0 normal flight, 1 entering at the start, 2 seen while the ship ignores the buttons (probably hit).</summary>
    public byte ShipState => Watch["ship_obj"][2];
}

/// <summary>
/// Reader for the capture CSV written by tools/mesen/log-player.lua. Rows of kind "s" (one per frame) become frames;
/// each full-state row ("v": script start or a save-state load) starts a new segment, because the game state jumps there.
/// </summary>
public static class Capture
{
    public const string EnvironmentVariable = "AXELAY_CAPTURE_PLAYER";

    /// <summary>
    /// Path of the capture file: the file named by the environment variable, else the newest captures/player-*.csv found in the
    /// repository root (git-ignored folder). Null when neither exists, so the replay tests skip.
    /// </summary>
    public static string? FindFile()
    {
        var path = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(path)) return File.Exists(path) ? path : null;

        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (!File.Exists(Path.Combine(dir.FullName, "Axelay.slnx"))) continue;
            var captures = Path.Combine(dir.FullName, "captures");
            return Directory.Exists(captures)
                ? Directory.GetFiles(captures, "player-*.csv").OrderByDescending(f => f).FirstOrDefault()
                : null;
        }
        return null;
    }

    public static IReadOnlyList<CaptureFrame> Load(string path)
    {
        var frames = new List<CaptureFrame>();
        int segment = -1;
        foreach (var line in File.ReadLines(path))
        {
            // frame,kind,a,b  (b may contain commas? it does not: fields are separated by ';')
            var parts = line.Split(',', 4);
            if (parts.Length < 4 || parts[0] == "frame") continue;
            if (parts[1] == "v") { segment++; continue; }
            if (parts[1] != "s") continue;

            var watch = new Dictionary<string, byte[]>();
            var fields = parts[3].Split(';');
            for (int i = 1; i < fields.Length; i++)   // fields[0] is the pad-read column, not used (callbacks on $4218 do not fire)
            {
                var kv = fields[i].Split('=');
                watch[kv[0]] = Convert.FromHexString(kv[1]);
            }
            frames.Add(new CaptureFrame(int.Parse(parts[0], CultureInfo.InvariantCulture), Math.Max(segment, 0), parts[2], watch));
        }
        return frames;
    }
}
