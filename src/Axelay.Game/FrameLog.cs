using System.Diagnostics;
using System.Globalization;

namespace Axelay.Game;

/// <summary>
/// Frame-time log for finding stutters (M5 step 10b), switched on with <c>AXELAY_FRAMELOG=&lt;file.csv&gt;</c>; with
/// <c>AXELAY_FRAMELOG_SECONDS=&lt;n&gt;</c> the game quits by itself after n seconds (unattended runs). Per update: the
/// wall time, the gap since the previous update, steps run, garbage collections so far (generations 0-2), time in
/// Update, time in Draw (of which: the view and texture uploads, the composing draw calls), and the time from the end of Draw to the next update (mostly the wait for the screen in
/// Present), and the sound queued at the device (ms; M7 step 4) with the sound frames dropped so far. Recorded into a preallocated table (no allocation while playing) and written once at exit.
/// </summary>
public sealed class FrameLog
{
    private struct Row
    {
        public double Wall, Gap, UpdateMs, DrawMs, PresentMs, ViewMs, UploadMs, ComposeMs, AudioMs;
        public int Steps, Gc0, Gc1, Gc2, AudioDropped;
        public long Allocated;
    }

    private readonly string _path;
    private readonly Row[] _rows = new Row[60 * 60 * 30];   // 30 minutes at 60 Hz
    private readonly Stopwatch _clock;
    private int _count;
    private double _updateStart, _drawStart, _mark, _drawEnd = double.NaN, _last = double.NaN;

    public double QuitAfterSeconds { get; }

    private FrameLog(string path, double quitAfter, Stopwatch clock) => (_path, QuitAfterSeconds, _clock) = (path, quitAfter, clock);

    /// <summary>The log when the env switch is set, else null.</summary>
    public static FrameLog? FromEnvironment(Stopwatch clock)
    {
        var path = Environment.GetEnvironmentVariable("AXELAY_FRAMELOG");
        if (string.IsNullOrEmpty(path)) return null;
        double.TryParse(Environment.GetEnvironmentVariable("AXELAY_FRAMELOG_SECONDS"), NumberStyles.Float, CultureInfo.InvariantCulture, out var quit);
        return new FrameLog(Path.GetFullPath(path), quit, clock);
    }

    private double Now => _clock.Elapsed.TotalMilliseconds;

    public void BeginUpdate() => _updateStart = Now;

    /// <param name="audioMs">The sound queued at the device after the update (the output's latency, M7 step 4).</param>
    /// <param name="audioDropped">Sound frames dropped so far to bring the latency down.</param>
    public void EndUpdate(int steps, double audioMs = 0, int audioDropped = 0)
    {
        if (_count == _rows.Length) return;
        double end = Now;
        ref var r = ref _rows[_count];
        r.Wall = _updateStart / 1000;
        r.Gap = double.IsNaN(_last) ? 0 : _updateStart - _last;
        r.PresentMs = double.IsNaN(_drawEnd) ? 0 : _updateStart - _drawEnd;
        r.UpdateMs = end - _updateStart;
        r.Steps = steps;
        r.AudioMs = audioMs;
        r.AudioDropped = audioDropped;
        r.Gc0 = GC.CollectionCount(0);
        r.Gc1 = GC.CollectionCount(1);
        r.Gc2 = GC.CollectionCount(2);
        r.Allocated = GC.GetAllocatedBytesForCurrentThread();
        _last = _updateStart;
    }

    public void BeginDraw() => _drawStart = _mark = Now;

    /// <summary>Within Draw: the time since the previous mark goes to the upload (view and textures) or compose column.</summary>
    public void MarkView() { double now = Now; if (_count < _rows.Length) _rows[_count].ViewMs = now - _mark; _mark = now; }

    public void MarkUpload() { double now = Now; if (_count < _rows.Length) _rows[_count].UploadMs = now - _mark; _mark = now; }

    public void MarkCompose() { double now = Now; if (_count < _rows.Length) _rows[_count].ComposeMs = now - _mark; _mark = now; }

    public void EndDraw()
    {
        _drawEnd = Now;
        if (_count < _rows.Length) _rows[_count++].DrawMs = _drawEnd - _drawStart;
    }

    public void Write()
    {
        using var w = new StreamWriter(_path);
        w.WriteLine("wall_s,gap_ms,steps,update_ms,draw_ms,view_ms,upload_ms,compose_ms,present_ms,gc0,gc1,gc2,alloc_bytes,audio_ms,audio_dropped");
        for (int i = 0; i < _count; i++)
        {
            var r = _rows[i];
            w.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{r.Wall:0.0000},{r.Gap:0.000},{r.Steps},{r.UpdateMs:0.000},{r.DrawMs:0.000},{r.ViewMs:0.000},{r.UploadMs:0.000},{r.ComposeMs:0.000},{r.PresentMs:0.000},{r.Gc0},{r.Gc1},{r.Gc2},{r.Allocated},{r.AudioMs:0.0},{r.AudioDropped}"));
        }
        Console.WriteLine($"frame log: {_count} updates written to {_path} (direct texture uploads: {TextureUpload.Direct})");
    }
}
