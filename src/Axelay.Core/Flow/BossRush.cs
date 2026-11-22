using Axelay.Core.Enemies;
using Axelay.Core.Player;
using Axelay.Core.Sound;
using Axelay.Core.Stage;

namespace Axelay.Core.Flow;

/// <summary>One fight of the boss rush: the boss's record kind and, for a boss with its own song, the song-only set the stage loads
/// for it and the command that starts it (the original's requests, docs/milestone-9.md step 5 research).</summary>
public sealed record RushFight(int Type, int? Song = null, int Start = 0);

/// <summary>
/// New mode's boss rush (M9 step 5, decision 0006; not the original's). Nine fights: stage 1's mid-boss and boss, stage 2's boss,
/// stage 3's mid-boss and boss, stage 4's and 5's bosses, stage 6's machine and boss. For each fight the run is carried ahead
/// (<see cref="Skip"/>), without buttons and with the ship held blinking (it cannot be hit), until the boss is in the enemy pools and,
/// for a boss with its own song, until the stage has started that song; the skipped steps' sound requests are dropped. The picture then
/// fades in (<see cref="Brightness"/>, a cap the host applies); for a boss with its own song a short cue plays: the original's music
/// fade-out, then the song-only load and its start, as the original does them but sooner (<see cref="FadeAt"/> and the times after it; no warning
/// sounds: tried 2026-11-22, too long on the mid-bosses for the user). A beaten mid-boss fades out at once and the run is carried on to the next fight;
/// a beaten end boss fades out after <see cref="EndDelaySteps"/> and the run is carried on to its stage clear without sound (no
/// fanfare). From a beaten boss to the next fade-in the ship cannot be hit (held blinking), so lives and weapons are as the fight left
/// them (a ship already exploding finishes its death during the skip, as it would have); the ship blinks a short while after each
/// skip, as after a spawn. Lost weapons stay lost from stage to stage (<see cref="GameFlow"/>; the original restores them at a clear).</summary>
public sealed class BossRush
{
    /// <summary>The fights of a stage, in order.</summary>
    public static IReadOnlyList<RushFight> Fights(int stageIndex) => stageIndex switch
    {
        0 => [new(MidBoss.Type), new(FinalBoss.Type, 0x8132, 0x56)],
        1 => [new(Stage2Boss.Type, 0x813B, 0x57)],
        2 => [new(Stage3MidBoss.Type), new(Stage3Boss.Type, 0x8144, 0x58)],
        3 => [new(Stage4Boss.Type, 0x814D, 0x59)],
        4 => [new(Stage5Boss.Type, 0x8156, 0x5A)],
        5 => [new(Stage6Types.Machine, 0x80BD, 0x54), new(Stage6Types.Boss)],
        _ => [],
    };

    /// <summary>The boss types (enemy pools' record kind) a stage's rush stops at, in order.</summary>
    public static IReadOnlyList<int> Targets(int stageIndex) => [.. Fights(stageIndex).Select(f => f.Type)];

    /// <summary>The stage whose weapon-select options the rush offers (stage 5: everything but the wind laser, which only the side
    /// view's stage 6 offers and which has no top-view shot).</summary>
    public const int OptionsStage = 4;

    /// <summary>Steps a skip gives up after (stage 6's final boss comes about 22,000 steps into the stage).</summary>
    public const int MaxSkipSteps = 40000;

    /// <summary>Steps per brightness level of the fades (15 levels: half a second).</summary>
    public const int FadeStepsPerLevel = 2;

    /// <summary>Steps a fought boss must stay out of the pools to count as beaten.</summary>
    public const int GoneSteps = 4;

    /// <summary>Steps from a beaten end boss to its fade-out (its explosion plays).</summary>
    public const int EndDelaySteps = 60;

    /// <summary>The original's music fade-out before a boss song, and the cue's times after the fade-in starts (the original: about 160
    /// steps from the fade-out to the load and 70-130 from the load to the start).</summary>
    public const int MusicFade = 0x74;
    public const int FadeAt = 0, LoadAt = 40, StartAt = 140;

    /// <summary>The blink after a skip (as a spawn's, $0324 = $80).</summary>
    public const ushort BlinkAfterSkip = 0x80;

    private enum Phase { Seek, FadeIn, Fight, FadeOut, EndDelay, EndFadeOut, Done }

    private Phase _phase = Phase.Seek;
    private int _fight;   // index into Fights
    private int _t;       // steps in the phase
    private readonly List<(int At, SoundEvent Event)> _cue = [];
    private int _cueClock;

    /// <summary>The highest brightness the picture may show now (0-15), or null for no cap: the fades around the skips.</summary>
    public int? Brightness { get; private set; }

    /// <summary>Steps the last skip carried the run (for tests).</summary>
    public int LastSkip { get; private set; }

    /// <summary>The fights reached so far in this game (each skip that found its boss counts one).</summary>
    public int FightsReached { get; private set; }

    /// <summary>A new game: no fights reached yet.</summary>
    public void Reset()
    {
        FightsReached = 0;
        NewRun();
    }

    /// <summary>A stage's run starts (a new game's, after a clear or a continue): its first fight, the picture dark until the skip.</summary>
    public void NewRun()
    {
        (_phase, _fight, _t) = (Phase.Seek, 0, 0);
        _cue.Clear();
        Brightness = 0;
    }

    /// <summary>Before the flow steps a run: the cue's sounds that are due, the fades, and the skips. <paramref name="sound"/> is the
    /// flow's queue (this step's). Afterwards the run may have reached its stage clear (then the flow does not step it).</summary>
    public void BeforeStep(StageRun run, int stageIndex, SoundQueue sound)
    {
        var fights = Fights(stageIndex);
        if (run.Paused) return;
        PlayCue(sound);
        if (run.Mode is not (StageMode.FlyIn or StageMode.Play)) return;
        _t++;
        switch (_phase)
        {
            case Phase.Seek:
                if (_fight >= fights.Count) { (_phase, Brightness) = (Phase.Done, null); break; }
                Skip(run, fights[_fight]);
                StartCue(fights[_fight]);
                (_phase, _t, Brightness) = (Phase.FadeIn, 0, 0);
                break;
            case Phase.FadeIn:
                Brightness = Math.Min(15, _t / FadeStepsPerLevel);
                if (Brightness == 15) (_phase, _t, Brightness) = (Phase.Fight, 0, null);
                break;
            case Phase.Fight:
                if (run.Ship.Leaving) { _fight = fights.Count; (_phase, _t) = (Phase.EndDelay, 0); break; }   // the stage is won (a dying boss may keep its record)
                if (Present(run, fights[_fight].Type)) { _t = 0; break; }
                if (_t < GoneSteps) break;
                _fight++;
                (_phase, _t) = _fight < fights.Count ? (Phase.FadeOut, 0) : (Phase.EndDelay, 0);
                break;
            case Phase.FadeOut:
                Brightness = Math.Max(0, 15 - _t / FadeStepsPerLevel);
                if (Brightness == 0) { (_phase, _t) = (Phase.Seek, 0); goto case Phase.Seek; }
                break;
            case Phase.EndDelay:
                if (_t >= EndDelaySteps) (_phase, _t) = (Phase.EndFadeOut, 0);
                break;
            case Phase.EndFadeOut:
                Brightness = Math.Max(0, 15 - _t / FadeStepsPerLevel);
                if (Brightness != 0) break;
                _cue.Clear();
                Carry(run, r => r.Mode is not (StageMode.FlyIn or StageMode.Play));
                _phase = Phase.Done;
                break;
        }
        // from a beaten boss to the skip the ship cannot be hit (the skip then sets the short blink after it)
        if (_phase is Phase.FadeOut or Phase.EndDelay or Phase.EndFadeOut) run.Ship.HoldBlink();
    }

    private static bool Present(StageRun run, int type) =>
        run.Enemies.PoolA.Slots.Any(r => !r.IsFree && r.Kind == type) || run.Enemies.PoolB.Slots.Any(r => !r.IsFree && r.Kind == type);

    // carried ahead to the fight: the boss there and, for a boss with a song, the song started by the stage (both as the original asks)
    private void Skip(StageRun run, RushFight fight)
    {
        bool loaded = fight.Song == null, started = fight.Song == null;
        void Watch(SoundQueue q)
        {
            foreach (var e in q.Events)
            {
                if (e.Kind is SoundEventKind.Load or SoundEventKind.LoadDeferred && e.Value == fight.Song) loaded = true;
                else if (loaded && e.Kind == SoundEventKind.Push && e.Value == fight.Start) started = true;
            }
        }
        LastSkip = Carry(run, r => Present(r, fight.Type) && started, Watch);
        if (Present(run, fight.Type)) FightsReached++;
        run.Ship.Blink(BlinkAfterSkip);
    }

    // the run stepped without buttons, the ship held blinking, its sound requests dropped, until done (or the run ends)
    private static int Carry(StageRun run, Func<StageRun, bool> done, Action<SoundQueue>? watch = null)
    {
        var (queue, owns) = (run.Sound, run.OwnsSoundStep);
        var scratch = new SoundQueue();
        (run.Sound, run.OwnsSoundStep) = (scratch, true);
        int steps = 0;
        while (steps < MaxSkipSteps && run.Mode is StageMode.FlyIn or StageMode.Play && !done(run))
        {
            run.Ship.HoldBlink();
            run.Step(Pad.None);
            watch?.Invoke(scratch);
            steps++;
        }
        (run.Sound, run.OwnsSoundStep) = (queue, owns);
        return steps;
    }

    // a boss's own song: the music's fade-out, the song-only load, its start (a fight without a song keeps the music playing)
    private void StartCue(RushFight fight)
    {
        _cue.Clear();
        _cueClock = 0;
        if (fight.Song is not { } song) return;
        _cue.Add((FadeAt, new(SoundEventKind.Push, MusicFade)));
        _cue.Add((LoadAt, new(SoundEventKind.LoadDeferred, song)));
        _cue.Add((StartAt, new(SoundEventKind.Push, fight.Start)));
    }

    private void PlayCue(SoundQueue sound)
    {
        if (_cue.Count == 0) return;
        foreach (var (_, e) in _cue.Where(c => c.At == _cueClock))
        {
            if (e.Kind == SoundEventKind.LoadDeferred) sound.LoadDeferred(e.Value);
            else sound.Push(e.Value);
        }
        _cue.RemoveAll(c => c.At <= _cueClock);
        _cueClock++;
    }
}
