// SoundChip.cs: the SNES sound chip as a whole: 64 KB RAM, the 64-byte boot ROM, the I/O registers at $F0-$FF (control, DSP
// address/data, the four ports to and from the main CPU, timers), the SPC700 and the DSP. Written in Spike E, moved here in M7
// step 2 with the boot-ROM path added. Register behaviour follows SNES_SPC.cpp from snes_spc 0.9.0 (Shay Green, LGPL 2.1+).
namespace Axelay.Sound;

public sealed class SoundChip : ISpcBus
{
    /// <summary>Processor cycles and DSP clocks per second (32 per output sample).</summary>
    public const int ClockRate = 1_024_000;
    /// <summary>Output samples per second (stereo).</summary>
    public const int SampleRate = ClockRate / 32;
    /// <summary>The boot ROM mapped at $FFC0-$FFFF while control bit 7 is set: waits for the main CPU's $CC kick and takes blocks
    /// of bytes through the ports. Not in the game ROM: the pack carries it (sound/boot.bin; the converter takes it from a dump of
    /// Mesen2's SPC ROM memory, tools/mesen/dump-spc-boot.lua).</summary>
    public const int BootRomLength = 64;
    private readonly byte[] _bootRom;

    public readonly byte[] Ram;
    public readonly Dsp Dsp;
    public readonly Spc700 Cpu;
    /// <summary>Ports as written by the main CPU (read by the sound program at $F4-$F7).</summary>
    public readonly byte[] PortIn = new byte[4];
    /// <summary>Ports as written by the sound program (read by the main CPU at $2140-$2143).</summary>
    public readonly byte[] PortOut = new byte[4];

    private sealed class Timer { public bool Enabled; public int Target, Divider, Counter, Prescale; public int Period; }
    private readonly Timer[] _timers = [new() { Period = 128 }, new() { Period = 128 }, new() { Period = 16 }];
    private int _dspAddr;
    private readonly byte[] _ramRegs = new byte[2];
    private bool _romEnabled;
    private int _debt;   // clocks Run ran past the requested time (paid back by the next Run; Step alone does not touch it)

    /// <summary>Clocks run since power-on or the snapshot.</summary>
    public long Clocks { get; private set; }

    /// <summary>Output samples, interleaved left/right, since the last <see cref="TakeSamples"/>.</summary>
    private readonly List<short> _samples = [];

    private SoundChip(byte[] ram, byte[] dspRegs, byte[] bootRom)
    {
        if (bootRom.Length != BootRomLength) throw new ArgumentException($"The boot ROM has {BootRomLength} bytes.", nameof(bootRom));
        _bootRom = (byte[])bootRom.Clone();
        Ram = ram;
        Dsp = new Dsp(Ram);
        Dsp.Load(dspRegs);
        Dsp.SampleOut = (l, r) => { _samples.Add(l); _samples.Add(r); };
        Cpu = new Spc700(this);
    }

    /// <summary>The chip at power-on: RAM cleared (on the console it holds noise, which the boot upload overwrites where the game
    /// uses it), the boot ROM enabled and running from its start at $FFC0, the DSP muted with echo off (FLG = $E0), timers off.</summary>
    public static SoundChip PowerOn(byte[] bootRom)
    {
        var dspRegs = new byte[128];
        dspRegs[0x6C] = 0xE0;
        var chip = new SoundChip(new byte[0x10000], dspRegs, bootRom);
        chip.Write(0xF1, 0xB0);   // control: boot ROM on, both port pairs cleared, timers off (as at reset)
        chip.Cpu.Pc = bootRom[0x3E] | bootRom[0x3F] << 8;
        chip.Cpu.Sp = 0xEF;
        chip.Cpu.Psw = 0x02;
        return chip;
    }

    /// <summary>The chip restored from a Mesen2 snapshot (the files log-sound.lua writes per upload: RAM, DSP registers and the
    /// spc.* keys of its text file).</summary>
    public static SoundChip FromSnapshot(byte[] ram, byte[] dspRegs, IReadOnlyDictionary<string, string> s, byte[] bootRom)
    {
        var chip = new SoundChip(ram, dspRegs, bootRom);
        int I(string k) => (int)double.Parse(s[k], System.Globalization.CultureInfo.InvariantCulture);
        var cpu = chip.Cpu;
        cpu.A = I("spc.a"); cpu.X = I("spc.x"); cpu.Y = I("spc.y"); cpu.Sp = I("spc.sp"); cpu.Pc = I("spc.pc"); cpu.Psw = I("spc.ps");
        for (int i = 0; i < 4; i++) { chip.PortIn[i] = (byte)I($"spc.cpuRegs[{i}]"); chip.PortOut[i] = (byte)I($"spc.outputReg[{i}]"); }
        chip._dspAddr = I("spc.dspReg");
        chip._ramRegs[0] = (byte)I("spc.ramReg[0]"); chip._ramRegs[1] = (byte)I("spc.ramReg[1]");
        chip._romEnabled = s["spc.romEnabled"] == "true";
        for (int t = 0; t < 3; t++)
        {
            var tm = chip._timers[t]; string p = $"spc.timer{t}.";
            tm.Enabled = s[p + "enabled"] == "true";
            tm.Target = I(p + "target");
            tm.Divider = I(p + "stage2") & 0xFF;      // Mesen: stage 2 = divider counting up to the target
            tm.Counter = I(p + "output") & 0x0F;      // 4-bit output counter
        }
        return chip;
    }

    /// <summary>True while the boot ROM is mapped at $FFC0-$FFFF.</summary>
    public bool BootRomEnabled => _romEnabled;

    public int Read(int addr)
    {
        if (addr >= 0xF0 && addr <= 0xFF)
        {
            switch (addr)
            {
                case 0xF2: return _dspAddr;
                case 0xF3: return Dsp.Read(_dspAddr & 0x7F);
                case 0xF4: case 0xF5: case 0xF6: case 0xF7: return PortIn[addr - 0xF4];
                case 0xF8: case 0xF9: return _ramRegs[addr - 0xF8];
                case 0xFD: case 0xFE: case 0xFF:
                {
                    var t = _timers[addr - 0xFD]; int v = t.Counter; t.Counter = 0; return v;
                }
                default: return 0;   // $F0, $F1, $FA-$FC are write-only
            }
        }
        if (addr >= 0xFFC0 && _romEnabled) return _bootRom[addr - 0xFFC0];
        return Ram[addr];
    }

    public void Write(int addr, int data)
    {
        Ram[addr] = (byte)data;   // writes always reach RAM, also under the registers and the boot ROM
        if (addr < 0xF0 || addr > 0xFF) return;
        switch (addr)
        {
            case 0xF1:
                if ((data & 0x10) != 0) { PortIn[0] = 0; PortIn[1] = 0; }
                if ((data & 0x20) != 0) { PortIn[2] = 0; PortIn[3] = 0; }
                for (int i = 0; i < 3; i++)
                {
                    bool en = (data >> i & 1) != 0;
                    if (en && !_timers[i].Enabled) { _timers[i].Divider = 0; _timers[i].Counter = 0; }
                    _timers[i].Enabled = en;
                }
                _romEnabled = (data & 0x80) != 0;
                break;
            case 0xF2: _dspAddr = data; break;
            case 0xF3: if (_dspAddr < 0x80) Dsp.Write(_dspAddr, data); break;
            case 0xF4: case 0xF5: case 0xF6: case 0xF7: PortOut[addr - 0xF4] = (byte)data; break;
            case 0xF8: case 0xF9: _ramRegs[addr - 0xF8] = (byte)data; break;
            case 0xFA: case 0xFB: case 0xFC: _timers[addr - 0xFA].Target = data; break;
        }
    }

    private void RunTimers(int clocks)
    {
        foreach (var t in _timers)
        {
            t.Prescale += clocks;
            while (t.Prescale >= t.Period)
            {
                t.Prescale -= t.Period;
                if (!t.Enabled) continue;
                t.Divider = (t.Divider + 1) & 0xFF;
                if (t.Divider == (t.Target & 0xFF)) { t.Divider = 0; t.Counter = (t.Counter + 1) & 0x0F; }
            }
        }
    }

    /// <summary>Runs one processor instruction with the timers and the DSP alongside; returns its clocks.</summary>
    public int Step()
    {
        int c = Cpu.Step();
        RunTimers(c);
        for (int i = 0; i < c; i++) Dsp.Clock();
        Clocks += c;
        return c;
    }

    /// <summary>Runs the processor, timers and DSP for the given number of clocks (an instruction that runs past the end is
    /// paid back by the next call).</summary>
    public void Run(long clocks)
    {
        long budget = clocks - _debt;
        while (budget > 0) budget -= Step();
        _debt = (int)-budget;
    }

    /// <summary>Number of stereo samples waiting.</summary>
    public int SampleCount => _samples.Count / 2;

    /// <summary>Takes the samples made so far (interleaved left/right) and clears the buffer.</summary>
    public short[] TakeSamples()
    {
        var s = _samples.ToArray();
        _samples.Clear();
        return s;
    }
}
