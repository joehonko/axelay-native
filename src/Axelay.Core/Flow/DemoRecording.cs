using Axelay.Core.Player;

namespace Axelay.Core.Flow;

/// <summary>
/// One of the six demos (mode $0D, $00:A9CB; docs/flow-findings.md section 8): a recording made with the game's own state at its start,
/// decompressed to $7F:7000. Header: the stage (the demo set-up writes it over word 0), the auto-fire setting ($1E38), the difficulty
/// ($1E3A), the random state ($56), the clock ($D6), then 17 words to $0330-$0351 (the weapon slots and the shots' tile offsets);
/// then (pad word, steps) pairs from $7F:7030 on. The stage set-up (mode 5 sub-state 0, $00:A164) loads the header; each play step
/// ($00:A211) counts the current pair's steps down (the first pair's count is one more: $00:AB0B) and moves to the next at 0, and the
/// pad is the pair's word.
/// </summary>
/// <param name="Stage">The stage index (0-5).</param>
/// <param name="Slots">$0330-$0351: the weapon slots ($0330-$0339) and the tile offsets.</param>
/// <param name="Input">The (pad, steps) pairs as stored (the first pair's steps before the set-up's + 1).</param>
public sealed record DemoRecording(int Stage, int RapidFire, int Difficulty, ushort Random, ushort Clock, IReadOnlyList<ushort> Slots,
    IReadOnlyList<(Pad Pad, int Steps)> Input)
{
    /// <summary>The weapon slots the demo's stage starts with.</summary>
    public IReadOnlyList<ushort> Loadout => [.. Slots.Take(5)];
}

/// <summary>A demo being played: the recording's pad per step ($00:A236).</summary>
public sealed class DemoPlayer(DemoRecording recording)
{
    private int _entry;
    private ushort _left = (ushort)(recording.Input.Count > 0 ? recording.Input[0].Steps + 1 : 0);   // 16 bits: a pair of 0 steps holds 65,536

    public DemoRecording Recording => recording;

    /// <summary>The recording has run out (its last pair, (0, 0), reached). The original would hold no buttons for 65,536 steps; the
    /// port ends the demo there (a liberty: the original's demos end earlier, when the ship loses a life).</summary>
    public bool Finished => _entry == recording.Input.Count - 1 && recording.Input[_entry].Steps == 0;

    /// <summary>The pad for the next play step.</summary>
    public Pad Next()
    {
        if (--_left == 0 && _entry + 1 < recording.Input.Count)
        {
            _entry++;
            _left = (ushort)recording.Input[_entry].Steps;
        }
        return _entry < recording.Input.Count ? recording.Input[_entry].Pad : Pad.None;
    }
}
