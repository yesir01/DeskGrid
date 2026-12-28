param([switch]$Verify)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @('System.dll','System.Core.dll','System.IO.Compression.dll','System.Drawing.dll','System.Security.dll','System.Windows.Forms.dll','System.Web.Extensions.dll','System.Xaml.dll','System.Xml.dll','Microsoft.CSharp.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll') | ForEach-Object { '/reference:' + (Join-Path $fx $_) }
$files=Get-ChildItem -LiteralPath .\src -Filter '*.cs'
$flags=@()
$output='DeskGrid.exe'
if($Verify){
    $flags+= '/define:VERIFY'
    $target=New-Item -ItemType Directory -Force -Path '.\checks\verify'
    $output=Join-Path $target.FullName 'DeskGrid.exe'
}else{
    $files=$files | Where-Object { $_.Name -notmatch '(Checks|Verification)\.cs$' }
}
$files=$files | Select-Object -ExpandProperty FullName
& "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:src\DeskGrid.ico /win32manifest:src\app.manifest /resource:src\Theme.xaml,Theme.xaml "/out:$output" $flags $refs $files
if($LASTEXITCODE){ throw "Build failed $LASTEXITCODE" }
Get-Item -LiteralPath $output | Select-Object FullName,Length
if($Verify){
    $process=Start-Process -FilePath $output -WorkingDirectory $target.FullName -ArgumentList '--verify' -PassThru -WindowStyle Hidden -Wait
    if($process.ExitCode){throw "Verification failed $($process.ExitCode). See checks\verify\checks."}
    $report=Get-ChildItem -Directory (Join-Path $target.FullName 'checks') -Filter 'run-*'|Sort-Object Name -Descending|Select-Object -First 1
    $report.FullName
    if($env:DESKGRID_FRAMES -eq '1'){
        if($env:DESKGRID_SW_FRAMES -eq '1'){Get-Content (Join-Path $report.FullName 'sweep.txt')}
        Get-Content (Join-Path $report.FullName 'frames.txt') -Tail 2
    }elseif($env:DESKGRID_STRESS -eq '1'){
        Get-Content (Join-Path $report.FullName 'stress.txt') -Tail 2
    }else{Get-Content (Join-Path $report.FullName 'checks.txt') -Tail 1}
}
