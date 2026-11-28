using System.Runtime.InteropServices;

namespace Axelay.Game;

/// <summary>
/// M12: tells Windows the game handles display scaling itself. Without it, a desktop scaled to 125% hands the game a smaller
/// screen (1536 x 864 for 1920 x 1080) and stretches the result, so the picture is blurred and the display filters get fewer
/// pixels per line. Must run before the window is made. The game runs as `dotnet Axelay.Game.dll`, so an app manifest would
/// belong to dotnet.exe and not apply; hence the call. `AXELAY_DPI=off` keeps the old behaviour.
/// </summary>
public static class DpiAwareness
{
    private static readonly IntPtr PerMonitorAwareV2 = new(-4);   // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    /// <summary>Returns what was done, for the log: "per-monitor", "system", "off" or "unavailable".</summary>
    public static string Enable()
    {
        if (!OperatingSystem.IsWindows()) return "unavailable";
        if (string.Equals(Environment.GetEnvironmentVariable("AXELAY_DPI"), "off", StringComparison.OrdinalIgnoreCase)) return "off";
        try
        {
            if (SetProcessDpiAwarenessContext(PerMonitorAwareV2)) return "per-monitor";
            return SetProcessDPIAware() ? "system" : "unavailable";
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            return "unavailable";
        }
    }
}
