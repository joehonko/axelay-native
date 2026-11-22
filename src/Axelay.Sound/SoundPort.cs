// SoundPort.cs: the game's side of the four sound ports, as the original's main-CPU code does it (bank $00, M7 step 2; disassembly
// read 2026-11-19, docs/sound-findings.md section 5): the boot upload through the boot ROM, set reloads through the driver's own
// receiver, and the per-frame command sender with its echo, resend and give-up rule. The main CPU is modelled as instantaneous:
// each port write happens at once and every wait for an echo runs the sound chip until the echo appears. The sound sets come from
// the pack (Axelay.Assets SoundBank), never the ROM.
using Axelay.Assets.Pack;

namespace Axelay.Sound;

public sealed class SoundPort
{
    /// <summary>Logic steps per second (SNES NTSC: 21,477,272.7 Hz / 357,368 per frame).</summary>
    public const double StepRate = 60.0988;
    // chip clocks per step as a fraction: 1,024,000 / 60.0988 = 10,240,000,000 / 600,988
    private const long StepClocksNumerator = 10_240_000_000, StepClocksDenominator = 600_988;
    /// <summary>A wait for an echo that takes longer than this (2 s of chip time) means the sound program does not answer.</summary>
    private const long EchoTimeout = 2 * SoundChip.ClockRate;
    private const byte LoadPendingMark = 0xFF;
    /// <summary>Chip clocks from an echo becoming visible to the main CPU's next port write. The original's main CPU is not instant:
    /// after the $FF echo of a reload, its kick reaches port 0 about 11 chip clocks later (65816 cycle count of $00:80E5-$80FE,
    /// SlowROM fetches), after the driver has cleared its input ports at +7 clocks (sound address $18A4); a write that came sooner
    /// would be wiped. 12 is that shortest path, used for every wait (Hypothesis: estimated from cycle counts, not measured; the
    /// byte loops are slower in the original, about 21 clocks per byte, which only changes how long an upload takes).</summary>
    private const int MainCpuLatency = 12;

    private readonly SoundBank _bank;
    private readonly byte[] _ring = new byte[256];       // the command queue ($7E:0100)
    private byte _read, _write;                           // its read and write indices ($42, $44)
    private int _pending;                                 // the command waiting for its echo, $FF while a load is pending ($40)
    private int _waitCount;                               // steps without the echo ($0384)
    private string? _deferredSet;                         // the list a deferred load will upload ($02AC)
    private long _steps;
    private long _uploadEnd, _stepsSinceUpload;           // chip clock at the end of the last upload, steps run since

    public SoundChip Chip { get; }

    /// <summary>Called when an upload has written its last byte, just before the final kick that starts the program at the given
    /// address (the moment log-sound.lua's images are taken, $00:8652).</summary>
    public Action<int>? UploadFinished;

    /// <summary>The start address the last upload sent ($0200 after the boot upload, $3700 after a reload).</summary>
    public int? LastStartAddress { get; private set; }

    /// <summary>The command bytes written to port 0 by the sender, in order, with the step they were sent in (resends excluded),
    /// as log-sound.lua logs them at $00:9BAC.</summary>
    public List<(long Step, byte Command)> Sent { get; } = [];

    public SoundPort(SoundBank bank)
    {
        _bank = bank;
        Chip = SoundChip.PowerOn(bank.BootRom);
    }

    /// <summary>True from a deferred load request until the load is done: nothing is sent meanwhile.</summary>
    public bool LoadPending => _pending == LoadPendingMark;

    /// <summary>Steps run so far.</summary>
    public long Steps => _steps;

    // ---- uploads ----

    /// <summary>The boot upload at power-on ($00:8CE9 -> $8137 -> $83EA): the boot set through the boot ROM's handshake ($00:85BD).</summary>
    public void Boot()
    {
        var blocks = _bank.Set(_bank.File.BootSet);
        // $00:85BD: wait for the boot ROM's ready signature $BBAA on ports 0/1, kick with $CC and port 1 = 1 (the boot ROM takes one
        // byte, port 1, at the address in ports 2/3), then the byte with index 0; the transfer counter starts at 1.
        WaitFor(() => Chip.PortOut[0] == 0xAA && Chip.PortOut[1] == 0xBB);
        Chip.PortIn[1] = 1;
        Chip.PortIn[0] = 0xCC;
        WaitEcho(0xCC);
        Chip.PortIn[0] = 0;
        WaitEcho(0);
        SendBlocks(blocks, counter: 1);
    }

    /// <summary>A load at once ($00:809A): the sender is blocked while it runs, then the queue is empty.</summary>
    public void LoadSet(string set)
    {
        _pending = LoadPendingMark;
        Reload(set);
        _pending = 0;
    }

    /// <summary>A deferred load ($00:8115): only blocks the sender and remembers the list; <see cref="RunDeferredLoad"/> loads it.</summary>
    public void RequestLoad(string set)
    {
        _pending = LoadPendingMark;
        _deferredSet = set;
    }

    /// <summary>The idle loop's part ($00:8120): when a load is pending, upload the remembered list, then empty the queue and free the
    /// sender. Returns whether it loaded.</summary>
    public bool RunDeferredLoad()
    {
        if (_pending != LoadPendingMark || _deferredSet == null) return false;
        Reload(_deferredSet);
        _deferredSet = null;
        _read = _write = 0;
        _pending = 0;
        return true;
    }

    /// <summary>$00:80A8: empty the queue, take the driver into its receiver ($00:80D4) and send the set.</summary>
    private void Reload(string set)
    {
        var blocks = _bank.Set(set);
        _read = _write = 0;
        // $00:80D4: $78 then $FF on port 0, each echoed; then ports 2/3 = $3700, port 1 = 1 and the $CC kick; then port 0 = 0.
        Chip.PortIn[0] = 0x78;
        WaitEcho(0x78);
        // the $FF loop ($00:80E2) writes $FF again on every pass while it waits: the driver clears its input ports right after
        // echoing $78 (control $F1 = $11 at sound address $18A4), which would wipe a single write
        Chip.PortIn[0] = 0xFF;
        WaitFor(() => Chip.PortOut[0] == 0xFF, () => Chip.PortIn[0] = 0xFF);
        Chip.PortIn[2] = 0x00;
        Chip.PortIn[3] = 0x37;
        Chip.PortIn[1] = 1;
        Chip.PortIn[0] = 0xCC;
        WaitEcho(0xCC);
        Chip.PortIn[0] = 0;
        WaitEcho(0);
        SendBlocks(blocks, counter: 1);
    }

    /// <summary>The block loop ($00:8406): per block the address kick ($00:85E8) and the bytes ($00:8549 raw, $00:860C after the
    /// ring decompressor: the same port traffic), then the start kick ($00:864E) with the last block's address.</summary>
    private void SendBlocks(List<SoundBank.Block> blocks, int counter)
    {
        foreach (var block in blocks)
        {
            // $00:85E8: ports 2/3 = destination, port 1 = 1, port 0 = counter + 1 (a jump in the counter starts a new block)
            Chip.PortIn[2] = (byte)block.Destination;
            Chip.PortIn[3] = (byte)(block.Destination >> 8);
            Chip.PortIn[1] = 1;
            byte kick = (byte)(counter + 1);
            Chip.PortIn[0] = kick;
            WaitEcho(kick);
            counter = 0;
            foreach (byte b in block.Data)
            {
                // port 1 = the byte, port 0 = the counter (one 16-bit write), wait for the counter's echo
                Chip.PortIn[1] = b;
                Chip.PortIn[0] = (byte)counter;
                WaitEcho((byte)counter);
                counter = (counter + 1) & 0xFF;
            }
        }
        // $00:864E: ports 2/3 = the last block's address (the program's start), port 1 = 0, port 0 = counter + 1; after the echo,
        // port 0 = 0 (not waited for)
        int start = blocks[^1].Destination;
        UploadFinished?.Invoke(start);
        Chip.PortIn[2] = (byte)start;
        Chip.PortIn[3] = (byte)(start >> 8);
        byte final = (byte)(counter + 1);
        Chip.PortIn[1] = 0;
        Chip.PortIn[0] = final;
        WaitEcho(final);
        Chip.PortIn[0] = 0;
        LastStartAddress = start;
        _uploadEnd = Chip.Clocks;
        _stepsSinceUpload = 0;
    }

    private void WaitEcho(byte value) => WaitFor(() => Chip.PortOut[0] == value);

    /// <summary>Runs the chip one instruction at a time until <paramref name="done"/>; <paramref name="eachPass"/> (optional) is a
    /// wait loop that also writes a port on every pass.</summary>
    private void WaitFor(Func<bool> done, Action? eachPass = null)
    {
        long limit = Chip.Clocks + EchoTimeout;
        while (!done())
        {
            if (Chip.Clocks > limit)
                throw new InvalidOperationException($"the sound program did not answer (pc ${Chip.Cpu.Pc:X4}, port 0 ${Chip.PortOut[0]:X2})");
            Chip.Step();
            eachPass?.Invoke();
        }
        long resume = Chip.Clocks + MainCpuLatency;
        while (Chip.Clocks < resume) { Chip.Step(); eachPass?.Invoke(); }
    }

    // ---- commands ----

    /// <summary>Adds a command to the queue as $00:9C0E stores it: when the ring is full the oldest entry is dropped. (The original's
    /// push also skips a command equal to the last one pushed in the same frame, $4C: that rule belongs to the game logic.)</summary>
    public void Push(byte command)
    {
        _ring[_write++] = command;
        if (_write == _read) _read++;
    }

    /// <summary>$00:9BD2 (at mode changes): the queue holds only $78, the announcement of a set reload.</summary>
    public void ResetQueue()
    {
        _ring[0] = 0x78;
        _read = 0;
        _write = 1;
    }

    /// <summary>Commands queued and not yet sent.</summary>
    public int Queued => (byte)(_write - _read);

    /// <summary>The per-frame sender $00:9B82 (once per NMI): while a load is pending nothing happens; a command whose echo is on
    /// port 0 is done and the next queued one is sent; without the echo the command is sent again every 4 frames, and after 64 frames
    /// it is given up (the next one goes out a frame later).</summary>
    public void SendFrame()
    {
        if (_pending == LoadPendingMark) return;
        if (_pending != 0)
        {
            if (Chip.PortOut[0] != _pending)
            {
                _waitCount++;
                if (_waitCount >= 64) { _pending = 0; _waitCount = 0; return; }
                if ((_waitCount & 3) == 0)
                {
                    // a 16-bit write: port 1 gets the byte above $40, $41, which the game keeps 0 (Hypothesis: no other writer seen)
                    Chip.PortIn[0] = (byte)_pending;
                    Chip.PortIn[1] = 0;
                }
                return;
            }
            _waitCount = 0;
            _pending = 0;
        }
        // ($4A, a command that jumps the queue, is set only by $00:9BE8, which nothing was found to call: not modelled)
        if (_read == _write) return;
        byte command = _ring[_read++];
        _pending = command;
        Chip.PortIn[0] = command;
        Sent.Add((_steps, command));
    }

    // ---- time ----

    /// <summary>One logic step: the sender (in the original's NMI), then the chip runs one step's time (1,024,000 / 60.0988 clocks,
    /// kept exact as a fraction). An upload adds its own chip time on top, as the original's game logic stands still while it runs:
    /// steps count on from where the upload ended.</summary>
    public void Step()
    {
        SendFrame();
        _steps++;
        _stepsSinceUpload++;
        RunTo(_uploadEnd + _stepsSinceUpload * StepClocksNumerator / StepClocksDenominator);
    }

    /// <summary>Runs the chip until its clock reaches the given count (nothing if it is already there).</summary>
    public void RunTo(long clocks)
    {
        while (Chip.Clocks < clocks) Chip.Step();
    }
}
