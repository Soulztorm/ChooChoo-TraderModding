# Usage: shot.ps1 <name> [x y w h]   full-res capture of the primary screen (or a region) into tools/Showcase/shots/<name>.png
param([string]$name, [int]$x = 0, [int]$y = 0, [int]$w = 0, [int]$h = 0)
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type 'using System.Runtime.InteropServices; public class Dpi { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }'
[Dpi]::SetProcessDPIAware() | Out-Null
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
if ($w -le 0) { $x = 0; $y = 0; $w = $b.Width; $h = $b.Height }
$bmp = New-Object System.Drawing.Bitmap $w, $h
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($x, $y, 0, 0, $bmp.Size)
$dir = Join-Path $PSScriptRoot 'shots'
New-Item -ItemType Directory -Force $dir | Out-Null
$out = Join-Path $dir ($name + '.png')
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
"$out ${w}x${h}"
