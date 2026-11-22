namespace Axelay.Core.Stage;

/// <summary>
/// Stage 5's per-stage routine beside the scroll (docs/stage5-findings.md section 9; entry 4 of $00:C94E, $00:CDB8): the lava's
/// wave (BG2's horizontal scroll per line, HDMA channel 1 from the table $7E:F600 that $00:AE7C built once at the setup and $00:AEEA
/// refills every step) and the colour animation of the lava and its lights. Values as the original keeps them in work RAM.
/// </summary>
public sealed class Stage5Lava
{
    /// <summary>Lines of one wave period (blocks of 32 repeated lines of the table).</summary>
    public const int WaveLines = 32;

    /// <summary>First palette entries of the three colour animations: the lava's five colours (41-45) and the four lights (75-78).</summary>
    public const int FirstLavaColour = 41, LavaColours = 5, FirstLightColour = 75, LightColours = 4;

    private readonly IReadOnlyList<int> _sine, _pulse, _forward, _reverse;
    private readonly ushort[] _wave = new ushort[WaveLines];

    /// <param name="pulse">The rings of five colours ($04:BFB7, $04:BF73, $04:E077) and the start values of the wave phase and of the two counters come from the pack (LavaFile).</param>
    /// <param name="pulse">The rings of five colours ($04:BFB7, $04:BF73, $04:E077) and the start values of the wave phase and of the two counters, from the pack (<c>LavaFile</c>).</param>
    public Stage5Lava(IReadOnlyList<int> sine, IReadOnlyList<int> pulse, IReadOnlyList<int> forward, IReadOnlyList<int> reverse, int flatLines, int startPhase, int pulseClock, int lavaClock)
    {
        _sine = sine;
        _pulse = pulse;
        _forward = forward;
        _reverse = reverse;
        FlatLines = flatLines;
        WavePhase = (ushort)startPhase;
        PulseClock = (ushort)pulseClock;
        LavaClock = (ushort)lavaClock;
    }

    /// <summary>Screen lines before the wave starts (the first count of the table, set by $00:AE7C with A = $30): BG2 holds $7E:F700 there.</summary>
    public int FlatLines { get; }

    /// <summary>$7E:F7FE: the wave's phase, 2 more every step (its start is a value left in work RAM by stage 4, only its low byte matters).</summary>
    public ushort WavePhase { get; private set; }

    /// <summary>$7E:F702 on: BG2's horizontal scroll on the wave's lines, repeated every 32 lines from <see cref="FlatLines"/>.</summary>
    public IReadOnlyList<ushort> Wave => _wave;

    /// <summary>$7E:F700: BG2's horizontal scroll on the flat lines ($1E24).</summary>
    public ushort FlatScroll { get; private set; }

    /// <summary>$C0 and $C2: the colour animations' counters.</summary>
    public ushort PulseClock { get; private set; }
    public ushort LavaClock { get; private set; }

    /// <summary>
    /// The routine $00:CDB8, after the scroll: the wave is refilled from this step's positions, then (unless <paramref name="gate"/>
    /// = 3, the boss's lights, not ported) the lights' ring turns every 16 steps and the lava's ring every 8 (backwards when the gate
    /// is 2).
    /// </summary>
    public void StageRoutine(int gate, int bg1V, int bg2V, int horizontal, PaletteBuffer? palette = null, BossRings? rings = null)
    {
        BuildWave(bg1V, bg2V, horizontal);
        if (gate == 3) { BossColours(palette, rings); return; }

        PulseClock = (ushort)(PulseClock + 1 < 0x40 ? PulseClock + 1 : 0);
        int x = (PulseClock >> 3) & 0xFE;
        for (int i = 0; i < LightColours; i++)
        {
            palette?.Load(FirstLightColour + i, [_pulse[x / 2]]);
            x = (x + 2) % 10;
        }

        LavaClock = (ushort)(LavaClock + 1 < 0x28 ? LavaClock + 1 : 0);
        x = (LavaClock >> 2) & 0xFE;
        for (int i = 0; i < LavaColours; i++)
        {
            if (gate == 2) palette?.Load(FirstLavaColour + LavaColours - 1 - i, [_reverse[x / 2]]);
            else palette?.Load(FirstLavaColour + i, [_forward[x / 2]]);
            x = (x + 2) % 10;
        }
    }

    /// <summary>$C4 and $C6, the counters of the boss's other two rings ($C2 is the lava's, <see cref="LavaClock"/>); their start values are as
    /// stage 4 leaves them (fitted to the capture: Hypothesis).</summary>
    public ushort BossClock4 { get; private set; } = StartBossClock4;
    public ushort BossClock6 { get; private set; } = StartBossClock6;
    private const ushort StartBossClock4 = 0, StartBossClock6 = 0;

    /// <summary>The routine $00:CE9D (gate 3, the boss, from frame 93,005): three rings of colours turn once every 8 steps: $04:D079 (5 colours) into
    /// entries 94 down to 90 on $C2 (mod 40), $04:D0BB (4) into 126 down to 123 on $C6 (mod 32), and $04:CDD1 into 184-186 with $04:CDD7 into 189-187
    /// on $C4 (mod 24, three colours each, the second starting from the third place of the first).</summary>
    private void BossColours(PaletteBuffer? palette, BossRings? rings)
    {
        LavaClock = (ushort)(LavaClock + 1 < 0x28 ? LavaClock + 1 : 0);
        int x = (LavaClock >> 2) & 0xFE;
        for (int i = 0; i < 5; i++)
        {
            if (rings != null) palette?.Load(94 - i, [rings.D079[x / 2]]);
            x = (x + 2) % 10;
        }
        BossClock6 = (ushort)(BossClock6 + 1 < 0x20 ? BossClock6 + 1 : 0);
        x = (BossClock6 >> 2) & 0xFE;
        for (int i = 0; i < 4; i++)
        {
            if (rings != null) palette?.Load(126 - i, [rings.D0BB[x / 2]]);
            x = (x + 2) % 8;
        }
        BossClock4 = (ushort)(BossClock4 + 1 < 0x18 ? BossClock4 + 1 : 0);
        x = (BossClock4 >> 2) & 0xFE;
        for (int i = 0; i < 3; i++)
        {
            if (rings != null) palette?.Load(184 + i, [rings.CDD1[x / 2]]);
            if (i < 2) x = (x + 2) % 6;
        }
        for (int i = 0; i < 3; i++)
        {
            if (rings != null) palette?.Load(189 - i, [rings.CDD7[x / 2]]);
            x = (x + 2) % 6;
        }
    }

    // $00:AEEA: phase += 2; angle = ((BG2 - BG1) & $1F) x 8 + phase, 8 more per line; each value is $1E24 plus the sign-extended high
    // byte of the sine doubled
    private void BuildWave(int bg1V, int bg2V, int horizontal)
    {
        WavePhase = (ushort)(WavePhase + 2);
        int angle = ((bg2V - bg1V) & 0x1F) * 8 + WavePhase;
        for (int i = 0; i < WaveLines; i++, angle += 8)
            _wave[i] = (ushort)((sbyte)(_sine[angle & 0xFF] * 2 >> 8) + horizontal);
        FlatScroll = (ushort)horizontal;
    }

    /// <summary>BG2's horizontal scroll on a screen line, as the table of $00:AE7C and $00:AEEA gives it.</summary>
    public ushort ScrollAt(int line) => line < FlatLines ? FlatScroll : _wave[(line - FlatLines) % WaveLines];
}

/// <summary>The boss's colour rings from the pack (enemy tables ringD079, ringD0BB, ringCDD1, ringCDD7).</summary>
public sealed record BossRings(IReadOnlyList<int> D079, IReadOnlyList<int> D0BB, IReadOnlyList<int> CDD1, IReadOnlyList<int> CDD7);
