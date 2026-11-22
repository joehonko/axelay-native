// wav-peaks.cs (M7 step 4): the loudest sample per interval of a 16-bit stereo WAV (AXELAY_WAV), and how often left and right differ,
// to see where the game played sound. Usage: dotnet wav-peaks.dll <file.wav> [seconds per column, default 1]
using System.Globalization;
var data = File.ReadAllBytes(args[0]);
double per = args.Length > 1 ? double.Parse(args[1], CultureInfo.InvariantCulture) : 1;
int rate = BitConverter.ToInt32(data, 24), n = (data.Length - 44) / 4, chunk = (int)(rate * per);
var line = new List<string>();
long differ = 0;
for (int start = 0; start < n; start += chunk)
{
    int peak = 0;
    for (int i = start; i < Math.Min(n, start + chunk); i++)
    {
        short l = BitConverter.ToInt16(data, 44 + i * 4), r = BitConverter.ToInt16(data, 46 + i * 4);
        peak = Math.Max(peak, Math.Max(Math.Abs((int)l), Math.Abs((int)r)));
        if (l != r) differ++;
    }
    line.Add($"{start / (double)rate:0.#}:{peak}");
}
Console.WriteLine($"{n / (double)rate:0.0} s, left != right in {differ} of {n} samples");
Console.WriteLine(string.Join(" ", line));
