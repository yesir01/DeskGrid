$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @('System.dll','System.Core.dll','System.Drawing.dll','System.Security.dll','System.Windows.Forms.dll','System.Web.Extensions.dll','System.Xaml.dll','System.Xml.dll','Microsoft.CSharp.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll') | ForEach-Object { '/reference:' + (Join-Path $fx $_) }
Add-Type -AssemblyName System.Drawing
$bmp = [Drawing.Bitmap]::new(64,64)
$g = [Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'
function Draw-RoundedBlock([string]$color,[int]$x,[int]$y,[int]$w,[int]$h,[int]$r) {
  $d=2*$r
  $p=[Drawing.Drawing2D.GraphicsPath]::new()
  $p.AddArc($x,$y,$d,$d,180,90)
  $p.AddArc(($x+$w-$d),$y,$d,$d,270,90)
  $p.AddArc(($x+$w-$d),($y+$h-$d),$d,$d,0,90)
  $p.AddArc($x,($y+$h-$d),$d,$d,90,90)
  $p.CloseFigure()
  $b=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($color))
  $g.FillPath($b,$p)
  $b.Dispose()
  $p.Dispose()
}
Draw-RoundedBlock '#4D51DA' 1 1 62 62 15
Draw-RoundedBlock '#FFFFFF' 12 13 16 38 4
Draw-RoundedBlock '#ABF6E3' 33 13 19 15 4
Draw-RoundedBlock '#D3D9FF' 33 33 19 18 4
$g.Dispose()
$stream=[IO.File]::Create((Join-Path $PSScriptRoot 'src\DeskGrid.ico'))
$icon=[IO.BinaryWriter]::new($stream)
try {
  $icon.Write([int16]0)
  $icon.Write([int16]1)
  $sizes=@(16,24,32,48,64)
  $icon.Write([int16]$sizes.Count)
  $offset=6+16*$sizes.Count
  $frames=[Collections.Generic.List[byte[]]]::new()
  foreach($size in $sizes) {
    $tile=[Drawing.Bitmap]::new($bmp,$size,$size)
    $buf=[IO.MemoryStream]::new()
    $tile.Save($buf,[Drawing.Imaging.ImageFormat]::Png)
    $frame=$buf.ToArray()
    $frames.Add($frame)
    $icon.Write([byte[]]@($size,$size,0,0))
    $icon.Write([int16]1)
    $icon.Write([int16]32)
    $icon.Write([int32]$frame.Length)
    $icon.Write([int32]$offset)
    $offset+=$frame.Length
    $buf.Dispose()
    $tile.Dispose()
  }
  foreach($frame in $frames) { $icon.Write([byte[]]$frame) }
} finally { $icon.Dispose(); $stream.Dispose(); $bmp.Dispose() }
$files=Get-ChildItem -LiteralPath .\src -Filter '*.cs' | Select-Object -ExpandProperty FullName
& "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:src\DeskGrid.ico /win32manifest:src\app.manifest /resource:src\Theme.xaml,Theme.xaml /out:DeskGrid.exe $refs $files
if($LASTEXITCODE){ throw "Build failed $LASTEXITCODE" }
Get-Item .\DeskGrid.exe | Select-Object FullName,Length
