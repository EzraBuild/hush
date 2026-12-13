# Screenshot the top-centre strip with GDI and count magenta pixels (the bar's colour).
param([string]$out)
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class Dpi { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }
"@
[Dpi]::SetProcessDPIAware() | Out-Null
$bmp = New-Object System.Drawing.Bitmap 600, 80
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen(660, 0, 0, 0, $bmp.Size)
$n = 0
for ($x = 0; $x -lt 600; $x += 2) { for ($y = 0; $y -lt 80; $y += 2) { $c = $bmp.GetPixel($x, $y); if ($c.R -gt 240 -and $c.G -lt 20 -and $c.B -gt 240) { $n++ } } }
if ($out) { $bmp.Save($out) }
"magenta pixels sampled: $n"
