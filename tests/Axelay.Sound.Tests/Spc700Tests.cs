using Axelay.Sound;

namespace Axelay.Sound.Tests;

/// <summary>Processor checks with hand-computed results (flags of ADC/SBC/CMP, MUL, DIV, 16-bit ops, branches, CALL/RET):
/// the Spike E prototype's self-test (--selftest), kept as unit tests when the prototype was retired in M7 step 2.</summary>
public class Spc700Tests
{
    private sealed class Ram : ISpcBus
    {
        public readonly byte[] M = new byte[65536];
        public int Read(int a) => M[a];
        public void Write(int a, int d) => M[a] = (byte)d;
    }

    private static Spc700 Run(byte[] code, Action<Ram>? setup = null)
    {
        var ram = new Ram(); code.CopyTo(ram.M, 0x200);
        setup?.Invoke(ram);
        var cpu = new Spc700(ram) { Pc = 0x200, Sp = 0xEF };
        while (cpu.Pc < 0x200 + code.Length) cpu.Step();
        return cpu;
    }

    [Fact]
    public void AdcOverflow()
    {
        // MOV A,#$7F; CLRC; ADC A,#$01 -> $80, V and H set, C clear, N set
        var c = Run([0xE8, 0x7F, 0x60, 0x88, 0x01]);
        Assert.True(c.A == 0x80 && (c.Psw & 0x40) != 0 && (c.Psw & 0x08) != 0 && (c.Psw & 0x01) == 0 && (c.Psw & 0x80) != 0);
    }

    [Fact]
    public void SbcBorrow()
    {
        // MOV A,#$00; SETC; SBC A,#$01 -> $FF, C clear (borrow), N set
        var c = Run([0xE8, 0x00, 0x80, 0xA8, 0x01]);
        Assert.True(c.A == 0xFF && (c.Psw & 0x01) == 0 && (c.Psw & 0x80) != 0);
    }

    [Fact]
    public void CmpEqual()
    {
        // MOV A,#$05; CMP A,#$05 -> Z and C set
        var c = Run([0xE8, 0x05, 0x68, 0x05]);
        Assert.Equal(0x03, c.Psw & 0x03);
    }

    [Fact]
    public void Mul()
    {
        // MOV A,#$10; MOV Y,#$20; MUL YA -> $0200: A=0, Y=2
        var c = Run([0xE8, 0x10, 0x8D, 0x20, 0xCF]);
        Assert.True(c.A == 0x00 && c.Y == 0x02);
    }

    [Fact]
    public void Div()
    {
        // MOV A,#$64 (100); MOV Y,#$00; MOV X,#$07; DIV YA,X -> A=14, Y=2
        var c = Run([0xE8, 0x64, 0x8D, 0x00, 0xCD, 0x07, 0x9E]);
        Assert.True(c.A == 14 && c.Y == 2);
    }

    [Fact]
    public void IncwMovw()
    {
        // MOVW YA,$10 with $10/$11 = $34,$12; INCW $10; MOVW YA,$10 -> $1235
        var c = Run([0x3A, 0x10, 0xBA, 0x10], r => { r.M[0x10] = 0x34; r.M[0x11] = 0x12; });
        Assert.True(c.A == 0x35 && c.Y == 0x12);
    }

    [Fact]
    public void Subw()
    {
        // MOV A,#$00; MOV Y,#$10 ($1000); SUBW YA,$10 with $10/$11 = $01,$00 -> $0FFF, C set (no borrow), H clear
        var c = Run([0xE8, 0x00, 0x8D, 0x10, 0x9A, 0x10], r => { r.M[0x10] = 0x01; r.M[0x11] = 0x00; });
        Assert.True(c.A == 0xFF && c.Y == 0x0F && (c.Psw & 0x01) != 0 && (c.Psw & 0x08) == 0);
    }

    [Fact]
    public void DecBneLoop()
    {
        // MOV X,#$03; loop: DEC X; BNE loop -> X=0 (exercises the taken and not-taken branch)
        var c = Run([0xCD, 0x03, 0x1D, 0xD0, 0xFD]);
        Assert.Equal(0, c.X);
    }

    [Fact]
    public void Set1Bbs()
    {
        // SET1 $20.3; BBS $20.3,+2 (skips MOV A,#$11); MOV A,#$22
        var c = Run([0x62, 0x20, 0x63, 0x20, 0x02, 0xE8, 0x11, 0xE8, 0x22]);
        Assert.Equal(0x22, c.A);
    }

    [Fact]
    public void CallRet()
    {
        // CALL $0210; (at $0210: MOV A,#$42; RET) -> after the CALL the program counter is past it
        var ram = new Ram();
        new byte[] { 0x3F, 0x10, 0x02 }.CopyTo(ram.M, 0x200);
        new byte[] { 0xE8, 0x42, 0x6F }.CopyTo(ram.M, 0x210);
        var cpu = new Spc700(ram) { Pc = 0x200, Sp = 0xEF };
        for (int i = 0; i < 3; i++) cpu.Step();
        Assert.True(cpu.A == 0x42 && cpu.Pc == 0x203 && cpu.Sp == 0xEF);
    }
}
