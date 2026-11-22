namespace Axelay.Core.Sound;

/// <summary>What the game asks of the sound side in one logic step, in order (docs/sound-findings.md sections 2-3).</summary>
public enum SoundEventKind
{
    /// <summary>A command byte for the queue (after the same-frame repeat rule of $00:9C0E).</summary>
    Push,
    /// <summary>The queue reset $00:9BD2: the ring then holds $78 alone (announces a set load).</summary>
    Reset,
    /// <summary>A sound set loaded at once ($00:809A -> $00:80A8): the game waits for the upload.</summary>
    Load,
    /// <summary>A sound set the idle loop loads after the step ($00:8115 stores it, $00:8120 -> $00:80A8).</summary>
    LoadDeferred,
}

/// <summary>One request: <see cref="Value"/> is the command byte (push) or the set's list address in bank $01 (loads).</summary>
public readonly record struct SoundEvent(SoundEventKind Kind, int Value)
{
    public override string ToString() => Kind switch
    {
        SoundEventKind.Push => $"push {Value:X2}",
        SoundEventKind.Reset => "reset",
        SoundEventKind.Load => $"load {Value:X4}",
        _ => $"defer {Value:X4}",
    };
}

/// <summary>
/// The game's side of the sound queue as far as the logic decides it (docs/sound-findings.md section 3): the push $00:9C0E drops a
/// command equal to the last one pushed ($4C), which the NMI clears ($00:8DD9) before each logic step, so the same command twice in
/// one step goes out once. The ring itself (256 entries, the oldest dropped when full), the per-frame sender and the uploads belong to
/// the host's sound port (Axelay.Sound.SoundPort), which takes <see cref="Events"/> in order after each step.
/// Deterministic and framework-free.
/// </summary>
public sealed class SoundQueue
{
    private readonly List<SoundEvent> _events = [];
    private readonly List<SoundEvent> _requested = [];
    private int _last;   // $4C

    /// <summary>This step's requests after the repeat rule, in order: what the sound port is handed.</summary>
    public IReadOnlyList<SoundEvent> Events => _events;

    /// <summary>This step's requests before the repeat rule (every call of the push, the captures' push rows).</summary>
    public IReadOnlyList<SoundEvent> Requested => _requested;

    /// <summary>Steps since the last <see cref="Reset"/> or load (no ordering role; for tests and the host).</summary>
    public int StepsSinceReset { get; private set; }

    /// <summary>The start of a logic step: the NMI clears $4C (a 16-bit store: $4C and $4D) and this step's lists start empty.</summary>
    public void BeginStep()
    {
        _last = 0;
        _events.Clear();
        _requested.Clear();
        StepsSinceReset++;
    }

    /// <summary>$00:9C0E: queue a command unless it equals the last one pushed in this step (or is 0 before any push).</summary>
    public void Push(int command)
    {
        command &= 0xFF;
        _requested.Add(new(SoundEventKind.Push, command));
        if (command == _last) return;
        _last = command;
        _events.Add(new(SoundEventKind.Push, command));
    }

    /// <summary>Several pushes in order (a list a ported routine collected).</summary>
    public void PushAll(IEnumerable<int> commands)
    {
        foreach (int c in commands) Push(c);
    }

    /// <summary>$00:9BD2 (the mode changes before a set load): the ring holds $78 alone. $4C stays as it is.</summary>
    public void Reset()
    {
        _requested.Add(new(SoundEventKind.Reset, 0));
        _events.Add(new(SoundEventKind.Reset, 0));
        StepsSinceReset = 0;
    }

    /// <summary>$00:809A: load the set with this list address at once (the receiver empties the ring first).</summary>
    public void Load(int list)
    {
        _requested.Add(new(SoundEventKind.Load, list));
        _events.Add(new(SoundEventKind.Load, list));
        StepsSinceReset = 0;
    }

    /// <summary>$00:8115: the idle loop loads this set after the step (the receiver empties the ring first).</summary>
    public void LoadDeferred(int list)
    {
        _requested.Add(new(SoundEventKind.LoadDeferred, list));
        _events.Add(new(SoundEventKind.LoadDeferred, list));
        StepsSinceReset = 0;
    }
}

/// <summary>
/// The sound tables the logic reads (the pack's sound.json; docs/sound-findings.md section 2): per stage index the set and its music
/// command and a second command (the "fourth byte"; $01:8354: the set loaded at $00:A0F0, both commands pushed at $00:A109), the script's
/// sub-command 1 sets by argument ($01:E94D) and the song table ($01:859A, read by no code found). Lists are bank $01 addresses.
/// </summary>
public sealed record SoundTables(IReadOnlyList<(int List, int Music, int Fourth)> Stages, IReadOnlyDictionary<int, int> ScriptSets,
    IReadOnlyList<(int Id, int Music, int List)> Songs)
{
    /// <summary>No tables (a run without the pack's sound): stage and script loads are not emitted.</summary>
    public static SoundTables None { get; } = new([], new Dictionary<int, int>(), []);
}
