namespace Axelay.RomTools;

/// <summary>
/// The game's second decompressor (routine $00:866C/$00:8679, docs/stage2-findings.md section 15): an LZSS variant on a
/// 1 KB ring buffer (cleared to 0 first, output starts at ring position 0, references count from $3DF), run by the stage
/// data lists of kind 1 ($00:831E) in chunks of $80 bytes. The stream starts with its own length (a word, counted from the
/// start); then command bytes c:
/// <list type="bullet">
/// <item>c &lt; $80: reference, one more byte n: copy (c &gt;&gt; 2) + 2 bytes from ring position ((c &lt;&lt; 8 | n) - $3DF) &amp; $3FF;</item>
/// <item>$80-$9F: c &amp; $1F literal bytes;</item>
/// <item>$A0-$BF: (c &amp; $1F) + 2 pairs of a 0 and a literal byte;</item>
/// <item>$C0-$DF: one more byte, written (c &amp; $1F) + 2 times;</item>
/// <item>$E0-$FF: (c &amp; $1F) + 2 zeros.</item>
/// </list>
/// The stream ends when its length is reached (checked before each command).
/// </summary>
public static class RingLz
{
    public sealed record Result(byte[] Data, int CompressedLength);

    public static Result Decompress(SnesRom rom, int bank, int address) => Decompress(rom.Bytes, SnesRom.Offset(bank, address));

    public static Result Decompress(ReadOnlySpan<byte> source, int start)
    {
        int length = source[start] | source[start + 1] << 8;
        var ring = new byte[0x400];
        var output = new List<byte>(0x4000);
        int at = 2;

        void Put(byte b)
        {
            ring[output.Count & 0x3FF] = b;
            output.Add(b);
        }

        byte Next(ReadOnlySpan<byte> src) => src[start + at++];

        while (at < length)
        {
            int c = Next(source);
            if (c < 0x80)
            {
                int from = ((c << 8 | Next(source)) - 0x3DF) & 0x3FF;
                for (int i = (c >> 2) + 2; i > 0; i--, from = (from + 1) & 0x3FF)
                    Put(ring[from]);
            }
            else if (c < 0xA0)
                for (int i = c & 0x1F; i > 0; i--)
                    Put(Next(source));
            else if (c < 0xC0)
                for (int i = (c & 0x1F) + 2; i > 0; i--)
                {
                    Put(0);
                    Put(Next(source));
                }
            else
            {
                byte fill = c < 0xE0 ? Next(source) : (byte)0;
                for (int i = (c & 0x1F) + 2; i > 0; i--)
                    Put(fill);
            }
        }
        return new Result([.. output], length);
    }
}
