# Usage: burst.ps1 <name> [seconds] [intervalMs]   full-res frames into tools/Showcase/shots/<name>_NN.png
param([string]$name, [double]$seconds = 10, [int]$interval = 500)
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type 'using System.Runtime.InteropServices; public class Dpi { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }'
[Dpi]::SetProcessDPIAware() | Out-Null
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$dir = Join-Path $PSScriptRoot 'shots'
New-Item -ItemType Directory -Force $dir | Out-Null
$end = (Get-Date).AddSeconds($seconds); $i = 0
while ((Get-Date) -lt $end) {
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen(0, 0, 0, 0, $bmp.Size)
    $bmp.Save((Join-Path $dir ('{0}_{1:D2}.png' -f $name, $i)), [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose(); $i++
    Start-Sleep -Milliseconds $interval
}
"$i frames"
