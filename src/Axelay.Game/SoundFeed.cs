using Axelay.Assets.Pack;
using Axelay.Core.Sound;
using Axelay.Sound;

namespace Axelay.Game;

/// <summary>
/// Plays the game's sound requests on the emulated sound chip (M7 step 4; docs/sound-findings.md sections 5-7): one call per video
/// frame, with the requests of the logic step that ran in that frame (none on the frames a long step holds, GameFlow.StepFrames).
/// The order is the original's: the step's pushes, resets and loads at once as they came; a deferred load ($00:8115) after the step
/// (the idle loop, $00:8120), which empties the queue again, so pushes made after the request in the same step are lost as in the
/// original; then the next frame's interrupt: the sender ($00:9B82) and one frame of chip time. Framework-free and deterministic: the
/// same requests give the same samples.
/// </summary>
public sealed class SoundFeed
{
    /// <summary>Frames between the boot upload and the game's first step: the original's 3 (the driver needs them to start; a reload
    /// sooner is not answered, docs/sound-findings.md section 5).</summary>
    public const int BootFrames = 3;

    private readonly SoundPort _port;

    public SoundFeed(SoundBank bank)
    {
        _port = new SoundPort(bank);
        _port.Boot();
        for (int i = 0; i < BootFrames; i++) _port.Step();
        _port.Chip.TakeSamples();   // the boot's chip time is silence, and the console is still showing nothing
    }

    public SoundPort Port => _port;

    /// <summary>The set name of a list address in bank $01 ("$01:80FC").</summary>
    public static string SetName(int list) => $"$01:{list:X4}";

    /// <summary>One video frame: the step's requests (empty on held frames), then the sender and a frame of chip time. Returns the
    /// frame's samples (interleaved left/right, 32 kHz); the chip time of an upload is left out (the original's game stands still
    /// while it runs, and the driver plays nothing then).</summary>
    public short[] Frame(IReadOnlyList<SoundEvent> events)
    {
        bool deferred = false, loaded = false;
        foreach (var e in events)
        {
            switch (e.Kind)
            {
                case SoundEventKind.Push: _port.Push((byte)e.Value); break;
                case SoundEventKind.Reset: _port.ResetQueue(); break;
                case SoundEventKind.Load: _port.LoadSet(SetName(e.Value)); loaded = true; break;
                case SoundEventKind.LoadDeferred: _port.RequestLoad(SetName(e.Value)); deferred = true; break;
            }
        }
        if (deferred) loaded |= _port.RunDeferredLoad();
        if (loaded) _port.Chip.TakeSamples();
        _port.Step();
        return _port.Chip.TakeSamples();
    }
}
