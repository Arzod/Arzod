# Builds ITCore.exe with the C# compiler that ships with Windows. Nothing to install.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$src = Join-Path $root 'src'
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$meta = Join-Path $env:WINDIR 'System32\WinMetadata'
$ico = Join-Path $src 'app.ico'

# Logo: a processor with a glowing core, drawn separately for each size so small icons stay sharp.
function New-LogoPng([int]$n) {
    $bmp = New-Object Drawing.Bitmap $n, $n
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $u = $n / 64.0
    function Get-Round($x, $y, $w, $r) {
        $p = New-Object Drawing.Drawing2D.GraphicsPath
        $d = 2 * $r * $u; $x *= $u; $y *= $u; $w *= $u
        $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
        $p.AddArc($x + $w - $d, $y + $w - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $w - $d, $d, $d, 90, 90)
        $p.CloseFigure(); return , $p
    }
    $all = New-Object Drawing.RectangleF 0, 0, $n, $n
    $back = New-Object Drawing.Drawing2D.LinearGradientBrush $all, ([Drawing.Color]::FromArgb(45, 212, 191)), ([Drawing.Color]::FromArgb(47, 107, 224)), 50
    $g.FillPath($back, (Get-Round 1 1 62 15))
    $white = New-Object Drawing.Pen ([Drawing.Color]::White), (4 * $u)
    $white.StartCap = 'Round'; $white.EndCap = 'Round'
    foreach ($k in 24, 32, 40) {
        if ($n -lt 32 -and $k -eq 32) { continue }
        $g.DrawLine($white, [single]($k * $u), [single](9 * $u), [single]($k * $u), [single](16 * $u))
        $g.DrawLine($white, [single]($k * $u), [single](48 * $u), [single]($k * $u), [single](55 * $u))
        $g.DrawLine($white, [single](9 * $u), [single]($k * $u), [single](16 * $u), [single]($k * $u))
        $g.DrawLine($white, [single](48 * $u), [single]($k * $u), [single](55 * $u), [single]($k * $u))
    }
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(11, 19, 29))), (Get-Round 16 16 32 6))
    $g.DrawPath($white, (Get-Round 16 16 32 6))
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(94, 234, 212))), (Get-Round 26 26 12 3))
    $g.Dispose()
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    return , $ms.ToArray()
}

if (-not (Test-Path $ico)) {
    Add-Type -AssemblyName System.Drawing
    $sizes = 16, 24, 32, 48, 64, 128, 256
    $pngs = @{}
    foreach ($n in $sizes) { $pngs[$n] = New-LogoPng $n }
    $w = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
    $at = 6 + 16 * $sizes.Count
    foreach ($n in $sizes) {
        $w.Write([byte]($n % 256)); $w.Write([byte]($n % 256)); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$pngs[$n].Length); $w.Write([uint32]$at)
        $at += $pngs[$n].Length
    }
    foreach ($n in $sizes) { $w.Write([byte[]]$pngs[$n]) }
    $w.Close()
}
$out = Join-Path $root 'ITCore.exe'
& "$fw\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 "/out:$out" "/win32icon:$ico" `
    "/resource:$src\MainWindow.xaml,MainWindow.xaml" "/resource:$ico,app.ico" `
    "/lib:$fw\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll `
    /r:System.Xaml.dll /r:System.Management.dll /r:System.Xml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    /r:Microsoft.CSharp.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.VisualBasic.dll "/r:$fw\System.Runtime.WindowsRuntime.dll" "/r:$fw\System.Runtime.dll" `
    "/r:$meta\Windows.Foundation.winmd" "/r:$meta\Windows.Storage.winmd" "/r:$meta\Windows.Data.winmd" "/r:$meta\Windows.Media.winmd" "/r:$meta\Windows.Graphics.winmd" `
    "$src\*.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Write-Output "Built $out"

# The small program for users' computers: the shared remote parts and its own file.
$client = Join-Path $root 'Client'
$agent = Join-Path $client 'ITCoreAgent.exe'
New-Item -ItemType Directory -Force $client | Out-Null
& "$fw\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 "/out:$agent" "/win32icon:$ico" "/resource:$ico,app.ico" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    "$src\Link.cs" "$src\Call.cs" "$src\Remote.cs" "$src\RemoteScreen.cs" "$src\Admin.cs" "$src\Alert.cs" "$root\agent\Agent.cs"
if ($LASTEXITCODE -ne 0) { throw 'Agent build failed. Close ITCoreAgent if it is running.' }
Write-Output "Built $agent"
