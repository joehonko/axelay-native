// montage.cs: tiles screenshots into one contact sheet, each scaled by 1/scale, with its frame number as a label
// strip (a bar whose length marks nothing; the order is the order given). Research aid for screen sequences (M6).
// Usage: dotnet build tools/analysis/montage.cs -o <dir>; dotnet <dir>/montage.dll <out.png> <columns> <scale> <a.png> [b.png ...]
#:project ../../src/Axelay.Assets/Axelay.Assets.csproj
using Axelay.Assets.Png;

string outPath = args[0];
int cols = int.Parse(args[1]), scale = int.Parse(args[2]);
var files = args.Skip(3).ToArray();
var imgs = files.Select(PngCodec.Load).ToArray();
int cw = imgs.Max(i => i.Width) / scale + 4, ch = imgs.Max(i => i.Height) / scale + 4;
int rows = (imgs.Length + cols - 1) / cols;
var px = new int[cols * cw * rows * ch];
Array.Fill(px, unchecked((int)0xFF404040));
for (int n = 0; n < imgs.Length; n++)
{
    var im = imgs[n];
    int ox = n % cols * cw + 2, oy = n / cols * ch + 2;
    for (int y = 0; y < im.Height / scale; y++)
        for (int x = 0; x < im.Width / scale; x++)
            px[(oy + y) * cols * cw + ox + x] = im.ColorAt(x * scale, y * scale) | unchecked((int)0xFF000000);
}
PngCodec.Save(outPath, PngImage.CreateArgb(cols * cw, rows * ch, px));
for (int n = 0; n < files.Length; n++) Console.WriteLine($"{n / cols},{n % cols}: {Path.GetFileName(files[n])}");
