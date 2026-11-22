# side-by-side.ps1: puts two pictures of the same size next to each other (left | right), scaled by -Scale, and prints how
# many pixels differ (any channel off by more than -Tolerance) and the bounding box of the differences. For checking the
# port's pictures against Mesen2's shots (M4 step 12).
# Usage: powershell -File tools/analysis/side-by-side.ps1 <left.png> <right.png> <out.png> [-Scale 1] [-Tolerance 8]
param([string]$Left, [string]$Right, [string]$Out, [int]$Scale = 1, [int]$Tolerance = 8)
Add-Type -AssemblyName System.Drawing
$a = [System.Drawing.Bitmap]::new((Resolve-Path $Left).Path)
$b = [System.Drawing.Bitmap]::new((Resolve-Path $Right).Path)
$w = [Math]::Min($a.Width, $b.Width); $h = [Math]::Min($a.Height, $b.Height)
$count = 0; $x0 = $w; $y0 = $h; $x1 = -1; $y1 = -1
for ($y = 0; $y -lt $h; $y++) {
    for ($x = 0; $x -lt $w; $x++) {
        $p = $a.GetPixel($x, $y); $q = $b.GetPixel($x, $y)
        if ([Math]::Abs($p.R - $q.R) -gt $Tolerance -or [Math]::Abs($p.G - $q.G) -gt $Tolerance -or [Math]::Abs($p.B - $q.B) -gt $Tolerance) {
            $count++
            if ($x -lt $x0) { $x0 = $x }; if ($x -gt $x1) { $x1 = $x }; if ($y -lt $y0) { $y0 = $y }; if ($y -gt $y1) { $y1 = $y }
        }
    }
}
$o = [System.Drawing.Bitmap]::new(($a.Width + $b.Width + 4) * $Scale, [Math]::Max($a.Height, $b.Height) * $Scale)
$g = [System.Drawing.Graphics]::FromImage($o)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
$g.Clear([System.Drawing.Color]::Magenta)
$g.DrawImage($a, 0, 0, $a.Width * $Scale, $a.Height * $Scale)
$g.DrawImage($b, ($a.Width + 4) * $Scale, 0, $b.Width * $Scale, $b.Height * $Scale)
$o.Save([System.IO.Path]::GetFullPath($Out), [System.Drawing.Imaging.ImageFormat]::Png)
"$count pixels differ" + $(if ($count -gt 0) { " in x $x0-$x1, y $y0-$y1" } else { "" })
$g.Dispose(); $o.Dispose(); $a.Dispose(); $b.Dispose()
