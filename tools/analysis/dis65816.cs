// dis65816.cs: small linear 65816 disassembler for reading the Axelay ROM (LoROM addressing).
// Usage: dotnet build tools/analysis/dis65816.cs -o <dir>; dotnet <dir>/dis65816.dll <rom> <bank:addr hex> [count] [m x]
//   m, x: initial register widths, 1 = 8-bit, 0 = 16-bit (default 0 0, as in most of the game's code). REP/SEP update them
//   as the listing goes on. The tracking is linear (it does not follow branches), so after a branch target the widths may
//   be wrong: check the flags the Mesen trace reports (P register: bit 5 = M, bit 4 = X; set = 8-bit).
// Output is a research aid (rom-notes quotes snippets); game code is not transliterated from it.
using System.Text;

var rom = File.ReadAllBytes(args[0]);
var parts = args[1].Split(':');
int bank = Convert.ToInt32(parts[0], 16), addr = Convert.ToInt32(parts[1], 16);
int count = args.Length > 2 ? int.Parse(args[2]) : 40;
bool m8 = args.Length > 3 && args[3] == "1", x8 = args.Length > 4 && args[4] == "1";

// mnemonic and addressing mode per opcode
// modes: i implied, A accumulator, M imm (width by m), X imm (width by x), 1 imm8, d dp, dx dp,X, dy dp,Y, a abs, ax abs,X,
// ay abs,Y, l long, lx long,X, (d) , (dx) (dp,X), (dy) (dp),Y, [d], [dy] [dp],Y, (a) , (ax) (abs,X), [a], r rel8, R rel16,
// s sr,S, sy (sr,S),Y, b block move
string[] table = (
"BRK 1|ORA (dx)|COP 1|ORA s|TSB d|ORA d|ASL d|ORA [d]|PHP i|ORA M|ASL A|PHD i|TSB a|ORA a|ASL a|ORA l|" +
"BPL r|ORA (dy)|ORA (d)|ORA sy|TRB d|ORA dx|ASL dx|ORA [dy]|CLC i|ORA ay|INC A|TCS i|TRB a|ORA ax|ASL ax|ORA lx|" +
"JSR a|AND (dx)|JSL l|AND s|BIT d|AND d|ROL d|AND [d]|PLP i|AND M|ROL A|PLD i|BIT a|AND a|ROL a|AND l|" +
"BMI r|AND (dy)|AND (d)|AND sy|BIT dx|AND dx|ROL dx|AND [dy]|SEC i|AND ay|DEC A|TSC i|BIT ax|AND ax|ROL ax|AND lx|" +
"RTI i|EOR (dx)|WDM 1|EOR s|MVP b|EOR d|LSR d|EOR [d]|PHA i|EOR M|LSR A|PHK i|JMP a|EOR a|LSR a|EOR l|" +
"BVC r|EOR (dy)|EOR (d)|EOR sy|MVN b|EOR dx|LSR dx|EOR [dy]|CLI i|EOR ay|PHY i|TCD i|JML l|EOR ax|LSR ax|EOR lx|" +
"RTS i|ADC (dx)|PER R|ADC s|STZ d|ADC d|ROR d|ADC [d]|PLA i|ADC M|ROR A|RTL i|JMP (a)|ADC a|ROR a|ADC l|" +
"BVS r|ADC (dy)|ADC (d)|ADC sy|STZ dx|ADC dx|ROR dx|ADC [dy]|SEI i|ADC ay|PLY i|TDC i|JMP (ax)|ADC ax|ROR ax|ADC lx|" +
"BRA r|STA (dx)|BRL R|STA s|STY d|STA d|STX d|STA [d]|DEY i|BIT M|TXA i|PHB i|STY a|STA a|STX a|STA l|" +
"BCC r|STA (dy)|STA (d)|STA sy|STY dx|STA dx|STX dy|STA [dy]|TYA i|STA ay|TXS i|TXY i|STZ a|STA ax|STZ ax|STA lx|" +
"LDY X|LDA (dx)|LDX X|LDA s|LDY d|LDA d|LDX d|LDA [d]|TAY i|LDA M|TAX i|PLB i|LDY a|LDA a|LDX a|LDA l|" +
"BCS r|LDA (dy)|LDA (d)|LDA sy|LDY dx|LDA dx|LDX dy|LDA [dy]|CLV i|LDA ay|TSX i|TYX i|LDY ax|LDA ax|LDX ay|LDA lx|" +
"CPY X|CMP (dx)|REP 1|CMP s|CPY d|CMP d|DEC d|CMP [d]|INY i|CMP M|DEX i|WAI i|CPY a|CMP a|DEC a|CMP l|" +
"BNE r|CMP (dy)|CMP (d)|CMP sy|PEI (d)|CMP dx|DEC dx|CMP [dy]|CLD i|CMP ay|PHX i|STP i|JML [a]|CMP ax|DEC ax|CMP lx|" +
"CPX X|SBC (dx)|SEP 1|SBC s|CPX d|SBC d|INC d|SBC [d]|INX i|SBC M|NOP i|XBA i|CPX a|SBC a|INC a|SBC l|" +
"BEQ r|SBC (dy)|SBC (d)|SBC sy|PEA a|SBC dx|INC dx|SBC [dy]|SED i|SBC ay|PLX i|XCE i|JSR (ax)|SBC ax|INC ax|SBC lx").Split('|');
if (table.Length != 256) { Console.WriteLine("table error: " + table.Length); return; }

int Off(int b, int a) => (b & 0x7F) * 0x8000 + (a - 0x8000);
byte Rd(int b, int a) => rom[Off(b, a)];

for (int n = 0; n < count; n++)
{
    int start = addr;
    byte op = Rd(bank, addr++);
    var ent = table[op].Split(' ');
    string mn = ent[0], mode = ent.Length > 1 ? ent[1] : "i";
    string arg = "";
    int Byte() => Rd(bank, addr++);
    int Word() { int lo = Byte(); int hi = Byte(); return lo | hi << 8; }
    switch (mode)
    {
        case "i": break;
        case "A": arg = "A"; break;
        case "M": arg = m8 ? $"#${Byte():X2}" : $"#${Word():X4}"; break;
        case "X": arg = x8 ? $"#${Byte():X2}" : $"#${Word():X4}"; break;
        case "1": arg = $"#${Byte():X2}"; break;
        case "d": arg = $"${Byte():X2}"; break;
        case "dx": arg = $"${Byte():X2},X"; break;
        case "dy": arg = $"${Byte():X2},Y"; break;
        case "a": arg = $"${Word():X4}"; break;
        case "ax": arg = $"${Word():X4},X"; break;
        case "ay": arg = $"${Word():X4},Y"; break;
        case "l": { int w = Word(); arg = $"${Byte():X2}:{w:X4}"; break; }
        case "lx": { int w = Word(); arg = $"${Byte():X2}:{w:X4},X"; break; }
        case "(d)": arg = $"(${Byte():X2})"; break;
        case "(dx)": arg = $"(${Byte():X2},X)"; break;
        case "(dy)": arg = $"(${Byte():X2}),Y"; break;
        case "[d]": arg = $"[${Byte():X2}]"; break;
        case "[dy]": arg = $"[${Byte():X2}],Y"; break;
        case "(a)": arg = $"(${Word():X4})"; break;
        case "(ax)": arg = $"(${Word():X4},X)"; break;
        case "[a]": arg = $"[${Word():X4}]"; break;
        case "r": { int d = (sbyte)Byte(); arg = $"${(addr + d) & 0xFFFF:X4}"; break; }
        case "R": { int d = (short)Word(); arg = $"${(addr + d) & 0xFFFF:X4}"; break; }
        case "s": arg = $"${Byte():X2},S"; break;
        case "sy": arg = $"(${Byte():X2},S),Y"; break;
        case "b": { int dst = Byte(); int src = Byte(); arg = $"${src:X2},${dst:X2}"; break; }
    }
    if (mn == "REP" || mn == "SEP")
    {
        int v = Convert.ToInt32(arg.Substring(2), 16);
        bool set = mn == "SEP";
        if ((v & 0x20) != 0) m8 = set;
        if ((v & 0x10) != 0) x8 = set;
    }
    var bytes = new StringBuilder();
    for (int k = start; k < addr; k++) bytes.Append($"{Rd(bank, k):X2} ");
    Console.WriteLine($"{bank:X2}:{start:X4}  {bytes,-12} {mn} {arg}   ; m={(m8 ? 8 : 16)} x={(x8 ? 8 : 16)}");
}
