// Spc700.cs: the sound chip's processor (SPC700), one instruction per Step(). Written for this project in Spike E (M7 step 2 moved
// it here from the prototype). Instruction behaviour and cycle counts follow SnesSmp.cpp / SPC_CPU.h from snes_spc 0.9.0 (Shay Green,
// LGPL 2.1+), rewritten with explicit flags. Timing is per instruction (cycles at 1,024,000 per second).
namespace Axelay.Sound;

public interface ISpcBus
{
    int Read(int addr);
    void Write(int addr, int data);
}

public sealed class Spc700
{
    private const int N = 0x80, V = 0x40, P = 0x20, B = 0x10, H = 0x08, I = 0x04, Z = 0x02, C = 0x01;

    private static readonly byte[] PackedCycles =
    {
        0x28,0x47,0x34,0x36,0x26,0x54,0x54,0x68, 0x48,0x47,0x45,0x56,0x55,0x65,0x22,0x46,
        0x28,0x47,0x34,0x36,0x26,0x54,0x54,0x74, 0x48,0x47,0x45,0x56,0x55,0x65,0x22,0x38,
        0x28,0x47,0x34,0x36,0x26,0x44,0x54,0x66, 0x48,0x47,0x45,0x56,0x55,0x45,0x22,0x43,
        0x28,0x47,0x34,0x36,0x26,0x44,0x54,0x75, 0x48,0x47,0x45,0x56,0x55,0x55,0x22,0x36,
        0x28,0x47,0x34,0x36,0x26,0x54,0x52,0x45, 0x48,0x47,0x45,0x56,0x55,0x55,0x22,0xC5,
        0x38,0x47,0x34,0x36,0x26,0x44,0x52,0x44, 0x48,0x47,0x45,0x56,0x55,0x55,0x22,0x34,
        0x38,0x47,0x45,0x47,0x25,0x64,0x52,0x49, 0x48,0x47,0x56,0x67,0x45,0x55,0x22,0x83,
        0x28,0x47,0x34,0x36,0x24,0x53,0x43,0x40, 0x48,0x47,0x45,0x56,0x34,0x54,0x22,0x60,
    };
    private static readonly int[] Cycles = Unpack();
    private static int[] Unpack()
    {
        var c = new int[256];
        for (int i = 0; i < 128; i++) { c[i * 2] = PackedCycles[i] >> 4; c[i * 2 + 1] = PackedCycles[i] & 0x0F; }
        return c;
    }

    private readonly ISpcBus _bus;
    public int A, X, Y, Sp, Pc, Psw;
    public bool Stopped;

    public Spc700(ISpcBus bus) { _bus = bus; }

    private int Rd(int a) => _bus.Read(a & 0xFFFF);
    private void Wr(int a, int d) => _bus.Write(a & 0xFFFF, d & 0xFF);
    private int Fetch() { int v = Rd(Pc); Pc = (Pc + 1) & 0xFFFF; return v; }
    private int Fetch16() { int lo = Fetch(); return lo | Fetch() << 8; }
    private int Dp => (Psw & P) != 0 ? 0x100 : 0;
    private int DpAddr(int d) => Dp + (d & 0xFF);
    private int Rd16Dp(int d) => Rd(DpAddr(d)) | Rd(DpAddr(d + 1)) << 8;
    private void Push(int v) { Wr(0x100 + Sp, v); Sp = (Sp - 1) & 0xFF; }
    private int Pop() { Sp = (Sp + 1) & 0xFF; return Rd(0x100 + Sp); }
    private void Push16(int v) { Push(v >> 8); Push(v); }
    private int Pop16() { int lo = Pop(); return lo | Pop() << 8; }
    private void SetNZ(int v) { Psw = (Psw & ~(N | Z)) | (v & 0x80) | ((v & 0xFF) == 0 ? Z : 0); }
    private void SetC(bool c) => Psw = c ? Psw | C : Psw & ~C;
    private bool Cf => (Psw & C) != 0;

    private int Adc(int a, int b)
    {
        int r = a + b + (Cf ? 1 : 0);
        Psw &= ~(V | H | C);
        if (((~(a ^ b)) & (a ^ r) & 0x80) != 0) Psw |= V;
        if (((a ^ b ^ r) & 0x10) != 0) Psw |= H;
        if (r > 0xFF) Psw |= C;
        SetNZ(r);
        return r & 0xFF;
    }
    private int Sbc(int a, int b) => Adc(a, b ^ 0xFF);
    private void Cmp(int a, int b) { int r = a - b; SetC(r >= 0); SetNZ(r); }

    /// <summary>The six ALU operations by opcode row (0: OR, 1: AND, 2: EOR, 3: CMP, 4: ADC, 5: SBC).</summary>
    private int Alu(int row, int a, int b)
    {
        switch (row)
        {
            case 0: a |= b; SetNZ(a); return a;
            case 1: a &= b; SetNZ(a); return a;
            case 2: a ^= b; SetNZ(a); return a;
            case 3: Cmp(a, b); return a;
            case 4: return Adc(a, b);
            default: return Sbc(a, b);
        }
    }

    private int MemBit(out int addr, out int bit)
    {
        int w = Fetch16(); addr = w & 0x1FFF; bit = w >> 13;
        return Rd(addr) >> bit & 1;
    }

    /// <summary>Executes one instruction; returns the cycles it took.</summary>
    public int Step()
    {
        if (Stopped) return 2;
        int op = Fetch();
        int cycles = Cycles[op];
        int lo = op & 0x0F, hi = op >> 4;

        // ALU group: rows 0-5 (OR, AND, EOR, CMP, ADC, SBC) of columns 4-9
        if (hi <= 0xB && lo >= 4 && lo <= 9)
        {
            int row = hi >> 1; bool odd = (hi & 1) != 0;
            int addr, val;
            switch (lo, odd)
            {
                case (4, false): addr = DpAddr(Fetch()); A = Alu(row, A, Rd(addr)); return cycles;            // A,dp
                case (4, true): addr = DpAddr(Fetch() + X); A = Alu(row, A, Rd(addr)); return cycles;        // A,dp+X
                case (5, false): addr = Fetch16(); A = Alu(row, A, Rd(addr)); return cycles;                 // A,abs
                case (5, true): addr = Fetch16() + X; A = Alu(row, A, Rd(addr)); return cycles;              // A,abs+X
                case (6, false): A = Alu(row, A, Rd(DpAddr(X))); return cycles;                              // A,(X)
                case (6, true): addr = Fetch16() + Y; A = Alu(row, A, Rd(addr)); return cycles;              // A,abs+Y
                case (7, false): addr = Rd16Dp(Fetch() + X); A = Alu(row, A, Rd(addr)); return cycles;       // A,[dp+X]
                case (7, true): addr = Rd16Dp(Fetch()) + Y; A = Alu(row, A, Rd(addr)); return cycles;        // A,[dp]+Y
                case (8, false): A = Alu(row, A, Fetch()); return cycles;                                    // A,#imm
                case (8, true):                                                                              // dp,#imm
                    val = Fetch(); addr = DpAddr(Fetch());
                    { int r = Alu(row, Rd(addr), val); if (row != 3) Wr(addr, r); }
                    return cycles;
                case (9, false):                                                                             // dp,dp
                    val = Rd(DpAddr(Fetch())); addr = DpAddr(Fetch());
                    { int r = Alu(row, Rd(addr), val); if (row != 3) Wr(addr, r); }
                    return cycles;
                case (9, true):                                                                              // (X),(Y)
                    val = Rd(DpAddr(Y)); addr = DpAddr(X);
                    { int r = Alu(row, Rd(addr), val); if (row != 3) Wr(addr, r); }
                    return cycles;
            }
        }

        switch (op)
        {
            // ---- column 0: branches and flag operations ----
            case 0x00: return cycles;
            case 0x10: return Branch((Psw & N) == 0, cycles);
            case 0x20: Psw &= ~P; return cycles;
            case 0x30: return Branch((Psw & N) != 0, cycles);
            case 0x40: Psw |= P; return cycles;
            case 0x50: return Branch((Psw & V) == 0, cycles);
            case 0x60: Psw &= ~C; return cycles;
            case 0x70: return Branch((Psw & V) != 0, cycles);
            case 0x80: Psw |= C; return cycles;
            case 0x90: return Branch(!Cf, cycles);
            case 0xA0: Psw |= I; return cycles;
            case 0xB0: return Branch(Cf, cycles);
            case 0xC0: Psw &= ~I; return cycles;
            case 0xD0: return Branch((Psw & Z) == 0, cycles);
            case 0xE0: Psw &= ~(V | H); return cycles;
            case 0xF0: return Branch((Psw & Z) != 0, cycles);

            // ---- column 1: TCALL ----
            case 0x01: case 0x11: case 0x21: case 0x31: case 0x41: case 0x51: case 0x61: case 0x71:
            case 0x81: case 0x91: case 0xA1: case 0xB1: case 0xC1: case 0xD1: case 0xE1: case 0xF1:
            {
                int vec = 0xFFDE - hi * 2;
                Push16(Pc);
                Pc = Rd(vec) | Rd(vec + 1) << 8;
                return cycles;
            }

            // ---- column 2: SET1 / CLR1 dp.bit ----
            case 0x02: case 0x22: case 0x42: case 0x62: case 0x82: case 0xA2: case 0xC2: case 0xE2:
            case 0x12: case 0x32: case 0x52: case 0x72: case 0x92: case 0xB2: case 0xD2: case 0xF2:
            {
                int addr = DpAddr(Fetch()); int bit = 1 << (op >> 5);
                int v = Rd(addr);
                Wr(addr, (op & 0x10) != 0 ? v & ~bit : v | bit);
                return cycles;
            }

            // ---- column 3: BBS / BBC ----
            case 0x03: case 0x23: case 0x43: case 0x63: case 0x83: case 0xA3: case 0xC3: case 0xE3:
            case 0x13: case 0x33: case 0x53: case 0x73: case 0x93: case 0xB3: case 0xD3: case 0xF3:
            {
                int v = Rd(DpAddr(Fetch())); int rel = (sbyte)Fetch();
                bool set = (v >> (op >> 5) & 1) != 0;
                bool take = (op & 0x10) == 0 ? set : !set;
                if (take) Pc = (Pc + rel) & 0xFFFF; else cycles -= 2;
                return cycles;
            }

            // ---- MOV group (rows C-F of columns 4-9) ----
            case 0xC4: Wr(DpAddr(Fetch()), A); return cycles;
            case 0xD4: Wr(DpAddr(Fetch() + X), A); return cycles;
            case 0xC5: Wr(Fetch16(), A); return cycles;
            case 0xD5: Wr(Fetch16() + X, A); return cycles;
            case 0xC6: Wr(DpAddr(X), A); return cycles;
            case 0xD6: Wr(Fetch16() + Y, A); return cycles;
            case 0xC7: Wr(Rd16Dp(Fetch() + X), A); return cycles;
            case 0xD7: Wr(Rd16Dp(Fetch()) + Y, A); return cycles;
            case 0xC8: Cmp(X, Fetch()); return cycles;
            case 0xD8: Wr(DpAddr(Fetch()), X); return cycles;
            case 0xC9: Wr(Fetch16(), X); return cycles;
            case 0xD9: Wr(DpAddr(Fetch() + Y), X); return cycles;
            case 0xE4: A = Rd(DpAddr(Fetch())); SetNZ(A); return cycles;
            case 0xF4: A = Rd(DpAddr(Fetch() + X)); SetNZ(A); return cycles;
            case 0xE5: A = Rd(Fetch16()); SetNZ(A); return cycles;
            case 0xF5: A = Rd(Fetch16() + X); SetNZ(A); return cycles;
            case 0xE6: A = Rd(DpAddr(X)); SetNZ(A); return cycles;
            case 0xF6: A = Rd(Fetch16() + Y); SetNZ(A); return cycles;
            case 0xE7: A = Rd(Rd16Dp(Fetch() + X)); SetNZ(A); return cycles;
            case 0xF7: A = Rd(Rd16Dp(Fetch()) + Y); SetNZ(A); return cycles;
            case 0xE8: A = Fetch(); SetNZ(A); return cycles;
            case 0xF8: X = Rd(DpAddr(Fetch())); SetNZ(X); return cycles;
            case 0xE9: X = Rd(Fetch16()); SetNZ(X); return cycles;
            case 0xF9: X = Rd(DpAddr(Fetch() + Y)); SetNZ(X); return cycles;

            // ---- column A ----
            case 0x0A: { int b = MemBit(out _, out _); if (b != 0) Psw |= C; return cycles; }                 // OR1 C,m.b
            case 0x2A: { int b = MemBit(out _, out _); if (b == 0) Psw |= C; return cycles; }                 // OR1 C,/m.b
            case 0x4A: { int b = MemBit(out _, out _); if (b == 0) Psw &= ~C; return cycles; }                // AND1 C,m.b
            case 0x6A: { int b = MemBit(out _, out _); if (b != 0) Psw &= ~C; return cycles; }                // AND1 C,/m.b
            case 0x8A: { int b = MemBit(out _, out _); if (b != 0) Psw ^= C; return cycles; }                 // EOR1 C,m.b
            case 0xAA: { int b = MemBit(out _, out _); SetC(b != 0); return cycles; }                         // MOV1 C,m.b
            case 0xCA: { MemBit(out int a, out int bit); int v = Rd(a); Wr(a, (v & ~(1 << bit)) | ((Cf ? 1 : 0) << bit)); return cycles; }
            case 0xEA: { MemBit(out int a, out int bit); Wr(a, Rd(a) ^ (1 << bit)); return cycles; }          // NOT1 m.b
            case 0x1A: case 0x3A:                                                                             // DECW / INCW dp
            {
                int d = Fetch();
                int w = (Rd(DpAddr(d)) | Rd(DpAddr(d + 1)) << 8) + (op == 0x3A ? 1 : -1);
                Wr(DpAddr(d), w); Wr(DpAddr(d + 1), w >> 8);
                SetNZ16(w);
                return cycles;
            }
            case 0x5A:                                                                                        // CMPW YA,dp
            {
                int w = Rd16Dp(Fetch()); int ya = Y << 8 | A; int r = ya - w;
                SetC(r >= 0); SetNZ16(r);
                return cycles;
            }
            case 0x7A: case 0x9A:                                                                             // ADDW / SUBW YA,dp
            {
                int w = Rd16Dp(Fetch()); int ya = Y << 8 | A; int carryIn = 0;
                if (op == 0x9A) { w = ~w & 0xFFFF; carryIn = 1; }                                       // SUBW = add the complement + 1
                int r = ya + w + carryIn;
                Psw &= ~(V | H | C);
                if (r > 0xFFFF) Psw |= C;
                if (((~(ya ^ w)) & (ya ^ r) & 0x8000) != 0) Psw |= V;
                if (((ya ^ w ^ r) & 0x1000) != 0) Psw |= H;
                r &= 0xFFFF; A = r & 0xFF; Y = r >> 8; SetNZ16(r);
                return cycles;
            }
            case 0xBA: { int w = Rd16Dp(Fetch()); A = w & 0xFF; Y = w >> 8; SetNZ16(w); return cycles; }    // MOVW YA,dp
            case 0xDA: { int d = Fetch(); Wr(DpAddr(d), A); Wr(DpAddr(d + 1), Y); return cycles; }          // MOVW dp,YA
            case 0xFA: { int v = Rd(DpAddr(Fetch())); Wr(DpAddr(Fetch()), v); return cycles; }              // MOV dp,dp

            // ---- column B: shifts, INC/DEC dp, MOV with Y ----
            case 0x0B: { int a = DpAddr(Fetch()); Wr(a, Asl(Rd(a))); return cycles; }
            case 0x1B: { int a = DpAddr(Fetch() + X); Wr(a, Asl(Rd(a))); return cycles; }
            case 0x2B: { int a = DpAddr(Fetch()); Wr(a, Rol(Rd(a))); return cycles; }
            case 0x3B: { int a = DpAddr(Fetch() + X); Wr(a, Rol(Rd(a))); return cycles; }
            case 0x4B: { int a = DpAddr(Fetch()); Wr(a, Lsr(Rd(a))); return cycles; }
            case 0x5B: { int a = DpAddr(Fetch() + X); Wr(a, Lsr(Rd(a))); return cycles; }
            case 0x6B: { int a = DpAddr(Fetch()); Wr(a, Ror(Rd(a))); return cycles; }
            case 0x7B: { int a = DpAddr(Fetch() + X); Wr(a, Ror(Rd(a))); return cycles; }
            case 0x8B: { int a = DpAddr(Fetch()); int v = (Rd(a) - 1) & 0xFF; Wr(a, v); SetNZ(v); return cycles; }
            case 0x9B: { int a = DpAddr(Fetch() + X); int v = (Rd(a) - 1) & 0xFF; Wr(a, v); SetNZ(v); return cycles; }
            case 0xAB: { int a = DpAddr(Fetch()); int v = (Rd(a) + 1) & 0xFF; Wr(a, v); SetNZ(v); return cycles; }
            case 0xBB: { int a = DpAddr(Fetch() + X); int v = (Rd(a) + 1) & 0xFF; Wr(a, v); SetNZ(v); return cycles; }
            case 0xCB: Wr(DpAddr(Fetch()), Y); return cycles;
            case 0xDB: Wr(DpAddr(Fetch() + X), Y); return cycles;
            case 0xEB: Y = Rd(DpAddr(Fetch())); SetNZ(Y); return cycles;
            case 0xFB: Y = Rd(DpAddr(Fetch() + X)); SetNZ(Y); return cycles;

            // ---- column C ----
            case 0x0C: { int a = Fetch16(); Wr(a, Asl(Rd(a))); return cycles; }
            case 0x1C: A = Asl(A); return cycles;
            case 0x2C: { int a = Fetch16(); Wr(a, Rol(Rd(a))); return cycles; }
            case 0x3C: A = Rol(A); return cycles;
            case 0x4C: { int a = Fetch16(); Wr(a, Lsr(Rd(a))); return cycles; }
            case 0x5C: A = Lsr(A); return cycles;
            case 0x6C: { int a = Fetch16(); Wr(a, Ror(Rd(a))); return cycles; }
            case 0x7C: A = Ror(A); return cycles;
            case 0x8C: { int a = Fetch16(); int v = (Rd(a) - 1) & 0xFF; Wr(a, v); SetNZ(v); return cycles; }
            case 0x9C: A = (A - 1) & 0xFF; SetNZ(A); return cycles;
            case 0xAC: { int a = Fetch16(); int v = (Rd(a) + 1) & 0xFF; Wr(a, v); SetNZ(v); return cycles; }
            case 0xBC: A = (A + 1) & 0xFF; SetNZ(A); return cycles;
            case 0xCC: Wr(Fetch16(), Y); return cycles;
            case 0xDC: Y = (Y - 1) & 0xFF; SetNZ(Y); return cycles;
            case 0xEC: Y = Rd(Fetch16()); SetNZ(Y); return cycles;
            case 0xFC: Y = (Y + 1) & 0xFF; SetNZ(Y); return cycles;

            // ---- column D ----
            case 0x0D: Push(Psw); return cycles;
            case 0x1D: X = (X - 1) & 0xFF; SetNZ(X); return cycles;
            case 0x2D: Push(A); return cycles;
            case 0x3D: X = (X + 1) & 0xFF; SetNZ(X); return cycles;
            case 0x4D: Push(X); return cycles;
            case 0x5D: X = A; SetNZ(X); return cycles;
            case 0x6D: Push(Y); return cycles;
            case 0x7D: A = X; SetNZ(A); return cycles;
            case 0x8D: Y = Fetch(); SetNZ(Y); return cycles;
            case 0x9D: X = Sp; SetNZ(X); return cycles;
            case 0xAD: Cmp(Y, Fetch()); return cycles;
            case 0xBD: Sp = X; return cycles;
            case 0xCD: X = Fetch(); SetNZ(X); return cycles;
            case 0xDD: A = Y; SetNZ(A); return cycles;
            case 0xED: Psw ^= C; return cycles;
            case 0xFD: Y = A; SetNZ(Y); return cycles;

            // ---- column E ----
            case 0x0E: case 0x4E:                                                                             // TSET1 / TCLR1 abs
            {
                int a = Fetch16(); int v = Rd(a);
                SetNZ(A - v);
                Wr(a, op == 0x0E ? v | A : v & ~A);
                return cycles;
            }
            case 0x1E: Cmp(X, Rd(Fetch16())); return cycles;
            case 0x3E: Cmp(X, Rd(DpAddr(Fetch()))); return cycles;
            case 0x5E: Cmp(Y, Rd(Fetch16())); return cycles;
            case 0x7E: Cmp(Y, Rd(DpAddr(Fetch()))); return cycles;
            case 0x2E: case 0xDE:                                                                             // CBNE dp(+X),rel
            {
                int d = Fetch(); if (op == 0xDE) d += X;
                int v = Rd(DpAddr(d)); int rel = (sbyte)Fetch();
                if (v != A) Pc = (Pc + rel) & 0xFFFF; else cycles -= 2;
                return cycles;
            }
            case 0x6E:                                                                                        // DBNZ dp,rel
            {
                int a = DpAddr(Fetch()); int v = (Rd(a) - 1) & 0xFF; Wr(a, v); int rel = (sbyte)Fetch();
                if (v != 0) Pc = (Pc + rel) & 0xFFFF; else cycles -= 2;
                return cycles;
            }
            case 0xFE:                                                                                        // DBNZ Y,rel
            {
                Y = (Y - 1) & 0xFF; int rel = (sbyte)Fetch();
                if (Y != 0) Pc = (Pc + rel) & 0xFFFF; else cycles -= 2;
                return cycles;
            }
            case 0x8E: Psw = Pop(); return cycles;
            case 0xAE: A = Pop(); return cycles;
            case 0xCE: X = Pop(); return cycles;
            case 0xEE: Y = Pop(); return cycles;
            case 0x9E:                                                                                        // DIV YA,X
            {
                int ya = Y << 8 | A;
                Psw &= ~(H | V);
                if (Y >= X) Psw |= V;
                if ((Y & 15) >= (X & 15)) Psw |= H;
                int q, r;
                if (Y < X * 2) { q = ya / X; r = ya - q * X; }
                else { q = 255 - (ya - X * 0x200) / (256 - X); r = X + (ya - X * 0x200) % (256 - X); }
                A = q & 0xFF; Y = r & 0xFF; SetNZ(A);
                return cycles;
            }
            case 0xBE:                                                                                        // DAS
                if (A > 0x99 || !Cf) { A -= 0x60; Psw &= ~C; }
                if ((A & 0x0F) > 9 || (Psw & H) == 0) A -= 0x06;
                A &= 0xFF; SetNZ(A);
                return cycles;

            // ---- column F ----
            case 0x0F:                                                                                        // BRK
                Push16(Pc); Push(Psw); Psw = (Psw | B) & ~I;
                Pc = Rd(0xFFDE) | Rd(0xFFDF) << 8;
                return cycles;
            case 0x1F: { int a = (Fetch16() + X) & 0xFFFF; Pc = Rd(a) | Rd(a + 1) << 8; return cycles; }   // JMP [abs+X]
            case 0x2F: { int rel = (sbyte)Fetch(); Pc = (Pc + rel) & 0xFFFF; return cycles; }               // BRA
            case 0x3F: { int a = Fetch16(); Push16(Pc); Pc = a; return cycles; }                            // CALL
            case 0x4F: { int a = 0xFF00 | Fetch(); Push16(Pc); Pc = a; return cycles; }                    // PCALL
            case 0x5F: Pc = Fetch16(); return cycles;                                                         // JMP abs
            case 0x6F: Pc = Pop16(); return cycles;                                                           // RET
            case 0x7F: Psw = Pop(); Pc = Pop16(); return cycles;                                              // RETI
            case 0x8F: { int v = Fetch(); Wr(DpAddr(Fetch()), v); return cycles; }                          // MOV dp,#imm
            case 0x9F: A = ((A >> 4) | (A << 4)) & 0xFF; SetNZ(A); return cycles;                             // XCN
            case 0xAF: Wr(DpAddr(X), A); X = (X + 1) & 0xFF; return cycles;                                  // MOV (X)+,A
            case 0xBF: A = Rd(DpAddr(X)); X = (X + 1) & 0xFF; SetNZ(A); return cycles;                       // MOV A,(X)+
            case 0xCF: { int r = Y * A; A = r & 0xFF; Y = r >> 8; SetNZ(Y); return cycles; }               // MUL YA
            case 0xDF:                                                                                        // DAA
                if (A > 0x99 || Cf) { A += 0x60; Psw |= C; }
                if ((A & 0x0F) > 9 || (Psw & H) != 0) A += 0x06;
                A &= 0xFF; SetNZ(A);
                return cycles;
            case 0xEF: case 0xFF:                                                                             // SLEEP / STOP
                Stopped = true; Pc = (Pc - 1) & 0xFFFF;
                return cycles;
        }
        throw new InvalidOperationException($"unhandled opcode {op:X2} at {(Pc - 1) & 0xFFFF:X4}");
    }

    private int Branch(bool take, int cycles)
    {
        int rel = (sbyte)Fetch();
        if (take) { Pc = (Pc + rel) & 0xFFFF; return cycles; }
        return cycles - 2;
    }

    private void SetNZ16(int w)
    {
        w &= 0xFFFF;
        Psw = (Psw & ~(N | Z)) | (w >> 8 & 0x80) | (w == 0 ? Z : 0);
    }

    private int Asl(int v) { SetC((v & 0x80) != 0); v = (v << 1) & 0xFF; SetNZ(v); return v; }
    private int Rol(int v) { int c = Cf ? 1 : 0; SetC((v & 0x80) != 0); v = ((v << 1) | c) & 0xFF; SetNZ(v); return v; }
    private int Lsr(int v) { SetC((v & 1) != 0); v >>= 1; SetNZ(v); return v; }
    private int Ror(int v) { int c = Cf ? 0x80 : 0; SetC((v & 1) != 0); v = (v >> 1) | c; SetNZ(v); return v; }
}
