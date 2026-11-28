using System.Collections.Concurrent;
using Axelay.Assets.Pack;
using Axelay.Core.Sound;
using Microsoft.Xna.Framework.Audio;

namespace Axelay.Game;

/// <summary>
/// The game's sound output (M7 step 4): an audio thread runs the emulated sound chip (<see cref="SoundFeed"/>) one video frame at a
/// time as the window posts them, and the window hands the finished frames to MonoGame's <see cref="DynamicSoundEffectInstance"/>
/// (32 kHz stereo, one buffer per frame, about 16.6 ms). The chip's work stays off the window's thread (a set upload takes 10-30 ms);
/// the buffers are submitted on the window's thread, where MonoGame also services them.
/// Latency: playback starts with <see cref="TargetBuffers"/> buffers queued (about 50 ms) and stays near that: each frame's samples are
/// stretched or squeezed by at most 0.5 % (linear interpolation; the audio filter, if any, is applied before) towards it, which also absorbs the 60 Hz screen lock (the logic then
/// makes 60 frames a second, not 60.0988). Far above it (a stall caught up), whole frames are dropped.
/// The host's freeze (P) pauses the output; the game's own pause does not (the original sends no command then and its music plays on).
/// <c>AXELAY_WAV=&lt;file.wav&gt;</c> also writes the chip's output (after the audio filter, before the stretching) to a file, for checks.
/// </summary>
public sealed class GameAudio : IDisposable
{
    public const int SampleRate = Axelay.Sound.SoundChip.SampleRate;
    /// <summary>Buffers (video frames of sound) queued at the device that the output aims for: 3, about 50 ms.</summary>
    public const int TargetBuffers = 3;
    /// <summary>Above this many queued buffers (about 133 ms) a ready frame is dropped instead of queued.</summary>
    public const int DropAbove = 8;
    private const double MaxStretch = 0.005;

    private readonly DynamicSoundEffectInstance _out;
    private readonly SoundFeed _feed;
    private readonly OutputStage _stage = new();
    private readonly Thread _thread;
    private readonly ConcurrentQueue<IReadOnlyList<SoundEvent>> _frames = new();
    private readonly ConcurrentQueue<short[]> _ready = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly BinaryWriter? _wav;
    private volatile bool _stop;
    private volatile string? _failure;
    private bool _started, _frozen;
    private double _ratio = 1, _phase;
    private short _lastL, _lastR;

    /// <summary>Frames dropped to bring the latency down (shown in the frame log).</summary>
    public int Dropped { get; private set; }

    /// <summary>The latency the output adds, in milliseconds: the sound queued at the device when this update's first frame was
    /// handed over, plus that frame (a new sound waits behind the queued ones).</summary>
    public double QueuedMs { get; private set; }
    private const double SoundPort60 = Axelay.Sound.SoundPort.StepRate;

    private GameAudio(Axelay.Assets.Pack.SoundBank bank)
    {
        _feed = new SoundFeed(bank);
        _out = new DynamicSoundEffectInstance(SampleRate, AudioChannels.Stereo);
        var wav = Environment.GetEnvironmentVariable("AXELAY_WAV");
        if (!string.IsNullOrEmpty(wav)) { _wav = new BinaryWriter(File.Create(wav)); _wav.Write(new byte[44]); }
        _thread = new Thread(Run) { IsBackground = true, Name = "Axelay sound", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>The output for the pack's sound sets, or null (no sound in the pack, or no audio device: the game runs silent).</summary>
    public static GameAudio? TryCreate(Pack pack)
    {
        var bank = pack.Sound();
        if (bank == null) { Console.WriteLine("sound: the pack has no sound sets; playing silent"); return null; }
        try { return new GameAudio(bank); }
        catch (Exception e) when (e is NoAudioHardwareException or InstancePlayLimitException or InvalidOperationException or TypeInitializationException)
        {
            Console.WriteLine($"sound: no audio output ({e.Message}); playing silent");
            return null;
        }
    }

    /// <summary>One video frame with the requests of the step that ran in it (empty on held frames). Window thread.</summary>
    public void Frame(IReadOnlyList<SoundEvent> events)
    {
        _frames.Enqueue(events);
        _signal.Release();
    }

    /// <summary>The output filter (from the settings); takes effect from the next frame the audio thread makes.</summary>
    public AudioFilter Filter { set => _stage.Mode = value; }

    /// <summary>The output volume, 0 to 1 (from the settings).</summary>
    public float Volume { set => _out.Volume = Math.Clamp(value, 0f, 1f); }

    /// <summary>The host's freeze: the output pauses at once (what is queued plays on when it ends). Window thread.</summary>
    public void Freeze(bool frozen)
    {
        _frozen = frozen;
        if (!_started) return;
        if (frozen) _out.Pause(); else _out.Resume();
    }

    /// <summary>Hands the finished frames to the device and adjusts the stretch towards <see cref="TargetBuffers"/>. Window thread,
    /// once per update.</summary>
    public void Update()
    {
        if (_failure is { } failure) { Console.WriteLine($"sound stopped: {failure}"); _failure = null; }
        int before = _out.PendingBufferCount;   // the low point: what is left of the queue when new frames come
        if (!_ready.IsEmpty) QueuedMs = (before + 1) * 1000.0 / SoundPort60;
        while (_ready.TryDequeue(out var samples))
        {
            if (_frozen) continue;   // frames stepped with N while frozen stay silent
            if (_out.PendingBufferCount > DropAbove) { Dropped++; continue; }
            var stretched = Stretch(samples);
            var bytes = new byte[stretched.Length * 2];
            Buffer.BlockCopy(stretched, 0, bytes, 0, bytes.Length);
            _out.SubmitBuffer(bytes);
        }
        if (!_started && !_frozen && _out.PendingBufferCount >= TargetBuffers) { _out.Play(); _started = true; }
        // the stretch: proportional to the distance of the low point from the target less the frame to come, slowly (the buffer
        // count moves in steps of one frame)
        double error = (TargetBuffers - 1 - before) / (double)TargetBuffers;
        double wanted = 1 + Math.Clamp(error * MaxStretch, -MaxStretch, MaxStretch);
        _ratio += (wanted - _ratio) * 0.05;
    }

    /// <summary>The frame's samples resampled to about length x ratio (linear interpolation, the phase carried across frames).</summary>
    private short[] Stretch(short[] input)
    {
        int frames = input.Length / 2;
        if (frames == 0) return input;
        double step = 1 / _ratio;
        int count = (int)((frames - _phase) / step);
        if (count <= 0) return [];
        var output = new short[count * 2];
        double pos = _phase;
        for (int i = 0; i < count; i++)
        {
            pos = _phase + i * step;
            int k = Math.Min((int)Math.Floor(pos), frames - 1);   // rounding can put the last position on the frame's end
            double f = pos - k;
            // position -1 is the previous frame's last sample (the phase can start before this frame's first)
            short l0 = k < 0 ? _lastL : input[k * 2], r0 = k < 0 ? _lastR : input[k * 2 + 1];
            short l1 = k + 1 < frames ? input[(k + 1) * 2] : input[(frames - 1) * 2];
            short r1 = k + 1 < frames ? input[(k + 1) * 2 + 1] : input[(frames - 1) * 2 + 1];
            output[i * 2] = (short)Math.Round(l0 + (l1 - l0) * f);
            output[i * 2 + 1] = (short)Math.Round(r0 + (r1 - r0) * f);
        }
        _phase = Math.Clamp(_phase + count * step - frames, -1, 0);
        _lastL = input[(frames - 1) * 2];
        _lastR = input[(frames - 1) * 2 + 1];
        return output;
    }

    private void Run()
    {
        try
        {
            while (!_stop)
            {
                _signal.Wait(100);
                while (!_stop && _frames.TryDequeue(out var events))
                {
                    var samples = _stage.Process(_feed.Frame(events));
                    if (_wav != null) foreach (short s in samples) _wav.Write(s);
                    _ready.Enqueue(samples);
                }
            }
        }
        catch (Exception e)
        {
            _failure = e.Message;   // the game goes on silent
        }
    }

    public void Dispose()
    {
        _stop = true;
        _signal.Release();
        bool joined = _thread.Join(1000);
        _out.Stop();
        _out.Dispose();
        if (_wav != null && joined) FinishWav(_wav);   // never under the audio thread's feet (M14)
    }

    private static void FinishWav(BinaryWriter w)
    {
        int data = (int)w.BaseStream.Length - 44;
        w.Seek(0, SeekOrigin.Begin);
        w.Write("RIFF"u8); w.Write(36 + data); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(SampleRate); w.Write(SampleRate * 4);
        w.Write((short)4); w.Write((short)16);
        w.Write("data"u8); w.Write(data);
        w.Dispose();
        Console.WriteLine($"sound written ({data / 4 / (double)SampleRate:0.0} s)");
    }
}
