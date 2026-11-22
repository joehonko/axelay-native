using System.Security.Cryptography;

namespace Axelay.RomTools;

/// <summary>
/// The Axelay (USA) ROM image: LoROM, 1 MB, no copier header (docs/rom-notes.md "Reference ROM"). Converts the CPU
/// addresses used in the research notes (bank:address, address $8000-$FFFF) to file offsets and reads bytes and words.
/// </summary>
public sealed class SnesRom
{
    /// <summary>SHA-1 of the reference ROM (rom-notes, verified against No-Intro).</summary>
    public const string ReferenceSha1 = "5ef7d869547a47cfb73402151330140a83ffed45";

    private readonly byte[] _data;

    public SnesRom(byte[] data)
    {
        if (data.Length % 0x8000 == 512)
            throw new InvalidDataException("The ROM has a 512-byte copier header; remove it first.");
        _data = data;
    }

    public static SnesRom Load(string path) => new(File.ReadAllBytes(path));

    public int Length => _data.Length;

    public ReadOnlySpan<byte> Bytes => _data;

    public string Sha1 => Convert.ToHexStringLower(SHA1.HashData(_data));

    public bool IsReference => Sha1 == ReferenceSha1;

    /// <summary>LoROM: bank b (mirrors $80-$FF folded onto $00-$7F), address $8000-$FFFF -> b * $8000 + address - $8000.</summary>
    public static int Offset(int bank, int address)
    {
        if (address < 0x8000 || address > 0xFFFF)
            throw new ArgumentOutOfRangeException(nameof(address), $"${address:X4} is not in the ROM half of a LoROM bank");
        return (bank & 0x7F) * 0x8000 + (address - 0x8000);
    }

    public static int Offset(int longAddress) => Offset(longAddress >> 16, longAddress & 0xFFFF);

    /// <summary>The CPU address (bank:address) of a file offset, as written in the notes.</summary>
    public static int CpuAddress(int offset) => (offset / 0x8000) << 16 | (0x8000 + offset % 0x8000);

    public byte Byte(int bank, int address) => _data[Offset(bank, address)];

    public int Word(int bank, int address)
    {
        int o = Offset(bank, address);
        return _data[o] | _data[o + 1] << 8;
    }

    public byte this[int offset] => _data[offset];
}
