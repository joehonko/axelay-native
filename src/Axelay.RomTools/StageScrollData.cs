namespace Axelay.RomTools;

/// <summary>Speed ramp started by stage script sub-commands 24 (BG1) and 25 (BG2): add <see cref="Step"/> (1/256 px, signed)
/// to the speed each logic step until it equals <see cref="Target"/>.</summary>
public readonly record struct SpeedRamp(int Target, int Step);

/// <summary>Stage 1's scrolling data as the game keeps it in the ROM (docs/scroll-findings.md).</summary>
public sealed record StageScrollTables(
    int SkyLines,
    int SkyScroll,
    int[] CurveBg1,
    int[] CurveBg2,
    int StartSpeed,
    int Bg1SpeedAfterTrigger,
    int Bg2SpeedAfterTrigger,
    int TriggerDistance,
    SpeedRamp[] Ramps,
    int[] Backdrop,
    int[] Haze,
    int BrightnessBase,
    int FadeStepsPerLevel,
    int? Bg2StartSpeed = null,
    bool TriggerOnBg1 = false,
    int HorizontalRange = 0,
    int HorizontalBase = 0);

/// <summary>A side-view stage's scrolling data (stage 2, M5 step 3): speeds, trigger, ramps, the gradient (fixed colour per
/// screen line, BGR555) and the fade.</summary>
public sealed record SideScrollTables(
    int StartSpeed,
    int Bg1SpeedAfterTrigger,
    int Bg2SpeedAfterTrigger,
    int TriggerDistance,
    SpeedRamp[] Ramps,
    int[] Gradient,
    int BrightnessBase,
    int FadeStepsPerLevel);

/// <summary>Stage 4's scroll data: the side-view values plus its own trigger, camera start and colour cycle.</summary>
public sealed record Stage4ScrollTables(SideScrollTables Scroll, int Bg2StopDistance, int CameraStart, int[] Colours);

/// <summary>Stage 6's scroll data: the side-view values plus the operands of its two-part scroll routine (see Stage6PhaseData in the pack model).</summary>
public sealed record Stage6ScrollTables(SideScrollTables Scroll, int BaseStart, int BaseBg1Speed, int BaseBg2Speed, int BaseTrigger, int BaseBg2SpeedAfter, int MainOffSpeed, int MainOnSpeed, int Bg2StopPosition, int Bg2Creep);

/// <summary>
/// Reads stage 1's scroll and line-colour data (M2 research, docs/scroll-findings.md; every address read in the disassembly
/// and checked against headless captures): the per-line curves (0 on the sky lines, which use SkyScroll), the speeds, the speed ramps, the backdrop gradient and the
/// haze. Lines are screen lines 0-223.
/// </summary>
public static class StageScrollData
{
    public const int Lines = 224;

    /// <summary>Per-line ROM words the curves are built from by $00:ACD1 (BG1, BG2): curve[L] = (word[L] - L) &amp; $1FF.</summary>
    public const int CurveTableBg1 = 0x1BF8D2, CurveTableBg2 = 0x1BFA92;

    /// <summary>Immediate operands in $00:ACD1: the sky line count ($0320 = 32, at $00:ACD2) and the sky scroll value, low byte at
    /// $00:ACF8 ($C6) and high byte at $00:AD0F ($01).</summary>
    private const int SkyLinesOperand = 0x00ACD2, SkyLowOperand = 0x00ACF8, SkyHighOperand = 0x00AD0F;

    /// <summary>Start speed: every per-stage init sets both speeds to the same immediate ($00:E6D3, $E733, $E784, $E805, $E87C).</summary>
    private static readonly int[] StartSpeedOperands = [0x00E6D4, 0x00E734, 0x00E785, 0x00E806, 0x00E87D];

    /// <summary>Per-stage speeds loaded by $00:FAB7 once the trigger fires (4 bytes per stage: BG1, BG2), stage 1 first.</summary>
    private const int TriggerSpeeds = 0x018E7B;

    /// <summary>Stage 1's trigger ($00:FA41): BG2 travelled at least this many pixels (operand of CMP at $00:FA48).</summary>
    private const int TriggerDistanceOperand = 0x00FA49;

    /// <summary>Ramp table read by sub-commands 24/25 ($02:C22B/$C244), 4 bytes per entry, up to the next table at $01:E94D.</summary>
    private const int RampTable = 0x01E929, RampCount = 9;

    /// <summary>HDMA tables of the line colours: backdrop colour per line (channel 5 -> $2122, words; channel 4 sets palette
    /// address 0 every line) and stage 1's haze (copied to $7E:F400 by $00:DC52; channel 3 -> $2132, bytes).</summary>
    public const int BackdropTable = 0x1EFAB7, HazeTable = 0x01861A;

    /// <summary>Brightness fade-in $00:C908: target = 2 x setting ($1E5E) + base (operand of ADC at $00:C90E); the counter
    /// $035A rises by 1 per step and brightness = counter >> 3, so one level per 8 steps.</summary>
    private const int BrightnessBaseOperand = 0x00C90E;

    public static StageScrollTables Stage1(SnesRom rom)
    {
        int Byte(int address) => rom.Byte(address >> 16, address & 0xFFFF);
        int Word(int address) => rom.Word(address >> 16, address & 0xFFFF);

        int skyLines = Word(SkyLinesOperand);
        int[] Curve(int table) => Enumerable.Range(0, Lines).Select(l => l < skyLines ? 0 : (Word(table + 2 * l) - l) & 0x1FF).ToArray();

        var starts = StartSpeedOperands.Select(Word).Distinct().ToList();
        if (starts.Count != 1) throw new InvalidDataException("The per-stage inits set different start speeds.");

        var ramps = Enumerable.Range(0, RampCount)
            .Select(i => new SpeedRamp(Word(RampTable + 4 * i), (short)Word(RampTable + 4 * i + 2))).ToArray();

        return new StageScrollTables(
            SkyLines: skyLines,
            SkyScroll: Byte(SkyLowOperand) | Byte(SkyHighOperand) << 8,
            CurveBg1: Curve(CurveTableBg1),
            CurveBg2: Curve(CurveTableBg2),
            StartSpeed: starts[0],
            Bg1SpeedAfterTrigger: Word(TriggerSpeeds),
            Bg2SpeedAfterTrigger: Word(TriggerSpeeds + 2),
            TriggerDistance: Word(TriggerDistanceOperand),
            Ramps: ramps,
            Backdrop: ExpandHdma(rom, BackdropTable, 2),
            Haze: ExpandHdma(rom, HazeTable, 1),
            BrightnessBase: Word(BrightnessBaseOperand),
            FadeStepsPerLevel: 8);
    }

    /// <summary>Stage 3's trigger ($00:FA24; entry 2 of the table at $00:F9CD): it first stores BG2's start speed (operand of
    /// LDA at $00:FA24), then waits until BG1's travelled pixels reach the CMP operand at $00:FA31; the stage routine
    /// $00:CAA2 keeps the sideways scroll within the CMP operand at $00:CACF and adds the ADC operand at $00:CB11.</summary>
    private const int Stage3Bg2StartOperand = 0x00FA25, Stage3TriggerOperand = 0x00FA32, Stage3RangeOperand = 0x00CAD0, Stage3BaseOperand = 0x00CB12;

    /// <summary>Stage 3's haze ($00:DC52 copies $01:8664 for stage index 2) and sky table (HDMA channel 5, $1E:FB04).</summary>
    public const int Stage3HazeTable = 0x018664, Stage3BackdropTable = 0x1EFB04;

    /// <summary>Stage 3's scroll (M5 step 12c, docs/stage3-findings.md section 9): stage 1's curves, sky lines and ramps (the
    /// builders $00:ACD1 and $02:C22B do not depend on the stage), its own speeds, trigger, centring, haze and sky table.</summary>
    public static StageScrollTables Stage3(SnesRom rom)
    {
        int Word(int address) => rom.Word(address >> 16, address & 0xFFFF);
        var stage1 = Stage1(rom);
        return stage1 with
        {
            Bg1SpeedAfterTrigger = Word(TriggerSpeeds + 8),
            Bg2SpeedAfterTrigger = Word(TriggerSpeeds + 10),
            TriggerDistance = Word(Stage3TriggerOperand),
            Backdrop = ExpandHdma(rom, Stage3BackdropTable, 2),
            Haze = ExpandHdma(rom, Stage3HazeTable, 1),
            Bg2StartSpeed = Word(Stage3Bg2StartOperand),
            TriggerOnBg1 = true,
            HorizontalRange = Word(Stage3RangeOperand),
            HorizontalBase = Word(Stage3BaseOperand),
        };
    }

    /// <summary>Stage 5 (M5 step 12x, docs/stage5-findings.md section 9): its trigger is stage 1's ($00:FA41: entry 4 of the table at
    /// $00:F9CD), its speeds entry 4 of $01:8E7B, its haze $01:86A6 ($00:DC52) and its sky table $1E:FB59; curves, ramps and brightness
    /// as stage 1.</summary>
    public const int Stage5HazeTable = 0x0186A6, Stage5BackdropTable = 0x1EFB59;

    /// <summary>$00:DC52 copies $42 bytes of the haze table to $7E:F400 and the rest of that buffer is 0 (the table runs on into zeros).</summary>
    private const int Stage5HazeBytes = 0x42;

    public static StageScrollTables Stage5(SnesRom rom)
    {
        int Word(int address) => rom.Word(address >> 16, address & 0xFFFF);
        return Stage1(rom) with
        {
            Bg1SpeedAfterTrigger = Word(TriggerSpeeds + 16),
            Bg2SpeedAfterTrigger = Word(TriggerSpeeds + 18),
            Backdrop = ExpandHdma(rom, Stage5BackdropTable, 2),
            Haze = ExpandHdma(a => a < Stage5HazeBytes ? rom.Byte((Stage5HazeTable + a) >> 16, (Stage5HazeTable + a) & 0xFFFF) : 0, 1),
        };
    }

    /// <summary>Stage 5's colour rings (M5 step 12x): five words each, cycled by $00:CDB8 into entries 75-78 ($04:BFB7) and 41-45 ($04:BF73 forward;
    /// $04:E077 backwards while the stage routine's argument is 2).</summary>
    public static (int[] Pulse, int[] Forward, int[] Reverse) Stage5Colours(SnesRom rom)
    {
        int[] Ring(int address) => [.. Enumerable.Range(0, 5).Select(i => rom.Word(address >> 16, (address & 0xFFFF) + 2 * i))];
        return (Ring(0x04BFB7), Ring(0x04BF73), Ring(0x04E077));
    }

    /// <summary>Stage 2's trigger ($00:F9D9): BG2's position $080E at least this (operand of CMP at $00:F9E4).</summary>
    private const int Stage2TriggerOperand = 0x00F9E5;

    /// <summary>Stage 2's fixed-colour gradient (HDMA channel 7 -> $2132, one byte per unit; set up with NMI setup 3 after
    /// script sub-command $0C).</summary>
    public const int Stage2GradientTable = 0x1EFA78;

    /// <summary>Stage 2's scroll (M5 step 3, docs/stage2-findings.md section 9): the shared start speed, its trigger speeds
    /// (entry 1 of $01:8E7B), the trigger, the ramp table, the brightness, and the gradient as a fixed colour per line.</summary>
    public static SideScrollTables Stage2(SnesRom rom)
    {
        int Word(int address) => rom.Word(address >> 16, address & 0xFFFF);
        var stage1 = Stage1(rom);
        return new SideScrollTables(
            StartSpeed: stage1.StartSpeed,
            Bg1SpeedAfterTrigger: Word(TriggerSpeeds + 4),
            Bg2SpeedAfterTrigger: Word(TriggerSpeeds + 6),
            TriggerDistance: Word(Stage2TriggerOperand),
            Ramps: stage1.Ramps,
            Gradient: FixedColours(ExpandHdma(rom, Stage2GradientTable, 1)),
            BrightnessBase: stage1.BrightnessBase,
            FadeStepsPerLevel: stage1.FadeStepsPerLevel);
    }

    /// <summary>Stage 4's trigger ($00:FA58, entry 3 of the table at $00:F9CD): BG2's position (operand of CMP at $00:FA5D) stops BG2's
    /// fetch; BG1's (operand of CMP at $00:FA6E) is the trigger. The camera's start is the operand of LDA at $00:E812 ($59); the colour
    /// cycle $00:CD4A reads 7 words each at $04:C875 and $04:C8B5.</summary>
    private const int Stage4Bg2StopOperand = 0x00FA5E, Stage4TriggerOperand = 0x00FA6F, Stage4CameraStartOperand = 0x00E813;
    public const int Stage4ColoursA = 0x04C875, Stage4ColoursB = 0x04C8B5, Stage4ColourWords = 7;


    /// <summary>Stage 6's scroll (M5 step 12ah2, docs/stage6-findings.md section 9): stage 2's trigger and fly-in ($00:F9D9, the speeds of $01:8E7B entry 5)
    /// plus the operands of the two-part routine $00:EAE2 and the commands $1E/$1F.</summary>
    public static Stage6ScrollTables Stage6(SnesRom rom)
    {
        int Word(int address) => rom.Word(address >> 16, address & 0xFFFF);
        var stage1 = Stage1(rom);
        return new Stage6ScrollTables(
            new SideScrollTables(stage1.StartSpeed, Word(TriggerSpeeds + 20), Word(TriggerSpeeds + 22), Word(0x00F9E5),
                stage1.Ramps, new int[224], stage1.BrightnessBase, stage1.FadeStepsPerLevel),
            BaseStart: Word(0x00EAFA), BaseBg1Speed: Word(0x00EB78), BaseBg2Speed: Word(0x00EB72), BaseTrigger: Word(0x00F9F8),
            BaseBg2SpeedAfter: Word(0x00FA04), MainOffSpeed: Word(0x02C836), MainOnSpeed: Word(0x02C849), Bg2StopPosition: Word(0x00D01E), Bg2Creep: Word(0x00D03A));
    }
    /// <summary>Stage 4's scroll (M5 step 12n, docs/stage4-findings.md section 9).</summary>
    public static Stage4ScrollTables Stage4(SnesRom rom)
    {
        int Word(int address) => rom.Word(address >> 16, address & 0xFFFF);
        var stage1 = Stage1(rom);
        return new Stage4ScrollTables(
            new SideScrollTables(stage1.StartSpeed, Word(TriggerSpeeds + 12), Word(TriggerSpeeds + 14), Word(Stage4TriggerOperand),
                stage1.Ramps, new int[224], stage1.BrightnessBase, stage1.FadeStepsPerLevel),
            Word(Stage4Bg2StopOperand), Word(Stage4CameraStartOperand),
            [.. Enumerable.Range(0, Stage4ColourWords).Select(i => Word(Stage4ColoursA + 2 * i)),
             .. Enumerable.Range(0, Stage4ColourWords).Select(i => Word(Stage4ColoursB + 2 * i))]);
    }

    /// <summary>$2132 writes per line as the fixed colour they leave (BGR555): bits 5, 6, 7 select red, green, blue, bits 0-4
    /// the intensity; a channel not selected keeps its value (0 before the first write).</summary>
    public static int[] FixedColours(int[] writes)
    {
        var colours = new int[writes.Length];
        int r = 0, g = 0, b = 0;
        for (int line = 0; line < writes.Length; line++)
        {
            int w = writes[line], i = w & 0x1F;
            if ((w & 0x20) != 0) r = i;
            if ((w & 0x40) != 0) g = i;
            if ((w & 0x80) != 0) b = i;
            colours[line] = r | g << 5 | b << 10;
        }
        return colours;
    }

    /// <summary>
    /// The value an HDMA channel leaves in its register on each screen line: header byte n (0 ends the table; $01-$80: one unit
    /// held for n lines; $81-$FF: repeat mode, a new unit on each of n &amp; $7F lines). After the end the last value stays.
    /// Units are little-endian, <paramref name="unitBytes"/> long.
    /// </summary>
    public static int[] ExpandHdma(SnesRom rom, int tableAddress, int unitBytes) =>
        ExpandHdma(a => rom.Byte((tableAddress + a) >> 16, (tableAddress + a) & 0xFFFF), unitBytes);

    /// <summary>The same for a table read byte by byte (offset from the table's start).</summary>
    public static int[] ExpandHdma(Func<int, int> byteAt, int unitBytes)
    {
        var lines = new int[Lines];
        int a = 0, line = 0, value = 0;
        int Read() { int v = 0; for (int i = 0; i < unitBytes; i++) v |= byteAt(a + i) << (8 * i); a += unitBytes; return v; }
        while (line < Lines)
        {
            int header = byteAt(a);
            a++;
            if (header == 0) break;
            int count = header == 0x80 ? 128 : header & 0x7F;
            bool repeat = header > 0x80;
            if (!repeat) value = Read();
            for (int i = 0; i < count && line < Lines; i++)
            {
                if (repeat) value = Read();
                lines[line++] = value;
            }
        }
        for (; line < Lines; line++) lines[line] = value;
        return lines;
    }
}
