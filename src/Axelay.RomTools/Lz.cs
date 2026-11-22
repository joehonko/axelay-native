namespace Axelay.RomTools;

/// <summary>
/// The game's graphics decompressor (routine $00:8922, docs/spike-b-findings.md): an LZ77 variant driven by flag bits
/// taken most significant first from flag bytes in the stream.
/// <list type="bullet">
/// <item>flag 1: copy one literal byte;</item>
/// <item>flags 0 0 n1 n0: short match, one byte b follows: copy n + 2 bytes from 256 - b back;</item>
/// <item>flags 0 1: long match, bytes b0 b1: distance from the top 13 bits, length from the low 3 bits of b1 (k + 2), or
/// when they are 0 from one more byte (b2 + 1); b2 = 0 ends the stream.</item>
/// </list>
/// Copies run byte by byte from what is already written, so they may overlap.
/// </summary>
public static class Lz
{
    /// <summary>Largest output accepted; real blocks are at most 12 KB.</summary>
    public const int MaxOutput = 0x20000;

    public sealed record Result(byte[] Data, int CompressedLength);

    public static Result Decompress(SnesRom rom, int bank, int address) => Decompress(rom.Bytes, SnesRom.Offset(bank, address));

    public static Result Decompress(ReadOnlySpan<byte> source, int start)
    {
        var output = new List<byte>(0x2000);
        int position = start, flags = 0, flagsLeft = 0;

        int NextFlag(ReadOnlySpan<byte> src)
        {
            if (flagsLeft == 0)
            {
                flags = Read(src);
                flagsLeft = 8;
            }
            flagsLeft--;
            int bit = (flags >> 7) & 1;
            flags = (flags << 1) & 0xFF;
            return bit;
        }

        int Read(ReadOnlySpan<byte> src)
        {
            if (position >= src.Length) throw new InvalidDataException($"Compressed stream at 0x{start:X6} runs past the end of the data.");
            return src[position++];
        }

        while (true)
        {
            if (NextFlag(source) == 1)
            {
                output.Add((byte)Read(source));
            }
            else
            {
                int distance, length;
                if (NextFlag(source) == 0)
                {
                    int n = NextFlag(source) << 1;
                    n |= NextFlag(source);
                    length = n + 2;
                    distance = 256 - Read(source);
                }
                else
                {
                    int b0 = Read(source), b1 = Read(source);
                    distance = 0x10000 - ((((b0 << 8) | b1) >> 3) | 0xE000);
                    int k = b1 & 7;
                    if (k != 0) length = k + 2;
                    else
                    {
                        int b2 = Read(source);
                        if (b2 == 0) break;
                        length = b2 + 1;
                    }
                }
                if (distance > output.Count)
                    throw new InvalidDataException($"Compressed stream at 0x{start:X6} copies from before its start.");
                for (int i = 0; i < length; i++) output.Add(output[output.Count - distance]);
            }
            if (output.Count > MaxOutput)
                throw new InvalidDataException($"Compressed stream at 0x{start:X6} produces more than {MaxOutput} bytes.");
        }
        return new Result(output.ToArray(), position - start);
    }
}
