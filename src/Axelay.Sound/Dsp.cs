// Dsp.cs: S-DSP (the SNES sound chip's mixer: 8 voices of BRR samples, envelopes, Gaussian interpolation, noise, pitch
// modulation, echo with an 8-tap FIR). Written in Spike E, moved here in M7 step 2.
// C# port of SPC_DSP.cpp from snes_spc 0.9.0, Copyright (C) 2007 Shay Green, GNU LGPL 2.1 or later (personal project; see
// docs/decisions/0004). Structure and arithmetic follow the original clock by clock; one call of Clock() is one DSP clock
// (32 clocks per output sample, 1,024,000 clocks per second).
namespace Axelay.Sound;

public sealed class Dsp
{
    private const int BrrBufSize = 12, BrrBlockSize = 9, EchoHistSize = 8;
    private const int RMvolL = 0x0C, RMvolR = 0x1C, REvolL = 0x2C, REvolR = 0x3C, RKon = 0x4C, RKoff = 0x5C, RFlg = 0x6C,
        REndx = 0x7C, REfb = 0x0D, RPmon = 0x2D, RNon = 0x3D, REon = 0x4D, RDir = 0x5D, REsa = 0x6D, REdl = 0x7D, RFir = 0x0F;
    private const int VVolL = 0, VPitchL = 2, VPitchH = 3, VSrcn = 4, VAdsr0 = 5, VAdsr1 = 6, VGain = 7, VEnvx = 8, VOutx = 9;
    private enum EnvMode { Release, Attack, Decay, Sustain }

    private sealed class Voice
    {
        public readonly int[] Buf = new int[BrrBufSize * 2];
        public int BufPos, InterpPos, BrrAddr, BrrOffset = 1, Regs, Vbit, KonDelay, Env, HiddenEnv;
        public EnvMode EnvMode;
        public byte TEnvxOut;
    }

    private static readonly short[] Gauss =
    {
           0,   0,   0,   0,   0,   0,   0,   0,   0,   0,   0,   0,   0,   0,   0,   0,
           1,   1,   1,   1,   1,   1,   1,   1,   1,   1,   1,   2,   2,   2,   2,   2,
           2,   2,   3,   3,   3,   3,   3,   4,   4,   4,   4,   4,   5,   5,   5,   5,
           6,   6,   6,   6,   7,   7,   7,   8,   8,   8,   9,   9,   9,  10,  10,  10,
          11,  11,  11,  12,  12,  13,  13,  14,  14,  15,  15,  15,  16,  16,  17,  17,
          18,  19,  19,  20,  20,  21,  21,  22,  23,  23,  24,  24,  25,  26,  27,  27,
          28,  29,  29,  30,  31,  32,  32,  33,  34,  35,  36,  36,  37,  38,  39,  40,
          41,  42,  43,  44,  45,  46,  47,  48,  49,  50,  51,  52,  53,  54,  55,  56,
          58,  59,  60,  61,  62,  64,  65,  66,  67,  69,  70,  71,  73,  74,  76,  77,
          78,  80,  81,  83,  84,  86,  87,  89,  90,  92,  94,  95,  97,  99, 100, 102,
         104, 106, 107, 109, 111, 113, 115, 117, 118, 120, 122, 124, 126, 128, 130, 132,
         134, 137, 139, 141, 143, 145, 147, 150, 152, 154, 156, 159, 161, 163, 166, 168,
         171, 173, 175, 178, 180, 183, 186, 188, 191, 193, 196, 199, 201, 204, 207, 210,
         212, 215, 218, 221, 224, 227, 230, 233, 236, 239, 242, 245, 248, 251, 254, 257,
         260, 263, 267, 270, 273, 276, 280, 283, 286, 290, 293, 297, 300, 304, 307, 311,
         314, 318, 321, 325, 328, 332, 336, 339, 343, 347, 351, 354, 358, 362, 366, 370,
         374, 378, 381, 385, 389, 393, 397, 401, 405, 410, 414, 418, 422, 426, 430, 434,
         439, 443, 447, 451, 456, 460, 464, 469, 473, 477, 482, 486, 491, 495, 499, 504,
         508, 513, 517, 522, 527, 531, 536, 540, 545, 550, 554, 559, 563, 568, 573, 577,
         582, 587, 592, 596, 601, 606, 611, 615, 620, 625, 630, 635, 640, 644, 649, 654,
         659, 664, 669, 674, 678, 683, 688, 693, 698, 703, 708, 713, 718, 723, 728, 732,
         737, 742, 747, 752, 757, 762, 767, 772, 777, 782, 787, 792, 797, 802, 806, 811,
         816, 821, 826, 831, 836, 841, 846, 851, 855, 860, 865, 870, 875, 880, 884, 889,
         894, 899, 904, 908, 913, 918, 923, 927, 932, 937, 941, 946, 951, 955, 960, 965,
         969, 974, 978, 983, 988, 992, 997,1001,1005,1010,1014,1019,1023,1027,1032,1036,
        1040,1045,1049,1053,1057,1061,1066,1070,1074,1078,1082,1086,1090,1094,1098,1102,
        1106,1109,1113,1117,1121,1125,1128,1132,1136,1139,1143,1146,1150,1153,1157,1160,
        1164,1167,1170,1174,1177,1180,1183,1186,1190,1193,1196,1199,1202,1205,1207,1210,
        1213,1216,1219,1221,1224,1227,1229,1232,1234,1237,1239,1241,1244,1246,1248,1251,
        1253,1255,1257,1259,1261,1263,1265,1267,1269,1270,1272,1274,1275,1277,1279,1280,
        1282,1283,1284,1286,1287,1288,1290,1291,1292,1293,1294,1295,1296,1297,1297,1298,
        1299,1300,1300,1301,1302,1302,1303,1303,1303,1304,1304,1304,1304,1304,1305,1305,
    };

    private const int SimpleCounterRange = 2048 * 5 * 3;
    private static readonly int[] CounterRates =
    {
        SimpleCounterRange + 1, 2048, 1536, 1280, 1024, 768, 640, 512, 384, 320, 256, 192, 160, 128, 96, 80, 64, 48, 40, 32,
        24, 20, 16, 12, 10, 8, 6, 5, 4, 3, 2, 1,
    };
    private static readonly int[] CounterOffsets =
    {
        1, 0, 1040, 536, 0, 1040, 536, 0, 1040, 536, 0, 1040, 536, 0, 1040, 536, 0, 1040, 536, 0, 1040, 536, 0, 1040, 536, 0,
        1040, 536, 0, 1040, 0, 0,
    };

    private readonly byte[] _ram;
    private readonly byte[] _regs = new byte[128];
    private readonly Voice[] _voices = new Voice[8];
    private readonly int[,] _echoHist = new int[EchoHistSize * 2, 2];
    private int _echoHistPos, _everyOtherSample, _kon, _noise, _counter, _echoOffset, _echoLength, _phase, _newKon;
    private byte _endxBuf, _envxBuf, _outxBuf;
    private int _tPmon, _tNon, _tEon, _tDir, _tKoff, _tBrrNextAddr, _tAdsr0, _tBrrHeader, _tBrrByte, _tSrcn, _tEsa,
        _tEchoEnabled, _tDirAddr, _tPitch, _tOutput, _tLooped, _tEchoPtr;
    private readonly int[] _tMainOut = new int[2], _tEchoOut = new int[2], _tEchoIn = new int[2];

    /// <summary>Called with each finished stereo sample (32,000 per second).</summary>
    public Action<short, short>? SampleOut;

    public Dsp(byte[] ram)
    {
        _ram = ram;
        for (int i = 0; i < 8; i++) _voices[i] = new Voice { Vbit = 1 << i, Regs = i * 0x10 };
    }

    /// <summary>Loads register values (as after a snapshot) and resets the internal state, like SPC_DSP::load.</summary>
    public void Load(byte[] regs)
    {
        Array.Copy(regs, _regs, 128);
        foreach (var v in _voices)
        {
            Array.Clear(v.Buf); v.BufPos = v.InterpPos = v.BrrAddr = v.KonDelay = v.Env = v.HiddenEnv = 0;
            v.BrrOffset = 1; v.EnvMode = EnvMode.Release; v.TEnvxOut = 0;
        }
        _newKon = _regs[RKon]; _tDir = _regs[RDir]; _tEsa = _regs[REsa];
        _noise = 0x4000; _echoHistPos = 0; _everyOtherSample = 1; _echoOffset = 0; _phase = 0; _counter = 0;
    }

    public int Read(int addr) => _regs[addr & 0x7F];

    public void Write(int addr, int data)
    {
        _regs[addr] = (byte)data;
        switch (addr & 0x0F)
        {
            case VEnvx: _envxBuf = (byte)data; break;
            case VOutx: _outxBuf = (byte)data; break;
            case 0x0C:
                if (addr == RKon) _newKon = (byte)data;
                if (addr == REndx) { _endxBuf = 0; _regs[REndx] = 0; }
                break;
        }
    }

    private static int Clamp16(int v) => (short)v != v ? (v >> 31) ^ 0x7FFF : v;

    private int Interpolate(Voice v)
    {
        int offset = v.InterpPos >> 4 & 0xFF;
        int fwd = 255 - offset, rev = offset;
        int i = (v.InterpPos >> 12) + v.BufPos;
        int o = (Gauss[fwd] * v.Buf[i]) >> 11;
        o += (Gauss[fwd + 256] * v.Buf[i + 1]) >> 11;
        o += (Gauss[rev + 256] * v.Buf[i + 2]) >> 11;
        o = (short)o;
        o += (Gauss[rev] * v.Buf[i + 3]) >> 11;
        return Clamp16(o) & ~1;
    }

    private void RunCounters() { if (--_counter < 0) _counter = SimpleCounterRange - 1; }
    private int ReadCounter(int rate) => (_counter + CounterOffsets[rate]) % CounterRates[rate];

    private void RunEnvelope(Voice v)
    {
        int env = v.Env;
        if (v.EnvMode == EnvMode.Release)
        {
            if ((env -= 0x8) < 0) env = 0;
            v.Env = env;
            return;
        }
        int rate;
        int envData = _regs[v.Regs + VAdsr1];
        if ((_tAdsr0 & 0x80) != 0)
        {
            if (v.EnvMode >= EnvMode.Decay)
            {
                env--; env -= env >> 8;
                rate = envData & 0x1F;
                if (v.EnvMode == EnvMode.Decay) rate = (_tAdsr0 >> 3 & 0x0E) + 0x10;
            }
            else
            {
                rate = (_tAdsr0 & 0x0F) * 2 + 1;
                env += rate < 31 ? 0x20 : 0x400;
            }
        }
        else
        {
            envData = _regs[v.Regs + VGain];
            int mode = envData >> 5;
            if (mode < 4) { env = envData * 0x10; rate = 31; }
            else
            {
                rate = envData & 0x1F;
                if (mode == 4) env -= 0x20;
                else if (mode < 6) { env--; env -= env >> 8; }
                else
                {
                    env += 0x20;
                    if (mode > 6 && (uint)v.HiddenEnv >= 0x600) env += 0x8 - 0x20;
                }
            }
        }
        if ((env >> 8) == (envData >> 5) && v.EnvMode == EnvMode.Decay) v.EnvMode = EnvMode.Sustain;
        v.HiddenEnv = env;
        if ((uint)env > 0x7FF)
        {
            env = env < 0 ? 0 : 0x7FF;
            if (v.EnvMode == EnvMode.Attack) v.EnvMode = EnvMode.Decay;
        }
        if (ReadCounter(rate) == 0) v.Env = env;
    }

    private void DecodeBrr(Voice v)
    {
        int nybbles = _tBrrByte * 0x100 + _ram[(v.BrrAddr + v.BrrOffset + 1) & 0xFFFF];
        int header = _tBrrHeader;
        int pos = v.BufPos;
        if ((v.BufPos += 4) >= BrrBufSize) v.BufPos = 0;
        for (int end = pos + 4; pos < end; pos++, nybbles <<= 4)
        {
            int s = (short)nybbles >> 12;
            int shift = header >> 4;
            s = (s << shift) >> 1;
            if (shift >= 0xD) s = (s >> 25) << 11;
            int filter = header & 0x0C;
            int p1 = v.Buf[pos + BrrBufSize - 1];
            int p2 = v.Buf[pos + BrrBufSize - 2] >> 1;
            if (filter >= 8)
            {
                s += p1; s -= p2;
                if (filter == 8) { s += p2 >> 4; s += (p1 * -3) >> 6; }
                else { s += (p1 * -13) >> 7; s += (p2 * 3) >> 4; }
            }
            else if (filter != 0) { s += p1 >> 1; s += (-p1) >> 5; }
            s = Clamp16(s);
            s = (short)(s * 2);
            v.Buf[pos + BrrBufSize] = v.Buf[pos] = s;
        }
    }

    // ---- misc clocks ----
    private void Misc27() => _tPmon = _regs[RPmon] & 0xFE;
    private void Misc28() { _tNon = _regs[RNon]; _tEon = _regs[REon]; _tDir = _regs[RDir]; }
    private void Misc29() { if ((_everyOtherSample ^= 1) != 0) _newKon &= ~_kon; }
    private void Misc30()
    {
        if (_everyOtherSample != 0) { _kon = _newKon; _tKoff = _regs[RKoff]; }
        RunCounters();
        if (ReadCounter(_regs[RFlg] & 0x1F) == 0)
        {
            int feedback = (_noise << 13) ^ (_noise << 14);
            _noise = (feedback & 0x4000) ^ (_noise >> 1);
        }
    }

    // ---- voice clocks ----
    private void V1(Voice v) { _tDirAddr = _tDir * 0x100 + _tSrcn * 4; _tSrcn = _regs[v.Regs + VSrcn]; }
    private void V2(Voice v)
    {
        int entry = _tDirAddr;
        if (v.KonDelay == 0) entry += 2;
        _tBrrNextAddr = _ram[entry & 0xFFFF] | _ram[(entry + 1) & 0xFFFF] << 8;
        _tAdsr0 = _regs[v.Regs + VAdsr0];
        _tPitch = _regs[v.Regs + VPitchL];
    }
    private void V3a(Voice v) => _tPitch += (_regs[v.Regs + VPitchH] & 0x3F) << 8;
    private void V3b(Voice v)
    {
        _tBrrByte = _ram[(v.BrrAddr + v.BrrOffset) & 0xFFFF];
        _tBrrHeader = _ram[v.BrrAddr & 0xFFFF];
    }
    private void V3c(Voice v)
    {
        if ((_tPmon & v.Vbit) != 0) _tPitch += ((_tOutput >> 5) * _tPitch) >> 10;
        if (v.KonDelay != 0)
        {
            if (v.KonDelay == 5)
            {
                v.BrrAddr = _tBrrNextAddr; v.BrrOffset = 1; v.BufPos = 0; _tBrrHeader = 0;
            }
            v.Env = 0; v.HiddenEnv = 0;
            v.InterpPos = 0;
            if ((--v.KonDelay & 3) != 0) v.InterpPos = 0x4000;
            _tPitch = 0;
        }
        int output = Interpolate(v);
        if ((_tNon & v.Vbit) != 0) output = (short)(_noise * 2);
        _tOutput = (output * v.Env) >> 11 & ~1;
        v.TEnvxOut = (byte)(v.Env >> 4);
        if ((_regs[RFlg] & 0x80) != 0 || (_tBrrHeader & 3) == 1) { v.EnvMode = EnvMode.Release; v.Env = 0; }
        if (_everyOtherSample != 0)
        {
            if ((_tKoff & v.Vbit) != 0) v.EnvMode = EnvMode.Release;
            if ((_kon & v.Vbit) != 0) { v.KonDelay = 5; v.EnvMode = EnvMode.Attack; }
        }
        if (v.KonDelay == 0) RunEnvelope(v);
    }
    private void VoiceOutput(Voice v, int ch)
    {
        int amp = (_tOutput * (sbyte)_regs[v.Regs + VVolL + ch]) >> 7;
        _tMainOut[ch] = Clamp16(_tMainOut[ch] + amp);
        if ((_tEon & v.Vbit) != 0) _tEchoOut[ch] = Clamp16(_tEchoOut[ch] + amp);
    }
    private void V4(Voice v)
    {
        _tLooped = 0;
        if (v.InterpPos >= 0x4000)
        {
            DecodeBrr(v);
            if ((v.BrrOffset += 2) >= BrrBlockSize)
            {
                v.BrrAddr = (v.BrrAddr + BrrBlockSize) & 0xFFFF;
                if ((_tBrrHeader & 1) != 0) { v.BrrAddr = _tBrrNextAddr; _tLooped = v.Vbit; }
                v.BrrOffset = 1;
            }
        }
        v.InterpPos = (v.InterpPos & 0x3FFF) + _tPitch;
        if (v.InterpPos > 0x7FFF) v.InterpPos = 0x7FFF;
        VoiceOutput(v, 0);
    }
    private void V5(Voice v)
    {
        VoiceOutput(v, 1);
        int endxBuf = _regs[REndx] | _tLooped;
        if (v.KonDelay == 5) endxBuf &= ~v.Vbit;
        _endxBuf = (byte)endxBuf;
    }
    private void V6(Voice v) => _outxBuf = (byte)(_tOutput >> 8);
    private void V7(Voice v) { _regs[REndx] = _endxBuf; _envxBuf = v.TEnvxOut; }
    private void V8(Voice v) => _regs[v.Regs + VOutx] = _outxBuf;
    private void V9(Voice v) => _regs[v.Regs + VEnvx] = _envxBuf;
    private void V3(Voice v) { V3a(v); V3b(v); V3c(v); }
    private void V7V4V1(int i) { V7(_voices[i]); V1(_voices[i + 3]); V4(_voices[i + 1]); }
    private void V8V5V2(int i) { V8(_voices[i]); V5(_voices[i + 1]); V2(_voices[i + 2]); }
    private void V9V6V3(int i) { V9(_voices[i]); V6(_voices[i + 1]); V3(_voices[i + 2]); }

    // ---- echo clocks ----
    private int EchoFir(int i, int ch) => _echoHist[_echoHistPos + i, ch];
    private int CalcFir(int i, int ch) => (EchoFir(i + 1, ch) * (sbyte)_regs[RFir + i * 0x10]) >> 6;
    private void EchoRead(int ch)
    {
        int p = (_tEchoPtr + ch * 2) & 0xFFFF;
        int s = (short)(_ram[p] | _ram[(p + 1) & 0xFFFF] << 8);
        _echoHist[_echoHistPos, ch] = _echoHist[_echoHistPos + 8, ch] = s >> 1;
    }
    private void Echo22()
    {
        if (++_echoHistPos >= EchoHistSize) _echoHistPos = 0;
        _tEchoPtr = (_tEsa * 0x100 + _echoOffset) & 0xFFFF;
        EchoRead(0);
        _tEchoIn[0] = CalcFir(0, 0);
        _tEchoIn[1] = CalcFir(0, 1);
    }
    private void Echo23()
    {
        _tEchoIn[0] += CalcFir(1, 0) + CalcFir(2, 0);
        _tEchoIn[1] += CalcFir(1, 1) + CalcFir(2, 1);
        EchoRead(1);
    }
    private void Echo24()
    {
        _tEchoIn[0] += CalcFir(3, 0) + CalcFir(4, 0) + CalcFir(5, 0);
        _tEchoIn[1] += CalcFir(3, 1) + CalcFir(4, 1) + CalcFir(5, 1);
    }
    private void Echo25()
    {
        int l = _tEchoIn[0] + CalcFir(6, 0), r = _tEchoIn[1] + CalcFir(6, 1);
        l = (short)l; r = (short)r;
        l += (short)CalcFir(7, 0); r += (short)CalcFir(7, 1);
        _tEchoIn[0] = Clamp16(l) & ~1; _tEchoIn[1] = Clamp16(r) & ~1;
    }
    private int EchoOutput(int ch)
    {
        int o = (short)((_tMainOut[ch] * (sbyte)_regs[RMvolL + ch * 0x10]) >> 7) +
                (short)((_tEchoIn[ch] * (sbyte)_regs[REvolL + ch * 0x10]) >> 7);
        return Clamp16(o);
    }
    private void Echo26()
    {
        _tMainOut[0] = EchoOutput(0);
        int l = _tEchoOut[0] + (short)((_tEchoIn[0] * (sbyte)_regs[REfb]) >> 7);
        int r = _tEchoOut[1] + (short)((_tEchoIn[1] * (sbyte)_regs[REfb]) >> 7);
        _tEchoOut[0] = Clamp16(l) & ~1; _tEchoOut[1] = Clamp16(r) & ~1;
    }
    private void Echo27()
    {
        int l = _tMainOut[0], r = EchoOutput(1);
        _tMainOut[0] = 0; _tMainOut[1] = 0;
        if ((_regs[RFlg] & 0x40) != 0) { l = 0; r = 0; }
        SampleOut?.Invoke((short)l, (short)r);
    }
    private void Echo28() => _tEchoEnabled = _regs[RFlg];
    private void EchoWrite(int ch)
    {
        if ((_tEchoEnabled & 0x20) == 0)
        {
            int p = (_tEchoPtr + ch * 2) & 0xFFFF;
            _ram[p] = (byte)_tEchoOut[ch]; _ram[(p + 1) & 0xFFFF] = (byte)(_tEchoOut[ch] >> 8);
        }
        _tEchoOut[ch] = 0;
    }
    private void Echo29()
    {
        _tEsa = _regs[REsa];
        if (_echoOffset == 0) _echoLength = (_regs[REdl] & 0x0F) * 0x800;
        _echoOffset += 4;
        if (_echoOffset >= _echoLength) _echoOffset = 0;
        EchoWrite(0);
        _tEchoEnabled = _regs[RFlg];
    }
    private void Echo30() => EchoWrite(1);

    /// <summary>One DSP clock (the 32-step schedule of SPC_DSP's GEN_DSP_TIMING).</summary>
    public void Clock()
    {
        var v = _voices;
        switch (_phase)
        {
            case 0: V5(v[0]); V2(v[1]); break;
            case 1: V6(v[0]); V3(v[1]); break;
            case 2: V7V4V1(0); break;
            case 3: V8V5V2(0); break;
            case 4: V9V6V3(0); break;
            case 5: V7V4V1(1); break;
            case 6: V8V5V2(1); break;
            case 7: V9V6V3(1); break;
            case 8: V7V4V1(2); break;
            case 9: V8V5V2(2); break;
            case 10: V9V6V3(2); break;
            case 11: V7V4V1(3); break;
            case 12: V8V5V2(3); break;
            case 13: V9V6V3(3); break;
            case 14: V7V4V1(4); break;
            case 15: V8V5V2(4); break;
            case 16: V9V6V3(4); break;
            case 17: V1(v[0]); V7(v[5]); V4(v[6]); break;
            case 18: V8V5V2(5); break;
            case 19: V9V6V3(5); break;
            case 20: V1(v[1]); V7(v[6]); V4(v[7]); break;
            case 21: V8(v[6]); V5(v[7]); V2(v[0]); break;
            case 22: V3a(v[0]); V9(v[6]); V6(v[7]); Echo22(); break;
            case 23: V7(v[7]); Echo23(); break;
            case 24: V8(v[7]); Echo24(); break;
            case 25: V3b(v[0]); V9(v[7]); Echo25(); break;
            case 26: Echo26(); break;
            case 27: Misc27(); Echo27(); break;
            case 28: Misc28(); Echo28(); break;
            case 29: Misc29(); Echo29(); break;
            case 30: Misc30(); V3c(v[0]); Echo30(); break;
            case 31: V4(v[0]); V1(v[2]); break;
        }
        _phase = (_phase + 1) & 31;
    }
}
