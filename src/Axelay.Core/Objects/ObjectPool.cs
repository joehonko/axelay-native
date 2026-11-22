namespace Axelay.Core.Objects;

/// <summary>
/// A pool of object records with the original's pointer allocator (docs/enemy-findings.md section 1): the search starts at
/// the pointer, which remembers the slot it found (so the next search starts there and passes it once it is taken), or the
/// end when none was free; once at the end it fails without searching until $02:ACFF resets it at the start of the next step.
/// Pool A ($12B8, 32 records, $02:AE71 with pointer $72) and pool B ($15B8, 28 records, $02:AEAD with pointer $70).
/// </summary>
public sealed class ObjectPool
{
    public const int RecordSize = 24;

    public ObjectPool(int firstAddress, int count)
    {
        FirstAddress = firstAddress;
        Slots = Enumerable.Range(0, count).Select(_ => new ObjectRecord()).ToArray();
    }

    /// <summary>The first record's work-RAM address in the original (for replays and debugging).</summary>
    public int FirstAddress { get; }

    public ObjectRecord[] Slots { get; }

    public int Count => Slots.Length;

    /// <summary>The allocator's pointer as a slot index (Count = at the end).</summary>
    public int Pointer { get; set; }

    public int AddressOf(int slot) => FirstAddress + slot * RecordSize;

    /// <summary>$02:ACFF: the pointer back to the first record.</summary>
    public void ResetPointer() => Pointer = 0;

    /// <summary>$02:AE61 from the last record ($03:FB14 for pool B): the last free record searching backwards; the pointer is
    /// not used. -1 when none is free.</summary>
    public int AllocateFromEnd()
    {
        for (int s = Count - 1; s >= 0; s--) if (Slots[s].IsFree) return s;
        return -1;
    }

    /// <summary>A free record from the pointer on, or -1 (the original's carry set).</summary>
    public int Allocate()
    {
        if (Pointer >= Count) return -1;
        for (int s = Pointer; s < Count; s++)
            if (Slots[s].IsFree) { Pointer = s; return s; }
        Pointer = Count;
        return -1;
    }
}
