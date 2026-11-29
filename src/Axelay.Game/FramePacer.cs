namespace Axelay.Game;

/// <summary>
/// Decides how many logic steps to run on each window update (from an earlier native port, its decision 0005; adapted
/// for Axelay in M2, the lock is a timing liberty to confirm in M2 step 7). Free: the SNES NTSC rate (60.0988 Hz) from the
/// clock, as before. Locked (when <see cref="Enabled"/>, vsync is on and the measured refresh rate is within 0.5% of
/// 60 Hz or 120 Hz): one step per refresh, or one every second refresh, so every logic frame is shown equally long. A
/// late refresh still owes its steps (rounded), so the game keeps to real time. Pure arithmetic on timestamps, no
/// framework; never affects what a step does, only when it runs.
/// </summary>
public sealed class FramePacer
{
    public const double SnesRate = 60.0988;
    /// <summary>Gaps longer than this (a window drag, a stall) are clamped instead of caught up.</summary>
    public const double MaxGap = 0.25;
    private const double Tolerance = 0.005;
    private const int Samples = 120, MinSamples = 60;

    private readonly double[] _gaps = new double[Samples];
    private readonly double[] _sorted = new double[Samples];
    private int _gapCount, _gapNext, _sinceMedian;
    private double _last = double.NaN, _free;
    private int _halfSteps;

    /// <summary>The option (on by default): lock to the screen when it runs at 60 or 120 Hz.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The measured time between refreshes (median of the last two seconds), 0 until known.</summary>
    public double RefreshSeconds { get; private set; }

    /// <summary>Refreshes per logic step when locked: 1 (60 Hz) or 2 (120 Hz); 0 = free.</summary>
    public int RefreshesPerStep { get; private set; }

    public bool Locked => RefreshesPerStep > 0;

    /// <summary>Logic steps per second right now: the screen's rate when locked, the SNES NTSC rate when free.</summary>
    public double StepRate => Locked ? 1 / (RefreshSeconds * RefreshesPerStep) : SnesRate;

    /// <summary>Steps to run for an update at <paramref name="now"/> (seconds). <paramref name="vsync"/>: the window waits for the screen.</summary>
    public int Advance(double now, bool vsync)
    {
        double gap = double.IsNaN(_last) ? 0 : Math.Clamp(now - _last, 0, MaxGap);
        _last = now;
        Measure(gap);
        int perStep = Enabled && vsync ? LockFor(RefreshSeconds) : 0;
        if (perStep != RefreshesPerStep)
        {
            RefreshesPerStep = perStep;
            (_free, _halfSteps) = (0, 0);
        }
        int result;
        if (!Locked)
        {
            _free += gap;
            result = (int)(_free * SnesRate);
            _free -= result / SnesRate;
            TickFraction = Math.Clamp(_free * SnesRate, 0, 1);
        }
        else
        {
            // Refreshes since the last update, rounded on their own (no carried remainder, which a slightly-off measurement
            // would turn into a stray 0 or 2): normally 1; a missed refresh owes 2.
            int refreshes = (int)Math.Floor(gap / RefreshSeconds + 0.5);
            if (RefreshesPerStep == 1) result = refreshes;
            else
            {
                _halfSteps += refreshes;
                result = _halfSteps / 2;
                _halfSteps -= result * 2;
            }
            // projected to the refresh this update's picture is shown on: at 60 Hz that refresh ends the step (1); at 120 Hz the
            // refresh a step runs on is half way to the next (0.5), the one after it ends it (1)
            TickFraction = RefreshesPerStep == 2 && _halfSteps == 0 ? 0.5 : 1;
        }
        if (result > 0) _settled = false;
        if (_settled) TickFraction = 1;
        return result;
    }

    /// <summary>
    /// How far the picture of this update is between the step before the newest and the newest, 0-1 (M16 step 4, decision 0008):
    /// the drawing blends (previous + (newest - previous) x fraction). Locked at 60 Hz always 1 (the picture is the console's);
    /// locked at 120 Hz 0.5 on the refresh a step runs, 1 on the next. Free (other refresh rates, vsync off): the time since the
    /// newest step was due, in steps, so the pictures are spread evenly in time (not projected a refresh ahead: a projection
    /// reaches past the newest step whenever the next one is due before the refresh, and clamping it there makes the motion
    /// uneven; the cost is up to one refresh more delay, milestone-16.md "Step 4 results"). 1 after <see cref="Reset"/> until a
    /// step runs. Long steps: <see cref="Spread"/>.
    /// </summary>
    public double TickFraction { get; private set; } = 1;

    /// <summary>The fraction for a step that lasts <paramref name="stepFrames"/> ticks (the original's long steps,
    /// <c>GameFlow.StepFrames</c>), <paramref name="ticksSinceStep"/> ticks after it ran: spread evenly over its ticks.</summary>
    public static double Spread(double tickFraction, int ticksSinceStep, int stepFrames) =>
        stepFrames <= 1 ? tickFraction : Math.Clamp((ticksSinceStep + tickFraction) / stepFrames, 0, 1);

    private bool _settled = true;

    /// <summary>Forget the timing (after a pause or when the window comes back): the next update starts afresh; the fraction is
    /// 1 until the next step runs.</summary>
    public void Reset()
    {
        _last = double.NaN;
        (_free, _halfSteps) = (0, 0);
        _settled = true;
        TickFraction = 1;
    }

    /// <summary>1 or 2 when a refresh interval is within the tolerance of 60 Hz or 120 Hz, else 0.</summary>
    public static int LockFor(double refreshSeconds)
    {
        if (refreshSeconds <= 0) return 0;
        if (Math.Abs(refreshSeconds * 60 - 1) < Tolerance) return 1;
        if (Math.Abs(refreshSeconds * 120 - 1) < Tolerance) return 2;
        return 0;
    }

    private void Measure(double gap)
    {
        if (gap is < 0.002 or > 0.1) return;   // the first update, a stall, or no vsync at all
        _gaps[_gapNext] = gap;
        _gapNext = (_gapNext + 1) % Samples;
        if (_gapCount < Samples) _gapCount++;
        if (_gapCount < MinSamples || ++_sinceMedian < 15 && RefreshSeconds > 0) return;
        _sinceMedian = 0;
        Array.Copy(_gaps, _sorted, _gapCount);
        Array.Sort(_sorted, 0, _gapCount);
        RefreshSeconds = _sorted[_gapCount / 2];
    }
}
